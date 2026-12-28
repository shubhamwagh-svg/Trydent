using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using SlitsWebApi.Models;

namespace SlitsWebApi.Services
{
    /// <summary>
    /// Thread-safe data store for Trident One Unified Operations Platform and ported GreaterWMS modules.
    /// Seeded with realistic agro-logistics, cold-chain, packhouse, QC/Lab, Vision AI forklift,
    /// and GreaterWMS (ASN, DN, Stock, Goods, Bins, CycleCount, Returns, Master Data) records.
    /// </summary>
    public class TridentDataStore
    {
        private readonly object _lock = new();
        private int _nextId = 1000;

        public List<ColdRoom> ColdRooms { get; } = new();
        public List<TemperatureReading> TempReadings { get; } = new();
        public List<ColdChainAlert> Alerts { get; } = new();

        public List<IntakeBatch> IntakeBatches { get; } = new();
        public List<PackingLine> PackingLines { get; } = new();
        public List<PackingOrder> PackingOrders { get; } = new();

        public List<QcInspection> QcInspections { get; } = new();
        public List<LabTestReport> LabTests { get; } = new();
        public List<ComplianceDocument> ComplianceDocs { get; } = new();

        public List<ForkliftTask> ForkliftTasks { get; } = new();
        public List<VisionDetectionEvent> VisionEvents { get; } = new();
        public List<ForkliftEquipment> Forklifts { get; } = new();

        public List<WmsAsn> Asns { get; } = new();
        public List<WmsDn> Dns { get; } = new();
        public List<WmsStock> Stocks { get; } = new();
        public List<WmsGoods> Goods { get; } = new();
        public List<WmsBin> Bins { get; } = new();
        public List<WmsCycleCount> CycleCounts { get; } = new();
        public List<WmsReturn> Returns { get; } = new();
        public List<WmsSupplier> Suppliers { get; } = new();
        public List<WmsCustomer> Customers { get; } = new();
        public List<WmsDriver> Drivers { get; } = new();
        public List<WmsStaff> Staff { get; } = new();
        public List<WmsCapital> Capitals { get; } = new();

        public TridentDataStore()
        {
            Seed();
        }

        public int NextId()
        {
            lock (_lock)
            {
                return ++_nextId;
            }
        }

        public IActionResult LockExec(Func<IActionResult> action)
        {
            lock (_lock)
            {
                return action();
            }
        }

        private void Seed()
        {
            var now = DateTime.UtcNow;

            // --- Cold Rooms ---
            ColdRooms.AddRange(new[]
            {
                new ColdRoom { Id = 1, RoomCode = "C-01", Name = "Cold Room C-01", ZoneType = "Chilled Produce", MinTempC = 2.0, MaxTempC = 5.0, CurrentTempC = 2.4, TargetHumidityPct = 85, CurrentHumidityPct = 86, CapacityPallets = 420, OccupiedPallets = 348, Status = "Nominal", StoredProducts = "Apples, Oranges, Citrus", LastReadingAt = now.AddMinutes(-2) },
                new ColdRoom { Id = 2, RoomCode = "C-02", Name = "Cold Room C-02", ZoneType = "Pre-Cool / Export", MinTempC = 0.0, MaxTempC = 2.0, CurrentTempC = 1.2, TargetHumidityPct = 90, CurrentHumidityPct = 89, CapacityPallets = 360, OccupiedPallets = 292, Status = "Nominal", StoredProducts = "Grapes, Pomegranates, Berries", LastReadingAt = now.AddMinutes(-1) },
                new ColdRoom { Id = 3, RoomCode = "C-03", Name = "Cold Room C-03", ZoneType = "Deep Freeze", MinTempC = -22.0, MaxTempC = -18.0, CurrentTempC = -18.4, TargetHumidityPct = 80, CurrentHumidityPct = 79, CapacityPallets = 280, OccupiedPallets = 210, Status = "Nominal", StoredProducts = "Frozen Green Peas (IQF), Mango Pulp", LastReadingAt = now.AddMinutes(-3) },
                new ColdRoom { Id = 4, RoomCode = "C-04", Name = "Chamber C-04", ZoneType = "Controlled Ambient", MinTempC = 12.0, MaxTempC = 16.0, CurrentTempC = 16.8, TargetHumidityPct = 65, CurrentHumidityPct = 68, CapacityPallets = 240, OccupiedPallets = 164, Status = "Warning", StoredProducts = "Bananas, Mixed Dry Fruits, Spices, Millets", LastReadingAt = now.AddMinutes(-1) }
            });

            // 24-hour temperature history (hourly)
            int tid = 1;
            var rnd = new Random(42);
            foreach (var room in ColdRooms)
            {
                double baseTemp = (room.MinTempC + room.MaxTempC) / 2.0;
                for (int h = 11; h >= 0; h--)
                {
                    double delta = (rnd.NextDouble() - 0.45) * 1.6;
                    double t = Math.Round(baseTemp + delta, 1);
                    if (room.RoomCode == "C-04" && h <= 1) t = 16.8;
                    if (room.RoomCode == "C-01" && h == 0) t = 2.4;
                    bool excursion = t > room.MaxTempC || t < room.MinTempC;
                    TempReadings.Add(new TemperatureReading
                    {
                        Id = tid++,
                        RoomCode = room.RoomCode,
                        SensorId = $"IOT-{room.RoomCode}-01",
                        TemperatureC = t,
                        HumidityPct = Math.Round(room.TargetHumidityPct + (rnd.NextDouble() - 0.5) * 6, 1),
                        IsExcursion = excursion,
                        RecordedAt = now.AddHours(-h * 2)
                    });
                }
            }

            // --- Alerts ---
            Alerts.AddRange(new[]
            {
                new ColdChainAlert { Id = 1, AlertCode = "ALT-901", Category = "Temperature", Severity = "Critical", Source = "Chamber C-04 (IOT-C04-01)", Message = "Cold room temperature deviation: 16.8°C exceeds upper threshold of 16.0°C", IsResolved = false, CreatedAt = now.AddMinutes(-4) },
                new ColdChainAlert { Id = 2, AlertCode = "ALT-902", Category = "QC Hold", Severity = "Critical", Source = "Batch BATCH-2026-084", Message = "QC Hold – Pesticide residue screening requires secondary lab confirmation", IsResolved = false, CreatedAt = now.AddMinutes(-18) },
                new ColdChainAlert { Id = 3, AlertCode = "ALT-903", Category = "FEFO Expiry", Severity = "Warning", Source = "Pallet TRD78310 / Bin C02-R1-B3", Message = "Thompson Seedless Grapes batch expires in 5 days – prioritize dispatch", IsResolved = false, CreatedAt = now.AddMinutes(-42) },
                new ColdChainAlert { Id = 4, AlertCode = "ALT-904", Category = "Vision AI", Severity = "Info", Source = "Forklift FL-02 / Staging B3", Message = "Pallet TRD78432 verified at Staging B3-12 (56 boxes, 99.1% confidence)", IsResolved = true, CreatedAt = now.AddHours(-1), ResolvedAt = now.AddMinutes(-55) },
                new ColdChainAlert { Id = 5, AlertCode = "ALT-905", Category = "Gate", Severity = "Warning", Source = "Dock 02 / MH12AB1234", Message = "Reefer arrival waiting for weighbridge clearance – 28 min turnaround", IsResolved = false, CreatedAt = now.AddHours(-2) }
            });

            // --- Processing & Packhouse ---
            IntakeBatches.AddRange(new[]
            {
                new IntakeBatch { Id = 1, BatchCode = "BATCH-2026-081", GrowerName = "Sahyadri Farms", FarmOrigin = "Nashik, MH", ProductName = "Apples", Variety = "Royal Gala", GrossWeightKg = 14800, NetWeightKg = 13650, CrateCount = 680, ArrivalTempC = 6.2, VehicleNo = "MH15TR4821", Stage = "Palletized", GradeAssigned = "Grade A (Export)", ReceivedAt = now.AddHours(-8) },
                new IntakeBatch { Id = 2, BatchCode = "BATCH-2026-082", GrowerName = "Deccan Orchards", FarmOrigin = "Pune, MH", ProductName = "Oranges", Variety = "Nagpur Mandarin", GrossWeightKg = 11200, NetWeightKg = 10400, CrateCount = 520, ArrivalTempC = 7.4, VehicleNo = "MH12AB1234", Stage = "Packing", GradeAssigned = "Grade A (Export)", ReceivedAt = now.AddHours(-5) },
                new IntakeBatch { Id = 3, BatchCode = "BATCH-2026-083", GrowerName = "GreenValley Growers", FarmOrigin = "Sangli, MH", ProductName = "Grapes", Variety = "Thompson Seedless", GrossWeightKg = 8900, NetWeightKg = 8240, CrateCount = 412, ArrivalTempC = 4.1, VehicleNo = "MH10GH7782", Stage = "Grading", GradeAssigned = "Grade A (Export)", ReceivedAt = now.AddHours(-3) },
                new IntakeBatch { Id = 4, BatchCode = "BATCH-2026-084", GrowerName = "Kaveri Agro Produce", FarmOrigin = "Solapur, MH", ProductName = "Pomegranates", Variety = "Bhagwa", GrossWeightKg = 9600, NetWeightKg = 8950, CrateCount = 448, ArrivalTempC = 8.9, VehicleNo = "MH13KL9012", Stage = "Intake", GradeAssigned = "Pending", ReceivedAt = now.AddHours(-1) },
                new IntakeBatch { Id = 5, BatchCode = "BATCH-2026-085", GrowerName = "Ratnagiri Estates", FarmOrigin = "Ratnagiri, MH", ProductName = "Mangoes", Variety = "Alphonso", GrossWeightKg = 6400, NetWeightKg = 5900, CrateCount = 295, ArrivalTempC = 11.2, VehicleNo = "MH08MN3310", Stage = "Released", GradeAssigned = "Grade A (Export)", ReceivedAt = now.AddDays(-1) }
            });

            PackingLines.AddRange(new[]
            {
                new PackingLine { Id = 1, LineCode = "LINE-01", LineName = "Optical Grading & Apple Pack Line", ActiveProduct = "Apples (Royal Gala)", ActiveBatch = "BATCH-2026-081", ThroughputMtHr = 34.5, TargetMtHr = 36.0, PalletsPackedToday = 28, BoxesPackedToday = 1568, YieldPct = 96.4, Status = "Running" },
                new PackingLine { Id = 2, LineCode = "LINE-02", LineName = "Citrus Automated Sizing Line", ActiveProduct = "Oranges (Mandarin)", ActiveBatch = "BATCH-2026-082", ThroughputMtHr = 41.2, TargetMtHr = 40.0, PalletsPackedToday = 32, BoxesPackedToday = 1792, YieldPct = 97.1, Status = "Running" },
                new PackingLine { Id = 3, LineCode = "LINE-03", LineName = "Table Grape Punnet Line", ActiveProduct = "Grapes (Seedless)", ActiveBatch = "BATCH-2026-083", ThroughputMtHr = 26.8, TargetMtHr = 30.0, PalletsPackedToday = 19, BoxesPackedToday = 1140, YieldPct = 94.8, Status = "Running" },
                new PackingLine { Id = 4, LineCode = "LINE-04", LineName = "Export Pomegranate & Mango Line", ActiveProduct = "Pomegranates (Bhagwa)", ActiveBatch = "BATCH-2026-084", ThroughputMtHr = 21.5, TargetMtHr = 28.0, PalletsPackedToday = 14, BoxesPackedToday = 784, YieldPct = 92.5, Status = "Changeover" }
            });

            PackingOrders.AddRange(new[]
            {
                new PackingOrder { Id = 1, OrderCode = "PKO-401", BatchCode = "BATCH-2026-081", ProductName = "Apples (Royal Gala)", PackFormat = "10 kg Export Carton", LineCode = "LINE-01", TargetBoxes = 1680, PackedBoxes = 1568, TargetColdRoom = "C-01", Status = "In Progress", CreatedAt = now.AddHours(-6) },
                new PackingOrder { Id = 2, OrderCode = "PKO-402", BatchCode = "BATCH-2026-082", ProductName = "Oranges (Mandarin)", PackFormat = "10 kg Ventilated Box", LineCode = "LINE-02", TargetBoxes = 1800, PackedBoxes = 1792, TargetColdRoom = "C-01", Status = "In Progress", CreatedAt = now.AddHours(-4) },
                new PackingOrder { Id = 3, OrderCode = "PKO-403", BatchCode = "BATCH-2026-083", ProductName = "Grapes (Seedless)", PackFormat = "4.5 kg Clamshell Carton", LineCode = "LINE-03", TargetBoxes = 1200, PackedBoxes = 1140, TargetColdRoom = "C-02", Status = "In Progress", CreatedAt = now.AddHours(-2) },
                new PackingOrder { Id = 4, OrderCode = "PKO-404", BatchCode = "BATCH-2026-085", ProductName = "Mangoes (Alphonso)", PackFormat = "3 kg Export Dozen Box", LineCode = "LINE-04", TargetBoxes = 960, PackedBoxes = 960, TargetColdRoom = "C-04", Status = "Completed", CreatedAt = now.AddDays(-1) }
            });

            // --- Quality & Laboratory ---
            QcInspections.AddRange(new[]
            {
                new QcInspection { Id = 1, InspectionCode = "QC-501", BatchCode = "BATCH-2026-081", ProductName = "Apples (Royal Gala)", Stage = "Pre-Dispatch", Inspector = "Dr. Anjali Deshmukh", BrixLevel = 13.8, FirmnessKg = 7.4, DefectPct = 1.2, CoreTempC = 2.5, VisualGrade = "A", Decision = "Approved", Remarks = "Export EU compliance met", InspectedAt = now.AddHours(-2) },
                new QcInspection { Id = 2, InspectionCode = "QC-502", BatchCode = "BATCH-2026-082", ProductName = "Oranges (Mandarin)", Stage = "In-Process", Inspector = "Rohan Kulkarni", BrixLevel = 11.4, FirmnessKg = 6.2, DefectPct = 1.8, CoreTempC = 3.8, VisualGrade = "A", Decision = "Approved", Remarks = "Color uniformity excellent", InspectedAt = now.AddHours(-3) },
                new QcInspection { Id = 3, InspectionCode = "QC-503", BatchCode = "BATCH-2026-083", ProductName = "Grapes (Seedless)", Stage = "Inbound", Inspector = "Dr. Anjali Deshmukh", BrixLevel = 17.6, FirmnessKg = 5.1, DefectPct = 2.1, CoreTempC = 1.9, VisualGrade = "A", Decision = "Approved", Remarks = "Low shatter rate, stems fresh", InspectedAt = now.AddHours(-4) },
                new QcInspection { Id = 4, InspectionCode = "QC-504", BatchCode = "BATCH-2026-084", ProductName = "Pomegranates (Bhagwa)", Stage = "Inbound", Inspector = "Sneha Joshi", BrixLevel = 15.2, FirmnessKg = 8.0, DefectPct = 4.6, CoreTempC = 8.5, VisualGrade = "B", Decision = "Hold", Remarks = "Awaiting secondary pesticide MRL lab test", InspectedAt = now.AddMinutes(-35) },
                new QcInspection { Id = 5, InspectionCode = "QC-505", BatchCode = "BATCH-2026-085", ProductName = "Mangoes (Alphonso)", Stage = "Pre-Dispatch", Inspector = "Rohan Kulkarni", BrixLevel = 19.4, FirmnessKg = 4.8, DefectPct = 0.9, CoreTempC = 12.1, VisualGrade = "A+", Decision = "Approved", Remarks = "Ready for air/reefer export", InspectedAt = now.AddHours(-12) }
            });

            LabTests.AddRange(new[]
            {
                new LabTestReport { Id = 1, SampleId = "LAB-2026-101", BatchCode = "BATCH-2026-081", ProductName = "Apples (Royal Gala)", TestType = "Pesticide Residue (MRL)", MeasuredValue = "0.004 mg/kg", LimitSpec = "< 0.01 mg/kg", Result = "Pass", ComplianceStandard = "EU MRL / GlobalGAP", TestedBy = "Dr. Meera Nair", TestedAt = now.AddHours(-5) },
                new LabTestReport { Id = 2, SampleId = "LAB-2026-102", BatchCode = "BATCH-2026-082", ProductName = "Oranges (Mandarin)", TestType = "Brix / Acid Ratio", MeasuredValue = "11.4 : 0.8", LimitSpec = "> 10.0 : 1", Result = "Pass", ComplianceStandard = "APEDA Export Std", TestedBy = "Vikram Patil", TestedAt = now.AddHours(-4) },
                new LabTestReport { Id = 3, SampleId = "LAB-2026-103", BatchCode = "BATCH-2026-083", ProductName = "Grapes (Seedless)", TestType = "Microbial (E. coli / Salmonella)", MeasuredValue = "Not Detected", LimitSpec = "Absent in 25g", Result = "Pass", ComplianceStandard = "FSSAI / BRCGS", TestedBy = "Dr. Meera Nair", TestedAt = now.AddHours(-3) },
                new LabTestReport { Id = 4, SampleId = "LAB-2026-104", BatchCode = "BATCH-2026-084", ProductName = "Pomegranates (Bhagwa)", TestType = "Pesticide Residue (MRL)", MeasuredValue = "0.014 mg/kg", LimitSpec = "< 0.01 mg/kg", Result = "Fail", ComplianceStandard = "EU MRL / GlobalGAP", TestedBy = "Vikram Patil", TestedAt = now.AddMinutes(-25) },
                new LabTestReport { Id = 5, SampleId = "LAB-2026-105", BatchCode = "BATCH-2026-085", ProductName = "Mangoes (Alphonso)", TestType = "Hot Water Treatment Verification", MeasuredValue = "48°C / 60 min", LimitSpec = "48°C ± 0.5°C", Result = "Pass", ComplianceStandard = "USDA / APEDA", TestedBy = "Dr. Meera Nair", TestedAt = now.AddHours(-10) }
            });

            ComplianceDocs.AddRange(new[]
            {
                new ComplianceDocument { Id = 1, DocNumber = "PHYTO-2026-881", DocType = "Phytosanitary Certificate", BatchCode = "BATCH-2026-081", IssuedBy = "NPQS India", ValidUntil = now.AddDays(45), Status = "Valid" },
                new ComplianceDocument { Id = 2, DocNumber = "GGAP-IN-2026-09", DocType = "GlobalGAP Farm Assurance", BatchCode = "BATCH-2026-082", IssuedBy = "Control Union", ValidUntil = now.AddDays(180), Status = "Valid" },
                new ComplianceDocument { Id = 3, DocNumber = "HACCP-TRD-2026", DocType = "HACCP Cold-Chain Compliance", BatchCode = "Facility-Wide", IssuedBy = "SGS Audits", ValidUntil = now.AddDays(12), Status = "Expiring Soon" },
                new ComplianceDocument { Id = 4, DocNumber = "RES-CLR-2026-44", DocType = "Residue Clearance Report", BatchCode = "BATCH-2026-083", IssuedBy = "NABL Accredited Lab", ValidUntil = now.AddDays(30), Status = "Valid" }
            });

            // --- Vision AI & Forklift ---
            Forklifts.AddRange(new[]
            {
                new ForkliftEquipment { Id = 1, ForkliftId = "FL-01", Name = "Reach Truck 01 (Vision AI)", Type = "Cold-Chain Reach Truck", CameraStatus = "Online", EdgeAiStatus = "Active", BatteryPct = 86, AssignedZone = "C-01 / Staging B3", OperatorName = "Ramesh Pawar", MovesToday = 64, Status = "Active" },
                new ForkliftEquipment { Id = 2, ForkliftId = "FL-02", Name = "Reach Truck 02 (Vision AI)", Type = "Cold-Chain Reach Truck", CameraStatus = "Online", EdgeAiStatus = "Active", BatteryPct = 74, AssignedZone = "C-02 / Dock 02", OperatorName = "Suresh Jadhav", MovesToday = 52, Status = "Active" },
                new ForkliftEquipment { Id = 3, ForkliftId = "FL-03", Name = "Counterbalance 03", Type = "Deep Freeze Forklift", CameraStatus = "Online", EdgeAiStatus = "Active", BatteryPct = 92, AssignedZone = "C-03 / Rack A", OperatorName = "Mahesh Shinde", MovesToday = 41, Status = "Active" },
                new ForkliftEquipment { Id = 4, ForkliftId = "FL-04", Name = "Reach Truck 04", Type = "Ambient Staging Lift", CameraStatus = "Online", EdgeAiStatus = "Standby", BatteryPct = 38, AssignedZone = "Charging Bay", OperatorName = "Unassigned", MovesToday = 29, Status = "Charging" }
            });

            ForkliftTasks.AddRange(new[]
            {
                new ForkliftTask { Id = 1, TaskCode = "MV-2026-701", ForkliftId = "FL-01", OperatorName = "Ramesh Pawar", PalletId = "TRD78432", ProductName = "Apples", BoxQty = 56, FromLocation = "Cold Room A1 (C-01)", ToLocation = "Staging B3-12", CurrentStep = 4, StepLabel = "Putaway / Staging Verification", AiConfidencePct = 99.1, DetectionMethod = "Edge AI + Depth + Visual ID", Status = "In Progress", AssignedAt = now.AddMinutes(-8) },
                new ForkliftTask { Id = 2, TaskCode = "MV-2026-702", ForkliftId = "FL-02", OperatorName = "Suresh Jadhav", PalletId = "TRD78440", ProductName = "Grapes", BoxQty = 80, FromLocation = "Packhouse Line 03", ToLocation = "C-02-R1-B2", CurrentStep = 2, StepLabel = "Pallet / Load Identification", AiConfidencePct = 97.6, DetectionMethod = "Edge AI + Barcode", Status = "In Progress", AssignedAt = now.AddMinutes(-5) },
                new ForkliftTask { Id = 3, TaskCode = "MV-2026-703", ForkliftId = "FL-03", OperatorName = "Mahesh Shinde", PalletId = "TRD78395", ProductName = "Frozen Green Peas (IQF)", BoxQty = 48, FromLocation = "C-03-R2-B1", ToLocation = "Dock 01 Reefer", CurrentStep = 5, StepLabel = "Inventory Updated", AiConfidencePct = 98.8, DetectionMethod = "Edge AI + Depth + RFID", Status = "Completed", AssignedAt = now.AddMinutes(-32), CompletedAt = now.AddMinutes(-19) },
                new ForkliftTask { Id = 4, TaskCode = "MV-2026-704", ForkliftId = "FL-01", OperatorName = "Ramesh Pawar", PalletId = "TRD78418", ProductName = "Oranges", BoxQty = 64, FromLocation = "Packhouse Line 02", ToLocation = "C-01-R3-B4", CurrentStep = 5, StepLabel = "Inventory Updated", AiConfidencePct = 99.4, DetectionMethod = "Edge AI + Visual ID", Status = "Completed", AssignedAt = now.AddMinutes(-48), CompletedAt = now.AddMinutes(-36) },
                new ForkliftTask { Id = 5, TaskCode = "MV-2026-705", ForkliftId = "FL-02", OperatorName = "Suresh Jadhav", PalletId = "TRD78451", ProductName = "Pomegranates", BoxQty = 52, FromLocation = "Receiving Dock 03", ToLocation = "QC Hold Zone H1", CurrentStep = 1, StepLabel = "Task Assigned", AiConfidencePct = 0, DetectionMethod = "Pending Camera Capture", Status = "Assigned", AssignedAt = now.AddMinutes(-2) }
            });

            VisionEvents.AddRange(new[]
            {
                new VisionDetectionEvent { Id = 1, CameraId = "CAM-FL01-FRONT", ForkliftId = "FL-01", PalletId = "TRD78432", ProductName = "Apples", BoxCount = 56, DetectedLocation = "Staging B3-12", EventType = "Staging Verify", ConfidencePct = 99.1, DepthVerified = true, BarcodeMatched = true, CapturedAt = now.AddMinutes(-1) },
                new VisionDetectionEvent { Id = 2, CameraId = "CAM-FL02-FRONT", ForkliftId = "FL-02", PalletId = "TRD78440", ProductName = "Grapes", BoxCount = 80, DetectedLocation = "Packhouse Line 03", EventType = "Pallet ID", ConfidencePct = 97.6, DepthVerified = true, BarcodeMatched = true, CapturedAt = now.AddMinutes(-3) },
                new VisionDetectionEvent { Id = 3, CameraId = "CAM-FL03-FRONT", ForkliftId = "FL-03", PalletId = "TRD78395", ProductName = "Frozen Green Peas (IQF)", BoxCount = 48, DetectedLocation = "Dock 01 Reefer", EventType = "Putaway Verify", ConfidencePct = 98.8, DepthVerified = true, BarcodeMatched = true, CapturedAt = now.AddMinutes(-19) },
                new VisionDetectionEvent { Id = 4, CameraId = "CAM-FL01-FRONT", ForkliftId = "FL-01", PalletId = "TRD78418", ProductName = "Oranges", BoxCount = 64, DetectedLocation = "C-01-R3-B4", EventType = "Putaway Verify", ConfidencePct = 99.4, DepthVerified = true, BarcodeMatched = true, CapturedAt = now.AddMinutes(-36) }
            });

            // --- GreaterWMS Master Data ---
            Goods.AddRange(new[]
            {
                new WmsGoods { Id = 1, Sku = "TRD-APP-001", GoodsCode = "G-APP-GALA", GoodsDesc = "Apples (Royal Gala)", GoodsSupplier = "Sahyadri Farms", GoodsUnit = "Box", GoodsClass = "Fresh Fruit", GoodsBrand = "Trident Fruits", GoodsOrigin = "Nashik, India", GoodsSpecs = "10 kg Export Carton", StorageTempBand = "2-5°C", ShelfLifeDays = 60, GoodsWeight = 10, GoodsCost = 14, GoodsPrice = 22, BarCode = "890100100001" },
                new WmsGoods { Id = 2, Sku = "TRD-ORG-002", GoodsCode = "G-ORG-MAND", GoodsDesc = "Oranges (Nagpur Mandarin)", GoodsSupplier = "Deccan Orchards", GoodsUnit = "Box", GoodsClass = "Fresh Fruit", GoodsBrand = "Trident Fruits", GoodsOrigin = "Nagpur, India", GoodsSpecs = "10 kg Ventilated Box", StorageTempBand = "2-5°C", ShelfLifeDays = 40, GoodsWeight = 10, GoodsCost = 10, GoodsPrice = 16, BarCode = "890100100002" },
                new WmsGoods { Id = 3, Sku = "TRD-GRP-003", GoodsCode = "G-GRP-THOM", GoodsDesc = "Grapes (Thompson Seedless)", GoodsSupplier = "GreenValley Growers", GoodsUnit = "Box", GoodsClass = "Fresh Fruit", GoodsBrand = "Trident Fruits", GoodsOrigin = "Sangli, India", GoodsSpecs = "4.5 kg Clamshell", StorageTempBand = "0-2°C", ShelfLifeDays = 25, GoodsWeight = 4.5, GoodsCost = 9, GoodsPrice = 15, BarCode = "890100100003" },
                new WmsGoods { Id = 4, Sku = "TRD-POM-004", GoodsCode = "G-POM-BHAG", GoodsDesc = "Pomegranates (Bhagwa)", GoodsSupplier = "Kaveri Agro Produce", GoodsUnit = "Box", GoodsClass = "Fresh Fruit", GoodsBrand = "Trident Fruits", GoodsOrigin = "Solapur, India", GoodsSpecs = "5 kg Export Carton", StorageTempBand = "0-2°C", ShelfLifeDays = 45, GoodsWeight = 5, GoodsCost = 11, GoodsPrice = 19, BarCode = "890100100004" },
                new WmsGoods { Id = 5, Sku = "TRD-PEA-005", GoodsCode = "FOOD-GRNPEAS-01", GoodsDesc = "Frozen Green Peas (IQF)", GoodsSupplier = "FrostFresh Agri", GoodsUnit = "Bag", GoodsClass = "Frozen Produce", GoodsBrand = "ColdTrace", GoodsOrigin = "Punjab, India", GoodsSpecs = "25 kg IQF Sack", StorageTempBand = "-18°C", ShelfLifeDays = 365, GoodsWeight = 25, GoodsCost = 18, GoodsPrice = 27, BarCode = "890100100005" },
                new WmsGoods { Id = 6, Sku = "TRD-DRF-006", GoodsCode = "FOOD-DRYFRUIT-01", GoodsDesc = "Premium Mixed Dry Fruits", GoodsSupplier = "NutriHarvest", GoodsUnit = "Box", GoodsClass = "Dry Fruits & Nuts", GoodsBrand = "ColdTrace", GoodsOrigin = "Kashmir, India", GoodsSpecs = "10 kg Vacuum Pack", StorageTempBand = "12-16°C", ShelfLifeDays = 240, GoodsWeight = 10, GoodsCost = 42, GoodsPrice = 65, BarCode = "890100100006" },
                new WmsGoods { Id = 7, Sku = "TRD-MIL-007", GoodsCode = "FOOD-MILLET-01", GoodsDesc = "Millets (Barnyard / Foxtail)", GoodsSupplier = "AgroFoods Ltd", GoodsUnit = "Bag", GoodsClass = "Grains & Spices", GoodsBrand = "ColdTrace", GoodsOrigin = "Karnataka, India", GoodsSpecs = "25 kg Woven Bag", StorageTempBand = "12-16°C", ShelfLifeDays = 300, GoodsWeight = 25, GoodsCost = 15, GoodsPrice = 24, BarCode = "890100100007" },
                new WmsGoods { Id = 8, Sku = "TRD-MNG-008", GoodsCode = "G-MNG-ALPH", GoodsDesc = "Mangoes (Alphonso)", GoodsSupplier = "Ratnagiri Estates", GoodsUnit = "Box", GoodsClass = "Fresh Fruit", GoodsBrand = "Trident Fruits", GoodsOrigin = "Ratnagiri, India", GoodsSpecs = "3 kg Export Dozen", StorageTempBand = "12-16°C", ShelfLifeDays = 18, GoodsWeight = 3, GoodsCost = 16, GoodsPrice = 29, BarCode = "890100100008" }
            });

            Suppliers.AddRange(new[]
            {
                new WmsSupplier { Id = 1, SupplierName = "Sahyadri Farms", City = "Nashik", Address = "Dindori Road, Nashik, MH", Contact = "+91 98220 11223", Manager = "Vilas Shinde", Certification = "GlobalGAP / BRCGS", Level = 1 },
                new WmsSupplier { Id = 2, SupplierName = "Deccan Orchards", City = "Nagpur", Address = "Katol Agro Zone, Nagpur, MH", Contact = "+91 98221 33445", Manager = "Prakash Deshmukh", Certification = "GlobalGAP", Level = 1 },
                new WmsSupplier { Id = 3, SupplierName = "GreenValley Growers", City = "Sangli", Address = "Tasgaon Grape Belt, MH", Contact = "+91 98230 55667", Manager = "Nitin Patil", Certification = "APEDA / EU MRL", Level = 1 },
                new WmsSupplier { Id = 4, SupplierName = "FrostFresh Agri", City = "Ludhiana", Address = "Industrial Cold Park, PB", Contact = "+91 98140 77889", Manager = "Harpreet Singh", Certification = "ISO 22000", Level = 2 },
                new WmsSupplier { Id = 5, SupplierName = "Kaveri Agro Produce", City = "Solapur", Address = "Pandharpur Rd, Solapur, MH", Contact = "+91 98225 99001", Manager = "Suresh Kale", Certification = "FSSAI", Level = 2 }
            });

            Customers.AddRange(new[]
            {
                new WmsCustomer { Id = 1, CustomerName = "EuroFresh Imports BV", City = "Rotterdam", Address = "Port Fruit Terminal, NL", Contact = "+31 10 442 8890", Manager = "Jan Vermeulen", MarketType = "Export", Level = 1 },
                new WmsCustomer { Id = 2, CustomerName = "Al-Maya Cold Logistics", City = "Dubai", Address = "Jebel Ali Free Zone, UAE", Contact = "+971 4 331 5521", Manager = "Tariq Al-Mansoor", MarketType = "Export", Level = 1 },
                new WmsCustomer { Id = 3, CustomerName = "Reliance Fresh Distribution", City = "Mumbai", Address = "Navi Mumbai APMC Hub, MH", Contact = "+91 22 4098 1122", Manager = "Anil Mehta", MarketType = "Retail", Level = 1 },
                new WmsCustomer { Id = 4, CustomerName = "Metro Cash & Carry", City = "Pune", Address = "Hadapsar Logistics Park, MH", Contact = "+91 20 6621 4455", Manager = "Kavita Rao", MarketType = "Wholesale", Level = 2 }
            });

            Drivers.AddRange(new[]
            {
                new WmsDriver { Id = 1, DriverName = "Rajesh Verma", LicensePlate = "MH12AB1234", Contact = "+91 98111 22334", VehicleType = "Reefer 40ft (C-01)", Status = "At Dock" },
                new WmsDriver { Id = 2, DriverName = "Santosh Gaikwad", LicensePlate = "MH15TR4821", Contact = "+91 98222 33445", VehicleType = "Reefer 20ft (JNPA)", Status = "In Transit" },
                new WmsDriver { Id = 3, DriverName = "Deepak Yadav", LicensePlate = "DL01BX4420", Contact = "+91 98333 44556", VehicleType = "Reefer 20ft (-18°C)", Status = "Available" },
                new WmsDriver { Id = 4, DriverName = "Imran Shaikh", LicensePlate = "MH43PQ8890", Contact = "+91 98444 55667", VehicleType = "Reefer 40ft Export", Status = "In Transit" }
            });

            Staff.AddRange(new[]
            {
                new WmsStaff { Id = 1, StaffName = "Ramesh Pawar", StaffType = "Forklift Operator", Shift = "Morning", CheckCode = "1101", IsActive = true },
                new WmsStaff { Id = 2, StaffName = "Suresh Jadhav", StaffType = "Forklift Operator", Shift = "Morning", CheckCode = "1102", IsActive = true },
                new WmsStaff { Id = 3, StaffName = "Dr. Anjali Deshmukh", StaffType = "QC Inspector", Shift = "Morning", CheckCode = "2201", IsActive = true },
                new WmsStaff { Id = 4, StaffName = "Dr. Meera Nair", StaffType = "Lab Analyst", Shift = "General", CheckCode = "3301", IsActive = true },
                new WmsStaff { Id = 5, StaffName = "Mahesh Shinde", StaffType = "Cold Store Supervisor", Shift = "Evening", CheckCode = "4401", IsActive = true }
            });

            Capitals.AddRange(new[]
            {
                new WmsCapital { Id = 1, CapitalName = "Euro Wooden Pallets (Heat Treated)", Category = "Pallets", CapitalQty = 1850, CapitalCost = 22200 },
                new WmsCapital { Id = 2, CapitalName = "Insulated HDPE Cold Crates", Category = "Containers", CapitalQty = 4200, CapitalCost = 33600 },
                new WmsCapital { Id = 3, CapitalName = "IoT BLE Temp/Humidity Sensors", Category = "IoT Hardware", CapitalQty = 96, CapitalCost = 11520 },
                new WmsCapital { Id = 4, CapitalName = "Edge AI Forklift Camera Kits", Category = "Vision AI", CapitalQty = 6, CapitalCost = 28800 }
            });

            // --- Bins / Racks ---
            int bid = 1;
            string[] rooms = { "C-01", "C-02", "C-03", "C-04", "STG" };
            string[] props = { "Chilled 2-5°C", "Pre-Cool 0-2°C", "Deep Freeze -18°C", "Ambient 12-16°C", "Dispatch Staging" };
            for (int r = 0; r < rooms.Length; r++)
            {
                for (int i = 1; i <= 4; i++)
                {
                    bool occupied = (r < 4 && i <= 3) || (r == 4 && i == 1);
                    Bins.Add(new WmsBin
                    {
                        Id = bid++,
                        BinName = rooms[r] == "STG" ? $"B3-1{i}" : $"{rooms[r]}-R{(i <= 2 ? 1 : 2)}-B{i}",
                        RoomCode = rooms[r],
                        BinSize = "Standard Pallet (120x100cm)",
                        BinProperty = props[r],
                        EmptyLabel = !occupied,
                        CurrentPalletId = occupied ? $"TRD784{bid:00}" : "",
                        CurrentGoods = occupied ? Goods[(bid + r) % Goods.Count].GoodsDesc : "",
                        CurrentQty = occupied ? 48 + (i * 4) : 0,
                        RfidEpc = $"E200470E524068214B04{bid:0000}"
                    });
                }
            }

            // --- Stock (GreaterWMS Buckets + FEFO Expiry) ---
            Stocks.AddRange(new[]
            {
                new WmsStock { Id = 1, PalletId = "TRD78432", GoodsCode = "G-APP-GALA", GoodsDesc = "Apples (Royal Gala)", GoodsClass = "Fresh Fruit", BatchNo = "BATCH-2026-081", BinName = "B3-12", RoomCode = "C-01", ExpiryDate = now.AddDays(38), ReceivedDate = now.AddDays(-2), OnhandStock = 56, CanOrderStock = 40, OrderedStock = 16, PickStock = 0, PickedStock = 0, AsnStock = 0, DnStock = 16, Supplier = "Sahyadri Farms", RfidEpc = "E28011B0A50200693B1A8D01" },
                new WmsStock { Id = 2, PalletId = "TRD78310", GoodsCode = "G-GRP-THOM", GoodsDesc = "Grapes (Thompson Seedless)", GoodsClass = "Fresh Fruit", BatchNo = "BATCH-2026-076", BinName = "C-02-R1-B1", RoomCode = "C-02", ExpiryDate = now.AddDays(5), ReceivedDate = now.AddDays(-12), OnhandStock = 80, CanOrderStock = 20, OrderedStock = 20, PickStock = 40, PickedStock = 0, AsnStock = 0, DnStock = 60, Supplier = "GreenValley Growers", RfidEpc = "E28011B0A50200693B1A8D02" },
                new WmsStock { Id = 3, PalletId = "TRD78418", GoodsCode = "G-ORG-MAND", GoodsDesc = "Oranges (Nagpur Mandarin)", GoodsClass = "Fresh Fruit", BatchNo = "BATCH-2026-082", BinName = "C-01-R1-B2", RoomCode = "C-01", ExpiryDate = now.AddDays(28), ReceivedDate = now.AddDays(-4), OnhandStock = 128, CanOrderStock = 104, OrderedStock = 24, PickStock = 0, PickedStock = 0, AsnStock = 40, DnStock = 24, Supplier = "Deccan Orchards", RfidEpc = "E28011B0A50200693B1A8D03" },
                new WmsStock { Id = 4, PalletId = "TRD78451", GoodsCode = "G-POM-BHAG", GoodsDesc = "Pomegranates (Bhagwa)", GoodsClass = "Fresh Fruit", BatchNo = "BATCH-2026-084", BinName = "C-02-R1-B2", RoomCode = "C-02", ExpiryDate = now.AddDays(34), ReceivedDate = now.AddDays(-1), OnhandStock = 96, CanOrderStock = 44, OrderedStock = 0, PickStock = 0, PickedStock = 0, InspectStock = 52, HoldStock = 52, Supplier = "Kaveri Agro Produce", RfidEpc = "E28011B0A50200693B1A8D04" },
                new WmsStock { Id = 5, PalletId = "TRD78395", GoodsCode = "FOOD-GRNPEAS-01", GoodsDesc = "Frozen Green Peas (IQF)", GoodsClass = "Frozen Produce", BatchNo = "B-PEAS-301", BinName = "C-03-R1-B1", RoomCode = "C-03", ExpiryDate = now.AddDays(290), ReceivedDate = now.AddDays(-15), OnhandStock = 160, CanOrderStock = 112, OrderedStock = 0, PickStock = 0, PickedStock = 48, AsnStock = 0, DnStock = 48, Supplier = "FrostFresh Agri", RfidEpc = "E28011B0A50200693B1A8D05" },
                new WmsStock { Id = 6, PalletId = "TRD78377", GoodsCode = "FOOD-DRYFRUIT-01", GoodsDesc = "Premium Mixed Dry Fruits", GoodsClass = "Dry Fruits & Nuts", BatchNo = "B-DRYFRUIT-201", BinName = "C-04-R1-B1", RoomCode = "C-04", ExpiryDate = now.AddDays(180), ReceivedDate = now.AddDays(-10), OnhandStock = 72, CanOrderStock = 72, OrderedStock = 0, PickStock = 0, PickedStock = 0, DamageStock = 2, Supplier = "NutriHarvest", RfidEpc = "E28011B0A50200693B1A8D06" },
                new WmsStock { Id = 7, PalletId = "TRD78388", GoodsCode = "FOOD-MILLET-01", GoodsDesc = "Millets (Barnyard / Foxtail)", GoodsClass = "Grains & Spices", BatchNo = "B-MILLET-101", BinName = "C-04-R1-B2", RoomCode = "C-04", ExpiryDate = now.AddDays(220), ReceivedDate = now.AddDays(-9), OnhandStock = 110, CanOrderStock = 90, OrderedStock = 20, PickStock = 0, PickedStock = 0, Supplier = "AgroFoods Ltd", RfidEpc = "E28011B0A50200693B1A8D07" },
                new WmsStock { Id = 8, PalletId = "TRD78402", GoodsCode = "G-MNG-ALPH", GoodsDesc = "Mangoes (Alphonso)", GoodsClass = "Fresh Fruit", BatchNo = "BATCH-2026-085", BinName = "C-04-R2-B3", RoomCode = "C-04", ExpiryDate = now.AddDays(9), ReceivedDate = now.AddDays(-3), OnhandStock = 64, CanOrderStock = 64, OrderedStock = 0, PickStock = 0, PickedStock = 0, Supplier = "Ratnagiri Estates", RfidEpc = "E28011B0A50200693B1A8D08" }
            });

            // --- ASNs (Inbound Workflow 1->5) ---
            Asns.AddRange(new[]
            {
                new WmsAsn { Id = 1, AsnCode = "ASN2026122801", AsnStatus = 4, StatusLabel = "Sorted / Received", Supplier = "Sahyadri Farms", GoodsCode = "G-APP-GALA", GoodsDesc = "Apples (Royal Gala)", ExpectedQty = 112, ReceivedQty = 112, TotalWeight = 1120, TotalVolume = 4.2, TotalCost = 1568, ArrivalTempC = 3.1, TargetBin = "C-01-R1-B1", BatchNo = "BATCH-2026-081", ExpiryDate = now.AddDays(45), BarCode = "ASN0001", CreateTime = now.AddHours(-10), UpdateTime = now.AddHours(-6) },
                new WmsAsn { Id = 2, AsnCode = "ASN2026122802", AsnStatus = 3, StatusLabel = "Pre-Sort / Unloaded", Supplier = "Deccan Orchards", GoodsCode = "G-ORG-MAND", GoodsDesc = "Oranges (Nagpur Mandarin)", ExpectedQty = 80, ReceivedQty = 0, TotalWeight = 800, TotalVolume = 3.4, TotalCost = 800, ArrivalTempC = 4.2, TargetBin = "C-01-R1-B2", BatchNo = "BATCH-2026-082", ExpiryDate = now.AddDays(32), BarCode = "ASN0002", CreateTime = now.AddHours(-5), UpdateTime = now.AddHours(-2) },
                new WmsAsn { Id = 3, AsnCode = "ASN2026122803", AsnStatus = 2, StatusLabel = "Pre-Load / Arrived", Supplier = "GreenValley Growers", GoodsCode = "G-GRP-THOM", GoodsDesc = "Grapes (Thompson Seedless)", ExpectedQty = 120, ReceivedQty = 0, TotalWeight = 540, TotalVolume = 2.8, TotalCost = 1080, ArrivalTempC = 1.6, TargetBin = "C-02-R1-B2", BatchNo = "BATCH-2026-083", ExpiryDate = now.AddDays(22), BarCode = "ASN0003", CreateTime = now.AddHours(-3), UpdateTime = now.AddHours(-1) },
                new WmsAsn { Id = 4, AsnCode = "ASN2026122804", AsnStatus = 1, StatusLabel = "Created", Supplier = "Kaveri Agro Produce", GoodsCode = "G-POM-BHAG", GoodsDesc = "Pomegranates (Bhagwa)", ExpectedQty = 90, ReceivedQty = 0, TotalWeight = 450, TotalVolume = 2.1, TotalCost = 990, ArrivalTempC = 5.0, TargetBin = "C-02-R2-B3", BatchNo = "BATCH-2026-086", ExpiryDate = now.AddDays(40), BarCode = "ASN0004", CreateTime = now.AddMinutes(-45), UpdateTime = now.AddMinutes(-45) },
                new WmsAsn { Id = 5, AsnCode = "ASN2026122709", AsnStatus = 5, StatusLabel = "Completed", Supplier = "FrostFresh Agri", GoodsCode = "FOOD-GRNPEAS-01", GoodsDesc = "Frozen Green Peas (IQF)", ExpectedQty = 160, ReceivedQty = 160, TotalWeight = 4000, TotalVolume = 8.4, TotalCost = 2880, ArrivalTempC = -18.6, TargetBin = "C-03-R1-B1", BatchNo = "B-PEAS-301", ExpiryDate = now.AddDays(290), BarCode = "ASN0005", CreateTime = now.AddDays(-1), UpdateTime = now.AddHours(-18) }
            });

            // --- DNs (Outbound Workflow 1->6 with FEFO) ---
            Dns.AddRange(new[]
            {
                new WmsDn { Id = 1, DnCode = "DN2026122801", DnStatus = 5, StatusLabel = "Dispatched", Customer = "EuroFresh Imports BV", GoodsCode = "FOOD-GRNPEAS-01", GoodsDesc = "Frozen Green Peas (IQF)", OrderedQty = 48, PickedQty = 48, TotalWeight = 1200, TotalCost = 1296, AllocatedBatch = "B-PEAS-301", AllocatedBin = "C-03-R1-B1", AllocatedExpiry = now.AddDays(290), AllocationMethod = "FEFO", DriverName = "Santosh Gaikwad", VehicleNo = "MH15TR4821", CreateTime = now.AddHours(-9), UpdateTime = now.AddHours(-1) },
                new WmsDn { Id = 2, DnCode = "DN2026122802", DnStatus = 3, StatusLabel = "Wave Picking", Customer = "Al-Maya Cold Logistics", GoodsCode = "G-GRP-THOM", GoodsDesc = "Grapes (Thompson Seedless)", OrderedQty = 40, PickedQty = 0, TotalWeight = 180, TotalCost = 600, AllocatedBatch = "BATCH-2026-076", AllocatedBin = "C-02-R1-B1", AllocatedExpiry = now.AddDays(5), AllocationMethod = "FEFO", DriverName = "Rajesh Verma", VehicleNo = "MH12AB1234", CreateTime = now.AddHours(-4), UpdateTime = now.AddMinutes(-40) },
                new WmsDn { Id = 3, DnCode = "DN2026122803", DnStatus = 2, StatusLabel = "Confirmed (FEFO)", Customer = "Reliance Fresh Distribution", GoodsCode = "G-APP-GALA", GoodsDesc = "Apples (Royal Gala)", OrderedQty = 56, PickedQty = 0, TotalWeight = 560, TotalCost = 1232, AllocatedBatch = "BATCH-2026-081", AllocatedBin = "B3-12", AllocatedExpiry = now.AddDays(38), AllocationMethod = "FEFO", DriverName = "Deepak Yadav", VehicleNo = "DL01BX4420", CreateTime = now.AddHours(-2), UpdateTime = now.AddMinutes(-20) },
                new WmsDn { Id = 4, DnCode = "DN2026122804", DnStatus = 1, StatusLabel = "Order Created", Customer = "Metro Cash & Carry", GoodsCode = "G-MNG-ALPH", GoodsDesc = "Mangoes (Alphonso)", OrderedQty = 32, PickedQty = 0, TotalWeight = 96, TotalCost = 928, AllocationMethod = "FEFO", CreateTime = now.AddMinutes(-30), UpdateTime = now.AddMinutes(-30) },
                new WmsDn { Id = 5, DnCode = "DN2026122708", DnStatus = 6, StatusLabel = "POD Completed", Customer = "EuroFresh Imports BV", GoodsCode = "G-ORG-MAND", GoodsDesc = "Oranges (Nagpur Mandarin)", OrderedQty = 64, PickedQty = 64, TotalWeight = 640, TotalCost = 1024, AllocatedBatch = "BATCH-2026-070", AllocatedBin = "C-01-R2-B3", AllocatedExpiry = now.AddDays(19), AllocationMethod = "FEFO", DriverName = "Imran Shaikh", VehicleNo = "MH43PQ8890", CreateTime = now.AddDays(-2), UpdateTime = now.AddDays(-1) }
            });

            // --- Cycle Counts ---
            CycleCounts.AddRange(new[]
            {
                new WmsCycleCount { Id = 1, CountCode = "CC-2026-101", RoomCode = "C-01", BinName = "B3-12", GoodsCode = "G-APP-GALA", GoodsDesc = "Apples (Royal Gala)", SystemQty = 56, PhysicalQty = 56, Variance = 0, CounterName = "Ramesh Pawar", Status = "Reconciled", CountDate = now.AddHours(-5) },
                new WmsCycleCount { Id = 2, CountCode = "CC-2026-102", RoomCode = "C-02", BinName = "C-02-R1-B1", GoodsCode = "G-GRP-THOM", GoodsDesc = "Grapes (Thompson Seedless)", SystemQty = 80, PhysicalQty = 79, Variance = -1, CounterName = "Suresh Jadhav", Status = "Pending", CountDate = now.AddHours(-2) },
                new WmsCycleCount { Id = 3, CountCode = "CC-2026-103", RoomCode = "C-04", BinName = "C-04-R1-B1", GoodsCode = "FOOD-DRYFRUIT-01", GoodsDesc = "Premium Mixed Dry Fruits", SystemQty = 72, PhysicalQty = 72, Variance = 0, CounterName = "Mahesh Shinde", Status = "Reconciled", CountDate = now.AddDays(-1) }
            });

            // --- Returns ---
            Returns.AddRange(new[]
            {
                new WmsReturn { Id = 1, ReturnCode = "RET-2026-011", OriginalDnCode = "DN2026122708", Customer = "EuroFresh Imports BV", GoodsCode = "G-ORG-MAND", GoodsDesc = "Oranges (Nagpur Mandarin)", TotalQty = 4, Reason = "Outer carton dampness during transit", Status = "Pending Inspection", CreateTime = now.AddHours(-6) },
                new WmsReturn { Id = 2, ReturnCode = "RET-2026-010", OriginalDnCode = "DN2026122501", Customer = "Metro Cash & Carry", GoodsCode = "FOOD-DRYFRUIT-01", GoodsDesc = "Premium Mixed Dry Fruits", TotalQty = 2, Reason = "Damaged vacuum seal", Status = "Damaged/Disposed", CreateTime = now.AddDays(-2) }
            });
        }
    }
}
