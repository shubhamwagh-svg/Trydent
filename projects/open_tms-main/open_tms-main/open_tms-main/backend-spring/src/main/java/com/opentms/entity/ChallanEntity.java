package com.opentms.entity;

import jakarta.persistence.*;
import lombok.Data;
import lombok.NoArgsConstructor;
import lombok.AllArgsConstructor;
import java.math.BigDecimal;
import java.time.LocalDate;

@Entity
@Table(name = "tms_lorry_receipts")
@Data
@NoArgsConstructor
@AllArgsConstructor
public class ChallanEntity {
    @Id
    @GeneratedValue(strategy = GenerationType.UUID)
    private String id;

    @Column(name = "challan_no", nullable = false, unique = true)
    private String challanNo;

    @Column(name = "lr_number")
    private String lrNumber;

    @Column(name = "date")
    private LocalDate date;

    @Column(name = "vehicle_no")
    private String vehicleNo;

    @Column(name = "driver_name")
    private String driverName;

    @Column(name = "driver_phone")
    private String driverPhone;

    @Column(name = "driver_dl")
    private String driverDl;

    @Column(name = "transporter_name")
    private String transporterName;

    @Column(name = "from_branch")
    private String fromBranch;

    @Column(name = "to_branch")
    private String toBranch;

    @Column(name = "eway_bill_no")
    private String ewayBillNo;

    @Column(name = "total_packages")
    private Integer totalPackages;

    @Column(name = "total_weight_kg")
    private Double totalWeightKg;

    @Column(name = "freight_amount")
    private BigDecimal freightAmount;

    @Column(name = "payment_terms")
    private String paymentTerms; // Paid / To Pay / Billed

    @Column(name = "status")
    private String status;
}
