using System;
using System.Collections.Generic;

namespace SlitsWebApi.Models
{
    // ===========================
    // 1. COLD CHAIN & IOT MODELS
    // ===========================
    public class ColdRoom
    {
        public int Id { get; set; }
        public string RoomCode { get; set; } = string.Empty; // C-01, C-02, C-03, C-04
        public string Name { get; set; } = string.Empty;
        public string ZoneType { get; set; } = string.Empty; // Chilled, Precool, Deep Freeze, Humidity Controlled
        public double MinTempC { get; set; }
        public double MaxTempC { get; set; }
        public double CurrentTempC { get; set; }
        public double TargetHumidityPct { get; set; }
        public double CurrentHumidityPct { get; set; }
        public int CapacityPallets { get; set; }
        public int OccupiedPallets { get; set; }
        public string Status { get; set; } = "Nominal"; // Nominal, Warning, Critical
        public string StoredProducts { get; set; } = string.Empty;
        public DateTime LastReadingAt { get; set; } = DateTime.UtcNow;
    }

    public class TemperatureReading
    {
        public int Id { get; set; }
        public string RoomCode { get; set; } = string.Empty;
        public string SensorId { get; set; } = string.Empty;
        public double TemperatureC { get; set; }
        public double HumidityPct { get; set; }
        public bool IsExcursion { get; set; }
        public DateTime RecordedAt { get; set; } = DateTime.UtcNow;
    }

    public class ColdChainAlert
    {
        public int Id { get; set; }
        public string AlertCode { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty; // Temperature, QC Hold, FEFO Expiry, Vision AI, Gate, Replenishment
        public string Severity { get; set; } = "Warning"; // Info, Warning, Critical
        public string Source { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public bool IsResolved { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? ResolvedAt { get; set; }
    }

    // ====================================
    // 2. PROCESSING & PACKHOUSE MODELS
    // ====================================
    public class IntakeBatch
    {
        public int Id { get; set; }
        public string BatchCode { get; set; } = string.Empty;
        public string GrowerName { get; set; } = string.Empty;
        public string FarmOrigin { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public string Variety { get; set; } = string.Empty;
        public double GrossWeightKg { get; set; }
        public double NetWeightKg { get; set; }
        public int CrateCount { get; set; }
        public double ArrivalTempC { get; set; }
        public string VehicleNo { get; set; } = string.Empty;
        public string Stage { get; set; } = "Intake"; // Intake, Grading, Packing, Palletized, Released
        public string GradeAssigned { get; set; } = "Pending"; // Grade A (Export), Grade B (Domestic), Processing, Reject
        public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
    }

    public class PackingLine
    {
        public int Id { get; set; }
        public string LineCode { get; set; } = string.Empty; // LINE-01, LINE-02, ...
        public string LineName { get; set; } = string.Empty;
        public string ActiveProduct { get; set; } = string.Empty;
        public string ActiveBatch { get; set; } = string.Empty;
        public double ThroughputMtHr { get; set; }
        public double TargetMtHr { get; set; }
        public int PalletsPackedToday { get; set; }
        public int BoxesPackedToday { get; set; }
        public double YieldPct { get; set; }
        public string Status { get; set; } = "Running"; // Running, Idle, Changeover, Maintenance
    }

    public class PackingOrder
    {
        public int Id { get; set; }
        public string OrderCode { get; set; } = string.Empty;
        public string BatchCode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public string PackFormat { get; set; } = string.Empty; // e.g. "10kg Carton", "5kg Punnet"
        public string LineCode { get; set; } = string.Empty;
        public int TargetBoxes { get; set; }
        public int PackedBoxes { get; set; }
        public string TargetColdRoom { get; set; } = "C-01";
        public string Status { get; set; } = "In Progress"; // Planned, In Progress, Completed
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    // ====================================
    // 3. QUALITY & LABORATORY MODELS
    // ====================================
    public class QcInspection
    {
        public int Id { get; set; }
        public string InspectionCode { get; set; } = string.Empty;
        public string BatchCode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public string Stage { get; set; } = "Inbound"; // Inbound, In-Process, Pre-Dispatch
        public string Inspector { get; set; } = string.Empty;
        public double BrixLevel { get; set; }
        public double FirmnessKg { get; set; }
        public double DefectPct { get; set; }
        public double CoreTempC { get; set; }
        public string VisualGrade { get; set; } = "A";
        public string Decision { get; set; } = "Approved"; // Approved, Hold, Rejected
        public string Remarks { get; set; } = string.Empty;
        public DateTime InspectedAt { get; set; } = DateTime.UtcNow;
    }

    public class LabTestReport
    {
        public int Id { get; set; }
        public string SampleId { get; set; } = string.Empty;
        public string BatchCode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public string TestType { get; set; } = string.Empty; // Pesticide Residue, Microbial, Heavy Metals, Moisture, Brix/Acid Ratio
        public string MeasuredValue { get; set; } = string.Empty;
        public string LimitSpec { get; set; } = string.Empty;
        public string Result { get; set; } = "Pass"; // Pass, Fail, Pending
        public string ComplianceStandard { get; set; } = "FSSAI / GlobalGAP";
        public string TestedBy { get; set; } = string.Empty;
        public DateTime TestedAt { get; set; } = DateTime.UtcNow;
    }

    public class ComplianceDocument
    {
        public int Id { get; set; }
        public string DocNumber { get; set; } = string.Empty;
        public string DocType { get; set; } = string.Empty; // Phytosanitary, GlobalGAP, HACCP, Cold-Chain Cert, Residue Clearance
        public string BatchCode { get; set; } = string.Empty;
        public string IssuedBy { get; set; } = string.Empty;
        public DateTime ValidUntil { get; set; }
        public string Status { get; set; } = "Valid"; // Valid, Expiring Soon, Expired
    }

    // ===========================================
    // 4. WAREHOUSE FORKLIFT VISION AI MODELS
    // ===========================================
    public class ForkliftTask
    {
        public int Id { get; set; }
        public string TaskCode { get; set; } = string.Empty;
        public string ForkliftId { get; set; } = string.Empty; // FL-01, FL-02, FL-03
        public string OperatorName { get; set; } = string.Empty;
        public string PalletId { get; set; } = string.Empty; // e.g. TRD78432
        public string ProductName { get; set; } = string.Empty;
        public int BoxQty { get; set; }
        public string FromLocation { get; set; } = string.Empty; // Cold Room A1
        public string ToLocation { get; set; } = string.Empty;   // Staging B3 / B3-12
        public int CurrentStep { get; set; } = 1; // 1=Task Assigned, 2=Pallet ID, 3=Pickup Verified, 4=Putaway/Staging Verified, 5=Inventory Updated
        public string StepLabel { get; set; } = "Task Assigned";
        public double AiConfidencePct { get; set; } = 98.4;
        public string DetectionMethod { get; set; } = "Edge AI + Barcode/Visual ID";
        public string Status { get; set; } = "In Progress"; // Assigned, In Progress, Completed
        public DateTime AssignedAt { get; set; } = DateTime.UtcNow;
        public DateTime? CompletedAt { get; set; }
    }

    public class VisionDetectionEvent
    {
        public int Id { get; set; }
        public string CameraId { get; set; } = string.Empty;
        public string ForkliftId { get; set; } = string.Empty;
        public string PalletId { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public int BoxCount { get; set; }
        public string DetectedLocation { get; set; } = string.Empty;
        public string EventType { get; set; } = string.Empty; // Pallet ID, Pickup Verify, Putaway Verify, Staging Verify
        public double ConfidencePct { get; set; }
        public bool DepthVerified { get; set; } = true;
        public bool BarcodeMatched { get; set; } = true;
        public DateTime CapturedAt { get; set; } = DateTime.UtcNow;
    }

    public class ForkliftEquipment
    {
        public int Id { get; set; }
        public string ForkliftId { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = "Cold-Chain Reach Truck";
        public string CameraStatus { get; set; } = "Online";
        public string EdgeAiStatus { get; set; } = "Active";
        public int BatteryPct { get; set; }
        public string AssignedZone { get; set; } = string.Empty;
        public string OperatorName { get; set; } = string.Empty;
        public int MovesToday { get; set; }
        public string Status { get; set; } = "Active"; // Active, Idle, Charging
    }

    // ====================================================
    // 5. GREATERWMS PORTED MODELS (FROM PYTHON wms/wms)
    // ====================================================
    public class WmsAsn
    {
        public int Id { get; set; }
        public string AsnCode { get; set; } = string.Empty;
        public int AsnStatus { get; set; } = 1; // 1=Created, 2=Pre-Load/Arrived, 3=Pre-Sort/Unloaded, 4=Sorted/Received, 5=Completed
        public string StatusLabel { get; set; } = "Created";
        public string Supplier { get; set; } = string.Empty;
        public string GoodsCode { get; set; } = string.Empty;
        public string GoodsDesc { get; set; } = string.Empty;
        public int ExpectedQty { get; set; }
        public int ReceivedQty { get; set; }
        public double TotalWeight { get; set; }
        public double TotalVolume { get; set; }
        public double TotalCost { get; set; }
        public double ArrivalTempC { get; set; }
        public string TargetBin { get; set; } = string.Empty;
        public string BatchNo { get; set; } = string.Empty;
        public DateTime ExpiryDate { get; set; } = DateTime.UtcNow.AddDays(30);
        public string BarCode { get; set; } = string.Empty;
        public string Creater { get; set; } = "Super Admin";
        public DateTime CreateTime { get; set; } = DateTime.UtcNow;
        public DateTime UpdateTime { get; set; } = DateTime.UtcNow;
    }

    public class WmsDn
    {
        public int Id { get; set; }
        public string DnCode { get; set; } = string.Empty;
        public int DnStatus { get; set; } = 1; // 1=Created, 2=Confirmed, 3=Released/Picking List, 4=Picked, 5=Dispatched, 6=POD Complete
        public string StatusLabel { get; set; } = "Order Created";
        public string Customer { get; set; } = string.Empty;
        public string GoodsCode { get; set; } = string.Empty;
        public string GoodsDesc { get; set; } = string.Empty;
        public int OrderedQty { get; set; }
        public int PickedQty { get; set; }
        public double TotalWeight { get; set; }
        public double TotalCost { get; set; }
        public string AllocatedBatch { get; set; } = string.Empty;
        public string AllocatedBin { get; set; } = string.Empty;
        public DateTime? AllocatedExpiry { get; set; }
        public string AllocationMethod { get; set; } = "FEFO";
        public string DriverName { get; set; } = string.Empty;
        public string VehicleNo { get; set; } = string.Empty;
        public bool BackOrderLabel { get; set; }
        public string Creater { get; set; } = "Super Admin";
        public DateTime CreateTime { get; set; } = DateTime.UtcNow;
        public DateTime UpdateTime { get; set; } = DateTime.UtcNow;
    }

    public class WmsStock
    {
        public int Id { get; set; }
        public string PalletId { get; set; } = string.Empty;
        public string GoodsCode { get; set; } = string.Empty;
        public string GoodsDesc { get; set; } = string.Empty;
        public string GoodsClass { get; set; } = string.Empty;
        public string BatchNo { get; set; } = string.Empty;
        public string BinName { get; set; } = string.Empty;
        public string RoomCode { get; set; } = string.Empty;
        public DateTime ExpiryDate { get; set; } = DateTime.UtcNow.AddDays(30);
        public DateTime ReceivedDate { get; set; } = DateTime.UtcNow;
        public int OnhandStock { get; set; }
        public int CanOrderStock { get; set; }
        public int OrderedStock { get; set; }
        public int PickStock { get; set; }
        public int PickedStock { get; set; }
        public int AsnStock { get; set; }
        public int DnStock { get; set; }
        public int PreLoadStock { get; set; }
        public int PreSortStock { get; set; }
        public int SortedStock { get; set; }
        public int InspectStock { get; set; }
        public int HoldStock { get; set; }
        public int DamageStock { get; set; }
        public string Supplier { get; set; } = string.Empty;
        public string RfidEpc { get; set; } = string.Empty;
    }

    public class WmsGoods
    {
        public int Id { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string GoodsCode { get; set; } = string.Empty;
        public string GoodsDesc { get; set; } = string.Empty;
        public string GoodsSupplier { get; set; } = string.Empty;
        public string GoodsUnit { get; set; } = "Box";
        public string GoodsClass { get; set; } = "Fresh Fruit";
        public string GoodsBrand { get; set; } = "Trident Fruits";
        public string GoodsOrigin { get; set; } = "Maharashtra, India";
        public string GoodsSpecs { get; set; } = "10 kg Export Carton";
        public string StorageTempBand { get; set; } = "2-5°C";
        public int ShelfLifeDays { get; set; } = 45;
        public double GoodsWeight { get; set; } = 10.0;
        public double GoodsCost { get; set; } = 18.5;
        public double GoodsPrice { get; set; } = 28.0;
        public string BarCode { get; set; } = string.Empty;
    }

    public class WmsBin
    {
        public int Id { get; set; }
        public string BinName { get; set; } = string.Empty;
        public string RoomCode { get; set; } = string.Empty; // C-01, C-02, C-03, C-04, STG
        public string BinSize { get; set; } = "Standard Pallet (120x100cm)";
        public string BinProperty { get; set; } = "Chilled 2-5°C"; // Chilled, Precool, Deep Freeze, Staging, Inspection
        public bool EmptyLabel { get; set; } = true;
        public string CurrentPalletId { get; set; } = string.Empty;
        public string CurrentGoods { get; set; } = string.Empty;
        public int CurrentQty { get; set; }
        public string RfidEpc { get; set; } = string.Empty;
    }

    public class WmsCycleCount
    {
        public int Id { get; set; }
        public string CountCode { get; set; } = string.Empty;
        public string RoomCode { get; set; } = string.Empty;
        public string BinName { get; set; } = string.Empty;
        public string GoodsCode { get; set; } = string.Empty;
        public string GoodsDesc { get; set; } = string.Empty;
        public int SystemQty { get; set; }
        public int PhysicalQty { get; set; }
        public int Variance { get; set; }
        public string CounterName { get; set; } = string.Empty;
        public string Status { get; set; } = "Pending"; // Pending, Reconciled
        public DateTime CountDate { get; set; } = DateTime.UtcNow;
    }

    public class WmsReturn
    {
        public int Id { get; set; }
        public string ReturnCode { get; set; } = string.Empty;
        public string OriginalDnCode { get; set; } = string.Empty;
        public string Customer { get; set; } = string.Empty;
        public string GoodsCode { get; set; } = string.Empty;
        public string GoodsDesc { get; set; } = string.Empty;
        public int TotalQty { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string Status { get; set; } = "Pending Inspection"; // Pending Inspection, Restocked, Damaged/Disposed
        public DateTime CreateTime { get; set; } = DateTime.UtcNow;
    }

    public class WmsSupplier
    {
        public int Id { get; set; }
        public string SupplierName { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string Contact { get; set; } = string.Empty;
        public string Manager { get; set; } = string.Empty;
        public string Certification { get; set; } = "GlobalGAP";
        public int Level { get; set; } = 1;
    }

    public class WmsCustomer
    {
        public int Id { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public string City { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string Contact { get; set; } = string.Empty;
        public string Manager { get; set; } = string.Empty;
        public string MarketType { get; set; } = "Export"; // Export, Retail, Wholesale
        public int Level { get; set; } = 1;
    }

    public class WmsDriver
    {
        public int Id { get; set; }
        public string DriverName { get; set; } = string.Empty;
        public string LicensePlate { get; set; } = string.Empty;
        public string Contact { get; set; } = string.Empty;
        public string VehicleType { get; set; } = "Reefer Truck 20ft";
        public string Status { get; set; } = "Available"; // Available, In Transit, At Dock
    }

    public class WmsStaff
    {
        public int Id { get; set; }
        public string StaffName { get; set; } = string.Empty;
        public string StaffType { get; set; } = string.Empty; // Supervisor, Forklift Operator, QC Inspector, Lab Analyst, Gate Security
        public string Shift { get; set; } = "Morning";
        public string CheckCode { get; set; } = "8888";
        public bool IsActive { get; set; } = true;
    }

    public class WmsCapital
    {
        public int Id { get; set; }
        public string CapitalName { get; set; } = string.Empty;
        public string Category { get; set; } = "Material Handling";
        public int CapitalQty { get; set; }
        public double CapitalCost { get; set; }
    }
}
