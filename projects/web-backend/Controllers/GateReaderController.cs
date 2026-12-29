using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.Authorization;
using SlitsWebApi.Models;
using SlitsWebApi.Hubs;
using SlitsWebApi.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace SlitsWebApi.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/gate-reader")]
    public class GateReaderController : ControllerBase
    {
        private readonly SlitsDbContext _db;
        private readonly IHubContext<NotificationHub> _hub;

        public GateReaderController(SlitsDbContext db, IHubContext<NotificationHub> hub)
        {
            _db = db;
            _hub = hub;
        }

        public class GateEventDto
        {
            public Guid ScanId { get; set; }
            public string Epc { get; set; } = string.Empty;
            public double Rssi { get; set; }
            public DateTime Timestamp { get; set; }
            public string Type { get; set; } = "Reader";
            public int AntennaId { get; set; } = 1; // 1, 2, 3, or 4
        }

        public class GatePayload
        {
            public string DeviceId { get; set; } = string.Empty;
            public string ReaderId { get; set; } = string.Empty;
            public string SiteId { get; set; } = string.Empty;
            public List<GateEventDto> Events { get; set; } = new List<GateEventDto>();
        }

        [HttpPost("events")]
        public async Task<IActionResult> ReceiveEvents([FromBody] GatePayload payload)
        {
            if (payload == null || payload.Events == null || payload.Events.Count == 0)
                return BadRequest(new { Message = "Events payload cannot be empty" });

            // Extract siteId from JWT
            var siteIdClaim = User.FindFirst("SiteId")?.Value;
            if (!int.TryParse(siteIdClaim, out int siteId))
            {
                return Unauthorized(new { Message = "SiteId claim is missing or invalid in JWT token." });
            }

            var transactionsList = new List<GateTransaction>();

            // Process each event
            foreach (var evt in payload.Events)
            {
                // 1. Store Raw Event
                var dbEvent = new ReaderEvent
                {
                    DeviceId = payload.DeviceId,
                    ReaderId = $"{payload.ReaderId}-Antenna{evt.AntennaId}",
                    SiteId = siteId,
                    ScanId = evt.ScanId,
                    Epc = evt.Epc,
                    Rssi = evt.Rssi,
                    ScanTimestamp = evt.Timestamp,
                    Type = evt.Type
                };
                _db.ReaderEvents.Add(dbEvent);

                // 2. Identify direction
                // Antenna 1 & 2 are placed INSIDE the warehouse. Antenna 3 & 4 are placed OUTSIDE.
                // Inbound (Entering Warehouse): Outside -> Inside (Antenna 3/4 read before Antenna 1/2)
                // Outbound (Leaving Warehouse): Inside -> Outside (Antenna 1/2 read before Antenna 3/4)
                string direction = "Inbound"; // Default
                string itemStatus = "In Stock";

                // Simple check based on Antenna ID
                if (evt.AntennaId == 3 || evt.AntennaId == 4)
                {
                    // If read outer antenna, we can check if there was a recent inner read for this EPC
                    var recentInnerRead = await _db.ReaderEvents
                        .Where(re => re.Epc == evt.Epc && (re.ReaderId.EndsWith("Antenna1") || re.ReaderId.EndsWith("Antenna2"))
                                     && re.ScanTimestamp >= DateTime.UtcNow.AddMinutes(-5))
                        .OrderByDescending(re => re.ScanTimestamp)
                        .FirstOrDefaultAsync();

                    if (recentInnerRead != null)
                    {
                        direction = "Outbound";
                        itemStatus = "Sold"; // Or Dispatched
                    }
                }
                else // Antenna 1 or 2
                {
                    var recentOuterRead = await _db.ReaderEvents
                        .Where(re => re.Epc == evt.Epc && (re.ReaderId.EndsWith("Antenna3") || re.ReaderId.EndsWith("Antenna4"))
                                     && re.ScanTimestamp >= DateTime.UtcNow.AddMinutes(-5))
                        .OrderByDescending(re => re.ScanTimestamp)
                        .FirstOrDefaultAsync();

                    if (recentOuterRead != null)
                    {
                        direction = "Inbound";
                        itemStatus = "In Stock";
                    }
                }

                // 3. Find and update the inventory (strips and container tags) corresponding to the scanned EPC (could be strip, box, carton)
                var resolvedChildren = new List<string>();
                await ResolveAllChildrenRecursivelyAsync(evt.Epc, resolvedChildren);

                var epcsToUpdate = new List<string> { evt.Epc };
                epcsToUpdate.AddRange(resolvedChildren);

                // Update location on RfidTags (for Carton, Box, or Strip tags)
                var tagsToUpdate = await _db.RfidTags
                    .Where(t => epcsToUpdate.Contains(t.Epc))
                    .ToListAsync();
                foreach (var tag in tagsToUpdate)
                {
                    tag.CurrentLocationId = payload.ReaderId; // e.g. GATE-01
                }

                // Update location on StripInventories
                var stripsToUpdate = await _db.StripInventories
                    .Where(s => epcsToUpdate.Contains(s.StripEpc))
                    .ToListAsync();

                foreach (var strip in stripsToUpdate)
                {
                    strip.CurrentLocationId = payload.ReaderId; // e.g. GATE-01
                    strip.Status = itemStatus;
                    strip.UpdatedAt = DateTime.UtcNow;
                }

                // 4. Save Gate Transaction
                var transaction = new GateTransaction
                {
                    DeviceId = payload.DeviceId,
                    SiteId = siteId,
                    Direction = direction,
                    Status = itemStatus,
                    Timestamp = DateTime.UtcNow,
                    EpcList = evt.Epc
                };
                _db.GateTransactions.Add(transaction);
                transactionsList.Add(transaction);

                // Broadcast WebSocket event
                await _hub.Clients.All.SendAsync("ReceiveNotification", "reader.scan.received", new
                {
                    Event = "reader.scan.received",
                    Epc = evt.Epc,
                    Antenna = evt.AntennaId,
                    Rssi = evt.Rssi,
                    Direction = direction,
                    Status = itemStatus,
                    Timestamp = evt.Timestamp
                });
            }

            await _db.SaveChangesAsync();

            // Broadcast refresh for dashboards
            await _hub.Clients.All.SendAsync("ReceiveNotification", "dashboard.refresh", new { Event = "dashboard.refresh" });

            return Ok(new
            {
                Message = "Gate events processed successfully",
                TransactionsCount = transactionsList.Count,
                Transactions = transactionsList.Select(t => new { t.Direction, t.Status, t.EpcList, t.Timestamp })
            });
        }

        private async Task ResolveAllChildrenRecursivelyAsync(string parentEpc, List<string> childEpcs)
        {
            var children = await _db.InventoryHierarchies
                .Where(h => h.ParentEpc == parentEpc)
                .ToListAsync();

            foreach (var child in children)
            {
                if (!childEpcs.Contains(child.ChildEpc))
                {
                    childEpcs.Add(child.ChildEpc);
                    await ResolveAllChildrenRecursivelyAsync(child.ChildEpc, childEpcs);
                }
            }
        }
    }
}
