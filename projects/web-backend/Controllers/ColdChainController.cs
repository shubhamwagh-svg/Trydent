using Microsoft.AspNetCore.Mvc;
using SlitsWebApi.Models;
using SlitsWebApi.Services;
using System;
using System.Linq;

namespace SlitsWebApi.Controllers
{
    [ApiController]
    [Route("api/trident/cold-chain")]
    public class ColdChainController : ControllerBase
    {
        private readonly TridentDataStore _store;

        public ColdChainController(TridentDataStore store)
        {
            _store = store;
        }

        [HttpGet("rooms")]
        public IActionResult GetRooms() => _store.LockExec(() => Ok(_store.ColdRooms));

        [HttpGet("readings")]
        public IActionResult GetReadings([FromQuery] string? roomCode = null)
        {
            return _store.LockExec(() =>
            {
                var q = _store.TempReadings.AsEnumerable();
                if (!string.IsNullOrWhiteSpace(roomCode))
                    q = q.Where(r => r.RoomCode.Equals(roomCode, StringComparison.OrdinalIgnoreCase));
                return Ok(q.OrderBy(r => r.RecordedAt).ToList());
            });
        }

        [HttpPost("readings")]
        public IActionResult RecordReading([FromBody] TemperatureReading reading)
        {
            return _store.LockExec(() =>
            {
                var room = _store.ColdRooms.FirstOrDefault(r => r.RoomCode == reading.RoomCode);
                reading.Id = _store.NextId();
                reading.RecordedAt = DateTime.UtcNow;
                if (room != null)
                {
                    reading.IsExcursion = reading.TemperatureC < room.MinTempC || reading.TemperatureC > room.MaxTempC;
                    room.CurrentTempC = reading.TemperatureC;
                    room.CurrentHumidityPct = reading.HumidityPct;
                    room.LastReadingAt = reading.RecordedAt;
                    room.Status = reading.IsExcursion ? "Warning" : "Nominal";
                    if (reading.IsExcursion)
                    {
                        _store.Alerts.Insert(0, new ColdChainAlert
                        {
                            Id = _store.NextId(),
                            AlertCode = $"ALT-{_store.NextId()}",
                            Category = "Temperature",
                            Severity = "Critical",
                            Source = $"{room.Name} ({reading.SensorId})",
                            Message = $"Excursion detected: {reading.TemperatureC}°C outside [{room.MinTempC}°C to {room.MaxTempC}°C]",
                            IsResolved = false,
                            CreatedAt = DateTime.UtcNow
                        });
                    }
                }
                _store.TempReadings.Add(reading);
                return Ok(reading);
            });
        }

        [HttpGet("alerts")]
        public IActionResult GetAlerts() => _store.LockExec(() => Ok(_store.Alerts.OrderByDescending(a => a.CreatedAt).ToList()));

        [HttpPost("alerts/{id}/resolve")]
        public IActionResult ResolveAlert(int id)
        {
            return _store.LockExec(() =>
            {
                var alert = _store.Alerts.FirstOrDefault(a => a.Id == id);
                if (alert == null) return NotFound();
                alert.IsResolved = true;
                alert.ResolvedAt = DateTime.UtcNow;
                return Ok(alert);
            });
        }

        [HttpGet("flow")]
        public IActionResult GetWarehouseFlow()
        {
            return _store.LockExec(() => Ok(new[]
            {
                new { step = 1, name = "Receipt", count = _store.Asns.Count(a => a.AsnStatus <= 2), desc = "Inbound ASN & dock check-in" },
                new { step = 2, name = "Putaway", count = _store.Asns.Count(a => a.AsnStatus == 3), desc = "Bin assignment & RFID scan" },
                new { step = 3, name = "Storage", count = _store.ColdRooms.Sum(r => r.OccupiedPallets), desc = "Monitored cold-room storage" },
                new { step = 4, name = "Allocation", count = _store.Dns.Count(d => d.DnStatus == 2), desc = "FEFO smart stock assignment" },
                new { step = 5, name = "Picking", count = _store.Dns.Count(d => d.DnStatus == 3), desc = "Wave picking & Vision AI verify" },
                new { step = 6, name = "Staging", count = _store.Bins.Count(b => b.RoomCode == "STG" && !b.EmptyLabel), desc = "Pre-dispatch staging lane" },
                new { step = 7, name = "Dispatch", count = _store.Dns.Count(d => d.DnStatus >= 5), desc = "Reefer loading & POD" }
            }));
        }
    }
}
