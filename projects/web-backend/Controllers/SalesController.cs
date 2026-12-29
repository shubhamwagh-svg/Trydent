using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using SlitsWebApi.Models;
using SlitsWebApi.Hubs;
using SlitsWebApi.Helpers;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SlitsWebApi.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class SalesController : ControllerBase
    {
        private readonly SlitsDbContext _db;
        private readonly IHubContext<NotificationHub> _hub;

        public SalesController(SlitsDbContext db, IHubContext<NotificationHub> hub)
        {
            _db = db;
            _hub = hub;
        }

        public class CheckoutRequest
        {
            public string StripEpc { get; set; } = string.Empty;
            public decimal Price { get; set; } = 150.00m; // Default dummy price
        }

        [HttpPost("checkout")]
        public async Task<IActionResult> POSCheckout([FromBody] CheckoutRequest request)
        {
            if (string.IsNullOrEmpty(request.StripEpc))
                return BadRequest(new { Message = "Strip EPC is required" });

            string cashierEmail = User.Identity?.Name ?? "cashier@slits.com";

            // 1. Check if the EPC is a Strip in StripInventories
            var strip = await _db.StripInventories.FirstOrDefaultAsync(s => s.StripEpc == request.StripEpc);
            if (strip != null)
            {
                // This is a strip checkout
                if (strip.Status == "Sold")
                {
                    return BadRequest(new { Message = "Strip is already sold." });
                }

                string oldStatus = strip.Status;
                strip.Status = "Sold";
                strip.CurrentLocationId = "Dispatched";
                strip.UpdatedAt = DateTime.UtcNow;

                // Also update status in RfidTags table if it exists
                var stripTag = await _db.RfidTags.FindAsync(request.StripEpc);
                if (stripTag != null)
                {
                    stripTag.Status = "Sold";
                    stripTag.CurrentLocationId = "Dispatched";
                }

                // 2. Register Sales Transaction
                var sale = new SalesTransaction
                {
                    StripEpc = request.StripEpc,
                    Price = request.Price,
                    SoldAt = DateTime.UtcNow,
                    CashierEmail = cashierEmail
                };
                _db.SalesTransactions.Add(sale);

                // 3. Update Parent Box Quantity & Replenishment Checks
                string alertMsg = string.Empty;
                bool alertCreated = false;

                var hierarchyMapping = await _db.InventoryHierarchies
                    .FirstOrDefaultAsync(h => h.ChildEpc == request.StripEpc && h.Level == "STRIP");

                if (hierarchyMapping != null)
                {
                    string parentBoxEpc = hierarchyMapping.ParentEpc;
                    var boxChildrenEpcs = await _db.InventoryHierarchies
                        .Where(h => h.ParentEpc == parentBoxEpc && h.Level == "STRIP")
                        .Select(h => h.ChildEpc)
                        .ToListAsync();

                    var remainingStripsInBox = await _db.StripInventories
                        .Where(s => boxChildrenEpcs.Contains(s.StripEpc) && s.Status != "Sold" && s.StripEpc != request.StripEpc)
                        .CountAsync();

                    int threshold = 10;
                    if (remainingStripsInBox < threshold)
                    {
                        var existingAlert = await _db.ReplenishmentAlerts
                            .FirstOrDefaultAsync(a => a.ParentEpc == parentBoxEpc && !a.IsResolved);

                        if (existingAlert == null)
                        {
                            var alert = new ReplenishmentAlert
                            {
                                ParentEpc = parentBoxEpc,
                                CurrentQty = remainingStripsInBox,
                                Threshold = threshold,
                                AlertMessage = $"Replenishment Required. Box {parentBoxEpc} quantity is down to {remainingStripsInBox} (Threshold: {threshold}).",
                                CreatedAt = DateTime.UtcNow,
                                IsResolved = false
                            };
                            _db.ReplenishmentAlerts.Add(alert);
                            alertCreated = true;
                            alertMsg = alert.AlertMessage;
                        }
                        else
                        {
                            existingAlert.CurrentQty = remainingStripsInBox;
                            existingAlert.AlertMessage = $"Replenishment Required. Box {parentBoxEpc} quantity is down to {remainingStripsInBox} (Threshold: {threshold}).";
                            alertMsg = existingAlert.AlertMessage;
                        }
                    }
                }

                await _db.SaveChangesAsync();

                // Audit log
                await AuditHelper.LogAsync(_db, cashierEmail, "SaleCheckout", "strip_inventory", $"Status: {oldStatus}", "Status: Sold", "POS Checkout Screen");

                // Broadcast websocket notifications
                await _hub.Clients.All.SendAsync("ReceiveNotification", "sale.completed", new
                {
                    Event = "sale.completed",
                    StripEpc = request.StripEpc,
                    Price = request.Price,
                    Cashier = cashierEmail,
                    Timestamp = sale.SoldAt
                });

                if (alertCreated)
                {
                    await _hub.Clients.All.SendAsync("ReceiveNotification", "replenishment.created", new
                    {
                        Event = "replenishment.created",
                        Message = alertMsg
                    });
                }

                await _hub.Clients.All.SendAsync("ReceiveNotification", "dashboard.refresh", new { Event = "dashboard.refresh" });

                return Ok(new
                {
                    Message = "POS Sale completed successfully",
                    StripEpc = request.StripEpc,
                    Price = request.Price,
                    ReplenishmentTriggered = alertCreated,
                    AlertMessage = alertMsg
                });
            }
            else
            {
                // 2. Check if the EPC is in RfidTags table (Box or Carton)
                var rfidTag = await _db.RfidTags.FindAsync(request.StripEpc);
                if (rfidTag == null)
                {
                    return BadRequest(new { Message = $"EPC '{request.StripEpc}' not found in inventory. Make sure it is registered first." });
                }

                if (rfidTag.TagType != "InnerBox" && rfidTag.TagType != "MasterCarton")
                {
                    return BadRequest(new { Message = $"Tag type '{rfidTag.TagType}' cannot be checked out via POS." });
                }

                if (rfidTag.Status == "Sold")
                {
                    return BadRequest(new { Message = $"This {rfidTag.TagType} is already sold." });
                }

                string oldTagStatus = rfidTag.Status;
                rfidTag.Status = "Sold";
                rfidTag.CurrentLocationId = "Dispatched";

                // Resolve all nested children recursively
                var nestedEpcs = new System.Collections.Generic.List<string>();
                await ResolveAllNestedTagsRecursivelyAsync(request.StripEpc, nestedEpcs);

                // Update all matching RfidTags to Sold
                var childTags = await _db.RfidTags
                    .Where(t => nestedEpcs.Contains(t.Epc))
                    .ToListAsync();
                foreach (var childTag in childTags)
                {
                    childTag.Status = "Sold";
                    childTag.CurrentLocationId = "Dispatched";
                }

                // Update all matching StripInventories to Sold
                var childStrips = await _db.StripInventories
                    .Where(s => nestedEpcs.Contains(s.StripEpc))
                    .ToListAsync();

                decimal pricePerStrip = childStrips.Count > 0 ? request.Price / childStrips.Count : request.Price;

                foreach (var childStrip in childStrips)
                {
                    if (childStrip.Status != "Sold")
                    {
                        childStrip.Status = "Sold";
                        childStrip.CurrentLocationId = "Dispatched";
                        childStrip.UpdatedAt = DateTime.UtcNow;

                        var childSale = new SalesTransaction
                        {
                            StripEpc = childStrip.StripEpc,
                            Price = pricePerStrip,
                            SoldAt = DateTime.UtcNow,
                            CashierEmail = cashierEmail
                        };
                        _db.SalesTransactions.Add(childSale);
                    }
                }

                await _db.SaveChangesAsync();

                // Audit log
                await AuditHelper.LogAsync(_db, cashierEmail, "SaleCheckoutBox", "rfid_tags", $"Status: {oldTagStatus}", "Status: Sold", "POS Checkout Screen");

                // Broadcast websocket notifications for the parent sale
                await _hub.Clients.All.SendAsync("ReceiveNotification", "sale.completed", new
                {
                    Event = "sale.completed",
                    StripEpc = request.StripEpc,
                    Price = request.Price,
                    Cashier = cashierEmail,
                    Timestamp = DateTime.UtcNow
                });

                await _hub.Clients.All.SendAsync("ReceiveNotification", "dashboard.refresh", new { Event = "dashboard.refresh" });

                return Ok(new
                {
                    Message = $"POS Checkout for {rfidTag.TagType} completed successfully",
                    StripEpc = request.StripEpc,
                    Price = request.Price,
                    StripsUpdatedCount = childStrips.Count
                });
            }
        }

        private async Task ResolveAllNestedTagsRecursivelyAsync(string parentEpc, System.Collections.Generic.List<string> allEpcs)
        {
            var children = await _db.InventoryHierarchies
                .Where(h => h.ParentEpc == parentEpc)
                .ToListAsync();

            foreach (var child in children)
            {
                if (!allEpcs.Contains(child.ChildEpc))
                {
                    allEpcs.Add(child.ChildEpc);
                }

                if (child.Level == "BOX")
                {
                    await ResolveAllNestedTagsRecursivelyAsync(child.ChildEpc, allEpcs);
                }
            }
        }
    }
}
