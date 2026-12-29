package com.opentms.entity;

import jakarta.persistence.*;
import lombok.Data;
import lombok.NoArgsConstructor;
import lombok.AllArgsConstructor;
import java.time.LocalDateTime;

@Entity
@Table(name = "wms_gate_entries")
@Data
@NoArgsConstructor
@AllArgsConstructor
public class GateEntryEntity {
    @Id
    @GeneratedValue(strategy = GenerationType.UUID)
    private String id;

    @Column(name = "token_no", nullable = false, unique = true)
    private String tokenNo;

    @Column(name = "vehicle_no")
    private String vehicleNo;

    @Column(name = "driver_name")
    private String driverName;

    @Column(name = "driver_dl")
    private String driverDl;

    @Column(name = "gross_weight_kg")
    private Double grossWeightKg;

    @Column(name = "tare_weight_kg")
    private Double tareWeightKg;

    @Column(name = "net_weight_kg")
    private Double netWeightKg;

    @Column(name = "dock_number")
    private String dockNumber;

    @Column(name = "status")
    private String status;

    @Column(name = "created_at")
    private LocalDateTime createdAt = LocalDateTime.now();
}
