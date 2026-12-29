using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using SlitsWebApi.Models;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace SlitsWebApi.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/[controller]")]
    public class DashboardController : ControllerBase
    {
        private readonly SlitsDbContext _db;

        public DashboardController(SlitsDbContext db)
        {
            _db = db;
        }

        [HttpGet("stats")]
        public async Task<IActionResult> GetDashboardStats()
        {
            DateTime todayUtc = DateTime.UtcNow.Date;

            // 1. Current Stock (active, unsold strips)
            int currentStock = await _db.StripInventories
                .Where(s => s.Status == "Produced" || s.Status == "Stored" || s.Status == "Returned")
                .CountAsync();

            // 2. Inbound Today (items produced or updated to Stored today)
            int inboundToday = await _db.StripInventories
                .Where(s => s.UpdatedAt >= todayUtc && (s.Status == "Produced" || s.Status == "Stored"))
                .CountAsync();

            // 3. Outbound Today (items marked sold today)
            int outboundToday = await _db.SalesTransactions
                .Where(s => s.SoldAt >= todayUtc)
                .CountAsync();

            // 4. Damaged Inventory (total damaged strips)
            int damagedInventory = await _db.StripInventories
                .Where(s => s.Status == "Damaged")
                .CountAsync();

            // Others Count (total inner boxes and master cartons)
            int othersCount = await _db.RfidTags
                .Where(t => t.TagType == "InnerBox" || t.TagType == "MasterCarton")
                .CountAsync();

            // 5. Low Inventory (count of unresolved alerts)
            int lowInventoryCount = await _db.ReplenishmentAlerts
                .Where(a => !a.IsResolved)
                .CountAsync();

            // 6. Recent Scan Feed (latest 10 gate scans)
            var recentScans = await _db.ReaderEvents
                .OrderByDescending(r => r.ScanTimestamp)
                .Take(10)
                .Select(r => new
                {
                    r.Epc,
                    r.ReaderId,
                    r.Rssi,
                    r.ScanTimestamp
                })
                .ToListAsync();

            // 7. Recent Transactions (latest 5 sales)
            var recentSales = await _db.SalesTransactions
                .OrderByDescending(s => s.SoldAt)
                .Take(5)
                .Select(s => new
                {
                    s.StripEpc,
                    s.Price,
                    s.SoldAt
                })
                .ToListAsync();

            return Ok(new
            {
                CurrentStock = currentStock,
                InboundToday = inboundToday,
                OutboundToday = outboundToday,
                DamagedInventory = damagedInventory,
                OthersCount = othersCount,
                LowInventoryCount = lowInventoryCount,
                RecentScans = recentScans,
                RecentSales = recentSales
            });
        }

        public class HierarchyNodeDto
        {
            public string Epc { get; set; } = string.Empty;
            public string Type { get; set; } = string.Empty; // Carton, Box, Strip
            public string DisplayName { get; set; } = string.Empty;
            public string Location { get; set; } = string.Empty;
            public string Status { get; set; } = string.Empty;
            public System.Collections.Generic.List<HierarchyNodeDto> Children { get; set; } = new System.Collections.Generic.List<HierarchyNodeDto>();
        }

        [HttpGet("hierarchy")]
        public async Task<IActionResult> GetHierarchy()
        {
            var siteIdClaim = User.FindFirst("SiteId")?.Value;
            if (!int.TryParse(siteIdClaim, out int siteId))
            {
                return Unauthorized(new { Message = "SiteId claim is missing or invalid in JWT token." });
            }

            var tags = await _db.RfidTags.Where(t => t.SiteId == siteId).ToListAsync();
            var hierarchies = await _db.InventoryHierarchies.Where(h => h.SiteId == siteId).ToListAsync();
            var strips = await _db.StripInventories.Include(s => s.Medicine).Where(s => s.SiteId == siteId).ToListAsync();

            var tagDict = tags.ToDictionary(t => t.Epc, t => t);
            var stripDict = strips.ToDictionary(s => s.StripEpc, s => s);

            var parentToChildren = hierarchies
                .GroupBy(h => h.ParentEpc)
                .ToDictionary(g => g.Key, g => g.ToList());

            var childEpcs = new System.Collections.Generic.HashSet<string>(hierarchies.Select(h => h.ChildEpc));
            var rootNodes = new System.Collections.Generic.List<HierarchyNodeDto>();

            HierarchyNodeDto BuildNode(string epc)
            {
                var node = new HierarchyNodeDto { Epc = epc };
                
                if (tagDict.TryGetValue(epc, out var tag))
                {
                    node.Type = tag.TagType;
                    node.Status = tag.Status;
                    node.DisplayName = tag.Remarks;
                    if (!string.IsNullOrEmpty(tag.Remarks) && tag.Remarks.Contains("BoxName:"))
                    {
                        var parts = tag.Remarks.Split("BoxName:");
                        if (parts.Length > 1) node.DisplayName = parts[1].Split('.')[0].Trim();
                    }
                    if (string.IsNullOrEmpty(node.DisplayName)) node.DisplayName = tag.TagType;
                    node.Location = tag.CurrentLocationId;
                }

                if (stripDict.TryGetValue(epc, out var strip))
                {
                    node.Type = "MedicineStrip";
                    node.Location = strip.Status == "Sold" ? "Sold" : strip.CurrentLocationId;
                    node.Status = strip.Status;
                    node.DisplayName = strip.Medicine?.Name ?? "Medicine Strip";
                }

                if (parentToChildren.TryGetValue(epc, out var links))
                {
                    foreach (var link in links)
                    {
                        node.Children.Add(BuildNode(link.ChildEpc));
                    }
                }

                if (string.IsNullOrEmpty(node.Location) && node.Children.Any())
                {
                    node.Location = node.Children
                        .Select(c => c.Location)
                        .FirstOrDefault(loc => !string.IsNullOrEmpty(loc) && loc != "Sold")
                        ?? node.Children
                            .Select(c => c.Location)
                            .FirstOrDefault(loc => !string.IsNullOrEmpty(loc)) ?? "";
                }

                return node;
            }

            var rootTags = tags
                .Where(t => !childEpcs.Contains(t.Epc) && 
                            (t.TagType == "MasterCarton" || t.TagType == "InnerBox" || t.TagType == "MedicineStrip"))
                .Select(t => t.Epc)
                .ToList();

            foreach (var stripEpc in stripDict.Keys)
            {
                if (!childEpcs.Contains(stripEpc) && !rootTags.Contains(stripEpc))
                {
                    rootTags.Add(stripEpc);
                }
            }

            foreach (var rootEpc in rootTags)
            {
                rootNodes.Add(BuildNode(rootEpc));
            }

            return Ok(rootNodes);
        }
    }
}
