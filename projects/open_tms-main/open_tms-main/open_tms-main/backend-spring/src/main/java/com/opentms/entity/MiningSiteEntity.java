package com.opentms.entity;

import jakarta.persistence.*;
import java.time.LocalDateTime;

@Entity
@Table(name = "mining_sites_geofences")
public class MiningSiteEntity {

    @Id
    private String id;

    @Column(name = "site_code", nullable = false, unique = true)
    private String siteCode; // e.g. MINE-OD-01

    @Column(name = "site_name", nullable = false)
    private String siteName; // e.g. Joda East Iron Ore Mine

    @Column(name = "lease_number")
    private String leaseNumber; // e.g. ML-OD-2018-8812

    @Column(name = "zone_type")
    private String zoneType; // "PIT", "CRUSHER", "STOCKPILE", "WEIGHBRIDGE_IN", "WEIGHBRIDGE_OUT", "RAIL_SIDING"

    @Column(name = "center_lat")
    private Double centerLat;

    @Column(name = "center_lng")
    private Double centerLng;

    @Column(name = "geofence_radius_meters")
    private Double geofenceRadiusMeters;

    @Column(name = "polygon_coordinates", columnDefinition = "TEXT")
    private String polygonCoordinates; // JSON polygon or geo points

    @Column(name = "active_vehicles_inside")
    private Integer activeVehiclesInside;

    @Column(name = "alert_on_breach")
    private Boolean alertOnBreach;

    @Column(name = "status")
    private String status; // "OPERATIONAL", "MAINTENANCE", "STANDBY"

    @Column(name = "updated_at")
    private LocalDateTime updatedAt;

    public MiningSiteEntity() {}

    public MiningSiteEntity(String id, String siteCode, String siteName, String leaseNumber, String zoneType,
                            Double centerLat, Double centerLng, Double geofenceRadiusMeters, String polygonCoordinates,
                            Integer activeVehiclesInside, Boolean alertOnBreach, String status, LocalDateTime updatedAt) {
        this.id = id;
        this.siteCode = siteCode;
        this.siteName = siteName;
        this.leaseNumber = leaseNumber;
        this.zoneType = zoneType;
        this.centerLat = centerLat;
        this.centerLng = centerLng;
        this.geofenceRadiusMeters = geofenceRadiusMeters;
        this.polygonCoordinates = polygonCoordinates;
        this.activeVehiclesInside = activeVehiclesInside;
        this.alertOnBreach = alertOnBreach;
        this.status = status;
        this.updatedAt = updatedAt;
    }

    public String getId() { return id; }
    public void setId(String id) { this.id = id; }

    public String getSiteCode() { return siteCode; }
    public void setSiteCode(String siteCode) { this.siteCode = siteCode; }

    public String getSiteName() { return siteName; }
    public void setSiteName(String siteName) { this.siteName = siteName; }

    public String getLeaseNumber() { return leaseNumber; }
    public void setLeaseNumber(String leaseNumber) { this.leaseNumber = leaseNumber; }

    public String getZoneType() { return zoneType; }
    public void setZoneType(String zoneType) { this.zoneType = zoneType; }

    public Double getCenterLat() { return centerLat; }
    public void setCenterLat(Double centerLat) { this.centerLat = centerLat; }

    public Double getCenterLng() { return centerLng; }
    public void setCenterLng(Double centerLng) { this.centerLng = centerLng; }

    public Double getGeofenceRadiusMeters() { return geofenceRadiusMeters; }
    public void setGeofenceRadiusMeters(Double geofenceRadiusMeters) { this.geofenceRadiusMeters = geofenceRadiusMeters; }

    public String getPolygonCoordinates() { return polygonCoordinates; }
    public void setPolygonCoordinates(String polygonCoordinates) { this.polygonCoordinates = polygonCoordinates; }

    public Integer getActiveVehiclesInside() { return activeVehiclesInside; }
    public void setActiveVehiclesInside(Integer activeVehiclesInside) { this.activeVehiclesInside = activeVehiclesInside; }

    public Boolean getAlertOnBreach() { return alertOnBreach; }
    public void setAlertOnBreach(Boolean alertOnBreach) { this.alertOnBreach = alertOnBreach; }

    public String getStatus() { return status; }
    public void setStatus(String status) { this.status = status; }

    public LocalDateTime getUpdatedAt() { return updatedAt; }
    public void setUpdatedAt(LocalDateTime updatedAt) { this.updatedAt = updatedAt; }
}
