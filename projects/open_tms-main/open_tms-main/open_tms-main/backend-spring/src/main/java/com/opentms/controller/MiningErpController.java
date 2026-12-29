package com.opentms.controller;

import com.opentms.entity.*;
import com.opentms.repository.*;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.*;

import java.time.LocalDate;
import java.time.LocalDateTime;
import java.util.*;

@RestController
@RequestMapping("/api/v1/mining")
@CrossOrigin(origins = "*")
public class MiningErpController {

    private final MiningSiteRepository siteRepository;
    private final MiningMachineryRepository machineryRepository;
    private final DriverRepository driverRepository;
    private final MiningStockpileRepository stockpileRepository;

    public MiningErpController(MiningSiteRepository siteRepository,
                               MiningMachineryRepository machineryRepository,
                               DriverRepository driverRepository,
                               MiningStockpileRepository stockpileRepository) {
        this.siteRepository = siteRepository;
        this.machineryRepository = machineryRepository;
        this.driverRepository = driverRepository;
        this.stockpileRepository = stockpileRepository;
    }

    @GetMapping("/dashboard-summary")
    public ResponseEntity<Map<String, Object>> getMiningDashboard() {
        Map<String, Object> map = new HashMap<>();
        map.put("totalTonnageMinedTodayMt", 14250.0);
        map.put("totalTonnageDispatchedTodayMt", 11840.0);
        map.put("activeTippersOnHaulage", 68);
        map.put("activeExcavatorsOperating", 14);
        map.put("averageCycleTurnAroundHours", 1.85);
        map.put("stockpileReserveMt", 425800.0);
        map.put("fuelConsumedTodayLiters", 8420.0);
        map.put("activeGeofenceBreaches", 0);
        map.put("activeEravannaPermits", 184);
        return ResponseEntity.ok(map);
    }

    @GetMapping("/stockpiles")
    public ResponseEntity<Map<String, Object>> getStockpiles() {
        List<MiningStockpileEntity> list = stockpileRepository.findAll();
        if (list.isEmpty()) {
            list = Arrays.asList(
                new MiningStockpileEntity("stk-1", "STK-IRON-CLO-01", "Iron Ore Calibrated Lumps (CLO 10-40mm)", "Fe 63.5% Premium",
                    "Stockpile Yard A (Crusher 1 Output)", 124500.0, 200000.0, 3.2, 4200.0, 3800.0, LocalDateTime.now()),
                new MiningStockpileEntity("stk-2", "STK-IRON-FINE-02", "Iron Ore High-Grade Fines (-10mm)", "Fe 62.2% Standard",
                    "Stockpile Yard B (Pellet Feed)", 185200.0, 300000.0, 5.8, 6100.0, 5200.0, LocalDateTime.now()),
                new MiningStockpileEntity("stk-3", "STK-COAL-G11-03", "Thermal Power Non-Coking Coal", "GCV 4200 Kcal/Kg (Grade G11)",
                    "Coal Storage Silo Yard 3", 68400.0, 150000.0, 9.4, 2800.0, 2100.0, LocalDateTime.now()),
                new MiningStockpileEntity("stk-4", "STK-LIME-BF-04", "Blast Furnace Flux Limestone", "CaO 49.5%, SiO2 2.1%",
                    "Limestone Quarry Stockpile 4", 47700.0, 100000.0, 1.8, 1150.0, 740.0, LocalDateTime.now())
            );
        }
        Map<String, Object> res = new HashMap<>();
        res.put("data", list);
        return ResponseEntity.ok(res);
    }

    @GetMapping("/machinery")
    public ResponseEntity<Map<String, Object>> getMachinery() {
        List<MiningMachineryEntity> list = machineryRepository.findAll();
        if (list.isEmpty()) {
            list = Arrays.asList(
                new MiningMachineryEntity("mac-1", "EXCAV-CAT-349-01", "HEMM-OD-09-01", "EXCAVATOR", "Caterpillar 349D2 L",
                    "Pit Alpha - Bench Level 4", "Ranjan Patra", 8420.5, 78, 38.5, 45.0,
                    LocalDate.now().plusMonths(8), LocalDate.now().plusMonths(6), LocalDate.now().plusMonths(4),
                    LocalDate.now().minusDays(12), 8500.0, "ACTIVE_HAULING", 21.8124, 85.3421, LocalDateTime.now()),
                new MiningMachineryEntity("mac-2", "DUMP-KOM-785-04", "OD-09-TR-4491", "DUMPER", "Komatsu HD785-7 (100 Ton)",
                    "Main Haul Road Sector 2", "Pradeep Naik", 11240.0, 64, 42.0, 100.0,
                    LocalDate.now().plusMonths(11), LocalDate.now().plusMonths(9), LocalDate.now().plusMonths(5),
                    LocalDate.now().minusDays(20), 11500.0, "ACTIVE_HAULING", 21.8156, 85.3489, LocalDateTime.now()),
                new MiningMachineryEntity("mac-3", "TIPPER-TATA-2830-10", "OD-09-EQ-4491", "TIPPER", "Tata Prima 2830.K (16 Cum)",
                    "Weighbridge Inbound Gate 1", "Rajesh Mohanty", 4820.0, 85, 2.4, 32.0,
                    LocalDate.now().plusMonths(5), LocalDate.now().plusMonths(4), LocalDate.now().plusMonths(3),
                    LocalDate.now().minusDays(5), 5000.0, "AT_WEIGHBRIDGE", 21.8210, 85.3540, LocalDateTime.now()),
                new MiningMachineryEntity("mac-4", "LOADER-VOLVO-L250", "HEMM-OD-09-08", "WHEEL_LOADER", "Volvo L250H (6.5 Cum)",
                    "Stockpile Yard A", "Manoj Tripathy", 6310.0, 52, 26.5, 35.0,
                    LocalDate.now().plusMonths(7), LocalDate.now().plusMonths(8), LocalDate.now().plusMonths(2),
                    LocalDate.now().minusDays(18), 6500.0, "ACTIVE_HAULING", 21.8180, 85.3465, LocalDateTime.now())
            );
        }
        Map<String, Object> res = new HashMap<>();
        res.put("data", list);
        return ResponseEntity.ok(res);
    }

    @GetMapping("/sites")
    public ResponseEntity<Map<String, Object>> getSites() {
        List<MiningSiteEntity> list = siteRepository.findAll();
        if (list.isEmpty()) {
            list = Arrays.asList(
                new MiningSiteEntity("ste-1", "GEO-PIT-ALPHA", "Barbil Iron Ore Pit Alpha (Extraction Zone)", "ML-OD-2018-8812",
                    "PIT", 21.8124, 85.3421, 800.0, "[[21.811,85.340],[21.814,85.340],[21.814,85.345],[21.811,85.345]]",
                    18, true, "OPERATIONAL", LocalDateTime.now()),
                new MiningSiteEntity("ste-2", "GEO-CRUSHER-01", "Primary Gyratory Crusher & Screening Plant", "ML-OD-2018-8812",
                    "CRUSHER", 21.8160, 85.3460, 350.0, "[[21.815,85.345],[21.817,85.345],[21.817,85.348],[21.815,85.348]]",
                    8, false, "OPERATIONAL", LocalDateTime.now()),
                new MiningSiteEntity("ste-3", "GEO-WEIGH-01", "Automated RFID Weighbridge & e-Ravanna Gate", "ML-OD-2018-8812",
                    "WEIGHBRIDGE_OUT", 21.8210, 85.3540, 200.0, "[[21.820,85.353],[21.822,85.353],[21.822,85.355],[21.820,85.355]]",
                    5, true, "OPERATIONAL", LocalDateTime.now()),
                new MiningSiteEntity("ste-4", "GEO-RAIL-SIDING", "Barbil Railway Siding Bulk Loading Terminal", "RL-OD-2020-04",
                    "RAIL_SIDING", 21.8300, 85.3700, 600.0, "[[21.828,85.368],[21.832,85.368],[21.832,85.372],[21.828,85.372]]",
                    12, false, "OPERATIONAL", LocalDateTime.now())
            );
        }
        Map<String, Object> res = new HashMap<>();
        res.put("data", list);
        return ResponseEntity.ok(res);
    }

    @GetMapping("/drivers")
    public ResponseEntity<Map<String, Object>> getDrivers() {
        List<DriverEntity> list = driverRepository.findAll();
        if (list.isEmpty()) {
            list = Arrays.asList(
                new DriverEntity("drv-1", "DRV-MINE-101", "Rajesh Mohanty", "+91 98610 12345", "DL-OD-2019-88123",
                    LocalDate.now().plusYears(3), "XXXX-XXXX-4412", "DGMS-PASS-9041", LocalDate.now().plusMonths(10),
                    "OD-09-EQ-4491", "ON_DUTY_HAULING", 4.9, 0, 1420, LocalDateTime.now()),
                new DriverEntity("drv-2", "DRV-MINE-102", "Pradeep Naik", "+91 94370 88912", "DL-OD-2018-44912",
                    LocalDate.now().plusYears(2), "XXXX-XXXX-9918", "DGMS-PASS-8842", LocalDate.now().plusMonths(8),
                    "OD-09-TR-4491", "ON_DUTY_HAULING", 4.8, 1, 980, LocalDateTime.now()),
                new DriverEntity("drv-3", "DRV-MINE-103", "Gurmit Singh", "+91 94311 55678", "DL-JH-2017-44012",
                    LocalDate.now().plusYears(4), "XXXX-XXXX-2234", "DGMS-PASS-7719", LocalDate.now().plusMonths(11),
                    "JH-04-TR-9921", "ON_DUTY_HAULING", 4.7, 2, 1840, LocalDateTime.now()),
                new DriverEntity("drv-4", "DRV-MINE-104", "Ranjan Patra", "+91 98612 99441", "DL-OD-2016-11094",
                    LocalDate.now().plusYears(1), "XXXX-XXXX-5561", "DGMS-PASS-6610", LocalDate.now().plusMonths(5),
                    "HEMM-OD-09-01", "ON_DUTY_HAULING", 4.95, 0, 2100, LocalDateTime.now())
            );
        }
        Map<String, Object> res = new HashMap<>();
        res.put("data", list);
        return ResponseEntity.ok(res);
    }
}
