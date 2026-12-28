package com.opentms.entity;

import jakarta.persistence.*;
import java.time.LocalDate;
import java.time.LocalDateTime;

@Entity
@Table(name = "master_drivers")
public class DriverEntity {

    @Id
    private String id;

    @Column(name = "driver_code", nullable = false, unique = true)
    private String driverCode; // e.g. DRV-MINE-104

    @Column(name = "full_name", nullable = false)
    private String fullName;

    @Column(name = "phone_number", nullable = false)
    private String phoneNumber;

    @Column(name = "license_number", nullable = false, unique = true)
    private String licenseNumber; // e.g. DL-OD-2019-88123

    @Column(name = "license_valid_until")
    private LocalDate licenseValidUntil;

    @Column(name = "aadhaar_masked")
    private String aadhaarMasked; // e.g. XXXX-XXXX-4412

    @Column(name = "mining_safety_pass_no")
    private String miningSafetyPassNo; // e.g. DGMS-PASS-9041

    @Column(name = "medical_fitness_expiry")
    private LocalDate medicalFitnessExpiry;

    @Column(name = "assigned_vehicle_no")
    private String assignedVehicleNo;

    @Column(name = "duty_status")
    private String dutyStatus; // "ON_DUTY_HAULING", "PIT_LOADING", "REST_PERIOD", "OFF_DUTY", "LEAVE"

    @Column(name = "safety_score_rating")
    private Double safetyScoreRating; // e.g. 4.8 out of 5.0

    @Column(name = "speed_violations_count")
    private Integer speedViolationsCount;

    @Column(name = "total_trips_completed")
    private Integer totalTripsCompleted;

    @Column(name = "updated_at")
    private LocalDateTime updatedAt;

    public DriverEntity() {}

    public DriverEntity(String id, String driverCode, String fullName, String phoneNumber, String licenseNumber,
                        LocalDate licenseValidUntil, String aadhaarMasked, String miningSafetyPassNo,
                        LocalDate medicalFitnessExpiry, String assignedVehicleNo, String dutyStatus,
                        Double safetyScoreRating, Integer speedViolationsCount, Integer totalTripsCompleted,
                        LocalDateTime updatedAt) {
        this.id = id;
        this.driverCode = driverCode;
        this.fullName = fullName;
        this.phoneNumber = phoneNumber;
        this.licenseNumber = licenseNumber;
        this.licenseValidUntil = licenseValidUntil;
        this.aadhaarMasked = aadhaarMasked;
        this.miningSafetyPassNo = miningSafetyPassNo;
        this.medicalFitnessExpiry = medicalFitnessExpiry;
        this.assignedVehicleNo = assignedVehicleNo;
        this.dutyStatus = dutyStatus;
        this.safetyScoreRating = safetyScoreRating;
        this.speedViolationsCount = speedViolationsCount;
        this.totalTripsCompleted = totalTripsCompleted;
        this.updatedAt = updatedAt;
    }

    // Getters and Setters
    public String getId() { return id; }
    public void setId(String id) { this.id = id; }

    public String getDriverCode() { return driverCode; }
    public void setDriverCode(String driverCode) { this.driverCode = driverCode; }

    public String getFullName() { return fullName; }
    public void setFullName(String fullName) { this.fullName = fullName; }

    public String getPhoneNumber() { return phoneNumber; }
    public void setPhoneNumber(String phoneNumber) { this.phoneNumber = phoneNumber; }

    public String getLicenseNumber() { return licenseNumber; }
    public void setLicenseNumber(String licenseNumber) { this.licenseNumber = licenseNumber; }

    public LocalDate getLicenseValidUntil() { return licenseValidUntil; }
    public void setLicenseValidUntil(LocalDate licenseValidUntil) { this.licenseValidUntil = licenseValidUntil; }

    public String getAadhaarMasked() { return aadhaarMasked; }
    public void setAadhaarMasked(String aadhaarMasked) { this.aadhaarMasked = aadhaarMasked; }

    public String getMiningSafetyPassNo() { return miningSafetyPassNo; }
    public void setMiningSafetyPassNo(String miningSafetyPassNo) { this.miningSafetyPassNo = miningSafetyPassNo; }

    public LocalDate getMedicalFitnessExpiry() { return medicalFitnessExpiry; }
    public void setMedicalFitnessExpiry(LocalDate medicalFitnessExpiry) { this.medicalFitnessExpiry = medicalFitnessExpiry; }

    public String getAssignedVehicleNo() { return assignedVehicleNo; }
    public void setAssignedVehicleNo(String assignedVehicleNo) { this.assignedVehicleNo = assignedVehicleNo; }

    public String getDutyStatus() { return dutyStatus; }
    public void setDutyStatus(String dutyStatus) { this.dutyStatus = dutyStatus; }

    public Double getSafetyScoreRating() { return safetyScoreRating; }
    public void setSafetyScoreRating(Double safetyScoreRating) { this.safetyScoreRating = safetyScoreRating; }

    public Integer getSpeedViolationsCount() { return speedViolationsCount; }
    public void setSpeedViolationsCount(Integer speedViolationsCount) { this.speedViolationsCount = speedViolationsCount; }

    public Integer getTotalTripsCompleted() { return totalTripsCompleted; }
    public void setTotalTripsCompleted(Integer totalTripsCompleted) { this.totalTripsCompleted = totalTripsCompleted; }

    public LocalDateTime getUpdatedAt() { return updatedAt; }
    public void setUpdatedAt(LocalDateTime updatedAt) { this.updatedAt = updatedAt; }
}
