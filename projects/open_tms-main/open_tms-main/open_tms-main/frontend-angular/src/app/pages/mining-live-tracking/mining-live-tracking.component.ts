import { Component, OnInit } from '@angular/core';
import { TmsService, LiveMiningVehicle, MiningSiteGeofence, GeofenceAlert } from '../../services/tms.service';

@Component({
  selector: 'app-mining-live-tracking',
  template: `
    <div class="page-header">
      <div>
        <div style="display: flex; align-items: center; gap: 10px;">
          <span class="badge" style="background: #EEF2FF; color: var(--primary); font-size: 11px;">FASTAG & SATELLITE TELEMATICS</span>
          <span class="badge" style="background: #DCFCE7; color: #15803D; font-size: 11px;">AUTOMATED GEOFENCING</span>
        </div>
        <h1 style="margin-top: 6px;">Real-Time GPS Fleet Tracking & Geofencing Console</h1>
        <p class="page-subtitle">Live Vehicle Location, National Highway Corridor Telematics, Speed Enforcement & Automated Hub Entry/Exit Geofence Alerts</p>
      </div>
      <div style="display: flex; gap: 10px;">
        <button class="btn" style="background: #0891B2;" (click)="simulateMovement()">
          <span class="material-icons">refresh</span> Sync Live GPS Telemetry
        </button>
      </div>
    </div>

    <!-- Live Telematics Stats Row -->
    <div class="card-grid" style="grid-template-columns: repeat(4, 1fr); margin-bottom: 24px;">
      <div class="card" style="border-left: 4px solid #4F46E5; padding: 18px 20px;">
        <div style="font-size: 12px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Active GPS Transponders</div>
        <div style="font-size: 26px; font-weight: 900; color: var(--text-primary); margin-top: 4px;">{{ vehicles.length }} Live Vehicles</div>
        <div style="font-size: 11px; color: #059669; font-weight: 700;">10-Sec Polling Interval</div>
      </div>

      <div class="card" style="border-left: 4px solid #059669; padding: 18px 20px;">
        <div style="font-size: 12px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Active Geofence Zones</div>
        <div style="font-size: 26px; font-weight: 900; color: #059669; margin-top: 4px;">{{ sites.length }} Polygons</div>
        <div style="font-size: 11px; color: var(--text-muted); margin-top: 4px;">Plant, Fulfillment Hub, Weighbridge & Port</div>
      </div>

      <div class="card" style="border-left: 4px solid #D97706; padding: 18px 20px;">
        <div style="font-size: 12px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Average Transit Speed</div>
        <div style="font-size: 26px; font-weight: 900; color: #D97706; margin-top: 4px;">48 Km/h</div>
        <div style="font-size: 11px; color: #059669; font-weight: 700;">NHAI Corridor Regulated</div>
      </div>

      <div class="card" style="border-left: 4px solid #E11D48; padding: 18px 20px;">
        <div style="font-size: 12px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Geofence Alerts Today</div>
        <div style="font-size: 26px; font-weight: 900; color: #E11D48; margin-top: 4px;">{{ alerts.length }} Events</div>
        <div style="font-size: 11px; color: #E11D48; font-weight: 700;">Exit, Speed & Idle Alerts</div>
      </div>
    </div>

    <!-- 2-Column Live Console: Interactive Map Simulation + Alerts Feed -->
    <div style="display: grid; grid-template-columns: 1.8fr 1.2fr; gap: 24px; margin-bottom: 24px;">
      <!-- Interactive Satellite Map Visualizer -->
      <div class="card" style="padding: 0; overflow: hidden; display: flex; flex-direction: column;">
        <div style="padding: 16px 20px; background: #0F172A; color: white; display: flex; justify-content: space-between; align-items: center;">
          <div style="display: flex; align-items: center; gap: 10px;">
            <span class="material-icons" style="color: #38BDF8;">satellite_alt</span>
            <div>
              <strong style="font-size: 14px; display: block;">Live GPS Fleet GIS Map</strong>
              <span style="font-size: 11px; color: #94A3B8;">National Highway Express Route Corridor (NH-44 / NH-48)</span>
            </div>
          </div>
          <span class="badge" style="background: rgba(34, 197, 94, 0.2); color: #4ADE80; font-size: 10px;">REALTIME GNSS ACTIVE</span>
        </div>

        <!-- Styled Simulated GIS Map Canvas -->
        <div class="gis-map-canvas">
          <!-- Geofence Zone 1: Central Fulfillment Hub -->
          <div class="geofence-polygon zone-pit" style="top: 15%; left: 8%; width: 140px; height: 110px;">
            <span class="zone-label">🏢 Central Logistics Hub</span>
          </div>

          <!-- Geofence Zone 2: Manufacturing Facility -->
          <div class="geofence-polygon zone-crusher" style="top: 25%; left: 32%; width: 120px; height: 90px;">
            <span class="zone-label">🏭 Manufacturing Plant</span>
          </div>

          <!-- Geofence Zone 3: Weighbridge & Security Gate -->
          <div class="geofence-polygon zone-weigh" style="top: 38%; left: 52%; width: 130px; height: 80px;">
            <span class="zone-label">⚖️ RFID Weighbridge Gate</span>
          </div>

          <!-- Geofence Zone 4: Destination Warehouse -->
          <div class="geofence-polygon zone-plant" style="top: 65%; left: 72%; width: 150px; height: 100px;">
            <span class="zone-label">📦 Destination Warehouse</span>
          </div>

          <!-- Connecting Freight Highway Polyline Simulation -->
          <svg class="haul-route-svg">
            <path d="M 120 70 Q 230 110 320 120 T 520 180 T 720 280" fill="none" stroke="#60A5FA" stroke-width="4" stroke-dasharray="6,6" />
          </svg>

          <!-- Moving Vehicle Pins -->
          <div *ngFor="let v of vehicles; let i = index" 
               class="vehicle-pin" 
               [style.top.%]="getVehicleTop(i)" 
               [style.left.%]="getVehicleLeft(i)"
               (click)="selectedVehicle = v">
            <div class="pin-pulse"></div>
            <div class="pin-marker">
              <span class="material-icons" style="font-size: 18px; color: white;">local_shipping</span>
            </div>
            <div class="pin-tooltip">
              <strong>{{ v.vehicleNumber }}</strong> ({{ v.speedKmh }} Km/h)
            </div>
          </div>
        </div>

        <!-- Selected Vehicle Telemetry Ribbon -->
        <div *ngIf="selectedVehicle" style="background: #F8FAFC; border-top: 1px solid var(--border-light); padding: 14px 20px; display: flex; justify-content: space-between; align-items: center;">
          <div>
            <span style="font-size: 11px; color: var(--text-muted); text-transform: uppercase; font-weight: 800;">Selected Transponder:</span>
            <div style="font-size: 15px; font-weight: 900; color: var(--text-primary);">
              {{ selectedVehicle.vehicleNumber }} — {{ selectedVehicle.driverName }}
            </div>
            <div style="font-size: 12px; color: var(--text-secondary); margin-top: 2px;">
              Cargo: <strong>{{ selectedVehicle.cargoType }}</strong> | Bilty: <strong>{{ selectedVehicle.biltyNumber }}</strong>
            </div>
          </div>
          <div style="display: flex; gap: 20px; text-align: right;">
            <div>
              <span style="font-size: 11px; color: var(--text-muted); display: block;">Speed:</span>
              <strong style="color: #059669; font-size: 16px;">{{ selectedVehicle.speedKmh }} Km/h</strong>
            </div>
            <div>
              <span style="font-size: 11px; color: var(--text-muted); display: block;">Fuel:</span>
              <strong style="color: #D97706; font-size: 16px;">{{ selectedVehicle.fuelPercent }}%</strong>
            </div>
            <div>
              <span style="font-size: 11px; color: var(--text-muted); display: block;">ETA:</span>
              <strong style="color: var(--primary); font-size: 16px;">{{ selectedVehicle.etaDestinationHours }} Hrs</strong>
            </div>
          </div>
        </div>
      </div>

      <!-- Live Geofence & Safety Alert Stream -->
      <div class="card" style="padding: 0; display: flex; flex-direction: column;">
        <div style="padding: 16px 20px; border-bottom: 1px solid var(--border-light); background: #FAF5FF; display: flex; justify-content: space-between; align-items: center;">
          <h3 style="font-size: 15px; font-weight: 800; margin: 0; display: flex; align-items: center; gap: 8px;">
            <span class="material-icons" style="color: #E11D48;">notification_important</span>
            Geofence Triggers & Telematics Alerts
          </h3>
          <span class="badge" style="background: #FEE2E2; color: #DC2626; font-size: 10px;">{{ alerts.length }} ALERTS</span>
        </div>

        <div style="padding: 16px 20px; overflow-y: auto; max-height: 480px; flex: 1;">
          <div *ngFor="let a of alerts" class="alert-item" [ngClass]="'alert-' + a.severity.toLowerCase()">
            <div style="display: flex; justify-content: space-between; align-items: flex-start;">
              <strong style="font-size: 13px; color: var(--text-primary);">{{ a.title }}</strong>
              <span style="font-size: 10px; color: var(--text-muted); font-weight: 600;">{{ a.timestamp }}</span>
            </div>
            <p style="font-size: 12px; color: var(--text-secondary); margin: 6px 0 8px;">{{ a.description }}</p>
            <div style="display: flex; justify-content: space-between; align-items: center; font-size: 11px;">
              <span style="font-weight: 700; color: var(--primary);">Vehicle: {{ a.vehicleNumber }}</span>
              <span class="badge" style="background: #F1F5F9; color: #475569; font-size: 9px;">{{ a.type }}</span>
            </div>
          </div>
        </div>
      </div>
    </div>

    <!-- Active Geofences List -->
    <div class="card" style="padding: 0; overflow: hidden;">
      <div style="padding: 16px 24px; border-bottom: 1px solid var(--border-light); background: #FAF5FF;">
        <h3 style="font-size: 16px; font-weight: 800; margin: 0;">Configured Logistics Facility Geofences & Operational Zones</h3>
      </div>
      <table class="data-table" style="margin-top: 0;">
        <thead>
          <tr>
            <th>Zone Code & Facility</th>
            <th>Zone Category</th>
            <th>Facility Code</th>
            <th>Center Coordinates</th>
            <th>Radius</th>
            <th>Active Vehicles Inside</th>
            <th>Breach Detection</th>
            <th>Status</th>
          </tr>
        </thead>
        <tbody>
          <tr *ngFor="let s of sites">
            <td>
              <strong style="color: var(--primary);">{{ s.siteCode }}</strong>
              <div style="font-size: 12px; color: var(--text-primary); margin-top: 2px;">{{ s.siteName }}</div>
            </td>
            <td><span class="badge" style="background: #EEF2FF; color: var(--primary);">{{ s.zoneType }}</span></td>
            <td><strong>{{ s.leaseNumber }}</strong></td>
            <td>{{ s.centerLat }}, {{ s.centerLng }}</td>
            <td>{{ s.geofenceRadiusMeters }} Meters</td>
            <td><strong style="color: #059669;">{{ s.activeVehiclesInside }} Trucks</strong></td>
            <td>
              <span class="badge" [style.background]="s.alertOnBreach ? '#DCFCE7' : '#F1F5F9'" [style.color]="s.alertOnBreach ? '#15803D' : '#64748B'">
                {{ s.alertOnBreach ? 'ENABLED' : 'MUTED' }}
              </span>
            </td>
            <td>
              <span class="badge" style="background: #DCFCE7; color: #15803D;">{{ s.status }}</span>
            </td>
          </tr>
        </tbody>
      </table>
    </div>
  `,
  styles: [`
    .gis-map-canvas {
      height: 380px;
      background: radial-gradient(circle at 50% 50%, #1E293B 0%, #0F172A 100%);
      position: relative;
      overflow: hidden;
    }
    .geofence-polygon {
      position: absolute;
      border: 2px dashed rgba(255, 255, 255, 0.4);
      border-radius: 12px;
      display: flex;
      align-items: center;
      justify-content: center;
      text-align: center;
      padding: 6px;
      transition: all 0.3s ease;
    }
    .zone-pit {
      background: rgba(239, 68, 68, 0.15);
      border-color: #EF4444;
    }
    .zone-crusher {
      background: rgba(245, 158, 11, 0.15);
      border-color: #F59E0B;
    }
    .zone-weigh {
      background: rgba(16, 185, 129, 0.15);
      border-color: #10B981;
    }
    .zone-plant {
      background: rgba(59, 130, 246, 0.15);
      border-color: #3B82F6;
    }
    .zone-label {
      color: white;
      font-size: 11px;
      font-weight: 800;
      text-shadow: 0 1px 3px rgba(0,0,0,0.8);
    }
    .haul-route-svg {
      position: absolute;
      top: 0; left: 0; width: 100%; height: 100%;
      pointer-events: none;
    }
    .vehicle-pin {
      position: absolute;
      cursor: pointer;
      transform: translate(-50%, -50%);
      z-index: 10;
    }
    .pin-marker {
      width: 32px;
      height: 32px;
      background: #4F46E5;
      border-radius: 50%;
      display: flex;
      align-items: center;
      justify-content: center;
      border: 2px solid white;
      box-shadow: 0 0 12px rgba(79, 70, 229, 0.8);
      transition: transform 0.2s;
    }
    .pin-marker:hover {
      transform: scale(1.2);
    }
    .pin-pulse {
      position: absolute;
      width: 44px;
      height: 44px;
      background: rgba(79, 70, 229, 0.4);
      border-radius: 50%;
      top: -6px;
      left: -6px;
      animation: pulse 2s infinite ease-out;
    }
    @keyframes pulse {
      0% { transform: scale(0.6); opacity: 1; }
      100% { transform: scale(1.5); opacity: 0; }
    }
    .pin-tooltip {
      position: absolute;
      bottom: 36px;
      left: 50%;
      transform: translateX(-50%);
      background: rgba(15, 23, 42, 0.95);
      color: white;
      padding: 4px 8px;
      border-radius: 6px;
      font-size: 10px;
      white-space: nowrap;
      pointer-events: none;
      box-shadow: 0 2px 8px rgba(0,0,0,0.3);
    }
    .alert-item {
      padding: 12px 14px;
      border-radius: 10px;
      margin-bottom: 10px;
      border: 1px solid var(--border-light);
      background: white;
    }
    .alert-info { border-left: 4px solid #3B82F6; }
    .alert-warning { border-left: 4px solid #F59E0B; background: #FFFBEB; }
    .alert-caution { border-left: 4px solid #E11D48; background: #FFF1F2; }
    .alert-critical { border-left: 4px solid #DC2626; background: #FEF2F2; }
  `]
})
export class MiningLiveTrackingComponent implements OnInit {
  vehicles: LiveMiningVehicle[] = [];
  sites: MiningSiteGeofence[] = [];
  alerts: GeofenceAlert[] = [];
  selectedVehicle: LiveMiningVehicle | null = null;

  constructor(private tmsService: TmsService) {}

  ngOnInit(): void {
    this.tmsService.getLiveVehicles().subscribe(data => {
      this.vehicles = data;
      if (data.length > 0 && !this.selectedVehicle) {
        this.selectedVehicle = data[0];
      }
    });

    this.tmsService.getSites().subscribe(data => {
      this.sites = data;
    });

    this.tmsService.getAlerts().subscribe(data => {
      this.alerts = data;
    });
  }

  getVehicleTop(index: number): number {
    const coords = [42, 28, 72];
    return coords[index % coords.length];
  }

  getVehicleLeft(index: number): number {
    const coords = [54, 38, 78];
    return coords[index % coords.length];
  }

  simulateMovement(): void {
    this.vehicles = this.vehicles.map(v => ({
      ...v,
      speedKmh: Math.floor(40 + Math.random() * 25),
      lastPingTime: 'Just now'
    }));
  }
}
