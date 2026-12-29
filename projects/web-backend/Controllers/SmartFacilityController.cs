using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SlitsWebApi.Controllers
{
    public class VisitorPass
    {
        public int Id { get; set; }
        public string PassNo { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Company { get; set; } = string.Empty;
        public string Purpose { get; set; } = string.Empty;
        public string HostName { get; set; } = string.Empty;
        public string ZoneAccess { get; set; } = "Office & Lobby";
        public string QrBadgeCode { get; set; } = string.Empty;
        public string CheckInTime { get; set; } = "—";
        public bool HostNotified { get; set; }
        public string Status { get; set; } = "Pre-Registered"; // Pre-Registered, Checked In, Checked Out
    }

    public class SecurityAlert
    {
        public int Id { get; set; }
        public string AlertCode { get; set; } = string.Empty;
        public string AlertType { get; set; } = "UNAUTHORIZED_ACCESS"; // WATCHLIST, UNAUTHORIZED_ACCESS, PPE_VIOLATION, TAILGATING
        public string Severity { get; set; } = "CRITICAL"; // CRITICAL, WARNING, INFO
        public string CameraZone { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string DetectedAt { get; set; } = string.Empty;
        public bool Resolved { get; set; }
    }

    public class FacilityCamera
    {
        public int Id { get; set; }
        public string CameraId { get; set; } = string.Empty;
        public string ZoneName { get; set; } = string.Empty;
        public string Category { get; set; } = "Entry Point";
        public string AiMode { get; set; } = "Face + Badge";
        public string Status { get; set; } = "Online";
    }

    [ApiController]
    [Route("api/trident/facility")]
    public class SmartFacilityController : ControllerBase
    {
        private static readonly object _lock = new();
        private static bool _seeded = false;
        private static int _seq = 400;
        private static readonly List<VisitorPass> _visitors = new();
        private static readonly List<SecurityAlert> _alerts = new();
        private static readonly List<FacilityCamera> _cameras = new();

        public SmartFacilityController()
        {
            lock (_lock)
            {
                if (_seeded) return;
                _seeded = true;

                _visitors.AddRange(new[]
                {
                    new VisitorPass { Id = 1, PassNo = "VIS0037", Name = "Vikram Mehta", Company = "APEDA Inspection Team", Purpose = "Export Packhouse Audit", HostName = "Priya Nair (QC Lead)", ZoneAccess = "Packhouse + Lab", QrBadgeCode = "QR-VIS-0037", CheckInTime = "09:15 AM", HostNotified = true, Status = "Checked In" },
                    new VisitorPass { Id = 2, PassNo = "VIS0038", Name = "S. Chatterjee", Company = "EuroFresh Imports BV", Purpose = "Pre-shipment Grape Inspection", HostName = "Commercial Desk", ZoneAccess = "Cold Room C-01 + Office", QrBadgeCode = "QR-VIS-0038", CheckInTime = "10:05 AM", HostNotified = true, Status = "Checked In" },
                    new VisitorPass { Id = 3, PassNo = "VIS0039", Name = "K. Sharma", Company = "Skyline Customs & CHA", Purpose = "Shipping Bill & Seal Sign-off", HostName = "CFS Yard Lead", ZoneAccess = "CFS Gate & Office", QrBadgeCode = "QR-VIS-0039", CheckInTime = "—", HostNotified = false, Status = "Pre-Registered" }
                });

                _alerts.AddRange(new[]
                {
                    new SecurityAlert { Id = 1, AlertCode = "SEC-901", AlertType = "WATCHLIST", Severity = "CRITICAL", CameraZone = "Cold Room Corridor B", Description = "Unrecognized / Watchlist individual detected near restricted Cold Chamber B access door.", DetectedAt = "10:24 AM", Resolved = false },
                    new SecurityAlert { Id = 2, AlertCode = "SEC-902", AlertType = "PPE_VIOLATION", Severity = "WARNING", CameraZone = "Packhouse Dock 3", Description = "Safety vest missing on forklift loading apron. Floor supervisor notified.", DetectedAt = "11:08 AM", Resolved = false },
                    new SecurityAlert { Id = 3, AlertCode = "SEC-898", AlertType = "TAILGATING", Severity = "INFO", CameraZone = "Main Lobby Turnstile 1", Description = "Dual-entry event cleared after manual badge scan confirmation.", DetectedAt = "08:42 AM", Resolved = true }
                });

                _cameras.AddRange(new[]
                {
                    new FacilityCamera { Id = 1, CameraId = "CAM-LOBBY-01", ZoneName = "Main Lobby Turnstiles", Category = "Entry Point", AiMode = "Face AI + Anti-Tailgate", Status = "Online" },
                    new FacilityCamera { Id = 2, CameraId = "CAM-PKH-02", ZoneName = "Packhouse Intake & Docks", Category = "Production", AiMode = "PPE + Forklift Safety", Status = "Online" },
                    new FacilityCamera { Id = 3, CameraId = "CAM-CC-03", ZoneName = "Cold Chain Airlock Corridor", Category = "Restricted", AiMode = "Watchlist + Door Alert", Status = "Online" },
                    new FacilityCamera { Id = 4, CameraId = "CAM-YARD-04", ZoneName = "CFS Container Apron & Gate", Category = "Perimeter", AiMode = "ANPR + Perimeter", Status = "Online" }
                });
            }
        }

        [HttpGet("overview")]
        public IActionResult GetOverview()
        {
            lock (_lock)
            {
                return Ok(new
                {
                    checkedInVisitors = _visitors.Count(v => v.Status == "Checked In"),
                    preRegisteredVisitors = _visitors.Count(v => v.Status == "Pre-Registered"),
                    openSecurityAlerts = _alerts.Count(a => !a.Resolved),
                    camerasOnline = _cameras.Count(c => c.Status == "Online"),
                    totalCameras = _cameras.Count
                });
            }
        }

        [HttpGet("visitors")]
        public IActionResult GetVisitors() { lock (_lock) { return Ok(_visitors); } }

        [HttpPost("visitors")]
        public IActionResult RegisterVisitor([FromBody] VisitorPass v)
        {
            lock (_lock)
            {
                v.Id = ++_seq;
                v.PassNo = $"VIS{v.Id}";
                v.QrBadgeCode = $"QR-VIS-{v.Id}";
                v.Status = "Pre-Registered";
                v.CheckInTime = "—";
                _visitors.Insert(0, v);
                return Ok(v);
            }
        }

        [HttpPost("visitors/{id}/checkin")]
        public IActionResult CheckInVisitor(int id)
        {
            lock (_lock)
            {
                var v = _visitors.FirstOrDefault(x => x.Id == id);
                if (v == null) return NotFound();
                v.Status = "Checked In";
                v.HostNotified = true;
                v.CheckInTime = DateTime.Now.ToString("hh:mm tt");
                return Ok(v);
            }
        }

        [HttpGet("alerts")]
        public IActionResult GetAlerts() { lock (_lock) { return Ok(_alerts.OrderBy(a => a.Resolved).ToList()); } }

        [HttpPost("alerts/{id}/resolve")]
        public IActionResult ResolveAlert(int id)
        {
            lock (_lock)
            {
                var a = _alerts.FirstOrDefault(x => x.Id == id);
                if (a == null) return NotFound();
                a.Resolved = true;
                return Ok(a);
            }
        }

        [HttpGet("cameras")]
        public IActionResult GetCameras() { lock (_lock) { return Ok(_cameras); } }
    }
}
