using System;
using System.Collections.Generic;

namespace SlitsWebApi.Models
{
    public class GateBarcodeSticker
    {
        public int Id { get; set; }
        public string GateBarcode { get; set; } = string.Empty; // e.g., GT-BC-2026-0001
        public string AsnCode { get; set; } = string.Empty;
        public string VehicleNo { get; set; } = string.Empty;
        public string Supplier { get; set; } = string.Empty;
        public string GoodsCode { get; set; } = string.Empty;
        public string GoodsDesc { get; set; } = string.Empty;
        public string BatchNo { get; set; } = string.Empty;
        public int BoxQty { get; set; }
        public double ArrivalTempC { get; set; }
        public DateTime ExpiryDate { get; set; } = DateTime.UtcNow.AddDays(30);
        public string Status { get; set; } = "Printed at Gate"; // Printed at Gate, Mapped to Pallet, Stored
        public string MappedPalletBarcode { get; set; } = string.Empty;
        public string StoredLocationBarcode { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class BarcodeTraceEvent
    {
        public int Id { get; set; }
        public string Stage { get; set; } = string.Empty; // Gate Sticker, Handheld Mapping, Forklift Camera Pickup, Location Camera Scan, Outbound Pick, Dispatch
        public string Device { get; set; } = string.Empty; // Gate Printer, Handheld RFID/Barcode, Forklift Vision AI Cam FL-01
        public string OperatorName { get; set; } = string.Empty;
        public string GateBarcode { get; set; } = string.Empty;
        public string PalletBarcode { get; set; } = string.Empty;
        public string LocationBarcode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public int Qty { get; set; }
        public string Details { get; set; } = string.Empty;
        public bool Verified { get; set; } = true;
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }

    public class ErpInvoiceLine
    {
        public string GoodsCode { get; set; } = string.Empty;
        public string GoodsDesc { get; set; } = string.Empty;
        public string HsCode { get; set; } = "0808.10";
        public string BatchNo { get; set; } = string.Empty;
        public string PalletBarcode { get; set; } = string.Empty;
        public int Qty { get; set; }
        public string Unit { get; set; } = "Boxes";
        public double UnitPrice { get; set; }
        public double LineTotal => Math.Round(Qty * UnitPrice, 2);
    }

    public class ErpInvoice
    {
        public int Id { get; set; }
        public string InvoiceNo { get; set; } = string.Empty; // INV-IN-2026-001 or INV-EXP-2026-001
        public string InvoiceType { get; set; } = "Outbound Export"; // Inbound GRN, Outbound Export
        public string RefDocCode { get; set; } = string.Empty; // ASN code or DN code
        public string PartyName { get; set; } = string.Empty; // Supplier or Customer
        public string PartyAddress { get; set; } = string.Empty;
        public string Currency { get; set; } = "USD";
        public string Incoterms { get; set; } = "CIF";
        public string ContainerNo { get; set; } = string.Empty;
        public string SealNo { get; set; } = string.Empty;
        public string PortOfLoading { get; set; } = "INNSA (JNPA Nhava Sheva)";
        public string PortOfDischarge { get; set; } = "NLRTM (Rotterdam)";
        public double SubTotal { get; set; }
        public double TaxAmount { get; set; }
        public double FreightAmount { get; set; }
        public double GrandTotal { get; set; }
        public string PaymentStatus { get; set; } = "Pending"; // Pending, Approved, Paid
        public DateTime InvoiceDate { get; set; } = DateTime.UtcNow;
        public DateTime DueDate { get; set; } = DateTime.UtcNow.AddDays(30);
        public List<ErpInvoiceLine> Lines { get; set; } = new();
    }

    public class GateStickerRequest
    {
        public string AsnCode { get; set; } = string.Empty;
        public string VehicleNo { get; set; } = string.Empty;
        public string Supplier { get; set; } = string.Empty;
        public string GoodsCode { get; set; } = string.Empty;
        public string GoodsDesc { get; set; } = string.Empty;
        public string BatchNo { get; set; } = string.Empty;
        public int BoxQty { get; set; } = 56;
        public double ArrivalTempC { get; set; } = 2.6;
        public DateTime? ExpiryDate { get; set; }
    }

    public class HandheldMapRequest
    {
        public string GateBarcode { get; set; } = string.Empty;
        public string PalletBarcode { get; set; } = string.Empty;
        public string OperatorName { get; set; } = "Handheld Operator";
        public string RfidEpc { get; set; } = string.Empty;
    }

    public class ForkliftPutawayRequest
    {
        public string ForkliftId { get; set; } = "FL-01";
        public string OperatorName { get; set; } = "Ramesh Pawar";
        public string PalletBarcode { get; set; } = string.Empty;
        public string LocationBarcode { get; set; } = string.Empty; // Cold storage compartment barcode
    }

    public class OutboundInvoiceRequest
    {
        public string DnCode { get; set; } = string.Empty;
        public string ContainerNo { get; set; } = "MSKU7748219";
        public string SealNo { get; set; } = "TRD-SEAL-88412";
        public string Incoterms { get; set; } = "CIF";
        public string PortOfDischarge { get; set; } = "NLRTM (Rotterdam)";
        public double FreightAmount { get; set; } = 650;
    }
}
