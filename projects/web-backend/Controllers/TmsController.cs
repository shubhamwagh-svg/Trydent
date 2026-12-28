using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SlitsWebApi.Controllers
{
    public class TmsVehicle
    {
        public int Id { get; set; }
        public string VehicleNo { get; set; } = string.Empty;
        public string VehicleType { get; set; } = "Reefer Truck 20ft"; // Reefer Truck 20ft, Reefer Trailer 40ft, Insulated Van, Prime Mover
        public string ContainerNo { get; set; } = string.Empty;
        public string Transporter { get; set; } = string.Empty;
        public string DriverName { get; set; } = string.Empty;
        public string DriverPhone { get; set; } = string.Empty;
        public double CapacityMt { get; set; } = 22.0;
        public double SetTempC { get; set; } = 2.0;
        public double CurrentTempC { get; set; } = 2.1;
        public double FuelPct { get; set; } = 78;
        public double SpeedKmh { get; set; } = 0;
        public double Lat { get; set; }
        public double Lng { get; set; }
        public string CurrentLocation { get; set; } = string.Empty;
        public string CurrentGeofence { get; set; } = string.Empty;
        public string Status { get; set; } = "Available"; // Available, In Transit, At Port Gate, Loading, Maintenance
        public string FitnessValidUntil { get; set; } = "2027-08-15";
        public string InsuranceValidUntil { get; set; } = "2027-06-30";
        public string PucValidUntil { get; set; } = "2027-03-31";
        public DateTime LastPing { get; set; } = DateTime.UtcNow;
    }

    public class TmsDriver
    {
        public int Id { get; set; }
        public string DriverCode { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string LicenseNo { get; set; } = string.Empty;
        public string LicenseValidUntil { get; set; } = "2029-05-20";
        public string MedicalValidUntil { get; set; } = "2027-04-10";
        public string AssignedVehicleNo { get; set; } = string.Empty;
        public string DutyStatus { get; set; } = "On Duty"; // On Duty, In Transit, Rest Period, Off Duty
        public double SafetyScore { get; set; } = 4.8;
        public int SpeedViolations { get; set; }
        public int TotalTrips { get; set; }
    }

    public class TmsTrip
    {
        public int Id { get; set; }
        public string TripNo { get; set; } = string.Empty;
        public string BiltyNo { get; set; } = string.Empty;
        public string EWayBillNo { get; set; } = string.Empty;
        public string ContainerNo { get; set; } = string.Empty;
        public string SealNo { get; set; } = string.Empty;
        public string VehicleNo { get; set; } = string.Empty;
        public string DriverName { get; set; } = string.Empty;
        public string Transporter { get; set; } = string.Empty;
        public string CargoDesc { get; set; } = string.Empty;
        public double NetWeightMt { get; set; }
        public string Origin { get; set; } = string.Empty;
        public string Destination { get; set; } = string.Empty;
        public string RouteCorridor { get; set; } = "NH-160 / Mumbai-Pune Expy";
        public double DistanceKm { get; set; }
        public int ProgressPct { get; set; }
        public double EtaHours { get; set; }
        public double CurrentTempC { get; set; }
        public double TargetTempC { get; set; }
        public double FreightAmount { get; set; }
        public string PaymentMode { get; set; } = "To Pay (5% GST RCM)";
        public string ShippingLine { get; set; } = string.Empty;
        public string PortCutOff { get; set; } = string.Empty;
        public string Status { get; set; } = "Planned"; // Planned, Dispatched, In Transit, At Port Gate, Delivered, ePOD Verified
        public string EpodReceiver { get; set; } = string.Empty;
        public string EpodNotes { get; set; } = string.Empty;
        public bool SealIntact { get; set; } = true;
        public DateTime? EpodVerifiedAt { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class TmsGeofence
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string ZoneType { get; set; } = "Packhouse"; // Packhouse, Cold CFS, Highway Checkpoint, Port Terminal
        public double Lat { get; set; }
        public double Lng { get; set; }
        public int RadiusMeters { get; set; }
        public int VehiclesInside { get; set; }
        public bool AlertOnBreach { get; set; } = true;
        public string Status { get; set; } = "Active";
    }

    public class TmsAlert
    {
        public int Id { get; set; }
        public string AlertType { get; set; } = "GEOFENCE_EXIT"; // GEOFENCE_EXIT, SPEED_WARNING, TEMP_EXCURSION, UNAUTHORIZED_STOP, PORT_CONGESTION
        public string Severity { get; set; } = "WARNING"; // INFO, WARNING, CRITICAL
        public string VehicleNo { get; set; } = string.Empty;
        public string TripNo { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public bool Resolved { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class TradeConnectivityLink
    {
        public int Id { get; set; }
        public string SystemCode { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty; // Port System, PCS 1x, Customs, Shipping Line, Telematics
        public string Endpoint { get; set; } = string.Empty;
        public string Protocol { get; set; } = "REST / EDI";
        public string Status { get; set; } = "Connected"; // Connected, Syncing, Degraded
        public int MessagesToday { get; set; }
        public string LastPayloadSummary { get; set; } = string.Empty;
        public DateTime LastSyncedAt { get; set; } = DateTime.UtcNow;
    }

    public class EpodRequest
    {
        public string ReceiverName { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        public bool SealIntact { get; set; } = true;
    }

    [ApiController]
    [Route("api/trident/tms")]
    public class TmsController : ControllerBase
    {
        private static readonly object _lock = new();
        private static bool _seeded = false;
        private static int _seq = 200;
        private static readonly List<TmsVehicle> _vehicles = new();
        private static readonly List<TmsDriver> _drivers = new();
        private static readonly List<TmsTrip> _trips = new();
        private static readonly List<TmsGeofence> _geofences = new();
        private static readonly List<TmsAlert> _alerts = new();
        private static readonly List<TradeConnectivityLink> _tradeLinks = new();

        public TmsController()
        {
            lock (_lock)
            {
                if (_seeded) return;
                _seeded = true;
                var now = DateTime.UtcNow;

                _vehicles.AddRange(new[]
                {
                    new TmsVehicle { Id = 1, VehicleNo = "MH-43-PQ-8890", VehicleType = "Reefer Trailer 40ft", ContainerNo = "MSKU8841203", Transporter = "Maersk Cold Fleet", DriverName = "Imran Shaikh", DriverPhone = "+91 98201 44512", CapacityMt = 26.0, SetTempC = 1.5, CurrentTempC = 1.7, FuelPct = 72, SpeedKmh = 54, Lat = 19.0488, Lng = 73.0695, CurrentLocation = "Panvel - JNPA Highway (NH-348)", CurrentGeofence = "JNPA Approach Corridor", Status = "In Transit", FitnessValidUntil = "2027-09-12", InsuranceValidUntil = "2027-07-18", PucValidUntil = "2027-02-28", LastPing = now.AddMinutes(-2) },
                    new TmsVehicle { Id = 2, VehicleNo = "MH-15-TR-4821", VehicleType = "Reefer Truck 20ft", ContainerNo = "HLXU4412098", Transporter = "Bharat Cold Carriers", DriverName = "Santosh Gaikwad", DriverPhone = "+91 98601 11882", CapacityMt = 18.0, SetTempC = 2.0, CurrentTempC = 2.2, FuelPct = 85, SpeedKmh = 48, Lat = 19.6967, Lng = 73.5326, CurrentLocation = "Igatpuri Kasara Ghat (NH-160)", CurrentGeofence = "NH-160 Highway Corridor", Status = "In Transit", FitnessValidUntil = "2027-11-20", InsuranceValidUntil = "2027-05-11", PucValidUntil = "2027-04-05", LastPing = now.AddMinutes(-1) },
                    new TmsVehicle { Id = 3, VehicleNo = "MH-12-AB-1234", VehicleType = "Reefer Truck 20ft", ContainerNo = "MSCU7720145", Transporter = "Prosper Agro Fleet", DriverName = "Rajesh Verma", DriverPhone = "+91 94220 77814", CapacityMt = 16.5, SetTempC = 4.0, CurrentTempC = 6.3, FuelPct = 46, SpeedKmh = 0, Lat = 18.9499, Lng = 72.9512, CurrentLocation = "JNPA NSFT Reefer Yard Gate 3", CurrentGeofence = "JNPA Port Terminal", Status = "At Port Gate", FitnessValidUntil = "2027-04-15", InsuranceValidUntil = "2027-02-28", PucValidUntil = "2027-01-31", LastPing = now.AddMinutes(-4) },
                    new TmsVehicle { Id = 4, VehicleNo = "MH-04-RF-7710", VehicleType = "Reefer Trailer 40ft", ContainerNo = "CMAU9012541", Transporter = "Sahyadri Reefer Lines", DriverName = "Vikram Jadhav", DriverPhone = "+91 97654 22019", CapacityMt = 25.0, SetTempC = -18.0, CurrentTempC = -17.8, FuelPct = 91, SpeedKmh = 0, Lat = 19.9975, Lng = 73.7898, CurrentLocation = "Trident Packhouse Dock 2, Nashik", CurrentGeofence = "Nashik Packhouse", Status = "Loading", FitnessValidUntil = "2028-01-10", InsuranceValidUntil = "2027-08-22", PucValidUntil = "2027-06-15", LastPing = now.AddMinutes(-3) },
                    new TmsVehicle { Id = 5, VehicleNo = "MH-46-GL-3305", VehicleType = "Insulated Van", ContainerNo = "LOCAL-VAN-05", Transporter = "Trident Own Fleet", DriverName = "Deepak More", DriverPhone = "+91 98900 55410", CapacityMt = 10.0, SetTempC = 3.0, CurrentTempC = 3.0, FuelPct = 64, SpeedKmh = 0, Lat = 18.9894, Lng = 73.1175, CurrentLocation = "Panvel Cold CFS Bay 4", CurrentGeofence = "Panvel Cold CFS", Status = "Available", FitnessValidUntil = "2027-10-30", InsuranceValidUntil = "2027-09-01", PucValidUntil = "2027-05-12", LastPing = now.AddMinutes(-6) }
                });

                _drivers.AddRange(new[]
                {
                    new TmsDriver { Id = 1, DriverCode = "DRV-TRD-101", FullName = "Imran Shaikh", Phone = "+91 98201 44512", LicenseNo = "DL-MH43-2018-99104", LicenseValidUntil = "2029-10-14", MedicalValidUntil = "2027-06-30", AssignedVehicleNo = "MH-43-PQ-8890", DutyStatus = "In Transit", SafetyScore = 4.9, SpeedViolations = 0, TotalTrips = 412 },
                    new TmsDriver { Id = 2, DriverCode = "DRV-TRD-102", FullName = "Santosh Gaikwad", Phone = "+91 98601 11882", LicenseNo = "DL-MH15-2017-44821", LicenseValidUntil = "2028-08-19", MedicalValidUntil = "2027-05-18", AssignedVehicleNo = "MH-15-TR-4821", DutyStatus = "In Transit", SafetyScore = 4.7, SpeedViolations = 1, TotalTrips = 368 },
                    new TmsDriver { Id = 3, DriverCode = "DRV-TRD-103", FullName = "Rajesh Verma", Phone = "+91 94220 77814", LicenseNo = "DL-MH12-2016-22190", LicenseValidUntil = "2028-03-22", MedicalValidUntil = "2027-04-12", AssignedVehicleNo = "MH-12-AB-1234", DutyStatus = "On Duty", SafetyScore = 4.6, SpeedViolations = 2, TotalTrips = 295 },
                    new TmsDriver { Id = 4, DriverCode = "DRV-TRD-104", FullName = "Vikram Jadhav", Phone = "+91 97654 22019", LicenseNo = "DL-MH04-2019-77312", LicenseValidUntil = "2030-01-15", MedicalValidUntil = "2027-09-25", AssignedVehicleNo = "MH-04-RF-7710", DutyStatus = "On Duty", SafetyScore = 4.95, SpeedViolations = 0, TotalTrips = 184 },
                    new TmsDriver { Id = 5, DriverCode = "DRV-TRD-105", FullName = "Deepak More", Phone = "+91 98900 55410", LicenseNo = "DL-MH46-2020-11904", LicenseValidUntil = "2030-07-08", MedicalValidUntil = "2027-11-30", AssignedVehicleNo = "MH-46-GL-3305", DutyStatus = "Rest Period", SafetyScore = 4.8, SpeedViolations = 0, TotalTrips = 127 }
                });

                _trips.AddRange(new[]
                {
                    new TmsTrip { Id = 1, TripNo = "TRP-2026-401", BiltyNo = "LR-OUT-2026-001", EWayBillNo = "EWB-24100991105", ContainerNo = "MSKU8841203", SealNo = "JNPA-SL-8841", VehicleNo = "MH-43-PQ-8890", DriverName = "Imran Shaikh", Transporter = "Maersk Cold Fleet", CargoDesc = "Thompson Seedless Grapes (Export EU)", NetWeightMt = 18.4, Origin = "Trident Cold CFS, Panvel", Destination = "JNPA NSFT Terminal (Berth 4)", RouteCorridor = "NH-348 JNPA Express", DistanceKm = 32, ProgressPct = 76, EtaHours = 0.6, CurrentTempC = 1.7, TargetTempC = 1.5, FreightAmount = 18500, PaymentMode = "TBB (Export LUT)", ShippingLine = "Maersk Line", PortCutOff = "Today 22:00", Status = "In Transit", CreatedAt = now.AddHours(-3) },
                    new TmsTrip { Id = 2, TripNo = "TRP-2026-402", BiltyNo = "LR-IN-2026-001", EWayBillNo = "EWB-24100988712", ContainerNo = "HLXU4412098", SealNo = "TRD-SL-4412", VehicleNo = "MH-15-TR-4821", DriverName = "Santosh Gaikwad", Transporter = "Bharat Cold Carriers", CargoDesc = "Royal Gala Apples (1120 Boxes)", NetWeightMt = 14.2, Origin = "Nashik Packhouse Unit 1", Destination = "Trident Cold CFS, Panvel", RouteCorridor = "NH-160 / Samruddhi Spur", DistanceKm = 168, ProgressPct = 44, EtaHours = 2.4, CurrentTempC = 2.2, TargetTempC = 2.0, FreightAmount = 32000, PaymentMode = "Paid", ShippingLine = "Hapag-Lloyd", PortCutOff = "Tomorrow 18:00", Status = "In Transit", CreatedAt = now.AddHours(-4) },
                    new TmsTrip { Id = 3, TripNo = "TRP-2026-403", BiltyNo = "LR-OUT-2026-002", EWayBillNo = "EWB-24100991244", ContainerNo = "MSCU7720145", SealNo = "MSC-SL-7720", VehicleNo = "MH-12-AB-1234", DriverName = "Rajesh Verma", Transporter = "Prosper Agro Fleet", CargoDesc = "Nagpur Mandarin Oranges (800 Boxes)", NetWeightMt = 12.6, Origin = "Trident Cold CFS, Panvel", Destination = "JNPA BMCT Gate 3", RouteCorridor = "NH-348 Port Corridor", DistanceKm = 28, ProgressPct = 95, EtaHours = 0.2, CurrentTempC = 6.3, TargetTempC = 4.0, FreightAmount = 16200, PaymentMode = "To Pay (5% GST RCM)", ShippingLine = "MSC", PortCutOff = "Today 19:30", Status = "At Port Gate", CreatedAt = now.AddHours(-5) },
                    new TmsTrip { Id = 4, TripNo = "TRP-2026-404", BiltyNo = "LR-OUT-2026-003", EWayBillNo = "EWB-24100991401", ContainerNo = "CMAU9012541", SealNo = "CMA-SL-9012", VehicleNo = "MH-04-RF-7710", DriverName = "Vikram Jadhav", Transporter = "Sahyadri Reefer Lines", CargoDesc = "Frozen Green Peas (IQF Export)", NetWeightMt = 21.0, Origin = "Nashik Packhouse Unit 2", Destination = "JNPA GTI Terminal", RouteCorridor = "NH-160 / Panvel Bypass", DistanceKm = 185, ProgressPct = 0, EtaHours = 5.5, CurrentTempC = -17.8, TargetTempC = -18.0, FreightAmount = 41500, PaymentMode = "TBB (Export LUT)", ShippingLine = "CMA CGM", PortCutOff = "Tomorrow 14:00", Status = "Planned", CreatedAt = now.AddHours(-1) },
                    new TmsTrip { Id = 5, TripNo = "TRP-2026-399", BiltyNo = "LR-OUT-2026-000", EWayBillNo = "EWB-24100987119", ContainerNo = "OOLU5521009", SealNo = "OOL-SL-5521", VehicleNo = "MH-46-GL-3305", DriverName = "Deepak More", Transporter = "Trident Own Fleet", CargoDesc = "Alphonso Mango Pulp (Export Lot)", NetWeightMt = 9.4, Origin = "Panvel Cold CFS", Destination = "JNPA NSICT Terminal", RouteCorridor = "NH-348 JNPA Express", DistanceKm = 26, ProgressPct = 100, EtaHours = 0, CurrentTempC = 3.0, TargetTempC = 3.0, FreightAmount = 12800, PaymentMode = "Paid", ShippingLine = "OOCL", PortCutOff = "Cleared", Status = "ePOD Verified", EpodReceiver = "S. Kulkarni (NSICT Gate Officer)", EpodNotes = "Seal verified intact, temp log downloaded (-0.1°C variance)", SealIntact = true, EpodVerifiedAt = now.AddHours(-6), CreatedAt = now.AddHours(-10) }
                });

                _geofences.AddRange(new[]
                {
                    new TmsGeofence { Id = 1, Code = "GEO-NSK-PKH", Name = "Nashik Packhouse & Intake Hub", ZoneType = "Packhouse", Lat = 19.9975, Lng = 73.7898, RadiusMeters = 600, VehiclesInside = 3, AlertOnBreach = true, Status = "Active" },
                    new TmsGeofence { Id = 2, Code = "GEO-PNV-CFS", Name = "Trident Panvel Cold CFS Yard", ZoneType = "Cold CFS", Lat = 18.9894, Lng = 73.1175, RadiusMeters = 850, VehiclesInside = 5, AlertOnBreach = true, Status = "Active" },
                    new TmsGeofence { Id = 3, Code = "GEO-NH160-CHK", Name = "Kasara Ghat Highway Checkpoint", ZoneType = "Highway Checkpoint", Lat = 19.6967, Lng = 73.5326, RadiusMeters = 450, VehiclesInside = 1, AlertOnBreach = false, Status = "Active" },
                    new TmsGeofence { Id = 4, Code = "GEO-JNPA-PORT", Name = "JNPA Port Terminal (NSFT / BMCT / GTI)", ZoneType = "Port Terminal", Lat = 18.9499, Lng = 72.9512, RadiusMeters = 1200, VehiclesInside = 2, AlertOnBreach = true, Status = "Active" }
                });

                _alerts.AddRange(new[]
                {
                    new TmsAlert { Id = 1, AlertType = "TEMP_EXCURSION", Severity = "CRITICAL", VehicleNo = "MH-12-AB-1234", TripNo = "TRP-2026-403", Title = "Reefer Temp Deviation (+2.3°C above target)", Description = "Container MSCU7720145 at 6.3°C (Target: 4.0°C) while queued at JNPA BMCT Gate 3. Genset check advised.", Resolved = false, CreatedAt = now.AddMinutes(-18) },
                    new TmsAlert { Id = 2, AlertType = "PORT_CONGESTION", Severity = "WARNING", VehicleNo = "MH-12-AB-1234", TripNo = "TRP-2026-403", Title = "JNPA Gate 3 Congestion (Avg Wait 42 min)", Description = "Port queue buildup ahead of 19:30 vessel cut-off. Priority reefer slot requested via PCS 1x.", Resolved = false, CreatedAt = now.AddMinutes(-34) },
                    new TmsAlert { Id = 3, AlertType = "GEOFENCE_EXIT", Severity = "INFO", VehicleNo = "MH-43-PQ-8890", TripNo = "TRP-2026-401", Title = "Cold CFS Geofence Exit Logged", Description = "Vehicle cleared Panvel Cold CFS Out-Gate with verified seal JNPA-SL-8841 and E-Way Bill EWB-24100991105.", Resolved = false, CreatedAt = now.AddMinutes(-52) },
                    new TmsAlert { Id = 4, AlertType = "SPEED_WARNING", Severity = "WARNING", VehicleNo = "MH-15-TR-4821", TripNo = "TRP-2026-402", Title = "Ghat Section Speed Advisory (48 km/h)", Description = "Driver notified on Kasara Ghat descending gradient (limit 40 km/h).", Resolved = true, CreatedAt = now.AddHours(-2) }
                });

                _tradeLinks.AddRange(new[]
                {
                    new TradeConnectivityLink { Id = 1, SystemCode = "JNPA-TOS", Name = "JNPA Port Terminal (NSFT / BMCT / GTI)", Category = "Port System", Endpoint = "https://tos-edi.jnpa.gov.in/api/v2/eir", Protocol = "REST / EDIFACT", Status = "Connected", MessagesToday = 148, LastPayloadSummary = "EIR Form 13 accepted for MSKU8841203 (Cut-off 22:00)", LastSyncedAt = now.AddMinutes(-3) },
                    new TradeConnectivityLink { Id = 2, SystemCode = "PCS-1X", Name = "Port Community System (PCS 1x)", Category = "PCS 1x", Endpoint = "https://pcs1x.ipa.gov.in/v1/messages", Protocol = "XML / JSON", Status = "Connected", MessagesToday = 92, LastPayloadSummary = "Gate-In advice VCN-2026-8812 acknowledged", LastSyncedAt = now.AddMinutes(-7) },
                    new TradeConnectivityLink { Id = 3, SystemCode = "ICEGATE", Name = "ICEGATE / Indian Customs (LEO & SB)", Category = "Customs", Endpoint = "https://icegate.gov.in/edi/shipping-bill", Protocol = "EDI / SFTP", Status = "Connected", MessagesToday = 64, LastPayloadSummary = "LEO granted for SB-8841902 (EuroFresh Grapes)", LastSyncedAt = now.AddMinutes(-12) },
                    new TradeConnectivityLink { Id = 4, SystemCode = "LINE-EDI", Name = "Shipping Lines (Maersk / MSC / CMA / Hapag)", Category = "Shipping Line", Endpoint = "https://dcsa.maersk-msc-hub.io/track/v2", Protocol = "DCSA REST API", Status = "Connected", MessagesToday = 215, LastPayloadSummary = "Vessel MV Maersk Sentosa ETA revised +1.5h", LastSyncedAt = now.AddMinutes(-5) },
                    new TradeConnectivityLink { Id = 5, SystemCode = "FASTAG-GPS", Name = "FASTag & AIS-140 Satellite Telematics", Category = "Telematics", Endpoint = "https://netc.npci.org.in/telematics/v1", Protocol = "Webhook / MQTT", Status = "Connected", MessagesToday = 1840, LastPayloadSummary = "Toll debit & GPS ping received for MH-43-PQ-8890", LastSyncedAt = now.AddMinutes(-1) },
                    new TradeConnectivityLink { Id = 6, SystemCode = "TRANS-NET", Name = "Transporter Partner Portal & E-Way Bill", Category = "Transporters", Endpoint = "https://ewaybillgst.gov.in/api/v1.03", Protocol = "NIC REST API", Status = "Connected", MessagesToday = 38, LastPayloadSummary = "Part-B updated for EWB-24100991105", LastSyncedAt = now.AddMinutes(-15) }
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
                    totalVehicles = _vehicles.Count,
                    inTransitCount = _trips.Count(t => t.Status == "In Transit" || t.Status == "At Port Gate"),
                    plannedCount = _trips.Count(t => t.Status == "Planned" || t.Status == "Dispatched"),
                    epodPending = _trips.Count(t => t.Status == "Delivered" || t.Status == "At Port Gate"),
                    epodVerified = _trips.Count(t => t.Status == "ePOD Verified"),
                    activeAlerts = _alerts.Count(a => !a.Resolved),
                    criticalAlerts = _alerts.Count(a => !a.Resolved && a.Severity == "CRITICAL"),
                    connectedTradeSystems = _tradeLinks.Count(l => l.Status == "Connected"),
                    totalTradeSystems = _tradeLinks.Count,
                    onTimePct = 88.4
                });
            }
        }

        [HttpGet("vehicles")]
        public IActionResult GetVehicles()
        {
            lock (_lock) { return Ok(_vehicles); }
        }

        [HttpPost("vehicles")]
        public IActionResult AddVehicle([FromBody] TmsVehicle v)
        {
            lock (_lock)
            {
                v.Id = ++_seq;
                v.LastPing = DateTime.UtcNow;
                if (string.IsNullOrWhiteSpace(v.Status)) v.Status = "Available";
                _vehicles.Insert(0, v);
                return Ok(v);
            }
        }

        [HttpGet("drivers")]
        public IActionResult GetDrivers()
        {
            lock (_lock) { return Ok(_drivers); }
        }

        [HttpPost("drivers")]
        public IActionResult AddDriver([FromBody] TmsDriver d)
        {
            lock (_lock)
            {
                d.Id = ++_seq;
                if (string.IsNullOrWhiteSpace(d.DriverCode)) d.DriverCode = $"DRV-TRD-{d.Id}";
                _drivers.Insert(0, d);
                return Ok(d);
            }
        }

        [HttpGet("trips")]
        public IActionResult GetTrips()
        {
            lock (_lock) { return Ok(_trips.OrderByDescending(t => t.CreatedAt).ToList()); }
        }

        [HttpPost("trips")]
        public IActionResult CreateTrip([FromBody] TmsTrip t)
        {
            lock (_lock)
            {
                t.Id = ++_seq;
                t.TripNo = $"TRP-2026-{t.Id}";
                if (string.IsNullOrWhiteSpace(t.EWayBillNo)) t.EWayBillNo = $"EWB-2410099{t.Id}";
                if (string.IsNullOrWhiteSpace(t.SealNo)) t.SealNo = $"TRD-SL-{t.Id}";
                if (string.IsNullOrWhiteSpace(t.Status)) t.Status = "Planned";
                t.CreatedAt = DateTime.UtcNow;
                _trips.Insert(0, t);
                return Ok(t);
            }
        }

        [HttpPost("trips/{id}/advance")]
        public IActionResult AdvanceTrip(int id)
        {
            lock (_lock)
            {
                var trip = _trips.FirstOrDefault(x => x.Id == id);
                if (trip == null) return NotFound();
                switch (trip.Status)
                {
                    case "Planned":
                        trip.Status = "Dispatched"; trip.ProgressPct = 15; break;
                    case "Dispatched":
                        trip.Status = "In Transit"; trip.ProgressPct = 55; break;
                    case "In Transit":
                        trip.Status = "At Port Gate"; trip.ProgressPct = 90; trip.EtaHours = 0.2; break;
                    case "At Port Gate":
                        trip.Status = "Delivered"; trip.ProgressPct = 100; trip.EtaHours = 0; break;
                    case "Delivered":
                        trip.Status = "ePOD Verified"; trip.ProgressPct = 100; trip.EpodVerifiedAt = DateTime.UtcNow;
                        if (string.IsNullOrWhiteSpace(trip.EpodReceiver)) trip.EpodReceiver = "Port Gate Officer";
                        break;
                }
                return Ok(trip);
            }
        }

        [HttpPost("trips/{id}/epod")]
        public IActionResult RecordEpod(int id, [FromBody] EpodRequest req)
        {
            lock (_lock)
            {
                var trip = _trips.FirstOrDefault(x => x.Id == id);
                if (trip == null) return NotFound();
                trip.Status = "ePOD Verified";
                trip.ProgressPct = 100;
                trip.EtaHours = 0;
                trip.EpodReceiver = string.IsNullOrWhiteSpace(req.ReceiverName) ? "Consignee Receiver" : req.ReceiverName;
                trip.EpodNotes = req.Notes;
                trip.SealIntact = req.SealIntact;
                trip.EpodVerifiedAt = DateTime.UtcNow;
                return Ok(trip);
            }
        }

        [HttpGet("geofences")]
        public IActionResult GetGeofences()
        {
            lock (_lock) { return Ok(_geofences); }
        }

        [HttpGet("alerts")]
        public IActionResult GetAlerts()
        {
            lock (_lock) { return Ok(_alerts.OrderBy(a => a.Resolved).ThenByDescending(a => a.CreatedAt).ToList()); }
        }

        [HttpPost("alerts/{id}/resolve")]
        public IActionResult ResolveAlert(int id)
        {
            lock (_lock)
            {
                var alert = _alerts.FirstOrDefault(x => x.Id == id);
                if (alert == null) return NotFound();
                alert.Resolved = true;
                return Ok(alert);
            }
        }

        [HttpGet("trade-links")]
        public IActionResult GetTradeLinks()
        {
            lock (_lock) { return Ok(_tradeLinks); }
        }

        [HttpPost("trade-links/{id}/sync")]
        public IActionResult SyncTradeLink(int id)
        {
            lock (_lock)
            {
                var link = _tradeLinks.FirstOrDefault(x => x.Id == id);
                if (link == null) return NotFound();
                link.MessagesToday += 1;
                link.LastSyncedAt = DateTime.UtcNow;
                link.Status = "Connected";
                link.LastPayloadSummary = $"Manual sync OK at {DateTime.Now:HH:mm:ss} — 0 pending errors";
                return Ok(link);
            }
        }
    }
}
