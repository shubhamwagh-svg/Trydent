package com.opentms.controller;

import com.opentms.entity.GateEntryEntity;
import com.opentms.repository.GateEntryRepository;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.*;

import java.time.LocalDateTime;
import java.util.*;

@RestController
@RequestMapping("/api/v1/wms")
@CrossOrigin(origins = "*")
public class WmsController {

    private final GateEntryRepository gateEntryRepository;

    public WmsController(GateEntryRepository gateEntryRepository) {
        this.gateEntryRepository = gateEntryRepository;
    }

    @GetMapping("/gate-entries")
    public ResponseEntity<Map<String, Object>> getGateEntries() {
        List<GateEntryEntity> list = gateEntryRepository.findAll();
        if (list.isEmpty()) {
            list = Arrays.asList(
                new GateEntryEntity("ge-1", "TOKEN-2026-BLR-001", "KA-01-EQ-4491",
                    "Ramesh Kumar", "DL-KA-2019-88123", 18500.0, 14000.0, 4500.0,
                    "DOCK-A01", "IN_PROCESS", LocalDateTime.now()),
                new GateEntryEntity("ge-2", "TOKEN-2026-BLR-002", "MH-12-PQ-9876",
                    "Suresh Patil", "DL-MH-2018-99412", 24900.0, 16000.0, 8900.0,
                    "DOCK-B04", "COMPLETED", LocalDateTime.now().minusHours(2))
            );
        }
        Map<String, Object> response = new HashMap<>();
        response.put("data", list);
        return ResponseEntity.ok(response);
    }
}
