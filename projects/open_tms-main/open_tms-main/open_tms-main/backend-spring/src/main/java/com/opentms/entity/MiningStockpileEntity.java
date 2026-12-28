package com.opentms.entity;

import jakarta.persistence.*;
import java.time.LocalDateTime;

@Entity
@Table(name = "mining_mineral_stockpiles")
public class MiningStockpileEntity {

    @Id
    private String id;

    @Column(name = "stockpile_code", nullable = false, unique = true)
    private String stockpileCode; // e.g. STK-IRON-01

    @Column(name = "mineral_name", nullable = false)
    private String mineralName; // e.g. "Iron Ore Lumps", "Iron Ore Fines", "Thermal Coal (G11)", "Bauxite High Grade", "Limestone 40mm"

    @Column(name = "mineral_grade")
    private String mineralGrade; // e.g. "Fe 63.5%", "Fe 58% Low Grade", "GCV 4300 Kcal/Kg", "CaO 48%"

    @Column(name = "stockpile_zone")
    private String stockpileZone; // e.g. "Zone A - Primary Crusher Outflow"

    @Column(name = "current_quantity_mt")
    private Double currentQuantityMt;

    @Column(name = "capacity_max_mt")
    private Double capacityMaxMt;

    @Column(name = "moisture_percent")
    private Double moisturePercent;

    @Column(name = "daily_extraction_rate_mt")
    private Double dailyExtractionRateMt;

    @Column(name = "daily_dispatch_rate_mt")
    private Double dailyDispatchRateMt;

    @Column(name = "last_surveyed_at")
    private LocalDateTime lastSurveyedAt;

    public MiningStockpileEntity() {}

    public MiningStockpileEntity(String id, String stockpileCode, String mineralName, String mineralGrade,
                                 String stockpileZone, Double currentQuantityMt, Double capacityMaxMt,
                                 Double moisturePercent, Double dailyExtractionRateMt, Double dailyDispatchRateMt,
                                 LocalDateTime lastSurveyedAt) {
        this.id = id;
        this.stockpileCode = stockpileCode;
        this.mineralName = mineralName;
        this.mineralGrade = mineralGrade;
        this.stockpileZone = stockpileZone;
        this.currentQuantityMt = currentQuantityMt;
        this.capacityMaxMt = capacityMaxMt;
        this.moisturePercent = moisturePercent;
        this.dailyExtractionRateMt = dailyExtractionRateMt;
        this.dailyDispatchRateMt = dailyDispatchRateMt;
        this.lastSurveyedAt = lastSurveyedAt;
    }

    public String getId() { return id; }
    public void setId(String id) { this.id = id; }

    public String getStockpileCode() { return stockpileCode; }
    public void setStockpileCode(String stockpileCode) { this.stockpileCode = stockpileCode; }

    public String getMineralName() { return mineralName; }
    public void setMineralName(String mineralName) { this.mineralName = mineralName; }

    public String getMineralGrade() { return mineralGrade; }
    public void setMineralGrade(String mineralGrade) { this.mineralGrade = mineralGrade; }

    public String getStockpileZone() { return stockpileZone; }
    public void setStockpileZone(String stockpileZone) { this.stockpileZone = stockpileZone; }

    public Double getCurrentQuantityMt() { return currentQuantityMt; }
    public void setCurrentQuantityMt(Double currentQuantityMt) { this.currentQuantityMt = currentQuantityMt; }

    public Double getCapacityMaxMt() { return capacityMaxMt; }
    public void setCapacityMaxMt(Double capacityMaxMt) { this.capacityMaxMt = capacityMaxMt; }

    public Double getMoisturePercent() { return moisturePercent; }
    public void setMoisturePercent(Double moisturePercent) { this.moisturePercent = moisturePercent; }

    public Double getDailyExtractionRateMt() { return dailyExtractionRateMt; }
    public void setDailyExtractionRateMt(Double dailyExtractionRateMt) { this.dailyExtractionRateMt = dailyExtractionRateMt; }

    public Double getDailyDispatchRateMt() { return dailyDispatchRateMt; }
    public void setDailyDispatchRateMt(Double dailyDispatchRateMt) { this.dailyDispatchRateMt = dailyDispatchRateMt; }

    public LocalDateTime getLastSurveyedAt() { return lastSurveyedAt; }
    public void setLastSurveyedAt(LocalDateTime lastSurveyedAt) { this.lastSurveyedAt = lastSurveyedAt; }
}
