package com.opentms.entity;

import jakarta.persistence.*;
import lombok.Data;
import lombok.NoArgsConstructor;
import lombok.AllArgsConstructor;
import java.math.BigDecimal;
import java.time.LocalDateTime;

@Entity
@Table(name = "tms_orders")
@Data
@NoArgsConstructor
@AllArgsConstructor
public class OrderEntity {
    @Id
    @GeneratedValue(strategy = GenerationType.UUID)
    private String id;

    @Column(name = "order_number", nullable = false, unique = true)
    private String orderNumber;

    @Column(name = "lr_number")
    private String lrNumber;

    @Column(name = "consignor_name")
    private String consignorName;

    @Column(name = "consignor_gstin")
    private String consignorGstin;

    @Column(name = "consignee_name")
    private String consigneeName;

    @Column(name = "consignee_gstin")
    private String consigneeGstin;

    @Column(name = "hsn_code")
    private String hsnCode;

    @Column(name = "origin_city")
    private String originCity;

    @Column(name = "destination_city")
    private String destinationCity;

    @Column(name = "package_quantity")
    private Integer packageQuantity;

    @Column(name = "package_type")
    private String packageType;

    @Column(name = "actual_weight_kg")
    private Double actualWeightKg;

    @Column(name = "charge_weight_kg")
    private Double chargeWeightKg;

    @Column(name = "total_amount")
    private BigDecimal totalAmount;

    @Column(name = "status")
    private String status;

    @Column(name = "created_at")
    private LocalDateTime createdAt = LocalDateTime.now();
}
