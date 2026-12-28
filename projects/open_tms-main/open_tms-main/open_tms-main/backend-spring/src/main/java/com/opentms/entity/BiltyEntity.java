package com.opentms.entity;

import jakarta.persistence.*;
import java.math.BigDecimal;
import java.time.LocalDate;
import java.time.LocalDateTime;

@Entity
@Table(name = "tms_bilty_records")
public class BiltyEntity {

    @Id
    private String id;

    @Column(name = "bilty_number", nullable = false, unique = true)
    private String biltyNumber; // e.g. BLT-MINE-2026-9041

    @Column(name = "lr_number", nullable = false, unique = true)
    private String lrNumber; // e.g. LR-OD-2026-8812

    @Column(name = "eway_bill_no")
    private String ewayBillNo; // e.g. EWAY-2901-8841-9012

    @Column(name = "eravanna_pass_no")
    private String eravannaPassNo; // e.g. MTP-OR-2026-77341 (Mineral Transit Pass)

    @Column(name = "issue_date")
    private LocalDate issueDate;

    // Consignor (Shipper / Mine Owner)
    @Column(name = "consignor_name", nullable = false)
    private String consignorName;

    @Column(name = "consignor_gstin", nullable = false)
    private String consignorGstin;

    @Column(name = "origin_location", nullable = false)
    private String originLocation; // e.g. Barbil Iron Ore Pit Alpha (Odisha)

    // Consignee (Receiver / Plant / Port)
    @Column(name = "consignee_name", nullable = false)
    private String consigneeName;

    @Column(name = "consignee_gstin", nullable = false)
    private String consigneeGstin;

    @Column(name = "destination_location", nullable = false)
    private String destinationLocation; // e.g. Paradeep Pellet Plant (Odisha)

    // Transporter & GTA
    @Column(name = "transporter_name", nullable = false)
    private String transporterName;

    @Column(name = "transporter_gstin")
    private String transporterGstin;

    // Commodity & Mining Mineral Details
    @Column(name = "commodity_type")
    private String commodityType; // e.g. Iron Ore Fines 62% Fe, Coal Grade G11, FMCG Pallets

    @Column(name = "hsn_code")
    private String hsnCode; // e.g. 260111, 270112

    @Column(name = "mineral_grade")
    private String mineralGrade; // e.g. Fe 62.5% High Grade

    // Weighbridge & Quantity
    @Column(name = "gross_weight_mt")
    private Double grossWeightMt;

    @Column(name = "tare_weight_mt")
    private Double tareWeightMt;

    @Column(name = "net_weight_mt")
    private Double netWeightMt;

    @Column(name = "weighbridge_slip_no")
    private String weighbridgeSlipNo;

    // Vehicle & Driver Details
    @Column(name = "vehicle_number", nullable = false)
    private String vehicleNumber; // e.g. OD-09-AB-7845

    @Column(name = "vehicle_type")
    private String vehicleType; // e.g. 10-Tyre Tipper, Dumper, Multi-Axle Trailer

    @Column(name = "driver_name")
    private String driverName;

    @Column(name = "driver_phone")
    private String driverPhone;

    @Column(name = "driver_dl")
    private String driverDl;

    // Freight & Financial Terms
    @Column(name = "freight_rate_per_mt")
    private BigDecimal freightRatePerMt;

    @Column(name = "base_freight_amount", precision = 15, scale = 2)
    private BigDecimal baseFreightAmount;

    @Column(name = "hamali_loading_charges", precision = 15, scale = 2)
    private BigDecimal hamaliLoadingCharges;

    @Column(name = "bilty_charges", precision = 15, scale = 2)
    private BigDecimal biltyCharges;

    @Column(name = "toll_surcharge", precision = 15, scale = 2)
    private BigDecimal tollSurcharge;

    @Column(name = "advance_paid", precision = 15, scale = 2)
    private BigDecimal advancePaid;

    @Column(name = "balance_to_pay", precision = 15, scale = 2)
    private BigDecimal balanceToPay;

    @Column(name = "payment_mode")
    private String paymentMode; // "To Pay (5% GST RCM)", "Paid", "To Be Billed (TBB)"

    @Column(name = "gst_rcm_applicable")
    private Boolean gstRcmApplicable;

    // Lifecycle Status
    @Column(name = "status")
    private String status; 
    // "DRAFT", "WEIGHED", "DISPATCHED", "GEOFENCE_EXIT", "IN_TRANSIT", "CHECKPOINT_CLEARED", "ARRIVED_DESTINATION", "UNLOADED_POD", "SETTLED"

    @Column(name = "pod_image_url")
    private String podImageUrl;

    @Column(name = "created_at")
    private LocalDateTime createdAt;

    public BiltyEntity() {}

    public BiltyEntity(String id, String biltyNumber, String lrNumber, String ewayBillNo, String eravannaPassNo,
                       LocalDate issueDate, String consignorName, String consignorGstin, String originLocation,
                       String consigneeName, String consigneeGstin, String destinationLocation,
                       String transporterName, String transporterGstin, String commodityType, String hsnCode,
                       String mineralGrade, Double grossWeightMt, Double tareWeightMt, Double netWeightMt,
                       String weighbridgeSlipNo, String vehicleNumber, String vehicleType, String driverName,
                       String driverPhone, String driverDl, BigDecimal freightRatePerMt, BigDecimal baseFreightAmount,
                       BigDecimal hamaliLoadingCharges, BigDecimal biltyCharges, BigDecimal tollSurcharge,
                       BigDecimal advancePaid, BigDecimal balanceToPay, String paymentMode, Boolean gstRcmApplicable,
                       String status, String podImageUrl, LocalDateTime createdAt) {
        this.id = id;
        this.biltyNumber = biltyNumber;
        this.lrNumber = lrNumber;
        this.ewayBillNo = ewayBillNo;
        this.eravannaPassNo = eravannaPassNo;
        this.issueDate = issueDate;
        this.consignorName = consignorName;
        this.consignorGstin = consignorGstin;
        this.originLocation = originLocation;
        this.consigneeName = consigneeName;
        this.consigneeGstin = consigneeGstin;
        this.destinationLocation = destinationLocation;
        this.transporterName = transporterName;
        this.transporterGstin = transporterGstin;
        this.commodityType = commodityType;
        this.hsnCode = hsnCode;
        this.mineralGrade = mineralGrade;
        this.grossWeightMt = grossWeightMt;
        this.tareWeightMt = tareWeightMt;
        this.netWeightMt = netWeightMt;
        this.weighbridgeSlipNo = weighbridgeSlipNo;
        this.vehicleNumber = vehicleNumber;
        this.vehicleType = vehicleType;
        this.driverName = driverName;
        this.driverPhone = driverPhone;
        this.driverDl = driverDl;
        this.freightRatePerMt = freightRatePerMt;
        this.baseFreightAmount = baseFreightAmount;
        this.hamaliLoadingCharges = hamaliLoadingCharges;
        this.biltyCharges = biltyCharges;
        this.tollSurcharge = tollSurcharge;
        this.advancePaid = advancePaid;
        this.balanceToPay = balanceToPay;
        this.paymentMode = paymentMode;
        this.gstRcmApplicable = gstRcmApplicable;
        this.status = status;
        this.podImageUrl = podImageUrl;
        this.createdAt = createdAt;
    }

    // Getters and Setters
    public String getId() { return id; }
    public void setId(String id) { this.id = id; }

    public String getBiltyNumber() { return biltyNumber; }
    public void setBiltyNumber(String biltyNumber) { this.biltyNumber = biltyNumber; }

    public String getLrNumber() { return lrNumber; }
    public void setLrNumber(String lrNumber) { this.lrNumber = lrNumber; }

    public String getEwayBillNo() { return ewayBillNo; }
    public void setEwayBillNo(String ewayBillNo) { this.ewayBillNo = ewayBillNo; }

    public String getEravannaPassNo() { return eravannaPassNo; }
    public void setEravannaPassNo(String eravannaPassNo) { this.eravannaPassNo = eravannaPassNo; }

    public LocalDate getIssueDate() { return issueDate; }
    public void setIssueDate(LocalDate issueDate) { this.issueDate = issueDate; }

    public String getConsignorName() { return consignorName; }
    public void setConsignorName(String consignorName) { this.consignorName = consignorName; }

    public String getConsignorGstin() { return consignorGstin; }
    public void setConsignorGstin(String consignorGstin) { this.consignorGstin = consignorGstin; }

    public String getOriginLocation() { return originLocation; }
    public void setOriginLocation(String originLocation) { this.originLocation = originLocation; }

    public String getConsigneeName() { return consigneeName; }
    public void setConsigneeName(String consigneeName) { this.consigneeName = consigneeName; }

    public String getConsigneeGstin() { return consigneeGstin; }
    public void setConsigneeGstin(String consigneeGstin) { this.consigneeGstin = consigneeGstin; }

    public String getDestinationLocation() { return destinationLocation; }
    public void setDestinationLocation(String destinationLocation) { this.destinationLocation = destinationLocation; }

    public String getTransporterName() { return transporterName; }
    public void setTransporterName(String transporterName) { this.transporterName = transporterName; }

    public String getTransporterGstin() { return transporterGstin; }
    public void setTransporterGstin(String transporterGstin) { this.transporterGstin = transporterGstin; }

    public String getCommodityType() { return commodityType; }
    public void setCommodityType(String commodityType) { this.commodityType = commodityType; }

    public String getHsnCode() { return hsnCode; }
    public void setHsnCode(String hsnCode) { this.hsnCode = hsnCode; }

    public String getMineralGrade() { return mineralGrade; }
    public void setMineralGrade(String mineralGrade) { this.mineralGrade = mineralGrade; }

    public Double getGrossWeightMt() { return grossWeightMt; }
    public void setGrossWeightMt(Double grossWeightMt) { this.grossWeightMt = grossWeightMt; }

    public Double getTareWeightMt() { return tareWeightMt; }
    public void setTareWeightMt(Double tareWeightMt) { this.tareWeightMt = tareWeightMt; }

    public Double getNetWeightMt() { return netWeightMt; }
    public void setNetWeightMt(Double netWeightMt) { this.netWeightMt = netWeightMt; }

    public String getWeighbridgeSlipNo() { return weighbridgeSlipNo; }
    public void setWeighbridgeSlipNo(String weighbridgeSlipNo) { this.weighbridgeSlipNo = weighbridgeSlipNo; }

    public String getVehicleNumber() { return vehicleNumber; }
    public void setVehicleNumber(String vehicleNumber) { this.vehicleNumber = vehicleNumber; }

    public String getVehicleType() { return vehicleType; }
    public void setVehicleType(String vehicleType) { this.vehicleType = vehicleType; }

    public String getDriverName() { return driverName; }
    public void setDriverName(String driverName) { this.driverName = driverName; }

    public String getDriverPhone() { return driverPhone; }
    public void setDriverPhone(String driverPhone) { this.driverPhone = driverPhone; }

    public String getDriverDl() { return driverDl; }
    public void setDriverDl(String driverDl) { this.driverDl = driverDl; }

    public BigDecimal getFreightRatePerMt() { return freightRatePerMt; }
    public void setFreightRatePerMt(BigDecimal freightRatePerMt) { this.freightRatePerMt = freightRatePerMt; }

    public BigDecimal getBaseFreightAmount() { return baseFreightAmount; }
    public void setBaseFreightAmount(BigDecimal baseFreightAmount) { this.baseFreightAmount = baseFreightAmount; }

    public BigDecimal getHamaliLoadingCharges() { return hamaliLoadingCharges; }
    public void setHamaliLoadingCharges(BigDecimal hamaliLoadingCharges) { this.hamaliLoadingCharges = hamaliLoadingCharges; }

    public BigDecimal getBiltyCharges() { return biltyCharges; }
    public void setBiltyCharges(BigDecimal biltyCharges) { this.biltyCharges = biltyCharges; }

    public BigDecimal getTollSurcharge() { return tollSurcharge; }
    public void setTollSurcharge(BigDecimal tollSurcharge) { this.tollSurcharge = tollSurcharge; }

    public BigDecimal getAdvancePaid() { return advancePaid; }
    public void setAdvancePaid(BigDecimal advancePaid) { this.advancePaid = advancePaid; }

    public BigDecimal getBalanceToPay() { return balanceToPay; }
    public void setBalanceToPay(BigDecimal balanceToPay) { this.balanceToPay = balanceToPay; }

    public String getPaymentMode() { return paymentMode; }
    public void setPaymentMode(String paymentMode) { this.paymentMode = paymentMode; }

    public Boolean getGstRcmApplicable() { return gstRcmApplicable; }
    public void setGstRcmApplicable(Boolean gstRcmApplicable) { this.gstRcmApplicable = gstRcmApplicable; }

    public String getStatus() { return status; }
    public void setStatus(String status) { this.status = status; }

    public String getPodImageUrl() { return podImageUrl; }
    public void setPodImageUrl(String podImageUrl) { this.podImageUrl = podImageUrl; }

    public LocalDateTime getCreatedAt() { return createdAt; }
    public void setCreatedAt(LocalDateTime createdAt) { this.createdAt = createdAt; }
}
