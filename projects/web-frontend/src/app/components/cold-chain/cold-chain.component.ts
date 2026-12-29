import { Component, OnInit } from '@angular/core';
import { TridentApiService } from '../../services/trident-api.service';

@Component({
  selector: 'app-cold-chain',
  template: `
    <div class="page-header-row">
      <div>
        <h2 class="page-title">Cold Chain &amp; Warehouse Operations</h2>
        <p class="page-subtitle">Inventory control, IoT temperature &amp; humidity monitoring, temperature history and FEFO-based fulfilment</p>
      </div>
      <div style="display:flex; gap:8px;">
        <button class="t-btn t-btn-outline t-btn-sm" (click)="load()"><i class="fa-solid fa-rotate"></i> Refresh</button>
        <button class="t-btn t-btn-amber t-btn-sm" (click)="showModal = true"><i class="fa-solid fa-temperature-half"></i> Log IoT Reading</button>
      </div>
    </div>

    <!-- 4 Pillar Highlights from Slide 7 -->
    <div class="kpi-strip-4">
      <div class="kpi-pastel-card blue">
        <div class="kpi-top"><i class="fa-solid fa-warehouse" style="color:#0b63ce;font-size:16px;"></i><strong style="font-size:13px;">Cold Storage WMS</strong></div>
        <span class="kpi-label">Real-time inventory visibility across C-01 to C-04</span>
      </div>
      <div class="kpi-pastel-card green">
        <div class="kpi-top"><i class="fa-solid fa-tower-broadcast" style="color:#10b981;font-size:16px;"></i><strong style="font-size:13px;">IoT Monitoring</strong></div>
        <span class="kpi-label">Continuous temperature &amp; humidity tracking</span>
      </div>
      <div class="kpi-pastel-card yellow">
        <div class="kpi-top"><i class="fa-solid fa-boxes-stacked" style="color:#d97706;font-size:16px;"></i><strong style="font-size:13px;">Smart Allocation</strong></div>
        <span class="kpi-label">FEFO-based stock assignment &amp; alerts</span>
      </div>
      <div class="kpi-pastel-card purple">
        <div class="kpi-top"><i class="fa-solid fa-chart-area" style="color:#6366f1;font-size:16px;"></i><strong style="font-size:13px;">Temperature History</strong></div>
        <span class="kpi-label">Complete cold-chain audit records</span>
      </div>
    </div>

    <!-- Cold Room Cards (C-01 2-5°C, C-02 0-2°C, C-03 -18°C, C-04 12-16°C) -->
    <div class="kpi-strip-4">
      <div *ngFor="let r of rooms" class="panel-card"
           (click)="selectRoom(r.roomCode)"
           style="cursor:pointer; transition:all 0.15s;"
           [style.border-color]="selectedRoom === r.roomCode ? '#0b63ce' : '#e2e8f0'"
           [style.border-width]="selectedRoom === r.roomCode ? '2px' : '1px'">
        <div style="display:flex; justify-content:space-between; align-items:center;">
          <div>
            <code class="code-pill">{{ r.roomCode }}</code>
            <span style="font-size:10.5px; color:#64748b; margin-left:6px;">{{ r.minTempC }} to {{ r.maxTempC }}°C</span>
          </div>
          <span class="t-badge" [ngClass]="r.status === 'Nominal' ? 'success' : 'danger'">{{ r.status }}</span>
        </div>
        <div style="display:flex; align-items:baseline; justify-content:space-between; margin:12px 0 6px;">
          <div style="font-size:28px; font-weight:800;" [style.color]="r.status === 'Nominal' ? '#0b63ce' : '#dc2626'">{{ r.currentTempC }}°C</div>
          <div style="font-size:12px; font-weight:600; color:#475569;"><i class="fa-solid fa-droplet" style="color:#0ea5e9;"></i> {{ r.currentHumidityPct }}% RH</div>
        </div>
        <div style="font-size:11.5px; font-weight:600; color:#0f172a;">{{ r.zoneType }}</div>
        <div style="font-size:10.5px; color:#64748b; margin-top:2px;">{{ r.storedProducts }}</div>
        <div style="margin-top:10px;">
          <div style="display:flex; justify-content:space-between; font-size:10.5px; color:#475569; margin-bottom:3px;">
            <span>Space Utilization</span>
            <strong>{{ r.occupiedPallets }} / {{ r.capacityPallets }} Plts</strong>
          </div>
          <div style="height:6px; background:#e2e8f0; border-radius:4px; overflow:hidden;">
            <div [style.width.%]="(r.occupiedPallets / r.capacityPallets) * 100"
                 [style.background]="r.status === 'Nominal' ? '#10b981' : '#f59e0b'"
                 style="height:100%;"></div>
          </div>
        </div>
      </div>
    </div>

    <!-- 7-Step Warehouse Flow (Slide 7) -->
    <div class="panel-card">
      <div class="panel-head">
        <h3><i class="fa-solid fa-diagram-next" style="color:#0b63ce;"></i> Warehouse Flow</h3>
        <span style="font-size:11px; color:#64748b;">Inventory Accuracy • FEFO Compliance • Cold-Chain Alerts • Space Utilization • Faster Dispatch</span>
      </div>
      <div class="flow-stepper">
        <ng-container *ngFor="let f of flow; let last = last">
          <div class="flow-step" [class.active]="f.step === 3 || f.step === 4" [class.done]="f.step < 3">
            <div class="flow-step-num">{{ f.step }}</div>
            <div class="flow-step-name">{{ f.name }}</div>
            <div class="flow-step-sub"><strong>{{ f.count }}</strong> • {{ f.desc }}</div>
          </div>
          <i *ngIf="!last" class="fa-solid fa-chevron-right flow-arrow"></i>
        </ng-container>
      </div>
    </div>

    <!-- Temperature History Chart + Active Alerts -->
    <div class="grid-2-1">
      <div class="panel-card">
        <div class="panel-head">
          <h3><i class="fa-solid fa-chart-line" style="color:#0b63ce;"></i> Temperature History — {{ selectedRoom }}</h3>
          <span class="t-badge info">24-Hour IoT Log</span>
        </div>
        <div class="table-wrap" style="max-height:240px; overflow-y:auto;">
          <table class="t-table">
            <thead>
              <tr><th>Sensor</th><th>Recorded At</th><th>Temp (°C)</th><th>Humidity</th><th>Status</th></tr>
            </thead>
            <tbody>
              <tr *ngFor="let t of readings">
                <td><code class="code-pill">{{ t.sensorId }}</code></td>
                <td>{{ t.recordedAt | date:'short' }}</td>
                <td><strong [style.color]="t.isExcursion ? '#dc2626' : '#0f172a'">{{ t.temperatureC }}°C</strong></td>
                <td>{{ t.humidityPct }}%</td>
                <td><span class="t-badge" [ngClass]="t.isExcursion ? 'danger' : 'success'">{{ t.isExcursion ? 'Excursion' : 'Nominal' }}</span></td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <div class="panel-card">
        <div class="panel-head">
          <h3><i class="fa-solid fa-bell" style="color:#dc2626;"></i> Cold-Chain Alerts</h3>
        </div>
        <div style="display:flex; flex-direction:column; gap:8px;">
          <div *ngFor="let a of alerts" style="padding:10px; border-radius:8px; border:1px solid #e2e8f0; background:#f8fafc;">
            <div style="display:flex; justify-content:space-between; align-items:center;">
              <span class="t-badge" [ngClass]="a.severity === 'Critical' ? 'danger' : (a.severity === 'Warning' ? 'warning' : 'info')">{{ a.severity }} • {{ a.category }}</span>
              <button *ngIf="!a.isResolved" class="t-btn t-btn-success t-btn-sm" (click)="resolve(a.id)">Resolve</button>
              <span *ngIf="a.isResolved" style="font-size:10.5px; color:#10b981; font-weight:700;">Resolved</span>
            </div>
            <div style="font-size:11.5px; margin-top:5px; color:#0f172a;">{{ a.message }}</div>
          </div>
        </div>
      </div>
    </div>

    <!-- Modal -->
    <div class="modal-backdrop" *ngIf="showModal">
      <div class="modal-card">
        <div class="modal-head">
          <h3>Record IoT Temperature Reading</h3>
          <button class="icon-btn" (click)="showModal = false"><i class="fa-solid fa-xmark"></i></button>
        </div>
        <div class="modal-body form-grid-2">
          <div class="form-field">
            <label>Cold Room</label>
            <select class="t-select" [(ngModel)]="form.roomCode">
              <option *ngFor="let r of rooms" [value]="r.roomCode">{{ r.roomCode }} ({{ r.minTempC }} to {{ r.maxTempC }}°C)</option>
            </select>
          </div>
          <div class="form-field"><label>Sensor ID</label><input class="t-input" [(ngModel)]="form.sensorId"></div>
          <div class="form-field"><label>Temperature (°C)</label><input class="t-input" type="number" step="0.1" [(ngModel)]="form.temperatureC"></div>
          <div class="form-field"><label>Humidity (% RH)</label><input class="t-input" type="number" step="0.5" [(ngModel)]="form.humidityPct"></div>
        </div>
        <div class="modal-foot">
          <button class="t-btn t-btn-outline" (click)="showModal = false">Cancel</button>
          <button class="t-btn t-btn-primary" (click)="saveReading()">Submit Reading</button>
        </div>
      </div>
    </div>
  `
})
export class ColdChainComponent implements OnInit {
  rooms: any[] = [];
  readings: any[] = [];
  alerts: any[] = [];
  flow: any[] = [];
  selectedRoom = 'C-01';
  showModal = false;
  form = { roomCode: 'C-01', sensorId: 'IOT-C01-01', temperatureC: 2.4, humidityPct: 86 };

  constructor(private api: TridentApiService) {}
  ngOnInit(): void { this.load(); }

  load(): void {
    this.api.getColdRooms().subscribe(r => this.rooms = r);
    this.api.getTempReadings(this.selectedRoom).subscribe(t => this.readings = t);
    this.api.getAlerts().subscribe(a => this.alerts = a);
    this.api.getWarehouseFlow().subscribe(f => this.flow = f);
  }
  selectRoom(code: string): void {
    this.selectedRoom = code;
    this.api.getTempReadings(code).subscribe(t => this.readings = t);
  }
  resolve(id: number): void {
    this.api.resolveAlert(id).subscribe(() => this.load());
  }
  saveReading(): void {
    this.api.recordTempReading(this.form).subscribe(() => {
      this.showModal = false;
      this.load();
    });
  }
}
