package com.opentms.controller;

import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.*;

import java.time.LocalDateTime;
import java.util.*;

@RestController
@RequestMapping("/api/v1/telematics")
@CrossOrigin(origins = "*")
public class GpsGeofenceController {

    @GetMapping("/live-vehicles")
    public ResponseEntity<Map<String, Object>> getLiveVehicles() {
        List<Map<String, Object>> vehicles = new ArrayList<>();

        Map<String, Object> v1 = new HashMap<>();
        v1.put("vehicleNumber", "OD-09-EQ-4491");
        v1.put("biltyNumber", "BLT-MINE-2026-9041");
        v1.put("driverName", "Rajesh Mohanty");
        v1.put("cargoType", "Iron Ore Lumps (32.3 MT)");
        v1.put("currentLat", 21.8210);
        v1.put("currentLng", 85.3540);
        v1.put("speedKmh", 38);
        v1.put("fuelPercent", 85);
        v1.put("currentGeofence", "Automated RFID Weighbridge Gate 1");
        v1.put("geofenceStatus", "INSIDE_GEOFENCE");
        v1.put("etaDestinationHours", 4.2);
        v1.put("routeOrigin", "Barbil Iron Pit Alpha");
        v1.put("routeDestination", "Angul Industrial Pellet Plant");
        v1.put("status", "IN_TRANSIT");
        v1.put("lastPingTime", LocalDateTime.now().toString());
        vehicles.add(v1);

        Map<String, Object> v2 = new HashMap<>();
        v2.put("vehicleNumber", "JH-04-TR-9921");
        v2.put("biltyNumber", "BLT-MINE-2026-9042");
        v2.put("driverName", "Gurmit Singh");
        v2.put("cargoType", "Thermal Coal Grade G11 (36.2 MT)");
        v2.put("currentLat", 24.8100);
        v2.put("currentLng", 87.2400);
        v2.put("speedKmh", 52);
        v2.put("fuelPercent", 68);
        v2.put("currentGeofence", "NH-80 Highway Corridor");
        v2.put("geofenceStatus", "OUTSIDE_MINE_GEOFENCE");
        v2.put("etaDestinationHours", 2.1);
        v2.put("routeOrigin", "Rajmahal Open Cast Mine");
        v2.put("routeDestination", "NTPC Farakka Power Siding");
        v2.put("status", "IN_TRANSIT");
        v2.put("lastPingTime", LocalDateTime.now().toString());
        vehicles.add(v2);

        Map<String, Object> v3 = new HashMap<>();
        v3.put("vehicleNumber", "CG-17-AB-5531");
        v3.put("biltyNumber", "BLT-MINE-2026-9043");
        v3.put("driverName", "Dharamveer Verma");
        v3.put("cargoType", "Iron Ore Fines (35.3 MT)");
        v3.put("currentLat", 17.6868);
        v3.put("currentLng", 83.2185);
        v3.put("speedKmh", 0);
        v3.put("fuelPercent", 42);
        v3.put("currentGeofence", "Visakhapatnam Port Berth 5 Geofence");
        v3.put("geofenceStatus", "INSIDE_DESTINATION");
        v3.put("etaDestinationHours", 0.0);
        v3.put("routeOrigin", "Bailadila Deposit 14 Pit");
        v3.put("routeDestination", "Visakhapatnam Port Berth 5");
        v3.put("status", "UNLOADED_POD");
        v3.put("lastPingTime", LocalDateTime.now().toString());
        vehicles.add(v3);

        Map<String, Object> res = new HashMap<>();
        res.put("data", vehicles);
        return ResponseEntity.ok(res);
    }

    @GetMapping("/alerts")
    public ResponseEntity<Map<String, Object>> getGeofenceAlerts() {
        List<Map<String, Object>> alerts = new ArrayList<>();

        Map<String, Object> a1 = new HashMap<>();
        a1.put("id", "alt-101");
        a1.put("type", "GEOFENCE_EXIT");
        a1.put("severity", "INFO");
        a1.put("vehicleNumber", "OD-09-EQ-4491");
        a1.put("title", "Mine Site Gate Exit Event");
        a1.put("description", "Vehicle cleared Weighbridge Outbound & exited Barbil Mine Lease Boundary ML-OD-2018-8812.");
        a1.put("timestamp", "10 Mins ago");
        alerts.add(a1);

        Map<String, Object> a2 = new HashMap<>();
        a2.put("id", "alt-102");
        a2.put("type", "SPEED_WARNING");
        a2.put("severity", "WARNING");
        a2.put("vehicleNumber", "JH-04-TR-9921");
        a2.put("title", "Mine Pit Speed Limit Exceeded (38 Km/h vs 30 Km/h Limit)");
        a2.put("description", "Overspeeding logged near Pit Haul Road Ramp 3. Driver notified via GPS In-Cab Buzzer.");
        a2.put("timestamp", "25 Mins ago");
        alerts.add(a2);

        Map<String, Object> a3 = new HashMap<>();
        a3.put("id", "alt-103");
        a3.put("type", "UNAUTHORIZED_STOP");
        a3.put("severity", "CAUTION");
        a3.put("vehicleNumber", "OR-04-XX-1120");
        a3.put("title", "Route Deviation / Prolonged Idle on NH-520");
        a3.put("description", "Vehicle stationary for > 20 mins outside authorized mineral corridor.");
        a3.put("timestamp", "45 Mins ago");
        alerts.add(a3);

        Map<String, Object> res = new HashMap<>();
        res.put("data", alerts);
        return ResponseEntity.ok(res);
    }
}
