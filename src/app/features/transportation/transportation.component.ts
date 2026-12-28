import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

type TmsTab = 'overview' | 'vehicles' | 'drivers' | 'trips' | 'geofences' | 'epod' | 'trade';

@Component({
  selector: 'app-transportation',
  standalone: true,
  imports: [CommonModule, FormsModule],
  styles: `
    .tms-wrap { display: flex; flex-direction: column; gap: 13px; }
    .tms-tabs {
      display: flex; flex-wrap: wrap; gap: 5px; padding: 8px 10px;
      background: #fff; border: 1px solid #e2e8f0; border-radius: 12px;
      box-shadow: 0 1px 2px rgba(15, 23, 42, .04);
    }
    .tms-tab {
      padding: 6px 11px; border-radius: 8px; border: none; background: transparent;
      font-size: 11.5px; font-weight: 600; color: #475569; cursor: pointer; white-space: nowrap;
    }
    .tms-tab:hover { background: #f1f5f9; color: #071d36; }
    .tms-tab.active { background: #071d36; color: #ffcf00; }
    .alert-pill {
      display: inline-flex; align-items: center; justify-content: center;
      min-width: 17px; height: 17px; padding: 0 5px; margin-left: 3px;
      border-radius: 999px; background: #e11d48; color: #fff; font-size: 9.5px; font-weight: 700;
    }
    .corridor-box {
      background: linear-gradient(135deg, #071d36 0%, #0f3a5c 100%);
      border-radius: 12px; padding: 16px; color: #fff;
    }
    .corridor-track {
      display: grid; grid-template-columns: repeat(4, 1fr); gap: 10px; margin-top: 12px;
      position: relative;
    }
    .corridor-node {
      background: rgba(255,255,255,0.08); border: 1px solid rgba(255,255,255,0.16);
      border-radius: 10px; padding: 10px 12px;
    }
    .corridor-node strong { display: block; font-size: 12.5px; color: #ffcf00; }
    .corridor-node span { font-size: 11px; color: #cbd5e1; }
    .modal-backdrop {
      position: fixed; inset: 0; background: rgba(7, 29, 54, 0.45);
      display: flex; align-items: center; justify-content: center; z-index: 1000; padding: 16px;
    }
    .modal-card {
      background: #fff; border-radius: 14px; padding: 18px; width: 100%; max-width: 520px;
      box-shadow: 0 20px 50px rgba(15, 23, 42, .25); display: flex; flex-direction: column; gap: 12px;
    }
    .form-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
    .form-lbl { display: block; font-size: 11px; font-weight: 600; color: #475569; margin-bottom: 3px; }
    .form-inp {
      width: 100%; padding: 7px 10px; border: 1px solid #cbd5e1; border-radius: 7px;
      font-size: 12.5px; color: #0f172a; background: #fff;
    }
    .temp-bad { color: #dc2626; font-weight: 700; }
    .temp-ok { color: #0f766e; font-weight: 700; }
  `,
  template: `
    <div class="tms-wrap">
      <nav class="tms-tabs">
        <button type="button" class="tms-tab" [class.active]="tab() === 'overview'" (click)="tab.set('overview')">1. Overview &amp; Live Fleet</button>
        <button type="button" class="tms-tab" [class.active]="tab() === 'vehicles'" (click)="tab.set('vehicles')">2. Vehicles &amp; Reefers ({{ vehicles.length }})</button>
        <button type="button" class="tms-tab" [class.active]="tab() === 'drivers'" (click)="tab.set('drivers')">3. Drivers &amp; Safety ({{ drivers.length }})</button>
        <button type="button" class="tms-tab" [class.active]="tab() === 'trips'" (click)="tab.set('trips')">4. Trips &amp; Containers ({{ trips.length }})</button>
        <button type="button" class="tms-tab" [class.active]="tab() === 'geofences'" (click)="tab.set('geofences')">
          5. Geofences &amp; Alerts
          @if (activeAlertsCount > 0) { <span class="alert-pill">{{ activeAlertsCount }}</span> }
        </button>
        <button type="button" class="tms-tab" [class.active]="tab() === 'epod'" (click)="tab.set('epod')">6. ePOD &amp; Proof</button>
        <button type="button" class="tms-tab" [class.active]="tab() === 'trade'" (click)="tab.set('trade')">7. Port, PCS 1x &amp; ICEGATE</button>
      </nav>

      @if (banner) {
        <div class="tm-banner">{{ banner }}</div>
      }

      <!-- 1. OVERVIEW & LIVE FLEET -->
      @if (tab() === 'overview') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">Transportation, Port, Customs &amp; Prosper TMS</h2>
            <p class="tm-sub">Live fleet visibility, reefer telematics, geofencing, ePOD &amp; JNPA / PCS 1x / ICEGATE trade connectivity (powered by OpenTMS)</p>
          </div>
          <div class="tm-actions">
            <button class="tm-btn tm-btn-outline" (click)="loadAll()">Refresh Telemetry</button>
            <button class="tm-btn tm-btn-amber" (click)="openTripModal()">+ Dispatch New Trip</button>
          </div>
        </div>

        <div class="tm-kpis">
          <div class="tm-kpi blue"><div class="tm-kpi-val">{{ overview?.totalVehicles ?? vehicles.length }}</div><div class="tm-kpi-lbl">Fleet &amp; Reefers</div></div>
          <div class="tm-kpi cyan"><div class="tm-kpi-val">{{ overview?.inTransitCount ?? 0 }}</div><div class="tm-kpi-lbl">Active / At Port Gate</div></div>
          <div class="tm-kpi green"><div class="tm-kpi-val">{{ overview?.onTimePct ?? 88.4 }}%</div><div class="tm-kpi-lbl">On-Time Deliveries</div></div>
          <div class="tm-kpi yellow"><div class="tm-kpi-val">{{ overview?.epodVerified ?? 0 }}</div><div class="tm-kpi-lbl">ePOD Verified</div></div>
          <div class="tm-kpi red"><div class="tm-kpi-val">{{ activeAlertsCount }}</div><div class="tm-kpi-lbl">Active Route Alerts</div></div>
          <div class="tm-kpi purple"><div class="tm-kpi-val">{{ overview?.connectedTradeSystems ?? tradeLinks.length }} / {{ tradeLinks.length }}</div><div class="tm-kpi-lbl">Port &amp; EDI Links</div></div>
        </div>

        <div class="corridor-box">
          <div style="display:flex; justify-content:space-between; align-items:center; flex-wrap:wrap; gap:8px;">
            <div>
              <strong style="font-size:14px;">Live Cold-Chain Corridor: Nashik Packhouse → Panvel Cold CFS → JNPA Port</strong>
              <div style="font-size:11.5px; color:#cbd5e1;">AIS-140 GPS, FASTag Auto-Toll &amp; Reefer Temp Telemetry</div>
            </div>
            <span class="tm-badge success">Live Feed Connected</span>
          </div>
          <div class="corridor-track">
            @for (g of geofences; track g.id) {
              <div class="corridor-node">
                <strong>{{ g.name }}</strong>
                <span>{{ g.zoneType }} • Radius {{ g.radiusMeters }}m</span>
                <div style="margin-top:6px; font-size:12px; font-weight:700; color:#fff;">{{ g.vehiclesInside }} Vehicles Inside</div>
              </div>
            }
          </div>
        </div>

        <div class="tm-card">
          <div style="display:flex; justify-content:space-between; align-items:center; margin-bottom:10px;">
            <strong style="font-size:13.5px;">Active Fleet Movement &amp; ETAs</strong>
            <button class="tm-btn tm-btn-outline" (click)="tab.set('trips')">Manage All Trips →</button>
          </div>
          <div style="overflow-x:auto;">
            <table class="tm-table">
              <thead>
                <tr>
                  <th>Trip / Container</th>
                  <th>Vehicle &amp; Driver</th>
                  <th>Route</th>
                  <th>Reefer Temp</th>
                  <th>Progress / ETA</th>
                  <th>Status</th>
                  <th>Action</th>
                </tr>
              </thead>
              <tbody>
                @for (t of trips; track t.id) {
                  <tr>
                    <td>
                      <span class="tm-code">{{ t.tripNo }}</span><br />
                      <small style="color:#64748b;">{{ t.containerNo }} • {{ t.biltyNo }}</small>
                    </td>
                    <td>{{ t.vehicleNo }}<br /><small style="color:#64748b;">{{ t.driverName }} ({{ t.transporter }})</small></td>
                    <td>{{ t.origin }} → {{ t.destination }}<br /><small style="color:#64748b;">{{ t.routeCorridor }} • {{ t.shippingLine }}</small></td>
                    <td>
                      <span [class]="isTempExcursion(t.currentTempC, t.targetTempC) ? 'temp-bad' : 'temp-ok'">{{ t.currentTempC }}°C</span>
                      <br /><small style="color:#64748b;">Target {{ t.targetTempC }}°C</small>
                    </td>
                    <td style="min-width:130px;">
                      <div class="tm-bar-bg"><div class="tm-bar-fill" [style.width.%]="t.progressPct"></div></div>
                      <small style="color:#475569;">{{ t.progressPct }}% • ETA {{ t.etaHours }}h</small>
                    </td>
                    <td><span class="tm-badge" [ngClass]="tripBadge(t.status)">{{ t.status }}</span></td>
                    <td>
                      @if (t.status !== 'ePOD Verified') {
                        <button class="tm-btn tm-btn-outline" (click)="advanceTrip(t)">Advance →</button>
                      } @else {
                        <span style="font-size:11px; color:#0f766e; font-weight:600;">✓ Closed</span>
                      }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      }

      <!-- 2. VEHICLES & REEFERS -->
      @if (tab() === 'vehicles') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">Fleet, Trailers &amp; Reefer Containers</h2>
            <p class="tm-sub">Compliance tracking (Fitness, Insurance, PUC), fuel telemetry &amp; container setpoint monitoring</p>
          </div>
          <div class="tm-actions">
            <button class="tm-btn tm-btn-amber" (click)="showVehicleModal = true">+ Add Vehicle / Reefer</button>
          </div>
        </div>
        <div class="tm-card" style="overflow-x:auto;">
          <table class="tm-table">
            <thead>
              <tr>
                <th>Vehicle / Container</th>
                <th>Type &amp; Capacity</th>
                <th>Transporter &amp; Driver</th>
                <th>Live Location / Speed</th>
                <th>Reefer Temp &amp; Fuel</th>
                <th>Compliance Expiry</th>
                <th>Status</th>
              </tr>
            </thead>
            <tbody>
              @for (v of vehicles; track v.id) {
                <tr>
                  <td><span class="tm-code">{{ v.vehicleNo }}</span><br /><small style="color:#64748b;">{{ v.containerNo }}</small></td>
                  <td>{{ v.vehicleType }}<br /><small style="color:#64748b;">{{ v.capacityMt }} MT Payload</small></td>
                  <td>{{ v.transporter }}<br /><small style="color:#64748b;">{{ v.driverName }} • {{ v.driverPhone }}</small></td>
                  <td>{{ v.currentLocation }}<br /><small style="color:#64748b;">{{ v.speedKmh }} km/h • {{ v.currentGeofence }}</small></td>
                  <td>
                    <span [class]="isTempExcursion(v.currentTempC, v.setTempC) ? 'temp-bad' : 'temp-ok'">{{ v.currentTempC }}°C</span>
                    <small style="color:#64748b;"> (Set {{ v.setTempC }}°C)</small><br />
                    <small style="color:#475569;">Fuel: {{ v.fuelPct }}%</small>
                  </td>
                  <td><small>Fit: {{ v.fitnessValidUntil }}<br />Ins: {{ v.insuranceValidUntil }}</small></td>
                  <td><span class="tm-badge" [ngClass]="vehicleBadge(v.status)">{{ v.status }}</span></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      <!-- 3. DRIVERS & SAFETY -->
      @if (tab() === 'drivers') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">Drivers, Licensing &amp; Safety Scores</h2>
            <p class="tm-sub">Duty status, commercial DL &amp; medical fitness tracking, speed violation history</p>
          </div>
        </div>
        <div class="tm-card" style="overflow-x:auto;">
          <table class="tm-table">
            <thead>
              <tr>
                <th>Driver</th>
                <th>Phone</th>
                <th>License &amp; Expiry</th>
                <th>Medical Fitness</th>
                <th>Assigned Vehicle</th>
                <th>Safety Score</th>
                <th>Trips / Violations</th>
                <th>Status</th>
              </tr>
            </thead>
            <tbody>
              @for (d of drivers; track d.id) {
                <tr>
                  <td><span class="tm-code">{{ d.driverCode }}</span><br /><strong>{{ d.fullName }}</strong></td>
                  <td>{{ d.phone }}</td>
                  <td>{{ d.licenseNo }}<br /><small style="color:#64748b;">Valid: {{ d.licenseValidUntil }}</small></td>
                  <td>{{ d.medicalValidUntil }}</td>
                  <td><span class="tm-code">{{ d.assignedVehicleNo }}</span></td>
                  <td><strong style="color:#0f766e;">{{ d.safetyScore }} ★</strong></td>
                  <td>{{ d.totalTrips }} trips / <span [style.color]="d.speedViolations > 0 ? '#dc2626' : '#0f766e'">{{ d.speedViolations }} alerts</span></td>
                  <td><span class="tm-badge" [ngClass]="d.dutyStatus === 'In Transit' ? 'info' : 'success'">{{ d.dutyStatus }}</span></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      <!-- 4. TRIPS & CONTAINERS -->
      @if (tab() === 'trips') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">Trips, Bilty (LR) &amp; Container Dispatch</h2>
            <p class="tm-sub">End-to-end trip lifecycle linked with E-Way Bill, Seal No, Port Cut-off &amp; Freight RCM</p>
          </div>
          <div class="tm-actions">
            <button class="tm-btn tm-btn-amber" (click)="openTripModal()">+ Create Trip</button>
          </div>
        </div>
        <div class="tm-card" style="overflow-x:auto;">
          <table class="tm-table">
            <thead>
              <tr>
                <th>Trip / LR / E-Way</th>
                <th>Container &amp; Seal</th>
                <th>Cargo &amp; Weight</th>
                <th>Origin → Destination</th>
                <th>Freight &amp; Mode</th>
                <th>Cut-Off</th>
                <th>Status</th>
                <th>Action</th>
              </tr>
            </thead>
            <tbody>
              @for (t of trips; track t.id) {
                <tr>
                  <td><span class="tm-code">{{ t.tripNo }}</span><br /><small>{{ t.biltyNo }}<br />{{ t.eWayBillNo }}</small></td>
                  <td><strong>{{ t.containerNo }}</strong><br /><small>Seal: {{ t.sealNo }}</small></td>
                  <td>{{ t.cargoDesc }}<br /><small>{{ t.netWeightMt }} MT • {{ t.vehicleNo }}</small></td>
                  <td>{{ t.origin }}<br />→ {{ t.destination }}</td>
                  <td>₹{{ t.freightAmount | number }}<br /><small>{{ t.paymentMode }}</small></td>
                  <td>{{ t.portCutOff }}<br /><small>{{ t.shippingLine }}</small></td>
                  <td><span class="tm-badge" [ngClass]="tripBadge(t.status)">{{ t.status }}</span></td>
                  <td>
                    @if (t.status !== 'ePOD Verified') {
                      <button class="tm-btn tm-btn-outline" (click)="advanceTrip(t)">Next Stage →</button>
                    } @else {
                      <small style="color:#0f766e; font-weight:700;">Verified</small>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      <!-- 5. GEOFENCES & ALERTS -->
      @if (tab() === 'geofences') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">Geofencing &amp; Exception Alerts</h2>
            <p class="tm-sub">Automated alerts for temperature excursions, port gate congestion, geofence exits &amp; speed violations</p>
          </div>
        </div>
        <div class="tm-grid-4">
          @for (g of geofences; track g.id) {
            <div class="tm-card" style="border-top:3px solid #071d36;">
              <div style="display:flex; justify-content:space-between;">
                <span class="tm-code">{{ g.code }}</span>
                <span class="tm-badge success">{{ g.status }}</span>
              </div>
              <div style="font-weight:700; margin-top:6px;">{{ g.name }}</div>
              <div style="font-size:11.5px; color:#64748b;">{{ g.zoneType }} • Radius {{ g.radiusMeters }}m</div>
              <div style="font-size:18px; font-weight:800; color:#0f766e; margin-top:8px;">{{ g.vehiclesInside }} <span style="font-size:11px; color:#475569; font-weight:600;">vehicles inside</span></div>
            </div>
          }
        </div>

        <div class="tm-card" style="overflow-x:auto;">
          <strong style="display:block; margin-bottom:10px; font-size:13.5px;">Telematics &amp; Route Alerts</strong>
          <table class="tm-table">
            <thead>
              <tr>
                <th>Severity</th>
                <th>Type</th>
                <th>Vehicle / Trip</th>
                <th>Alert Details</th>
                <th>Status</th>
                <th>Action</th>
              </tr>
            </thead>
            <tbody>
              @for (a of alerts; track a.id) {
                <tr>
                  <td><span class="tm-badge" [ngClass]="a.severity === 'CRITICAL' ? 'danger' : (a.severity === 'WARNING' ? 'warn' : 'info')">{{ a.severity }}</span></td>
                  <td><span class="tm-code">{{ a.alertType }}</span></td>
                  <td>{{ a.vehicleNo }}<br /><small>{{ a.tripNo }}</small></td>
                  <td><strong>{{ a.title }}</strong><br /><small style="color:#64748b;">{{ a.description }}</small></td>
                  <td><span class="tm-badge" [ngClass]="a.resolved ? 'success' : 'danger'">{{ a.resolved ? 'Resolved' : 'Open' }}</span></td>
                  <td>
                    @if (!a.resolved) {
                      <button class="tm-btn tm-btn-outline" (click)="resolveAlert(a)">Resolve</button>
                    } @else {
                      <small style="color:#64748b;">Closed</small>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      <!-- 6. ePOD & PROOF OF MOVEMENT -->
      @if (tab() === 'epod') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">ePOD &amp; Proof of Movement</h2>
            <p class="tm-sub">Digital delivery verification, container seal integrity check &amp; cold-chain temperature log sign-off</p>
          </div>
        </div>
        <div class="tm-card" style="overflow-x:auto;">
          <table class="tm-table">
            <thead>
              <tr>
                <th>Trip / Container</th>
                <th>Destination</th>
                <th>Seal &amp; Temp</th>
                <th>Receiver</th>
                <th>ePOD Notes</th>
                <th>Status</th>
                <th>Action</th>
              </tr>
            </thead>
            <tbody>
              @for (t of trips; track t.id) {
                <tr>
                  <td><span class="tm-code">{{ t.tripNo }}</span><br /><small>{{ t.containerNo }} • {{ t.biltyNo }}</small></td>
                  <td>{{ t.destination }}</td>
                  <td>Seal: {{ t.sealNo }} ({{ t.sealIntact ? 'Intact' : 'Check' }})<br /><small>{{ t.currentTempC }}°C</small></td>
                  <td>{{ t.epodReceiver || '—' }}</td>
                  <td><small>{{ t.epodNotes || 'Awaiting digital signature' }}</small></td>
                  <td><span class="tm-badge" [ngClass]="tripBadge(t.status)">{{ t.status }}</span></td>
                  <td>
                    @if (t.status !== 'ePOD Verified') {
                      <button class="tm-btn tm-btn-amber" (click)="openEpodModal(t)">Record ePOD</button>
                    } @else {
                      <span style="font-size:11px; color:#0f766e; font-weight:700;">✓ Signed</span>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      <!-- 7. EXTERNAL TRADE CONNECTIVITY -->
      @if (tab() === 'trade') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">External Trade, Port, PCS 1x &amp; ICEGATE Connectivity</h2>
            <p class="tm-sub">Real-time EDI/API integrations with JNPA Port Systems, PCS 1x, Indian Customs (ICEGATE), Shipping Lines &amp; FASTag</p>
          </div>
          <div class="tm-actions">
            <button class="tm-btn tm-btn-outline" (click)="loadAll()">Refresh Status</button>
          </div>
        </div>
        <div class="tm-grid-3">
          @for (l of tradeLinks; track l.id) {
            <div class="tm-card" style="border-left:4px solid #0f766e; display:flex; flex-direction:column; gap:6px;">
              <div style="display:flex; justify-content:space-between; align-items:center;">
                <span class="tm-code">{{ l.systemCode }}</span>
                <span class="tm-badge success">{{ l.status }}</span>
              </div>
              <strong style="font-size:13.5px;">{{ l.name }}</strong>
              <div style="font-size:11px; color:#64748b;">{{ l.category }} • {{ l.protocol }}</div>
              <div style="font-size:11px; color:#0f172a; background:#f8fafc; padding:6px 8px; border-radius:6px; border:1px solid #e2e8f0;">
                {{ l.lastPayloadSummary }}
              </div>
              <div style="display:flex; justify-content:space-between; align-items:center; margin-top:4px;">
                <small style="color:#475569;"><strong>{{ l.messagesToday }}</strong> EDI msgs today</small>
                <button class="tm-btn tm-btn-outline" (click)="syncTradeLink(l)">Sync Now</button>
              </div>
            </div>
          }
        </div>
      }

      <!-- CREATE TRIP MODAL -->
      @if (showTripModal) {
        <div class="modal-backdrop" (click)="showTripModal = false">
          <div class="modal-card" (click)="$event.stopPropagation()">
            <h3 style="margin:0; font-size:16px;">Dispatch New Reefer Trip</h3>
            <div class="form-grid">
              <div><label class="form-lbl">Bilty / LR No</label><input class="form-inp" [(ngModel)]="newTrip.biltyNo" /></div>
              <div><label class="form-lbl">Container No</label><input class="form-inp" [(ngModel)]="newTrip.containerNo" /></div>
              <div><label class="form-lbl">Vehicle No</label><input class="form-inp" [(ngModel)]="newTrip.vehicleNo" /></div>
              <div><label class="form-lbl">Driver Name</label><input class="form-inp" [(ngModel)]="newTrip.driverName" /></div>
              <div><label class="form-lbl">Cargo Description</label><input class="form-inp" [(ngModel)]="newTrip.cargoDesc" /></div>
              <div><label class="form-lbl">Net Weight (MT)</label><input class="form-inp" type="number" [(ngModel)]="newTrip.netWeightMt" /></div>
              <div><label class="form-lbl">Origin</label><input class="form-inp" [(ngModel)]="newTrip.origin" /></div>
              <div><label class="form-lbl">Destination / Port</label><input class="form-inp" [(ngModel)]="newTrip.destination" /></div>
              <div><label class="form-lbl">Target Temp (°C)</label><input class="form-inp" type="number" [(ngModel)]="newTrip.targetTempC" /></div>
              <div><label class="form-lbl">Freight Amount (₹)</label><input class="form-inp" type="number" [(ngModel)]="newTrip.freightAmount" /></div>
              <div><label class="form-lbl">Shipping Line</label><input class="form-inp" [(ngModel)]="newTrip.shippingLine" /></div>
              <div><label class="form-lbl">Port Cut-Off</label><input class="form-inp" [(ngModel)]="newTrip.portCutOff" /></div>
            </div>
            <div style="display:flex; justify-content:flex-end; gap:8px; margin-top:6px;">
              <button class="tm-btn tm-btn-outline" (click)="showTripModal = false">Cancel</button>
              <button class="tm-btn tm-btn-amber" (click)="createTrip()">Dispatch Trip</button>
            </div>
          </div>
        </div>
      }

      <!-- ADD VEHICLE MODAL -->
      @if (showVehicleModal) {
        <div class="modal-backdrop" (click)="showVehicleModal = false">
          <div class="modal-card" (click)="$event.stopPropagation()">
            <h3 style="margin:0; font-size:16px;">Add Fleet Vehicle / Reefer</h3>
            <div class="form-grid">
              <div><label class="form-lbl">Vehicle No</label><input class="form-inp" [(ngModel)]="newVehicle.vehicleNo" placeholder="MH-43-XX-0001" /></div>
              <div><label class="form-lbl">Container No</label><input class="form-inp" [(ngModel)]="newVehicle.containerNo" placeholder="MSKU0001234" /></div>
              <div><label class="form-lbl">Vehicle Type</label>
                <select class="form-inp" [(ngModel)]="newVehicle.vehicleType">
                  <option>Reefer Truck 20ft</option>
                  <option>Reefer Trailer 40ft</option>
                  <option>Insulated Van</option>
                </select>
              </div>
              <div><label class="form-lbl">Transporter</label><input class="form-inp" [(ngModel)]="newVehicle.transporter" /></div>
              <div><label class="form-lbl">Driver Name</label><input class="form-inp" [(ngModel)]="newVehicle.driverName" /></div>
              <div><label class="form-lbl">Set Temp (°C)</label><input class="form-inp" type="number" [(ngModel)]="newVehicle.setTempC" /></div>
            </div>
            <div style="display:flex; justify-content:flex-end; gap:8px;">
              <button class="tm-btn tm-btn-outline" (click)="showVehicleModal = false">Cancel</button>
              <button class="tm-btn tm-btn-amber" (click)="addVehicle()">Save Vehicle</button>
            </div>
          </div>
        </div>
      }

      <!-- RECORD ePOD MODAL -->
      @if (epodTrip) {
        <div class="modal-backdrop" (click)="epodTrip = null">
          <div class="modal-card" (click)="$event.stopPropagation()">
            <h3 style="margin:0; font-size:16px;">Record ePOD — {{ epodTrip.tripNo }}</h3>
            <div style="font-size:12px; color:#475569;">Container <strong>{{ epodTrip.containerNo }}</strong> • Seal <strong>{{ epodTrip.sealNo }}</strong></div>
            <div><label class="form-lbl">Receiver / Port Officer Name</label><input class="form-inp" [(ngModel)]="epodForm.receiverName" placeholder="e.g. R. Deshmukh (JNPA Gate 4)" /></div>
            <div><label class="form-lbl">Condition &amp; Temp Notes</label><textarea class="form-inp" rows="3" [(ngModel)]="epodForm.notes" placeholder="Seal intact, temperature verified"></textarea></div>
            <label style="display:flex; align-items:center; gap:6px; font-size:12px; font-weight:600;">
              <input type="checkbox" [(ngModel)]="epodForm.sealIntact" /> Container Seal Verified Intact
            </label>
            <div style="display:flex; justify-content:flex-end; gap:8px;">
              <button class="tm-btn tm-btn-outline" (click)="epodTrip = null">Cancel</button>
              <button class="tm-btn tm-btn-amber" (click)="submitEpod()">Verify &amp; Close ePOD</button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
})
export class TransportationComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly api = 'http://localhost:5000/api/trident/tms';

  tab = signal<TmsTab>('overview');
  banner = '';
  overview: any = null;
  vehicles: any[] = [];
  drivers: any[] = [];
  trips: any[] = [];
  geofences: any[] = [];
  alerts: any[] = [];
  tradeLinks: any[] = [];

  showTripModal = false;
  showVehicleModal = false;
  epodTrip: any = null;

  newTrip = {
    biltyNo: 'LR-OUT-2026-010',
    containerNo: 'MSKU9912440',
    vehicleNo: 'MH-46-GL-3305',
    driverName: 'Deepak More',
    transporter: 'Trident Own Fleet',
    cargoDesc: 'Export Grapes (EU Grade)',
    netWeightMt: 16.5,
    origin: 'Trident Cold CFS, Panvel',
    destination: 'JNPA NSFT Terminal',
    targetTempC: 1.5,
    currentTempC: 1.6,
    freightAmount: 19500,
    shippingLine: 'Maersk Line',
    portCutOff: 'Tomorrow 20:00',
  };

  newVehicle = {
    vehicleNo: '',
    containerNo: '',
    vehicleType: 'Reefer Truck 20ft',
    transporter: 'Trident Own Fleet',
    driverName: '',
    setTempC: 2.0,
    currentTempC: 2.0,
    currentLocation: 'Panvel Cold CFS',
    currentGeofence: 'Panvel Cold CFS',
  };

  epodForm = { receiverName: '', notes: 'Seal verified intact, cold-chain temp log clean.', sealIntact: true };

  get activeAlertsCount(): number {
    return this.alerts.filter((a) => !a.resolved).length;
  }

  ngOnInit(): void {
    this.loadAll();
  }

  loadAll(): void {
    this.http.get(`${this.api}/overview`).subscribe({ next: (d) => (this.overview = d), error: () => {} });
    this.http.get<any[]>(`${this.api}/vehicles`).subscribe({ next: (d) => (this.vehicles = d), error: () => (this.banner = 'Backend API offline — start .NET server on port 5000.') });
    this.http.get<any[]>(`${this.api}/drivers`).subscribe({ next: (d) => (this.drivers = d), error: () => {} });
    this.http.get<any[]>(`${this.api}/trips`).subscribe({ next: (d) => (this.trips = d), error: () => {} });
    this.http.get<any[]>(`${this.api}/geofences`).subscribe({ next: (d) => (this.geofences = d), error: () => {} });
    this.http.get<any[]>(`${this.api}/alerts`).subscribe({ next: (d) => (this.alerts = d), error: () => {} });
    this.http.get<any[]>(`${this.api}/trade-links`).subscribe({ next: (d) => (this.tradeLinks = d), error: () => {} });
  }

  isTempExcursion(current: number, target: number): boolean {
    return Math.abs(current - target) > 1.5;
  }

  tripBadge(status: string): string {
    if (status === 'ePOD Verified' || status === 'Delivered') return 'success';
    if (status === 'At Port Gate') return 'warn';
    if (status === 'In Transit' || status === 'Dispatched') return 'info';
    return 'neutral';
  }

  vehicleBadge(status: string): string {
    if (status === 'Available') return 'success';
    if (status === 'In Transit') return 'info';
    if (status === 'At Port Gate' || status === 'Loading') return 'warn';
    return 'danger';
  }

  openTripModal(): void {
    this.showTripModal = true;
  }

  createTrip(): void {
    this.http.post<any>(`${this.api}/trips`, this.newTrip).subscribe({
      next: () => {
        this.showTripModal = false;
        this.banner = 'New trip dispatched and synced with OpenTMS API.';
        this.loadAll();
      },
      error: () => (this.banner = 'Failed to create trip.'),
    });
  }

  advanceTrip(t: any): void {
    this.http.post<any>(`${this.api}/trips/${t.id}/advance`, {}).subscribe({
      next: (u) => {
        this.banner = `Trip ${u.tripNo} advanced to ${u.status}.`;
        this.loadAll();
      },
    });
  }

  addVehicle(): void {
    if (!this.newVehicle.vehicleNo) return;
    this.http.post<any>(`${this.api}/vehicles`, this.newVehicle).subscribe({
      next: () => {
        this.showVehicleModal = false;
        this.banner = `Vehicle ${this.newVehicle.vehicleNo} registered in fleet.`;
        this.newVehicle.vehicleNo = '';
        this.loadAll();
      },
    });
  }

  resolveAlert(a: any): void {
    this.http.post<any>(`${this.api}/alerts/${a.id}/resolve`, {}).subscribe({
      next: () => {
        this.banner = `Alert ${a.alertType} resolved.`;
        this.loadAll();
      },
    });
  }

  openEpodModal(t: any): void {
    this.epodTrip = t;
    this.epodForm = { receiverName: '', notes: 'Seal verified intact, cold-chain temp log clean.', sealIntact: true };
  }

  submitEpod(): void {
    if (!this.epodTrip) return;
    this.http.post<any>(`${this.api}/trips/${this.epodTrip.id}/epod`, this.epodForm).subscribe({
      next: (u) => {
        this.epodTrip = null;
        this.banner = `ePOD verified for ${u.tripNo}.`;
        this.loadAll();
      },
    });
  }

  syncTradeLink(l: any): void {
    this.http.post<any>(`${this.api}/trade-links/${l.id}/sync`, {}).subscribe({
      next: (u) => {
        this.banner = `${u.systemCode} synced successfully.`;
        this.loadAll();
      },
    });
  }
}
