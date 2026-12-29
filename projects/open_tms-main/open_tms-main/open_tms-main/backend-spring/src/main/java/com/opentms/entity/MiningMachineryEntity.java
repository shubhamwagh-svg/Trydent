package com.opentms.entity;

import jakarta.persistence.*;
import java.time.LocalDate;
import java.time.LocalDateTime;

@Entity
@Table(name = "mining_fleet_machinery")
public class MiningMachineryEntity {

    @Id
    private String id;

    @Column(name = "asset_tag", nullable = false, unique = true)
    private String assetTag; // e.g. DUMP-01, EXCAV-04, CRUSH-02, TIPPER-10

    @Column(name = "registration_no")
    private String registrationNo; // e.g. OD-09-K-4491

    @Column(name = "asset_type", nullable = false)
    private String assetType; // "DUMPER", "EXCAVATOR", "TIPPER", "WHEEL_LOADER", "MOBILE_CRUSHER", "WATER_TANKER"

    @Column(name = "make_model")
    private String makeModel; // e.g. Komatsu HD785-7, CAT 349D, Tata Prima 2830.K

    @Column(name = "assigned_site")
    private String assignedSite; // e.g. Barbil Pit Alpha

    @Column(name = "operator_driver_name")
    private String operatorDriverName;

    @Column(name = "engine_hours_total")
    private Double engineHoursTotal;

    @Column(name = "fuel_level_percent")
    private Integer fuelLevelPercent;

    @Column(name = "fuel_consumption_rate")
    private Double fuelConsumptionRate; // Liters/Hour or KMPL

    @Column(name = "payload_capacity_mt")
    private Double payloadCapacityMt;

    @Column(name = "fitness_valid_until")
    private LocalDate fitnessValidUntil;

    @Column(name = "insurance_valid_until")
    private LocalDate insuranceValidUntil;

    @Column(name = "puc_valid_until")
    private LocalDate pucValidUntil;

    @Column(name = "last_service_date")
    private LocalDate lastServiceDate;

    @Column(name = "next_service_due_hours")
    private Double nextServiceDueHours;

    @Column(name = "operational_status")
    private String operationalStatus; // "ACTIVE_HAULING", "LOADING_AT_PIT", "AT_WEIGHBRIDGE", "MAINTENANCE", "IDLE"

    @Column(name = "current_lat")
    private Double currentLat;

    @Column(name = "current_lng")
    private Double currentLng;

    @Column(name = "updated_at")
    private LocalDateTime updatedAt;

    public MiningMachineryEntity() {}

    public MiningMachineryEntity(String id, String assetTag, String registrationNo, String assetType, String makeModel,
                                 String assignedSite, String operatorDriverName, Double engineHoursTotal,
                                 Integer fuelLevelPercent, Double fuelConsumptionRate, Double payloadCapacityMt,
                                 LocalDate fitnessValidUntil, LocalDate insuranceValidUntil, LocalDate pucValidUntil,
                                 LocalDate lastServiceDate, Double nextServiceDueHours, String operationalStatus,
                                 Double currentLat, Double currentLng, LocalDateTime updatedAt) {
        this.id = id;
        this.assetTag = assetTag;
        this.registrationNo = registrationNo;
        this.assetType = assetType;
        this.makeModel = makeModel;
        this.assignedSite = assignedSite;
        this.operatorDriverName = operatorDriverName;
        this.engineHoursTotal = engineHoursTotal;
        this.fuelLevelPercent = fuelLevelPercent;
        this.fuelConsumptionRate = fuelConsumptionRate;
        this.payloadCapacityMt = payloadCapacityMt;
        this.fitnessValidUntil = fitnessValidUntil;
        this.insuranceValidUntil = insuranceValidUntil;
        this.pucValidUntil = pucValidUntil;
        this.lastServiceDate = lastServiceDate;
        this.nextServiceDueHours = nextServiceDueHours;
        this.operationalStatus = operationalStatus;
        this.currentLat = currentLat;
        this.currentLng = currentLng;
        this.updatedAt = updatedAt;
    }

    // Getters and Setters
    public String getId() { return id; }
    public void setId(String id) { this.id = id; }

    public String getAssetTag() { return assetTag; }
    public void setAssetTag(String assetTag) { this.assetTag = assetTag; }

    public String getRegistrationNo() { return registrationNo; }
    public void setRegistrationNo(String registrationNo) { this.registrationNo = registrationNo; }

    public String getAssetType() { return assetType; }
    public void setAssetType(String assetType) { this.assetType = assetType; }

    public String getMakeModel() { return makeModel; }
    public void setMakeModel(String makeModel) { this.makeModel = makeModel; }

    public String getAssignedSite() { return assignedSite; }
    public void setAssignedSite(String assignedSite) { this.assignedSite = assignedSite; }

    public String getOperatorDriverName() { return operatorDriverName; }
    public void setOperatorDriverName(String operatorDriverName) { this.operatorDriverName = operatorDriverName; }

    public Double getEngineHoursTotal() { return engineHoursTotal; }
    public void setEngineHoursTotal(Double engineHoursTotal) { this.engineHoursTotal = engineHoursTotal; }

    public Integer getFuelLevelPercent() { return fuelLevelPercent; }
    public void setFuelLevelPercent(Integer fuelLevelPercent) { this.fuelLevelPercent = fuelLevelPercent; }

    public Double getFuelConsumptionRate() { return fuelConsumptionRate; }
    public void setFuelConsumptionRate(Double fuelConsumptionRate) { this.fuelConsumptionRate = fuelConsumptionRate; }

    public Double getPayloadCapacityMt() { return payloadCapacityMt; }
    public void setPayloadCapacityMt(Double payloadCapacityMt) { this.payloadCapacityMt = payloadCapacityMt; }

    public LocalDate getFitnessValidUntil() { return fitnessValidUntil; }
    public void setFitnessValidUntil(LocalDate fitnessValidUntil) { this.fitnessValidUntil = fitnessValidUntil; }

    public LocalDate getInsuranceValidUntil() { return insuranceValidUntil; }
    public void setInsuranceValidUntil(LocalDate insuranceValidUntil) { this.insuranceValidUntil = insuranceValidUntil; }

    public LocalDate getPucValidUntil() { return pucValidUntil; }
    public void setPucValidUntil(LocalDate pucValidUntil) { this.pucValidUntil = pucValidUntil; }

    public LocalDate getLastServiceDate() { return lastServiceDate; }
    public void setLastServiceDate(LocalDate lastServiceDate) { this.lastServiceDate = lastServiceDate; }

    public Double getNextServiceDueHours() { return nextServiceDueHours; }
    public void setNextServiceDueHours(Double nextServiceDueHours) { this.nextServiceDueHours = nextServiceDueHours; }

    public String getOperationalStatus() { return operationalStatus; }
    public void setOperationalStatus(String operationalStatus) { this.operationalStatus = operationalStatus; }

    public Double getCurrentLat() { return currentLat; }
    public void setCurrentLat(Double currentLat) { this.currentLat = currentLat; }

    public Double getCurrentLng() { return currentLng; }
    public void setCurrentLng(Double currentLng) { this.currentLng = currentLng; }

    public LocalDateTime getUpdatedAt() { return updatedAt; }
    public void setUpdatedAt(LocalDateTime updatedAt) { this.updatedAt = updatedAt; }
}
