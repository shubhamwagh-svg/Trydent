package com.opentms.controller;

import com.opentms.entity.OrderEntity;
import com.opentms.entity.ChallanEntity;
import com.opentms.repository.OrderRepository;
import com.opentms.repository.ChallanRepository;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.*;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.*;

@RestController
@RequestMapping("/api/v1")
@CrossOrigin(origins = "*")
public class TmsController {

    private final OrderRepository orderRepository;
    private final ChallanRepository challanRepository;

    public TmsController(OrderRepository orderRepository, ChallanRepository challanRepository) {
        this.orderRepository = orderRepository;
        this.challanRepository = challanRepository;
    }

    @GetMapping("/orders")
    public ResponseEntity<Map<String, Object>> getOrders() {
        List<OrderEntity> list = orderRepository.findAll();
        if (list.isEmpty()) {
            list = Arrays.asList(
                new OrderEntity("ord-1", "ORD-2026-BLR-8841", "LR-BLR-2026-9041",
                    "ABC Pharma & FMCG India Pvt Ltd", "29ABCDE1234F1Z5",
                    "XYZ Healthcare Distribution Ltd", "33XYZDE5678F1Z9",
                    "3002.90", "Bengaluru", "Chennai", 240, "CARTONS",
                    4200.0, 4500.0, new BigDecimal("35000"), "new", null),
                new OrderEntity("ord-2", "ORD-2026-BOM-9912", "LR-PUN-2026-8812",
                    "Tata Motors Component Supply", "27TATA1234F1Z1",
                    "Sanand Assembly Depot", "24TATA9912G1Z8",
                    "8708.29", "Pune", "Ahmedabad", 18, "PALLETS",
                    8500.0, 8900.0, new BigDecimal("60000"), "pending", null)
            );
        }
        Map<String, Object> response = new HashMap<>();
        response.put("data", list);
        return ResponseEntity.ok(response);
    }

    @GetMapping("/challans")
    public ResponseEntity<Map<String, Object>> getChallans() {
        List<ChallanEntity> list = challanRepository.findAll();
        if (list.isEmpty()) {
            list = Arrays.asList(
                new ChallanEntity("chl-1", "DC-BLR-2026-9041", "LR-BLR-2026-9041",
                    LocalDate.of(2026, 7, 27), "KA-01-EQ-4491", "Ramesh Kumar", "+91 98765 43210",
                    "DL-KA-2019-88123", "Royal India Transports (GTA)", "Bengaluru Peenya Hub",
                    "Chennai Guindy Warehouse", "EWAY-2901-8841-9012", 240, 4500.0,
                    new BigDecimal("35000"), "To Pay", "ISSUED"),
                new ChallanEntity("chl-2", "DC-PUN-2026-8812", "LR-PUN-2026-8812",
                    LocalDate.of(2026, 7, 26), "MH-12-PQ-9876", "Suresh Patil", "+91 91234 56789",
                    "DL-MH-2018-99412", "VRL Logistics Hub", "Pune Chakan Zone",
                    "Ahmedabad Sanand Depot", "EWAY-2702-9912-4410", 18, 8900.0,
                    new BigDecimal("60000"), "Paid", "ISSUED")
            );
        }
        Map<String, Object> response = new HashMap<>();
        response.put("data", list);
        return ResponseEntity.ok(response);
    }
}
