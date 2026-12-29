using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SlitsWebApi.Controllers
{
    public class GstLineItem
    {
        public string Description { get; set; } = string.Empty;
        public string HsnSac { get; set; } = "08081000";
        public string BatchNo { get; set; } = string.Empty;
        public string PalletId { get; set; } = string.Empty;
        public double Qty { get; set; }
        public string Unit { get; set; } = "Boxes";
        public double Rate { get; set; }
        public double DiscountPct { get; set; }
        public double GstRatePct { get; set; } = 18;
        public double CessRatePct { get; set; }
        public double TaxableValue { get; set; }
        public double CgstAmount { get; set; }
        public double SgstAmount { get; set; }
        public double IgstAmount { get; set; }
        public double CessAmount { get; set; }
        public double LineTotal { get; set; }
    }

    public class GstInvoice
    {
        public int Id { get; set; }
        public string InvoiceNo { get; set; } = string.Empty;
        public string InvoiceType { get; set; } = "Intra-State Tax Invoice"; // Intra-State Tax Invoice, Inter-State Tax Invoice, Export Invoice (LUT), Cold Storage Service Bill, Purchase Invoice (GRN), Credit Note, Debit Note
        public string TaxMode { get; set; } = "INTRA"; // INTRA (CGST+SGST), INTER (IGST), EXPORT (0% LUT)
        public string RefDocNo { get; set; } = string.Empty;
        public string PoNumber { get; set; } = string.Empty;
        public string BiltyLrNo { get; set; } = string.Empty;
        public string EWayBillNo { get; set; } = string.Empty;
        public string IrnNumber { get; set; } = string.Empty;
        public string VehicleNo { get; set; } = string.Empty;
        public string ContainerNo { get; set; } = string.Empty;
        public string SealNo { get; set; } = string.Empty;
        public string Incoterms { get; set; } = "CIF";
        public string PortOfLoading { get; set; } = "INNSA (JNPA Nhava Sheva)";
        public string PortOfDischarge { get; set; } = "NLRTM (Rotterdam)";
        public bool ReverseCharge { get; set; }
        public string Currency { get; set; } = "INR";

        // Supplier Legal Info
        public string SupplierName { get; set; } = "Trident Fruits & Cold Logistics Pvt. Ltd.";
        public string SupplierGstin { get; set; } = "27AABCT1234F1Z5";
        public string SupplierPan { get; set; } = "AABCT1234F";
        public string SupplierState { get; set; } = "27 - Maharashtra";
        public string SupplierFssai { get; set; } = "11521000004821";
        public string SupplierIec { get; set; } = "AABCT1234F";

        // Party / Buyer Legal Info
        public string PartyName { get; set; } = string.Empty;
        public string PartyGstin { get; set; } = string.Empty;
        public string PartyAddress { get; set; } = string.Empty;
        public string PlaceOfSupply { get; set; } = "27 - Maharashtra";

        // Charges & Totals
        public double TotalTaxable { get; set; }
        public double TotalCgst { get; set; }
        public double TotalSgst { get; set; }
        public double TotalIgst { get; set; }
        public double TotalCess { get; set; }
        public double ColdStorageCharge { get; set; }
        public double HandlingCharge { get; set; }
        public double LabQcCharge { get; set; }
        public double FreightCharge { get; set; }
        public double InsuranceCharge { get; set; }
        public double TcsPct { get; set; }
        public double TcsAmount { get; set; }
        public double RoundOff { get; set; }
        public double GrandTotal { get; set; }
        public double PaidAmount { get; set; }
        public string PaymentStatus { get; set; } = "Unpaid"; // Unpaid, Partial, Paid
        public string PaymentTerms { get; set; } = "Net 30 Days";

        public DateTime InvoiceDate { get; set; } = DateTime.UtcNow;
        public DateTime DueDate { get; set; } = DateTime.UtcNow.AddDays(30);
        public string Notes { get; set; } = "Goods inspected & maintained under continuous cold-chain IoT monitoring.";
        public List<GstLineItem> Lines { get; set; } = new();
    }

    [ApiController]
    [Route("api/trident/erp/gst-invoices")]
    public class GstInvoiceController : ControllerBase
    {
        private static readonly object _lock = new();
        private static bool _seeded = false;
        private static int _seq = 500;
        private static readonly List<GstInvoice> _invoices = new();

        public GstInvoiceController()
        {
            lock (_lock)
            {
                if (_seeded) return;
                _seeded = true;

                var inv1 = new GstInvoice
                {
                    Id = 1,
                    InvoiceNo = "TI/2026-27/001",
                    InvoiceType = "Cold Storage Service Bill",
                    TaxMode = "INTRA",
                    RefDocNo = "ASN2026122801",
                    PoNumber = "PO-SF-2026-88",
                    BiltyLrNo = "LR-IN-2026-001",
                    EWayBillNo = "EWB-24100988712",
                    IrnNumber = "e8c4f1a2b3d9...4a7c82d1",
                    VehicleNo = "MH15TR4821",
                    PartyName = "Sahyadri Farms Producer Co. Ltd.",
                    PartyGstin = "27AAACS9988K1Z2",
                    PartyAddress = "Mohadi, Dindori Road, Nashik - 422207, MH",
                    PlaceOfSupply = "27 - Maharashtra",
                    ColdStorageCharge = 18500,
                    HandlingCharge = 6400,
                    LabQcCharge = 4500,
                    FreightCharge = 0,
                    TcsPct = 0,
                    PaymentStatus = "Paid",
                    PaidAmount = 94158,
                    InvoiceDate = DateTime.UtcNow.AddDays(-2),
                    Lines = new List<GstLineItem>
                    {
                        new GstLineItem { Description = "Cold Storage Pallet Rent (C-01: 2-5°C)", HsnSac = "996721", BatchNo = "BATCH-2026-081", PalletId = "TRD78432", Qty = 56, Unit = "Pallet-Day", Rate = 650, DiscountPct = 0, GstRatePct = 18, CessRatePct = 0 },
                        new GstLineItem { Description = "Pre-Cooling & Optical Grading Charge", HsnSac = "998611", BatchNo = "BATCH-2026-081", PalletId = "TRD78432", Qty = 112, Unit = "Boxes", Rate = 120, DiscountPct = 5, GstRatePct = 18, CessRatePct = 0 },
                        new GstLineItem { Description = "Pesticide MRL & Microbial Lab Test (NABL)", HsnSac = "998346", BatchNo = "BATCH-2026-081", PalletId = "LAB-2026-101", Qty = 2, Unit = "Samples", Rate = 3200, DiscountPct = 0, GstRatePct = 18, CessRatePct = 0 }
                    }
                };
                Recalculate(inv1);
                inv1.PaidAmount = inv1.GrandTotal;

                var inv2 = new GstInvoice
                {
                    Id = 2,
                    InvoiceNo = "TI/2026-27/002",
                    InvoiceType = "Inter-State Tax Invoice",
                    TaxMode = "INTER",
                    RefDocNo = "DN2026122803",
                    PoNumber = "PO-RF-4421",
                    BiltyLrNo = "LR-OUT-2026-002",
                    EWayBillNo = "EWB-24100995510",
                    IrnNumber = "a1b2c3d4e5f6...9z8y7x6w",
                    VehicleNo = "DL01BX4420",
                    PartyName = "Reliance Retail Fresh Distribution",
                    PartyGstin = "07AAACR5055K1Z7",
                    PartyAddress = "Azadpur Cold Hub, New Delhi - 110033",
                    PlaceOfSupply = "07 - Delhi",
                    HandlingCharge = 3500,
                    FreightCharge = 14500,
                    InsuranceCharge = 1200,
                    TcsPct = 0.1,
                    PaymentStatus = "Unpaid",
                    InvoiceDate = DateTime.UtcNow.AddDays(-1),
                    Lines = new List<GstLineItem>
                    {
                        new GstLineItem { Description = "Apples (Royal Gala) — Export Grade A", HsnSac = "08081000", BatchNo = "BATCH-2026-081", PalletId = "TRD78432", Qty = 56, Unit = "Boxes", Rate = 1850, DiscountPct = 2, GstRatePct = 0, CessRatePct = 0 },
                        new GstLineItem { Description = "Frozen Green Peas (IQF 25kg Sack)", HsnSac = "07102100", BatchNo = "B-PEAS-301", PalletId = "TRD78395", Qty = 40, Unit = "Bags", Rate = 2200, DiscountPct = 0, GstRatePct = 5, CessRatePct = 0 }
                    }
                };
                Recalculate(inv2);

                var inv3 = new GstInvoice
                {
                    Id = 3,
                    InvoiceNo = "EXP/2026-27/001",
                    InvoiceType = "Export Invoice (LUT)",
                    TaxMode = "EXPORT",
                    RefDocNo = "DN2026122801",
                    PoNumber = "EF-NL-9081",
                    BiltyLrNo = "LR-OUT-2026-001",
                    EWayBillNo = "EWB-24100991105",
                    IrnNumber = "f9e8d7c6b5a4...1a2b3c4d",
                    VehicleNo = "MH43PQ8890",
                    ContainerNo = "MSKU7748219",
                    SealNo = "TRD-SEAL-88412",
                    Incoterms = "CIF",
                    Currency = "USD",
                    PortOfLoading = "INNSA (JNPA Nhava Sheva)",
                    PortOfDischarge = "NLRTM (Rotterdam)",
                    PartyName = "EuroFresh Imports BV",
                    PartyGstin = "URP / EXPORT-NL",
                    PartyAddress = "Port Fruit Terminal, Waalhaven, Rotterdam, Netherlands",
                    PlaceOfSupply = "96 - Foreign Country",
                    FreightCharge = 650,
                    InsuranceCharge = 120,
                    PaymentStatus = "Partial",
                    PaidAmount = 1000,
                    InvoiceDate = DateTime.UtcNow.AddHours(-5),
                    Notes = "Supply meant for export under Letter of Undertaking (LUT) without payment of IGST.",
                    Lines = new List<GstLineItem>
                    {
                        new GstLineItem { Description = "Frozen Green Peas (IQF Export Pack)", HsnSac = "07102100", BatchNo = "B-PEAS-301", PalletId = "TRD78395", Qty = 48, Unit = "Bags", Rate = 27, DiscountPct = 0, GstRatePct = 0, CessRatePct = 0 }
                    }
                };
                Recalculate(inv3);

                _invoices.AddRange(new[] { inv3, inv2, inv1 });
            }
        }

        private static void Recalculate(GstInvoice inv)
        {
            double totTaxable = 0, totCgst = 0, totSgst = 0, totIgst = 0, totCess = 0;
            foreach (var l in inv.Lines)
            {
                double gross = l.Qty * l.Rate;
                double taxable = Math.Round(gross - (gross * l.DiscountPct / 100.0), 2);
                l.TaxableValue = taxable;
                if (inv.TaxMode == "EXPORT")
                {
                    l.CgstAmount = 0; l.SgstAmount = 0; l.IgstAmount = 0; l.CessAmount = 0;
                }
                else if (inv.TaxMode == "INTER")
                {
                    l.CgstAmount = 0;
                    l.SgstAmount = 0;
                    l.IgstAmount = Math.Round(taxable * l.GstRatePct / 100.0, 2);
                    l.CessAmount = Math.Round(taxable * l.CessRatePct / 100.0, 2);
                }
                else
                {
                    l.CgstAmount = Math.Round(taxable * (l.GstRatePct / 2.0) / 100.0, 2);
                    l.SgstAmount = Math.Round(taxable * (l.GstRatePct / 2.0) / 100.0, 2);
                    l.IgstAmount = 0;
                    l.CessAmount = Math.Round(taxable * l.CessRatePct / 100.0, 2);
                }
                l.LineTotal = Math.Round(taxable + l.CgstAmount + l.SgstAmount + l.IgstAmount + l.CessAmount, 2);
                totTaxable += taxable;
                totCgst += l.CgstAmount;
                totSgst += l.SgstAmount;
                totIgst += l.IgstAmount;
                totCess += l.CessAmount;
            }

            // Apply 18% GST on additional cold-storage/handling/lab services if domestic
            double extraCharges = inv.ColdStorageCharge + inv.HandlingCharge + inv.LabQcCharge + inv.FreightCharge + inv.InsuranceCharge;
            if (extraCharges > 0 && inv.TaxMode != "EXPORT")
            {
                if (inv.TaxMode == "INTER")
                    totIgst += Math.Round(extraCharges * 0.18, 2);
                else
                {
                    totCgst += Math.Round(extraCharges * 0.09, 2);
                    totSgst += Math.Round(extraCharges * 0.09, 2);
                }
            }

            inv.TotalTaxable = Math.Round(totTaxable + extraCharges, 2);
            inv.TotalCgst = Math.Round(totCgst, 2);
            inv.TotalSgst = Math.Round(totSgst, 2);
            inv.TotalIgst = Math.Round(totIgst, 2);
            inv.TotalCess = Math.Round(totCess, 2);

            double preRound = inv.TotalTaxable + inv.TotalCgst + inv.TotalSgst + inv.TotalIgst + inv.TotalCess;
            inv.TcsAmount = Math.Round(preRound * inv.TcsPct / 100.0, 2);
            double withTcs = preRound + inv.TcsAmount;
            inv.GrandTotal = Math.Round(withTcs, 0);
            inv.RoundOff = Math.Round(inv.GrandTotal - withTcs, 2);
        }

        [HttpGet]
        public IActionResult GetAll()
        {
            lock (_lock) { return Ok(_invoices.OrderByDescending(i => i.InvoiceDate).ToList()); }
        }

        [HttpPost]
        public IActionResult Create([FromBody] GstInvoice inv)
        {
            lock (_lock)
            {
                inv.Id = ++_seq;
                string prefix = inv.TaxMode == "EXPORT" ? "EXP" : (inv.InvoiceType.Contains("Credit") ? "CN" : (inv.InvoiceType.Contains("Debit") ? "DN" : "TI"));
                inv.InvoiceNo = $"{prefix}/2026-27/{inv.Id}";
                inv.IrnNumber = Guid.NewGuid().ToString("N").Substring(0, 20);
                inv.InvoiceDate = DateTime.UtcNow;
                inv.DueDate = DateTime.UtcNow.AddDays(30);
                Recalculate(inv);
                _invoices.Insert(0, inv);
                return Ok(inv);
            }
        }

        [HttpPost("{id}/mark-paid")]
        public IActionResult MarkPaid(int id)
        {
            lock (_lock)
            {
                var inv = _invoices.FirstOrDefault(i => i.Id == id);
                if (inv == null) return NotFound();
                inv.PaidAmount = inv.GrandTotal;
                inv.PaymentStatus = "Paid";
                return Ok(inv);
            }
        }
    }
}
