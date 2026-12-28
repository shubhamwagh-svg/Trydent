using Microsoft.AspNetCore.Mvc;
using SlitsWebApi.Services;
using System;
using System.Linq;

namespace SlitsWebApi.Controllers
{
    [ApiController]
    [Route("api/trident/dashboard")]
    public class TridentDashboardController : ControllerBase
    {
        private readonly TridentDataStore _store;

        public TridentDashboardController(TridentDataStore store)
        {
            _store = store;
        }

        [HttpGet]
        public IActionResult GetControlTower()
        {
            return _store.LockExec(() =>
            {
                var totalPallets = _store.ColdRooms.Sum(r => r.OccupiedPallets);
                var totalCapacity = _store.ColdRooms.Sum(r => r.CapacityPallets);
                var spaceUtilPct = totalCapacity > 0 ? Math.Round((double)totalPallets / totalCapacity * 100, 1) : 0;
                var activeAlerts = _store.Alerts.Count(a => !a.IsResolved);
                var qcHolds = _store.QcInspections.Count(q => q.Decision == "Hold");
                var qcPassed = _store.QcInspections.Count(q => q.Decision == "Approved");
                var qcPassRate = _store.QcInspections.Count > 0
                    ? Math.Round((double)qcPassed / _store.QcInspections.Count * 100, 0) : 100;
                var avgTemp = Math.Round(_store.ColdRooms.Where(r => r.RoomCode != "C-03").Average(r => r.CurrentTempC), 1);
                var roomsNominal = _store.ColdRooms.Count(r => r.Status == "Nominal");
                var totalThroughput = Math.Round(_store.PackingLines.Sum(l => l.ThroughputMtHr), 1);
                var inboundToday = _store.Asns.Sum(a => a.ExpectedQty);
                var outboundToday = _store.Dns.Sum(d => d.OrderedQty);

                var movementTrend = new[]
                {
                    new { label = "06:00", inbound = 42, outbound = 18 },
                    new { label = "08:00", inbound = 68, outbound = 34 },
                    new { label = "10:00", inbound = 55, outbound = 49 },
                    new { label = "12:00", inbound = 84, outbound = 62 },
                    new { label = "14:00", inbound = 96, outbound = 71 },
                    new { label = "16:00", inbound = 73, outbound = 54 },
                    new { label = "18:00", inbound = 48, outbound = 39 },
                    new { label = "20:00", inbound = 29, outbound = 21 }
                };

                var categoryInventory = _store.Stocks
                    .GroupBy(s => s.GoodsDesc.Split(' ')[0])
                    .Select(g => new
                    {
                        category = g.Key,
                        onhand = g.Sum(x => x.OnhandStock),
                        allocated = g.Sum(x => x.OrderedStock + x.PickStock + x.PickedStock),
                        available = g.Sum(x => x.CanOrderStock)
                    })
                    .ToList();

                var chamberSlots = _store.ColdRooms.Select(r => new
                {
                    roomCode = r.RoomCode,
                    name = r.Name,
                    occupied = r.OccupiedPallets,
                    empty = Math.Max(0, r.CapacityPallets - r.OccupiedPallets),
                    capacity = r.CapacityPallets,
                    tempC = r.CurrentTempC,
                    humidityPct = r.CurrentHumidityPct,
                    minTempC = r.MinTempC,
                    maxTempC = r.MaxTempC,
                    status = r.Status,
                    storedProducts = r.StoredProducts
                }).ToList();

                var dwellBuckets = new[]
                {
                    new { label = "0-3 Days", count = 312, color = "#10B981" },
                    new { label = "4-7 Days", count = 248, color = "#3B82F6" },
                    new { label = "8-15 Days", count = 196, color = "#F59E0B" },
                    new { label = "16-30 Days", count = 154, color = "#F97316" },
                    new { label = "> 30 Days", count = 104, color = "#EF4444" }
                };

                return Ok(new
                {
                    kpis = new
                    {
                        totalGateEvents = 244,
                        palletsInColdStore = totalPallets,
                        spaceUtilizationPct = spaceUtilPct,
                        inboundBoxes = inboundToday,
                        outboundBoxes = outboundToday,
                        avgDwellDays = 11.4,
                        activeAlerts,
                        qcHolds,
                        qcPassRate,
                        avgTempC = avgTemp,
                        roomsNominal,
                        totalRooms = _store.ColdRooms.Count,
                        packhouseMtHr = totalThroughput,
                        fefoCompliancePct = 98.6,
                        inventoryAccuracyPct = 99.4,
                        forkliftMovesToday = _store.Forklifts.Sum(f => f.MovesToday)
                    },
                    movementTrend,
                    categoryInventory,
                    chamberSlots,
                    dwellBuckets,
                    recentAlerts = _store.Alerts.OrderByDescending(a => a.CreatedAt).Take(6).ToList(),
                    activeForkliftHighlight = _store.ForkliftTasks.FirstOrDefault(t => t.PalletId == "TRD78432")
                        ?? _store.ForkliftTasks.FirstOrDefault()
                });
            });
        }
    }
}
