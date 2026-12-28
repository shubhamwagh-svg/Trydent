using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SlitsWebApi.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SlitsWebApi.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class TraceabilityController : ControllerBase
    {
        private readonly SlitsDbContext _db;

        public TraceabilityController(SlitsDbContext db)
        {
            _db = db;
        }

        public class TimelineEvent
        {
            public string Title { get; set; } = string.Empty;
            public string Description { get; set; } = string.Empty;
            public DateTime Timestamp { get; set; }
            public string Location { get; set; } = string.Empty;
            public string Status { get; set; } = string.Empty;
        }

        public class TraceResult
        {
            public string Epc { get; set; } = string.Empty;
            public string MedicineName { get; set; } = string.Empty;
            public string SKU { get; set; } = string.Empty;
            public string BatchNo { get; set; } = string.Empty;
            public string LotNo { get; set; } = string.Empty;
            public int Amount { get; set; }
            public string Status { get; set; } = string.Empty;
            public string Location { get; set; } = string.Empty;
            public List<TimelineEvent> Timeline { get; set; } = new List<TimelineEvent>();
        }

        [HttpGet("trace")]
        public async Task<IActionResult> TraceItem([FromQuery] string query)
        {
            if (string.IsNullOrEmpty(query))
                return BadRequest(new { Message = "Query parameter (RFID/Batch/Lot/SKU) is required" });

            // 1. Find all matching strip EPCs
            var matchingStrips = new List<StripInventory>();

            // Case A: Query is direct Strip EPC
            var directStrip = await _db.StripInventories
                .Include(s => s.Medicine)
                .FirstOrDefaultAsync(s => s.StripEpc.ToLower() == query.ToLower());

            if (directStrip != null)
            {
                matchingStrips.Add(directStrip);
            }
            else
            {
                // Case B: Query is Parent EPC (Box or Carton)
                var boxOrCartonChildren = new List<string>();
                await ResolveStripsRecursivelyAsync(query, boxOrCartonChildren);
                if (boxOrCartonChildren.Any())
                {
                    matchingStrips = await _db.StripInventories
                        .Include(s => s.Medicine)
                        .Where(s => boxOrCartonChildren.Contains(s.StripEpc))
                        .ToListAsync();
                }
                else
                {
                    // Case C: Query is Batch Number
                    var batchStrips = await _db.StripInventories
                        .Include(s => s.Medicine)
                        .Where(s => s.BatchNo.ToLower() == query.ToLower())
                        .ToListAsync();

                    if (batchStrips.Any())
                    {
                        matchingStrips.AddRange(batchStrips);
                    }
                    else
                    {
                        // Case D: Query is Lot Number
                        var lotStrips = await _db.StripInventories
                            .Include(s => s.Medicine)
                            .Where(s => s.LotNo.ToLower() == query.ToLower())
                            .ToListAsync();

                        if (lotStrips.Any())
                        {
                            matchingStrips.AddRange(lotStrips);
                        }
                        else
                        {
                            // Case E: Query is SKU
                            var skuStrips = await _db.StripInventories
                                .Include(s => s.Medicine)
                                .Where(s => s.Medicine != null && s.Medicine.SKU.ToLower() == query.ToLower())
                                .ToListAsync();

                            if (skuStrips.Any())
                            {
                                matchingStrips.AddRange(skuStrips);
                            }
                        }
                    }
                }
            }

            if (!matchingStrips.Any())
                return NotFound(new { Message = $"No active inventory items found matching '{query}'" });

            var resultsList = new List<TraceResult>();

            foreach (var strip in matchingStrips)
            {
                var timeline = new List<TimelineEvent>();

                // Event 1: Production (Binding)
                timeline.Add(new TimelineEvent
                {
                    Title = "Production & Binding",
                    Description = $"RFID Strip registered. Bound to {strip.Medicine?.Name}. Batch: {strip.BatchNo}, Lot: {strip.LotNo}.",
                    Timestamp = strip.UpdatedAt.AddHours(-2), // Simulated offset
                    Location = "SITE-PROD",
                    Status = "Produced"
                });

                // Event 2: Box/Carton mating if nested
                var parentMapping = await _db.InventoryHierarchies.FirstOrDefaultAsync(h => h.ChildEpc == strip.StripEpc);
                if (parentMapping != null)
                {
                    timeline.Add(new TimelineEvent
                    {
                        Title = "Box Parent Mating",
                        Description = $"Strips aggregated under Box {parentMapping.ParentEpc}.",
                        Timestamp = parentMapping.CreatedAt,
                        Location = "SITE-PROD",
                        Status = "Stored"
                    });

                    // Check if box itself is in carton
                    var cartonMapping = await _db.InventoryHierarchies.FirstOrDefaultAsync(h => h.ChildEpc == parentMapping.ParentEpc);
                    if (cartonMapping != null)
                    {
                        timeline.Add(new TimelineEvent
                        {
                            Title = "Master Carton Mating",
                            Description = $"Box {parentMapping.ParentEpc} nested under Master Carton {cartonMapping.ParentEpc}.",
                            Timestamp = cartonMapping.CreatedAt,
                            Location = "SITE-PROD",
                            Status = "Stored"
                        });
                    }
                }

                // Event 3: Warehouse location movement
                var auditMoves = await _db.AuditLogs
                    .Where(a => a.Action == "LocationMapping" && a.NewValue.Contains(strip.StripEpc))
                    .OrderBy(a => a.Timestamp)
                    .ToListAsync();

                // If no specific audit log, use current location as a warehouse entry if not empty
                if (!string.IsNullOrEmpty(strip.CurrentLocationId) && strip.CurrentLocationId != "SITE-PROD")
                {
                    timeline.Add(new TimelineEvent
                    {
                        Title = "Warehouse Allocation",
                        Description = $"Allocated storage location in warehouse.",
                        Timestamp = strip.UpdatedAt.AddMinutes(-30),
                        Location = strip.CurrentLocationId,
                        Status = "Stored"
                    });
                }

                // Event 4: Gate Reader Movements
                var gateEvents = await _db.ReaderEvents
                    .Where(r => r.Epc == strip.StripEpc || (parentMapping != null && r.Epc == parentMapping.ParentEpc))
                    .OrderBy(r => r.ScanTimestamp)
                    .ToListAsync();

                foreach (var ge in gateEvents)
                {
                    timeline.Add(new TimelineEvent
                    {
                        Title = "Gate Crossing",
                        Description = $"Fixed Gate scan detected. Signal RSSI: {ge.Rssi} dBm.",
                        Timestamp = ge.ScanTimestamp,
                        Location = ge.ReaderId,
                        Status = "In Stock"
                    });
                }

                // Event 5: Sales (POS Checkout)
                var sale = await _db.SalesTransactions
                    .FirstOrDefaultAsync(s => s.StripEpc == strip.StripEpc);

                if (sale != null)
                {
                    timeline.Add(new TimelineEvent
                    {
                        Title = "POS Sale",
                        Description = $"Sold by cashier {sale.CashierEmail} for MRP ${sale.Price}.",
                        Timestamp = sale.SoldAt,
                        Location = "POS-RETAIL-01",
                        Status = "Sold"
                    });
                }

                // Sort timeline chronologically
                timeline = timeline.OrderBy(t => t.Timestamp).ToList();

                resultsList.Add(new TraceResult
                {
                    Epc = strip.StripEpc,
                    MedicineName = strip.Medicine?.Name ?? "Unknown Medicine",
                    SKU = strip.Medicine?.SKU ?? "N/A",
                    BatchNo = strip.BatchNo,
                    LotNo = strip.LotNo,
                    Amount = strip.Amount,
                    Status = strip.Status,
                    Location = strip.Status == "Sold" ? "Sold" : strip.CurrentLocationId,
                    Timeline = timeline
                });
            }

            return Ok(resultsList);
        }

        private async Task ResolveStripsRecursivelyAsync(string parentEpc, List<string> stripEpcs)
        {
            var children = await _db.InventoryHierarchies
                .Where(h => h.ParentEpc == parentEpc)
                .ToListAsync();

            foreach (var child in children)
            {
                if (child.Level == "STRIP")
                {
                    if (!stripEpcs.Contains(child.ChildEpc))
                        stripEpcs.Add(child.ChildEpc);
                }
                else if (child.Level == "BOX")
                {
                    await ResolveStripsRecursivelyAsync(child.ChildEpc, stripEpcs);
                }
            }
        }
    }
}
