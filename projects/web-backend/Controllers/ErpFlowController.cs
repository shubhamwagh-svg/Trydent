using Microsoft.AspNetCore.Mvc;
using SlitsWebApi.Models;
using SlitsWebApi.Services;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SlitsWebApi.Controllers
{
    /// <summary>
    /// Deep Export CFS + Cold Chain WMS ERP workflow controller:
    /// 1. Gate Inbound Barcode Sticker generation
    /// 2. Handheld Reader: Gate Barcode -> Pallet Barcode mapping
    /// 3. Forklift Vision AI Camera: Pallet Barcode + Compartment Location Barcode scan -> Inventory Stored
    /// 4. Outbound Inventory Search by Product Name -> Exact Cold Storage Location (FEFO sorted)
    /// 5. Proper Inbound GRN Invoices & Outbound Export Commercial Invoices
    /// 6. Full End-to-End Barcode Traceability Audit Log
    /// </summary>
    [ApiController]
    [Route("api/trident/erp")]
    public class ErpFlowController : ControllerBase
    {
        private readonly TridentDataStore _store;

        // Thread-safe supplementary ERP lists seeded on first access
        private static readonly object _erpLock = new();
        private static bool _seeded = false;
        private static int _seq = 200;
        private static readonly List<GateBarcodeSticker> _gateStickers = new();
        private static readonly List<BarcodeTraceEvent> _traceEvents = new();
        private static readonly List<ErpInvoice> _invoices = new();

        public ErpFlowController(TridentDataStore store)
        {
            _store = store;
            EnsureSeeded();
        }

        private void EnsureSeeded()
        {
            lock (_erpLock)
            {
                if (_seeded) return;
                _seeded = true;
                var now = DateTime.UtcNow;

                _gateStickers.AddRange(new[]
                {
                    new GateBarcodeSticker
                    {
                        Id = 1, GateBarcode = "GT-BC-2026-101", AsnCode = "ASN2026122801", VehicleNo = "MH15TR4821",
                        Supplier = "Sahyadri Farms", GoodsCode = "G-APP-GALA", GoodsDesc = "Apples (Royal Gala)",
                        BatchNo = "BATCH-2026-081", BoxQty = 56, ArrivalTempC = 3.1, ExpiryDate = now.AddDays(38),
                        Status = "Stored", MappedPalletBarcode = "TRD78432", StoredLocationBarcode = "B3-12", CreatedAt = now.AddHours(-8)
                    },
                    new GateBarcodeSticker
                    {
                        Id = 2, GateBarcode = "GT-BC-2026-102", AsnCode = "ASN2026122802", VehicleNo = "MH12AB1234",
                        Supplier = "Deccan Orchards", GoodsCode = "G-ORG-MAND", GoodsDesc = "Oranges (Nagpur Mandarin)",
                        BatchNo = "BATCH-2026-082", BoxQty = 64, ArrivalTempC = 4.2, ExpiryDate = now.AddDays(32),
                        Status = "Mapped to Pallet", MappedPalletBarcode = "TRD78460", StoredLocationBarcode = "", CreatedAt = now.AddHours(-3)
                    },
                    new GateBarcodeSticker
                    {
                        Id = 3, GateBarcode = "GT-BC-2026-103", AsnCode = "ASN2026122803", VehicleNo = "MH10GH7782",
                        Supplier = "GreenValley Growers", GoodsCode = "G-GRP-THOM", GoodsDesc = "Grapes (Thompson Seedless)",
                        BatchNo = "BATCH-2026-083", BoxQty = 80, ArrivalTempC = 1.6, ExpiryDate = now.AddDays(22),
                        Status = "Printed at Gate", MappedPalletBarcode = "", StoredLocationBarcode = "", CreatedAt = now.AddHours(-1)
                    }
                });

                _traceEvents.AddRange(new[]
                {
                    new BarcodeTraceEvent { Id = 1, Stage = "Gate Sticker", Device = "Gate Printer G-01", OperatorName = "Gate Security", GateBarcode = "GT-BC-2026-101", ProductName = "Apples (Royal Gala)", Qty = 56, Details = "Gate barcode sticker printed & attached to vehicle MH15TR4821 crates", Timestamp = now.AddHours(-8) },
                    new BarcodeTraceEvent { Id = 2, Stage = "Handheld Mapping", Device = "Handheld RFID/BC HH-02", OperatorName = "Suresh Jadhav", GateBarcode = "GT-BC-2026-101", PalletBarcode = "TRD78432", ProductName = "Apples (Royal Gala)", Qty = 56, Details = "Scanned gate sticker & mapped to pallet barcode TRD78432", Timestamp = now.AddHours(-7).AddMinutes(-30) },
                    new BarcodeTraceEvent { Id = 3, Stage = "Forklift Camera Putaway", Device = "Vision AI Cam FL-01", OperatorName = "Ramesh Pawar", GateBarcode = "GT-BC-2026-101", PalletBarcode = "TRD78432", LocationBarcode = "B3-12", ProductName = "Apples (Royal Gala)", Qty = 56, Details = "Camera scanned pallet TRD78432 + compartment barcode B3-12 (99.1% confidence). Inventory stored.", Timestamp = now.AddHours(-7) },
                    new BarcodeTraceEvent { Id = 4, Stage = "Gate Sticker", Device = "Gate Printer G-01", OperatorName = "Gate Security", GateBarcode = "GT-BC-2026-102", ProductName = "Oranges (Nagpur Mandarin)", Qty = 64, Details = "Sticker attached at inbound dock 02", Timestamp = now.AddHours(-3) },
                    new BarcodeTraceEvent { Id = 5, Stage = "Handheld Mapping", Device = "Handheld RFID/BC HH-01", OperatorName = "Mahesh Shinde", GateBarcode = "GT-BC-2026-102", PalletBarcode = "TRD78460", ProductName = "Oranges (Nagpur Mandarin)", Qty = 64, Details = "Mapped to pallet TRD78460 — awaiting forklift putaway camera scan", Timestamp = now.AddHours(-2).AddMinutes(-40) }
                });

                _invoices.AddRange(new[]
                {
                    new ErpInvoice
                    {
                        Id = 1, InvoiceNo = "INV-IN-2026-001", InvoiceType = "Inbound GRN", RefDocCode = "ASN2026122801",
                        PartyName = "Sahyadri Farms", PartyAddress = "Dindori Road, Nashik, MH, India",
                        Currency = "USD", Incoterms = "EXW", ContainerNo = "REFR-IN-01", SealNo = "GRN-SEAL-101",
                        PortOfLoading = "Nashik Farm Gate", PortOfDischarge = "Trident Cold Store C-01",
                        SubTotal = 1568, TaxAmount = 78.40, FreightAmount = 120, GrandTotal = 1766.40,
                        PaymentStatus = "Approved", InvoiceDate = now.AddHours(-6), DueDate = now.AddDays(30),
                        Lines = new List<ErpInvoiceLine>
                        {
                            new ErpInvoiceLine { GoodsCode = "G-APP-GALA", GoodsDesc = "Apples (Royal Gala) - Grade A", HsCode = "0808.10", BatchNo = "BATCH-2026-081", PalletBarcode = "TRD78432", Qty = 112, Unit = "Boxes", UnitPrice = 14 }
                        }
                    },
                    new ErpInvoice
                    {
                        Id = 2, InvoiceNo = "INV-EXP-2026-001", InvoiceType = "Outbound Export", RefDocCode = "DN2026122801",
                        PartyName = "EuroFresh Imports BV", PartyAddress = "Port Fruit Terminal, Rotterdam, NL",
                        Currency = "USD", Incoterms = "CIF", ContainerNo = "MSKU7748219", SealNo = "TRD-SEAL-88412",
                        PortOfLoading = "INNSA (JNPA Nhava Sheva)", PortOfDischarge = "NLRTM (Rotterdam)",
                        SubTotal = 1296, TaxAmount = 0, FreightAmount = 650, GrandTotal = 1946.00,
                        PaymentStatus = "Pending", InvoiceDate = now.AddHours(-2), DueDate = now.AddDays(45),
                        Lines = new List<ErpInvoiceLine>
                        {
                            new ErpInvoiceLine { GoodsCode = "FOOD-GRNPEAS-01", GoodsDesc = "Frozen Green Peas (IQF Export)", HsCode = "0710.21", BatchNo = "B-PEAS-301", PalletBarcode = "TRD78395", Qty = 48, Unit = "Bags", UnitPrice = 27 }
                        }
                    }
                });
            }
        }

        [HttpGet("gate-stickers")]
        public IActionResult GetGateStickers()
        {
            lock (_erpLock) { return Ok(_gateStickers.OrderByDescending(g => g.CreatedAt).ToList()); }
        }

        [HttpPost("gate-sticker")]
        public IActionResult CreateGateSticker([FromBody] GateStickerRequest req)
        {
            lock (_erpLock)
            {
                int id = ++_seq;
                var sticker = new GateBarcodeSticker
                {
                    Id = id,
                    GateBarcode = $"GT-BC-2026-{id}",
                    AsnCode = string.IsNullOrWhiteSpace(req.AsnCode) ? $"ASN{DateTime.UtcNow:yyyyMMdd}{id}" : req.AsnCode,
                    VehicleNo = string.IsNullOrWhiteSpace(req.VehicleNo) ? "MH15TR4821" : req.VehicleNo,
                    Supplier = req.Supplier,
                    GoodsCode = req.GoodsCode,
                    GoodsDesc = req.GoodsDesc,
                    BatchNo = req.BatchNo,
                    BoxQty = req.BoxQty,
                    ArrivalTempC = req.ArrivalTempC,
                    ExpiryDate = req.ExpiryDate ?? DateTime.UtcNow.AddDays(35),
                    Status = "Printed at Gate",
                    CreatedAt = DateTime.UtcNow
                };
                _gateStickers.Insert(0, sticker);
                _traceEvents.Insert(0, new BarcodeTraceEvent
                {
                    Id = ++_seq, Stage = "Gate Sticker", Device = "Gate Printer G-01",
                    OperatorName = "Gate Security", GateBarcode = sticker.GateBarcode,
                    ProductName = sticker.GoodsDesc, Qty = sticker.BoxQty,
                    Details = $"Gate barcode {sticker.GateBarcode} printed & affixed for vehicle {sticker.VehicleNo} ({sticker.AsnCode})",
                    Timestamp = DateTime.UtcNow
                });
                return Ok(sticker);
            }
        }

        [HttpPost("handheld-map")]
        public IActionResult MapGateToPallet([FromBody] HandheldMapRequest req)
        {
            lock (_erpLock)
            {
                var sticker = _gateStickers.FirstOrDefault(g => g.GateBarcode.Equals(req.GateBarcode, StringComparison.OrdinalIgnoreCase));
                if (sticker == null) return NotFound(new { message = $"Gate barcode '{req.GateBarcode}' not found." });

                var palletBc = string.IsNullOrWhiteSpace(req.PalletBarcode) ? $"TRD{78600 + (_seq % 399)}" : req.PalletBarcode.Trim().ToUpperInvariant();
                sticker.MappedPalletBarcode = palletBc;
                sticker.Status = "Mapped to Pallet";

                _traceEvents.Insert(0, new BarcodeTraceEvent
                {
                    Id = ++_seq, Stage = "Handheld Mapping", Device = "Handheld RFID/BC Reader",
                    OperatorName = req.OperatorName, GateBarcode = sticker.GateBarcode,
                    PalletBarcode = palletBc, ProductName = sticker.GoodsDesc, Qty = sticker.BoxQty,
                    Details = $"Handheld paired Gate Barcode {sticker.GateBarcode} → Pallet Barcode {palletBc} ({sticker.BatchNo}, {sticker.BoxQty} boxes)",
                    Timestamp = DateTime.UtcNow
                });
                return Ok(sticker);
            }
        }

        [HttpPost("forklift-putaway")]
        public IActionResult ForkliftCameraPutaway([FromBody] ForkliftPutawayRequest req)
        {
            lock (_erpLock)
            {
                var sticker = _gateStickers.FirstOrDefault(g =>
                    g.MappedPalletBarcode.Equals(req.PalletBarcode, StringComparison.OrdinalIgnoreCase));
                if (sticker == null)
                    return NotFound(new { message = $"Mapped pallet barcode '{req.PalletBarcode}' not found. Complete Handheld Mapping first." });

                var locCode = req.LocationBarcode.Trim().ToUpperInvariant();
                var bin = _store.Bins.FirstOrDefault(b => b.BinName.Equals(locCode, StringComparison.OrdinalIgnoreCase) || b.RfidEpc.Equals(locCode, StringComparison.OrdinalIgnoreCase));
                if (bin == null)
                    return NotFound(new { message = $"Location barcode '{req.LocationBarcode}' not found in warehouse master locations." });

                sticker.StoredLocationBarcode = bin.BinName;
                sticker.Status = "Stored";

                // Update Bin Master + Stock Inventory
                bin.EmptyLabel = false;
                bin.CurrentPalletId = sticker.MappedPalletBarcode;
                bin.CurrentGoods = sticker.GoodsDesc;
                bin.CurrentQty = sticker.BoxQty;

                var existing = _store.Stocks.FirstOrDefault(s => s.PalletId == sticker.MappedPalletBarcode);
                if (existing != null)
                {
                    existing.BinName = bin.BinName;
                    existing.RoomCode = bin.RoomCode;
                }
                else
                {
                    _store.Stocks.Insert(0, new WmsStock
                    {
                        Id = _store.NextId(),
                        PalletId = sticker.MappedPalletBarcode,
                        GoodsCode = sticker.GoodsCode,
                        GoodsDesc = sticker.GoodsDesc,
                        GoodsClass = "Fresh Fruit",
                        BatchNo = sticker.BatchNo,
                        BinName = bin.BinName,
                        RoomCode = bin.RoomCode,
                        ExpiryDate = sticker.ExpiryDate,
                        ReceivedDate = DateTime.UtcNow,
                        OnhandStock = sticker.BoxQty,
                        CanOrderStock = sticker.BoxQty,
                        SortedStock = sticker.BoxQty,
                        Supplier = sticker.Supplier,
                        RfidEpc = bin.RfidEpc
                    });
                }

                // Auto-create Inbound GRN Invoice if not already present for this ASN
                if (!_invoices.Any(i => i.RefDocCode == sticker.AsnCode && i.InvoiceType == "Inbound GRN"))
                {
                    int invId = ++_seq;
                    double sub = Math.Round(sticker.BoxQty * 14.0, 2);
                    double tax = Math.Round(sub * 0.05, 2);
                    _invoices.Insert(0, new ErpInvoice
                    {
                        Id = invId, InvoiceNo = $"INV-IN-2026-{invId}", InvoiceType = "Inbound GRN",
                        RefDocCode = sticker.AsnCode, PartyName = sticker.Supplier, PartyAddress = "Verified Farm Supplier, MH",
                        Currency = "USD", Incoterms = "EXW", ContainerNo = sticker.VehicleNo, SealNo = sticker.GateBarcode,
                        PortOfLoading = "Farm Gate", PortOfDischarge = $"Cold Room {bin.RoomCode} / {bin.BinName}",
                        SubTotal = sub, TaxAmount = tax, FreightAmount = 95, GrandTotal = Math.Round(sub + tax + 95, 2),
                        PaymentStatus = "Approved", InvoiceDate = DateTime.UtcNow, DueDate = DateTime.UtcNow.AddDays(30),
                        Lines = new List<ErpInvoiceLine>
                        {
                            new ErpInvoiceLine { GoodsCode = sticker.GoodsCode, GoodsDesc = sticker.GoodsDesc, HsCode = "0808.10", BatchNo = sticker.BatchNo, PalletBarcode = sticker.MappedPalletBarcode, Qty = sticker.BoxQty, Unit = "Boxes", UnitPrice = 14.0 }
                        }
                    });
                }

                _traceEvents.Insert(0, new BarcodeTraceEvent
                {
                    Id = ++_seq, Stage = "Forklift Camera Putaway", Device = $"Vision AI Cam {req.ForkliftId}",
                    OperatorName = req.OperatorName, GateBarcode = sticker.GateBarcode,
                    PalletBarcode = sticker.MappedPalletBarcode, LocationBarcode = bin.BinName,
                    ProductName = sticker.GoodsDesc, Qty = sticker.BoxQty,
                    Details = $"Forklift camera verified Pallet {sticker.MappedPalletBarcode} + Compartment Barcode {bin.BinName} ({bin.RoomCode}). Inventory committed & GRN Invoice generated.",
                    Timestamp = DateTime.UtcNow
                });

                return Ok(new { sticker, bin, message = $"Pallet {sticker.MappedPalletBarcode} stored in {bin.RoomCode} / {bin.BinName}" });
            }
        }

        [HttpGet("search-inventory")]
        public IActionResult SearchInventoryLocation([FromQuery] string? query = "")
        {
            var q = (query ?? "").Trim().ToLowerInvariant();
            var matches = _store.Stocks
                .Where(s => string.IsNullOrEmpty(q)
                    || s.GoodsDesc.ToLowerInvariant().Contains(q)
                    || s.GoodsCode.ToLowerInvariant().Contains(q)
                    || s.PalletId.ToLowerInvariant().Contains(q)
                    || s.BatchNo.ToLowerInvariant().Contains(q)
                    || s.BinName.ToLowerInvariant().Contains(q))
                .OrderBy(s => s.ExpiryDate)
                .Select((s, idx) => new
                {
                    fefoRank = idx + 1,
                    s.PalletId,
                    s.GoodsCode,
                    s.GoodsDesc,
                    s.BatchNo,
                    s.RoomCode,
                    s.BinName,
                    locationBarcode = s.BinName,
                    s.RfidEpc,
                    s.OnhandStock,
                    s.CanOrderStock,
                    s.ExpiryDate,
                    daysToExpiry = (int)Math.Ceiling((s.ExpiryDate - DateTime.UtcNow).TotalDays),
                    s.Supplier
                })
                .ToList();

            return Ok(matches);
        }

        [HttpGet("invoices")]
        public IActionResult GetInvoices()
        {
            lock (_erpLock) { return Ok(_invoices.OrderByDescending(i => i.InvoiceDate).ToList()); }
        }

        [HttpPost("invoices/outbound")]
        public IActionResult GenerateOutboundInvoice([FromBody] OutboundInvoiceRequest req)
        {
            lock (_erpLock)
            {
                var dn = _store.Dns.FirstOrDefault(d => d.DnCode.Equals(req.DnCode, StringComparison.OrdinalIgnoreCase));
                if (dn == null) return NotFound(new { message = $"DN '{req.DnCode}' not found." });

                var existing = _invoices.FirstOrDefault(i => i.RefDocCode == dn.DnCode && i.InvoiceType == "Outbound Export");
                if (existing != null) return Ok(existing);

                var goods = _store.Goods.FirstOrDefault(g => g.GoodsCode == dn.GoodsCode || g.GoodsDesc == dn.GoodsDesc);
                double unitPrice = goods?.GoodsPrice ?? 22.0;
                double sub = Math.Round(dn.OrderedQty * unitPrice, 2);
                int invId = ++_seq;

                var inv = new ErpInvoice
                {
                    Id = invId, InvoiceNo = $"INV-EXP-2026-{invId}", InvoiceType = "Outbound Export",
                    RefDocCode = dn.DnCode, PartyName = dn.Customer, PartyAddress = "Export Consignee / Port Terminal",
                    Currency = "USD", Incoterms = req.Incoterms, ContainerNo = req.ContainerNo, SealNo = req.SealNo,
                    PortOfLoading = "INNSA (JNPA Nhava Sheva)", PortOfDischarge = req.PortOfDischarge,
                    SubTotal = sub, TaxAmount = 0, FreightAmount = req.FreightAmount, GrandTotal = Math.Round(sub + req.FreightAmount, 2),
                    PaymentStatus = "Pending", InvoiceDate = DateTime.UtcNow, DueDate = DateTime.UtcNow.AddDays(45),
                    Lines = new List<ErpInvoiceLine>
                    {
                        new ErpInvoiceLine { GoodsCode = dn.GoodsCode, GoodsDesc = dn.GoodsDesc, HsCode = "0808.10", BatchNo = dn.AllocatedBatch, PalletBarcode = dn.AllocatedBin, Qty = dn.OrderedQty, Unit = "Boxes", UnitPrice = unitPrice }
                    }
                };
                _invoices.Insert(0, inv);

                _traceEvents.Insert(0, new BarcodeTraceEvent
                {
                    Id = ++_seq, Stage = "Export Invoice & Dispatch", Device = "Trident ERP",
                    OperatorName = "Export Documentation", PalletBarcode = dn.AllocatedBin,
                    LocationBarcode = req.ContainerNo, ProductName = dn.GoodsDesc, Qty = dn.OrderedQty,
                    Details = $"Commercial Export Invoice {inv.InvoiceNo} generated for {dn.DnCode} (Container {req.ContainerNo}, Seal {req.SealNo})",
                    Timestamp = DateTime.UtcNow
                });
                return Ok(inv);
            }
        }

        [HttpGet("barcode-trail")]
        public IActionResult GetBarcodeTrail()
        {
            lock (_erpLock) { return Ok(_traceEvents.OrderByDescending(e => e.Timestamp).ToList()); }
        }
    }
}
