using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SlitsWebApi.Controllers
{
    public class BiltyRecord
    {
        public int Id { get; set; }
        public string BiltyNo { get; set; } = string.Empty; // LR-2026-0001
        public string Direction { get; set; } = "Inbound"; // Inbound, Outbound
        public string RefDocCode { get; set; } = string.Empty; // PO/ASN or SO/DN
        public string Consignor { get; set; } = string.Empty;
        public string Consignee { get; set; } = string.Empty;
        public string Transporter { get; set; } = string.Empty;
        public string VehicleNo { get; set; } = string.Empty;
        public string DriverName { get; set; } = string.Empty;
        public string EWayBillNo { get; set; } = string.Empty;
        public string GoodsDesc { get; set; } = string.Empty;
        public int Packages { get; set; }
        public double ActualWeightKg { get; set; }
        public double ChargedWeightKg { get; set; }
        public double DeclaredValue { get; set; }
        public double FreightAmount { get; set; }
        public string FreightBasis { get; set; } = "To Pay"; // Paid, To Pay, TBB
        public string FromCity { get; set; } = string.Empty;
        public string ToCity { get; set; } = string.Empty;
        public string Status { get; set; } = "Generated"; // Generated, In Transit, At Gate, Unloaded, Delivered
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class WeighbridgeEntry
    {
        public int Id { get; set; }
        public string SlipNo { get; set; } = string.Empty;
        public string BiltyNo { get; set; } = string.Empty;
        public string VehicleNo { get; set; } = string.Empty;
        public string Direction { get; set; } = "Inbound";
        public double GrossWeightKg { get; set; }
        public double TareWeightKg { get; set; }
        public double NetWeightKg => Math.Round(GrossWeightKg - TareWeightKg, 1);
        public string GatePassNo { get; set; } = string.Empty;
        public DateTime RecordedAt { get; set; } = DateTime.UtcNow;
    }

    [ApiController]
    [Route("api/trident/erp/bilty")]
    public class BiltyController : ControllerBase
    {
        private static readonly object _lock = new();
        private static bool _seeded = false;
        private static int _seq = 100;
        private static readonly List<BiltyRecord> _bilties = new();
        private static readonly List<WeighbridgeEntry> _weighSlips = new();

        public BiltyController()
        {
            lock (_lock)
            {
                if (_seeded) return;
                _seeded = true;
                var now = DateTime.UtcNow;
                _bilties.AddRange(new[]
                {
                    new BiltyRecord
                    {
                        Id = 1, BiltyNo = "LR-IN-2026-001", Direction = "Inbound", RefDocCode = "ASN2026122801",
                        Consignor = "Sahyadri Farms, Nashik", Consignee = "Trident One Cold Store C-01",
                        Transporter = "Bharat Cold Carriers", VehicleNo = "MH15TR4821", DriverName = "Santosh Gaikwad",
                        EWayBillNo = "EWB-24100988712", GoodsDesc = "Apples (Royal Gala) - Export Grade",
                        Packages = 112, ActualWeightKg = 1120, ChargedWeightKg = 1200, DeclaredValue = 1568,
                        FreightAmount = 140, FreightBasis = "Paid", FromCity = "Nashik", ToCity = "JNPA Cold CFS",
                        Status = "Unloaded", CreatedAt = now.AddHours(-9)
                    },
                    new BiltyRecord
                    {
                        Id = 2, BiltyNo = "LR-IN-2026-002", Direction = "Inbound", RefDocCode = "ASN2026122802",
                        Consignor = "Deccan Orchards, Nagpur", Consignee = "Trident One Cold Store C-01",
                        Transporter = "Prosper Agro Fleet", VehicleNo = "MH12AB1234", DriverName = "Rajesh Verma",
                        EWayBillNo = "EWB-24100988744", GoodsDesc = "Oranges (Nagpur Mandarin)",
                        Packages = 80, ActualWeightKg = 800, ChargedWeightKg = 850, DeclaredValue = 800,
                        FreightAmount = 110, FreightBasis = "To Pay", FromCity = "Nagpur", ToCity = "JNPA Cold CFS",
                        Status = "At Gate", CreatedAt = now.AddHours(-4)
                    },
                    new BiltyRecord
                    {
                        Id = 3, BiltyNo = "LR-OUT-2026-001", Direction = "Outbound", RefDocCode = "DN2026122801",
                        Consignor = "Trident One Cold Store C-03", Consignee = "EuroFresh Imports BV (JNPA Port)",
                        Transporter = "Maersk Reefer Line", VehicleNo = "MH43PQ8890", DriverName = "Imran Shaikh",
                        EWayBillNo = "EWB-24100991105", GoodsDesc = "Frozen Green Peas (IQF Export)",
                        Packages = 48, ActualWeightKg = 1200, ChargedWeightKg = 1250, DeclaredValue = 1296,
                        FreightAmount = 185, FreightBasis = "TBB", FromCity = "Nashik", ToCity = "JNPA Port Terminal",
                        Status = "In Transit", CreatedAt = now.AddHours(-2)
                    }
                });

                _weighSlips.AddRange(new[]
                {
                    new WeighbridgeEntry { Id = 1, SlipNo = "WB-2026-301", BiltyNo = "LR-IN-2026-001", VehicleNo = "MH15TR4821", Direction = "Inbound", GrossWeightKg = 14820, TareWeightKg = 13700, GatePassNo = "GP-IN-101", RecordedAt = now.AddHours(-8) },
                    new WeighbridgeEntry { Id = 2, SlipNo = "WB-2026-302", BiltyNo = "LR-IN-2026-002", VehicleNo = "MH12AB1234", Direction = "Inbound", GrossWeightKg = 11950, TareWeightKg = 11150, GatePassNo = "GP-IN-102", RecordedAt = now.AddHours(-3) },
                    new WeighbridgeEntry { Id = 3, SlipNo = "WB-2026-303", BiltyNo = "LR-OUT-2026-001", VehicleNo = "MH43PQ8890", Direction = "Outbound", GrossWeightKg = 16400, TareWeightKg = 15200, GatePassNo = "GP-OUT-201", RecordedAt = now.AddHours(-1) }
                });
            }
        }

        [HttpGet]
        public IActionResult GetBilties()
        {
            lock (_lock) { return Ok(_bilties.OrderByDescending(b => b.CreatedAt).ToList()); }
        }

        [HttpPost]
        public IActionResult CreateBilty([FromBody] BiltyRecord rec)
        {
            lock (_lock)
            {
                rec.Id = ++_seq;
                string prefix = rec.Direction == "Outbound" ? "LR-OUT" : "LR-IN";
                rec.BiltyNo = $"{prefix}-2026-{rec.Id}";
                if (string.IsNullOrWhiteSpace(rec.EWayBillNo))
                    rec.EWayBillNo = $"EWB-2410099{rec.Id}";
                rec.CreatedAt = DateTime.UtcNow;
                rec.Status = "Generated";
                _bilties.Insert(0, rec);
                return Ok(rec);
            }
        }

        [HttpGet("weighbridge")]
        public IActionResult GetWeighbridge()
        {
            lock (_lock) { return Ok(_weighSlips.OrderByDescending(w => w.RecordedAt).ToList()); }
        }

        [HttpPost("weighbridge")]
        public IActionResult CreateWeighbridge([FromBody] WeighbridgeEntry entry)
        {
            lock (_lock)
            {
                entry.Id = ++_seq;
                entry.SlipNo = $"WB-2026-{entry.Id}";
                entry.GatePassNo = entry.Direction == "Outbound" ? $"GP-OUT-{entry.Id}" : $"GP-IN-{entry.Id}";
                entry.RecordedAt = DateTime.UtcNow;
                _weighSlips.Insert(0, entry);
                return Ok(entry);
            }
        }
    }
}
