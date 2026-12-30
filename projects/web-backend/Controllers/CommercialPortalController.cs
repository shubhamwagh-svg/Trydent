using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SlitsWebApi.Controllers
{
    public class CommercialBooking
    {
        public int Id { get; set; }
        public string BookingNo { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string ChaPartner { get; set; } = string.Empty;
        public string Commodity { get; set; } = string.Empty;
        public double QuantityMt { get; set; }
        public int Containers { get; set; } = 1;
        public string ContainerType { get; set; } = "40ft Reefer HC";
        public string TradeType { get; set; } = "Export"; // Export, Domestic
        public string DestinationMarket { get; set; } = string.Empty;
        public string ShippingLine { get; set; } = string.Empty;
        public double EstimatedValueUsd { get; set; }
        public string Stage { get; set; } = "Booking"; // Booking, Documents, Operations, Tariff, Invoice, Closed
        public string Status { get; set; } = "Active";
        public DateTime Etd { get; set; } = DateTime.UtcNow.AddDays(3);
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class TradeDocument
    {
        public int Id { get; set; }
        public string DocNo { get; set; } = string.Empty;
        public string BookingNo { get; set; } = string.Empty;
        public string ContainerNo { get; set; } = string.Empty;
        public string DocType { get; set; } = "Phytosanitary Certificate"; // Packing List, Phytosanitary Certificate, Certificate of Origin, Shipping Bill, Bill of Lading, Lab COA, Commercial Invoice, E-Way Bill
        public string IssuedBy { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public string Remarks { get; set; } = string.Empty;
        public bool MandatoryForLeo { get; set; } = false;
        public string IssueDate { get; set; } = string.Empty;
        public string Status { get; set; } = "Pending Review"; // Pending Review, Verified, Rejected
        public string ValidUntil { get; set; } = "2027-03-31";
        public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
    }

    public class ApprovalItem
    {
        public int Id { get; set; }
        public string RefNo { get; set; } = string.Empty;
        public string ApprovalType { get; set; } = "Tariff Discount"; // Credit Exception, Tariff Discount, Demurrage Waiver, QC Release Override, Export Sign-off
        public string RequestedBy { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public double ImpactAmountInr { get; set; }
        public string Status { get; set; } = "Pending"; // Pending, Approved, Rejected
        public string DecisionNote { get; set; } = string.Empty;
        public DateTime RequestedAt { get; set; } = DateTime.UtcNow;
    }

    public class TariffRule
    {
        public int Id { get; set; }
        public string ServiceCode { get; set; } = string.Empty;
        public string ServiceName { get; set; } = string.Empty;
        public string Category { get; set; } = "Cold Storage"; // Cold Storage, Packhouse, Quality Lab, CFS Handling, Transport
        public string Unit { get; set; } = "Pallet / Day";
        public double RateInr { get; set; }
        public double GstPct { get; set; } = 18;
        public string HsnSac { get; set; } = "996721";
    }

    public class TariffCalcRequest
    {
        public int Pallets { get; set; } = 20;
        public int StorageDays { get; set; } = 10;
        public double PackedMt { get; set; } = 18;
        public int LabSamples { get; set; } = 4;
        public int Containers { get; set; } = 1;
        public double TransportKm { get; set; } = 165;
        public bool IsExportLut { get; set; } = true;
    }

    public class CommercialCustomer
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Role { get; set; } = "Export Buyer"; // Export Buyer, CHA Partner, Domestic Retail, Distributor
        public string Country { get; set; } = "India";
        public double CreditLimitInr { get; set; }
        public double UtilizedInr { get; set; }
        public int ActiveBookings { get; set; }
        public double SlaScorePct { get; set; }
        public string Status { get; set; } = "Active";
    }

    public class CommercialControlRule
    {
        public int Id { get; set; }
        public string RuleCode { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Scope { get; set; } = "Billing"; // Billing, Customs, Quality, Cold Chain
        public string Description { get; set; } = string.Empty;
        public bool Enabled { get; set; } = true;
    }

    public class ApprovalDecisionRequest
    {
        public string Decision { get; set; } = "Approved"; // Approved, Rejected
        public string Note { get; set; } = string.Empty;
    }

    public class PortalShipment
    {
        public int Id { get; set; }
        public string ShipmentNo { get; set; } = string.Empty;
        public string BookingNo { get; set; } = string.Empty;
        public string OrderRef { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string ChaPartner { get; set; } = string.Empty;
        public string Commodity { get; set; } = string.Empty;
        public string Incoterms { get; set; } = "CIF"; // FOB, CIF, CFR, DDP
        public string ContainerNo { get; set; } = string.Empty;
        public string SealNo { get; set; } = string.Empty;
        public string ShippingLine { get; set; } = string.Empty;
        public string VesselVoyage { get; set; } = string.Empty;
        public string Pol { get; set; } = "INNSA (JNPA)";
        public string Pod { get; set; } = string.Empty;
        public string ShippingBillNo { get; set; } = string.Empty;
        public string BlNo { get; set; } = string.Empty;
        public string CustomsStatus { get; set; } = "Filed"; // Filed, Appraised, LEO Granted, Hold
        public string CurrentStage { get; set; } = "Stuffed"; // Booked, Stuffed, Sealed, Customs LEO, Gate-Out, Loaded on Vessel, In Transit, Delivered
        public double SetTempC { get; set; } = 1.5;
        public double CurrentTempC { get; set; } = 1.6;
        public int Cartons { get; set; }
        public double NetWeightMt { get; set; }
        public double FobValueUsd { get; set; }
        public string Etd { get; set; } = string.Empty;
        public string Eta { get; set; } = string.Empty;
        public int ProgressPct { get; set; }
        public string LastEvent { get; set; } = string.Empty;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }

    [ApiController]
    [Route("api/trident/commercial")]
    public class CommercialPortalController : ControllerBase
    {
        private static readonly object _lock = new();
        private static bool _seeded = false;
        private static int _seq = 300;
        private static readonly List<CommercialBooking> _bookings = new();
        private static readonly List<TradeDocument> _documents = new();
        private static readonly List<ApprovalItem> _approvals = new();
        private static readonly List<TariffRule> _tariffs = new();
        private static readonly List<CommercialCustomer> _customers = new();
        private static readonly List<CommercialControlRule> _controls = new();
        private static readonly List<PortalShipment> _shipments = new();

        public CommercialPortalController()
        {
            lock (_lock)
            {
                if (_seeded) return;
                _seeded = true;
                var now = DateTime.UtcNow;

                _bookings.AddRange(new[]
                {
                    new CommercialBooking { Id = 1, BookingNo = "BKG-2026-901", CustomerName = "EuroFresh Imports BV", ChaPartner = "Skyline Customs & CHA", Commodity = "Thompson Seedless Grapes", QuantityMt = 18.4, Containers = 1, ContainerType = "40ft Reefer HC", TradeType = "Export", DestinationMarket = "Rotterdam, NL", ShippingLine = "Maersk Line", EstimatedValueUsd = 42800, Stage = "Operations", Status = "Active", Etd = now.AddDays(2), CreatedAt = now.AddDays(-2) },
                    new CommercialBooking { Id = 2, BookingNo = "BKG-2026-902", CustomerName = "Gulf Star Fresh LLC", ChaPartner = "Meridian Port Logistics", Commodity = "Royal Gala Apples", QuantityMt = 14.2, Containers = 1, ContainerType = "20ft Reefer", TradeType = "Export", DestinationMarket = "Jebel Ali, UAE", ShippingLine = "Hapag-Lloyd", EstimatedValueUsd = 28500, Stage = "Documents", Status = "Active", Etd = now.AddDays(4), CreatedAt = now.AddDays(-1) },
                    new CommercialBooking { Id = 3, BookingNo = "BKG-2026-903", CustomerName = "Reliance Fresh Retail", ChaPartner = "Direct Domestic", Commodity = "Nagpur Mandarin Oranges", QuantityMt = 12.6, Containers = 1, ContainerType = "20ft Reefer", TradeType = "Domestic", DestinationMarket = "Mumbai Vashi APMC", ShippingLine = "Prosper Agro Fleet", EstimatedValueUsd = 14200, Stage = "Tariff", Status = "Active", Etd = now.AddDays(1), CreatedAt = now.AddHours(-16) },
                    new CommercialBooking { Id = 4, BookingNo = "BKG-2026-904", CustomerName = "UK Orchard Foods Ltd", ChaPartner = "Skyline Customs & CHA", Commodity = "Frozen Green Peas (IQF)", QuantityMt = 21.0, Containers = 2, ContainerType = "40ft Reefer HC", TradeType = "Export", DestinationMarket = "Felixstowe, UK", ShippingLine = "CMA CGM", EstimatedValueUsd = 51900, Stage = "Invoice", Status = "Active", Etd = now.AddDays(5), CreatedAt = now.AddDays(-3) },
                    new CommercialBooking { Id = 5, BookingNo = "BKG-2026-898", CustomerName = "FreshMart Singapore Pte", ChaPartner = "Oceanic CHA Services", Commodity = "Alphonso Mango Pulp", QuantityMt = 9.4, Containers = 1, ContainerType = "20ft Reefer", TradeType = "Export", DestinationMarket = "Singapore PSA", ShippingLine = "OOCL", EstimatedValueUsd = 33600, Stage = "Closed", Status = "Completed", Etd = now.AddDays(-2), CreatedAt = now.AddDays(-9) }
                });

                _documents.AddRange(new[]
                {
                    new TradeDocument { Id = 1, DocNo = "SB-8841902", BookingNo = "BKG-2026-901", DocType = "Shipping Bill", IssuedBy = "ICEGATE Customs JNPA", Status = "Verified", ValidUntil = "2027-01-31", UploadedAt = now.AddHours(-6) },
                    new TradeDocument { Id = 2, DocNo = "PHY-2026-4418", BookingNo = "BKG-2026-901", DocType = "Phytosanitary Certificate", IssuedBy = "NPQS Plant Quarantine", Status = "Verified", ValidUntil = "2027-01-15", UploadedAt = now.AddHours(-8) },
                    new TradeDocument { Id = 3, DocNo = "COA-LAB-310", BookingNo = "BKG-2026-902", DocType = "Lab COA (Residue/MRL)", IssuedBy = "Trident Quality Lab", Status = "Pending Review", ValidUntil = "2027-02-28", UploadedAt = now.AddHours(-3) },
                    new TradeDocument { Id = 4, DocNo = "PKL-2026-902", BookingNo = "BKG-2026-902", DocType = "Packing List", IssuedBy = "Trident Packhouse Unit 1", Status = "Verified", ValidUntil = "2027-03-31", UploadedAt = now.AddHours(-5) },
                    new TradeDocument { Id = 5, DocNo = "COO-APEDA-771", BookingNo = "BKG-2026-904", DocType = "Certificate of Origin", IssuedBy = "APEDA / Chamber of Commerce", Status = "Pending Review", ValidUntil = "2027-06-30", UploadedAt = now.AddHours(-2) },
                    new TradeDocument { Id = 6, DocNo = "BL-MAEU-99021", BookingNo = "BKG-2026-898", DocType = "Bill of Lading", IssuedBy = "Maersk Line", Status = "Verified", ValidUntil = "2027-12-31", UploadedAt = now.AddDays(-2) }
                });

                _approvals.AddRange(new[]
                {
                    new ApprovalItem { Id = 1, RefNo = "APR-2026-51", ApprovalType = "Tariff Discount", RequestedBy = "Commercial Desk", CustomerName = "EuroFresh Imports BV", Summary = "Request 4% volume rebate on cold storage (20+ pallets/wk)", ImpactAmountInr = 18500, Status = "Pending", RequestedAt = now.AddHours(-2) },
                    new ApprovalItem { Id = 2, RefNo = "APR-2026-52", ApprovalType = "Demurrage Waiver", RequestedBy = "CHA Skyline", CustomerName = "Gulf Star Fresh LLC", Summary = "Waive 1-day reefer plug-in detention due to port congestion", ImpactAmountInr = 6500, Status = "Pending", RequestedAt = now.AddHours(-5) },
                    new ApprovalItem { Id = 3, RefNo = "APR-2026-53", ApprovalType = "QC Release Override", RequestedBy = "Quality Lead", CustomerName = "Reliance Fresh Retail", Summary = "Domestic release for Nagpur Oranges (minor blemish, Brix OK)", ImpactAmountInr = 42000, Status = "Pending", RequestedAt = now.AddHours(-1) },
                    new ApprovalItem { Id = 4, RefNo = "APR-2026-49", ApprovalType = "Export Sign-off", RequestedBy = "Ops Manager", CustomerName = "FreshMart Singapore Pte", Summary = "Final LEO & invoice clearance for BKG-2026-898", ImpactAmountInr = 148000, Status = "Approved", DecisionNote = "All docs verified", RequestedAt = now.AddDays(-2) }
                });

                _tariffs.AddRange(new[]
                {
                    new TariffRule { Id = 1, ServiceCode = "CS-PLT-DAY", ServiceName = "Cold Storage (0–4°C Chamber)", Category = "Cold Storage", Unit = "Pallet / Day", RateInr = 185, GstPct = 18, HsnSac = "996721" },
                    new TariffRule { Id = 2, ServiceCode = "PKH-GRD-MT", ServiceName = "Intake Grading, Washing & Packing", Category = "Packhouse", Unit = "MT", RateInr = 2400, GstPct = 12, HsnSac = "998611" },
                    new TariffRule { Id = 3, ServiceCode = "LAB-MRL-SMP", ServiceName = "Residue / MRL & Brix Lab Testing", Category = "Quality Lab", Unit = "Sample", RateInr = 1800, GstPct = 18, HsnSac = "998346" },
                    new TariffRule { Id = 4, ServiceCode = "CFS-RF-TEU", ServiceName = "CFS Handling, Stuffing & Reefer Plug-in", Category = "CFS Handling", Unit = "Container", RateInr = 14500, GstPct = 18, HsnSac = "996719" },
                    new TariffRule { Id = 5, ServiceCode = "TMS-RF-KM", ServiceName = "Reefer Line-Haul Transport", Category = "Transport", Unit = "KM", RateInr = 115, GstPct = 5, HsnSac = "996511" }
                });

                _customers.AddRange(new[]
                {
                    new CommercialCustomer { Id = 1, Code = "CUS-EU-01", Name = "EuroFresh Imports BV", Role = "Export Buyer", Country = "Netherlands", CreditLimitInr = 4500000, UtilizedInr = 1820000, ActiveBookings = 3, SlaScorePct = 97.2, Status = "Active" },
                    new CommercialCustomer { Id = 2, Code = "CUS-AE-02", Name = "Gulf Star Fresh LLC", Role = "Export Buyer", Country = "UAE", CreditLimitInr = 3200000, UtilizedInr = 1140000, ActiveBookings = 2, SlaScorePct = 94.8, Status = "Active" },
                    new CommercialCustomer { Id = 3, Code = "CUS-UK-03", Name = "UK Orchard Foods Ltd", Role = "Export Buyer", Country = "United Kingdom", CreditLimitInr = 5000000, UtilizedInr = 2190000, ActiveBookings = 2, SlaScorePct = 96.1, Status = "Active" },
                    new CommercialCustomer { Id = 4, Code = "CHA-IN-01", Name = "Skyline Customs & CHA", Role = "CHA Partner", Country = "India", CreditLimitInr = 1200000, UtilizedInr = 420000, ActiveBookings = 4, SlaScorePct = 98.4, Status = "Active" },
                    new CommercialCustomer { Id = 5, Code = "CUS-IN-04", Name = "Reliance Fresh Retail", Role = "Domestic Retail", Country = "India", CreditLimitInr = 6000000, UtilizedInr = 2850000, ActiveBookings = 1, SlaScorePct = 95.5, Status = "Active" }
                });

                _controls.AddRange(new[]
                {
                    new CommercialControlRule { Id = 1, RuleCode = "CTRL-CRD-01", Name = "Credit Limit Auto-Hold", Scope = "Billing", Description = "Automatically pause outbound gate pass when customer receivables exceed 100% of credit limit.", Enabled = true },
                    new CommercialControlRule { Id = 2, RuleCode = "CTRL-PHY-02", Name = "Phytosanitary & LEO Gate Check", Scope = "Customs", Description = "Block export container dispatch to JNPA unless Phytosanitary Cert and Shipping Bill are Verified.", Enabled = true },
                    new CommercialControlRule { Id = 3, RuleCode = "CTRL-QC-03", Name = "QC Hold Lock Enforcement", Scope = "Quality", Description = "Prevent booking allocation for any lot flagged with active QC Hold in Lab module.", Enabled = true },
                    new CommercialControlRule { Id = 4, RuleCode = "CTRL-CC-04", Name = "Cold-Chain SLA Penalty Alert", Scope = "Cold Chain", Description = "Flag commercial credit-note review if reefer temp breaches ±2.0°C for over 30 minutes.", Enabled = true },
                    new CommercialControlRule { Id = 5, RuleCode = "CTRL-LUT-05", Name = "GST Export LUT Validity Check", Scope = "Billing", Description = "Require active Letter of Undertaking (LUT) bond number on all 0% GST export invoices.", Enabled = true }
                });

                _shipments.AddRange(new[]
                {
                    new PortalShipment { Id = 1, ShipmentNo = "SHP-2026-701", BookingNo = "BKG-2026-901", OrderRef = "PO-EU-8841", CustomerName = "EuroFresh Imports BV", ChaPartner = "Skyline Customs & CHA", Commodity = "Thompson Seedless Grapes (EU MRL Pass)", Incoterms = "CIF", ContainerNo = "MSKU8841203", SealNo = "JNPA-SL-8841", ShippingLine = "Maersk Line", VesselVoyage = "MV Maersk Sentosa / 612W", Pol = "INNSA (JNPA NSFT)", Pod = "NLRTM (Rotterdam)", ShippingBillNo = "SB-8841902", BlNo = "MAEU291884102", CustomsStatus = "LEO Granted", CurrentStage = "Gate-Out", SetTempC = 1.5, CurrentTempC = 1.7, Cartons = 1840, NetWeightMt = 18.4, FobValueUsd = 42800, Etd = "2026-12-30", Eta = "2027-01-19", ProgressPct = 65, LastEvent = "EIR Form 13 accepted; container en route to JNPA Berth 4", UpdatedAt = now.AddMinutes(-20) },
                    new PortalShipment { Id = 2, ShipmentNo = "SHP-2026-702", BookingNo = "BKG-2026-902", OrderRef = "PO-UAE-3390", CustomerName = "Gulf Star Fresh LLC", ChaPartner = "Meridian Port Logistics", Commodity = "Royal Gala Apples (Grade A)", Incoterms = "FOB", ContainerNo = "HLXU4412098", SealNo = "TRD-SL-4412", ShippingLine = "Hapag-Lloyd", VesselVoyage = "MV Express Berlin / 241E", Pol = "INNSA (JNPA GTI)", Pod = "AEJEA (Jebel Ali)", ShippingBillNo = "SB-8842105", BlNo = "HLCU7742109", CustomsStatus = "Appraised", CurrentStage = "Customs LEO", SetTempC = 2.0, CurrentTempC = 2.1, Cartons = 1420, NetWeightMt = 14.2, FobValueUsd = 28500, Etd = "2027-01-01", Eta = "2027-01-06", ProgressPct = 48, LastEvent = "Phyto verified; awaiting final ICEGATE LEO clearance", UpdatedAt = now.AddMinutes(-55) },
                    new PortalShipment { Id = 3, ShipmentNo = "SHP-2026-703", BookingNo = "BKG-2026-904", OrderRef = "PO-UK-5518", CustomerName = "UK Orchard Foods Ltd", ChaPartner = "Skyline Customs & CHA", Commodity = "Frozen Green Peas (IQF Export)", Incoterms = "CIF", ContainerNo = "CMAU9012541", SealNo = "CMA-SL-9012", ShippingLine = "CMA CGM", VesselVoyage = "MV CMA CGM Marco Polo / 089W", Pol = "INNSA (JNPA BMCT)", Pod = "GBFXT (Felixstowe)", ShippingBillNo = "SB-8842440", BlNo = "CMDU9912440", CustomsStatus = "Filed", CurrentStage = "Stuffed", SetTempC = -18.0, CurrentTempC = -17.8, Cartons = 2100, NetWeightMt = 21.0, FobValueUsd = 51900, Etd = "2027-01-03", Eta = "2027-01-24", ProgressPct = 28, LastEvent = "Container stuffed & pre-cooled at Cold CFS Bay 2", UpdatedAt = now.AddHours(-2) },
                    new PortalShipment { Id = 4, ShipmentNo = "SHP-2026-698", BookingNo = "BKG-2026-898", OrderRef = "PO-SG-1102", CustomerName = "FreshMart Singapore Pte", ChaPartner = "Oceanic CHA Services", Commodity = "Alphonso Mango Pulp (Aseptic)", Incoterms = "CIF", ContainerNo = "OOLU5521009", SealNo = "OOL-SL-5521", ShippingLine = "OOCL", VesselVoyage = "MV OOCL Singapore / 114E", Pol = "INNSA (JNPA NSICT)", Pod = "SGSIN (Singapore PSA)", ShippingBillNo = "SB-8839011", BlNo = "OOLU5521009", CustomsStatus = "LEO Granted", CurrentStage = "In Transit", SetTempC = 3.0, CurrentTempC = 3.0, Cartons = 940, NetWeightMt = 9.4, FobValueUsd = 33600, Etd = "2026-12-26", Eta = "2027-01-02", ProgressPct = 82, LastEvent = "Vessel departed INNSA; reefer temp logged nominal", UpdatedAt = now.AddHours(-5) },
                    new PortalShipment { Id = 5, ShipmentNo = "SHP-2026-695", BookingNo = "BKG-2026-895", OrderRef = "PO-EU-8710", CustomerName = "EuroFresh Imports BV", ChaPartner = "Skyline Customs & CHA", Commodity = "Pomegranate Arils & Fresh Fruits", Incoterms = "CFR", ContainerNo = "MSCU7720145", SealNo = "MSC-SL-7720", ShippingLine = "MSC", VesselVoyage = "MV MSC Mina / 502W", Pol = "INNSA (JNPA BMCT)", Pod = "NLRTM (Rotterdam)", ShippingBillNo = "SB-8834218", BlNo = "MEDU7720145", CustomsStatus = "LEO Granted", CurrentStage = "Delivered", SetTempC = 4.0, CurrentTempC = 4.0, Cartons = 1260, NetWeightMt = 12.6, FobValueUsd = 29400, Etd = "2026-12-05", Eta = "2026-12-24", ProgressPct = 100, LastEvent = "Delivered to Rotterdam Cold Hub; ePOD closed", UpdatedAt = now.AddDays(-2) }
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
                    activeBookings = _bookings.Count(b => b.Status != "Completed"),
                    totalBookings = _bookings.Count,
                    pendingApprovals = _approvals.Count(a => a.Status == "Pending"),
                    verifiedDocs = _documents.Count(d => d.Status == "Verified"),
                    totalDocs = _documents.Count,
                    exportValueUsd = _bookings.Where(b => b.TradeType == "Export").Sum(b => b.EstimatedValueUsd),
                    avgSlaPct = Math.Round(_customers.Average(c => c.SlaScorePct), 1),
                    activeControls = _controls.Count(c => c.Enabled)
                });
            }
        }

        [HttpGet("bookings")]
        public IActionResult GetBookings()
        {
            lock (_lock) { return Ok(_bookings.OrderByDescending(b => b.CreatedAt).ToList()); }
        }

        [HttpPost("bookings")]
        public IActionResult CreateBooking([FromBody] CommercialBooking b)
        {
            lock (_lock)
            {
                b.Id = ++_seq;
                b.BookingNo = $"BKG-2026-{b.Id}";
                b.Stage = "Booking";
                b.Status = "Active";
                b.CreatedAt = DateTime.UtcNow;
                if (b.Etd == default) b.Etd = DateTime.UtcNow.AddDays(3);
                _bookings.Insert(0, b);
                return Ok(b);
            }
        }

        [HttpPost("bookings/{id}/advance")]
        public IActionResult AdvanceBooking(int id)
        {
            lock (_lock)
            {
                var b = _bookings.FirstOrDefault(x => x.Id == id);
                if (b == null) return NotFound();
                b.Stage = b.Stage switch
                {
                    "Booking" => "Documents",
                    "Documents" => "Operations",
                    "Operations" => "Tariff",
                    "Tariff" => "Invoice",
                    "Invoice" => "Closed",
                    _ => "Closed"
                };
                if (b.Stage == "Closed") b.Status = "Completed";
                return Ok(b);
            }
        }

        [HttpGet("documents")]
        public IActionResult GetDocuments()
        {
            lock (_lock) { return Ok(_documents.OrderBy(d => d.BookingNo).ThenByDescending(d => d.UploadedAt).ToList()); }
        }

        [HttpPost("documents")]
        public IActionResult AddDocument([FromBody] TradeDocument d)
        {
            lock (_lock)
            {
                d.Id = ++_seq;
                if (string.IsNullOrWhiteSpace(d.DocNo)) d.DocNo = $"DOC-2026-{d.Id}";
                d.Status = "Pending Review";
                d.UploadedAt = DateTime.UtcNow;
                _documents.Insert(0, d);
                return Ok(d);
            }
        }

        [HttpPost("documents/{id}/verify")]
        public IActionResult VerifyDocument(int id)
        {
            lock (_lock)
            {
                var d = _documents.FirstOrDefault(x => x.Id == id);
                if (d == null) return NotFound();
                d.Status = "Verified";
                return Ok(d);
            }
        }

        [HttpGet("approvals")]
        public IActionResult GetApprovals()
        {
            lock (_lock) { return Ok(_approvals.OrderBy(a => a.Status == "Pending" ? 0 : 1).ThenByDescending(a => a.RequestedAt).ToList()); }
        }

        [HttpPost("approvals/{id}/decide")]
        public IActionResult DecideApproval(int id, [FromBody] ApprovalDecisionRequest req)
        {
            lock (_lock)
            {
                var a = _approvals.FirstOrDefault(x => x.Id == id);
                if (a == null) return NotFound();
                a.Status = req.Decision == "Rejected" ? "Rejected" : "Approved";
                a.DecisionNote = req.Note;
                return Ok(a);
            }
        }

        [HttpGet("tariffs")]
        public IActionResult GetTariffs()
        {
            lock (_lock) { return Ok(_tariffs); }
        }

        [HttpPost("tariffs/calculate")]
        public IActionResult CalculateTariff([FromBody] TariffCalcRequest req)
        {
            double storage = req.Pallets * req.StorageDays * 185;
            double packing = req.PackedMt * 2400;
            double lab = req.LabSamples * 1800;
            double cfs = req.Containers * 14500;
            double transport = req.TransportKm * 115;
            double subtotal = storage + packing + lab + cfs + transport;
            double gst = req.IsExportLut ? 0 : Math.Round(storage * 0.18 + packing * 0.12 + lab * 0.18 + cfs * 0.18 + transport * 0.05, 2);
            double total = Math.Round(subtotal + gst, 2);
            return Ok(new
            {
                storageInr = storage,
                packingInr = packing,
                labInr = lab,
                cfsInr = cfs,
                transportInr = transport,
                subtotalInr = subtotal,
                gstInr = gst,
                grandTotalInr = total,
                taxMode = req.IsExportLut ? "EXPORT 0% GST (Under LUT)" : "Domestic GST Applied"
            });
        }

        [HttpGet("customers")]
        public IActionResult GetCustomers()
        {
            lock (_lock) { return Ok(_customers); }
        }

        [HttpGet("controls")]
        public IActionResult GetControls()
        {
            lock (_lock) { return Ok(_controls); }
        }

        [HttpPost("controls/{id}/toggle")]
        public IActionResult ToggleControl(int id)
        {
            lock (_lock)
            {
                var c = _controls.FirstOrDefault(x => x.Id == id);
                if (c == null) return NotFound();
                c.Enabled = !c.Enabled;
                return Ok(c);
            }
        }

        [HttpGet("shipments")]
        public IActionResult GetShipments()
        {
            lock (_lock) { return Ok(_shipments.OrderByDescending(s => s.UpdatedAt).ToList()); }
        }

        [HttpPost("shipments/{id}/advance")]
        public IActionResult AdvanceShipment(int id)
        {
            lock (_lock)
            {
                var s = _shipments.FirstOrDefault(x => x.Id == id);
                if (s == null) return NotFound();
                switch (s.CurrentStage)
                {
                    case "Booked": s.CurrentStage = "Stuffed"; s.ProgressPct = 28; s.LastEvent = "Cargo stuffed in reefer container"; break;
                    case "Stuffed": s.CurrentStage = "Sealed"; s.ProgressPct = 40; s.LastEvent = "Customs bottle seal applied & verified"; break;
                    case "Sealed": s.CurrentStage = "Customs LEO"; s.CustomsStatus = "LEO Granted"; s.ProgressPct = 55; s.LastEvent = "ICEGATE Let Export Order (LEO) granted"; break;
                    case "Customs LEO": s.CurrentStage = "Gate-Out"; s.ProgressPct = 68; s.LastEvent = "CFS Gate-Out completed; moving to JNPA"; break;
                    case "Gate-Out": s.CurrentStage = "Loaded on Vessel"; s.ProgressPct = 80; s.LastEvent = $"Loaded onto {s.VesselVoyage}"; break;
                    case "Loaded on Vessel": s.CurrentStage = "In Transit"; s.ProgressPct = 90; s.LastEvent = "Vessel departed INNSA on schedule"; break;
                    case "In Transit": s.CurrentStage = "Delivered"; s.ProgressPct = 100; s.LastEvent = "Delivered at destination port & ePOD signed"; break;
                }
                s.UpdatedAt = DateTime.UtcNow;
                return Ok(s);
            }
        }
    }
}
