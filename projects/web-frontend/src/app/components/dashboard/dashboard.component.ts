import { Component, EventEmitter, OnInit, Output } from '@angular/core';
import { TridentApiService } from '../../services/trident-api.service';

@Component({
  selector: 'app-dashboard',
  template: `
    <div class="page-header-row">
      <div>
        <h2 class="page-title">Dashboard</h2>
        <p class="page-subtitle">Trident One Control Tower — Real-time Cold Chain, Packhouse, Quality &amp; Vision AI Overview</p>
      </div>
      <div style="display:flex; align-items:center; gap:10px;">
        <button class="t-btn t-btn-outline t-btn-sm" (click)="load()">
          <i class="fa-solid fa-rotate"></i> Refresh
        </button>
        <div class="time-filter-pill">
          <span>Last 24 Hours</span>
          <i class="fa-regular fa-calendar"></i>
        </div>
      </div>
    </div>

    <!-- ROW 1: 6 PASTEL KPI CARDS (matching Prosper CFS Template) -->
    <div class="kpi-strip-6" *ngIf="data">
      <div class="kpi-pastel-card blue" (click)="navigate.emit('asn')" style="cursor:pointer;">
        <div class="kpi-top">
          <i class="fa-solid fa-truck-moving" style="color:#0b63ce; font-size:17px;"></i>
          <span class="kpi-value">{{ data.kpis.totalGateEvents }}</span>
        </div>
        <span class="kpi-label">Total Gate Events</span>
      </div>

      <div class="kpi-pastel-card green" (click)="navigate.emit('cold-chain')" style="cursor:pointer;">
        <div class="kpi-top">
          <i class="fa-solid fa-shield-halved" style="color:#10b981; font-size:17px;"></i>
          <span class="kpi-value">{{ data.kpis.palletsInColdStore | number }}</span>
        </div>
        <span class="kpi-label">Pallets in Cold Store</span>
      </div>

      <div class="kpi-pastel-card yellow" (click)="navigate.emit('asn')" style="cursor:pointer;">
        <div class="kpi-top">
          <i class="fa-solid fa-arrow-right-to-bracket" style="color:#d97706; font-size:17px;"></i>
          <span class="kpi-value">{{ data.kpis.inboundBoxes }}</span>
        </div>
        <span class="kpi-label">Inbound Boxes (ASN)</span>
      </div>

      <div class="kpi-pastel-card cyan" (click)="navigate.emit('dn')" style="cursor:pointer;">
        <div class="kpi-top">
          <i class="fa-solid fa-truck-fast" style="color:#0891b2; font-size:17px;"></i>
          <span class="kpi-value">{{ data.kpis.outboundBoxes }}</span>
        </div>
        <span class="kpi-label">Outbound Boxes (DN)</span>
      </div>

      <div class="kpi-pastel-card purple" (click)="navigate.emit('inventory')" style="cursor:pointer;">
        <div class="kpi-top">
          <i class="fa-regular fa-clock" style="color:#475569; font-size:17px;"></i>
          <span class="kpi-value">{{ data.kpis.avgDwellDays }}<span class="kpi-unit">days</span></span>
        </div>
        <span class="kpi-label">Avg Dwell Time (FEFO)</span>
      </div>

      <div class="kpi-pastel-card red" (click)="navigate.emit('reports')" style="cursor:pointer;">
        <div class="kpi-top">
          <i class="fa-solid fa-triangle-exclamation" style="color:#dc2626; font-size:17px;"></i>
          <span class="kpi-value">{{ data.kpis.activeAlerts }}</span>
        </div>
        <span class="kpi-label">Active Alerts (24 hr)</span>
      </div>
    </div>

    <!-- ROW 2: Movement Trend | Cold Store Inventory & Dwell | Gate & Ops Summary -->
    <div class="grid-3-row" *ngIf="data">
      <!-- Bar Chart: Pallet Movement Trend -->
      <div class="panel-card">
        <div class="panel-head">
          <h3>Pallet Movement Trend</h3>
          <div style="display:flex; gap:12px; font-size:11px; font-weight:600; color:#475569;">
            <span><span style="display:inline-block;width:8px;height:8px;background:#10b981;border-radius:2px;margin-right:4px;"></span>Inbound <strong>{{ data.kpis.inboundBoxes }}</strong></span>
            <span><span style="display:inline-block;width:8px;height:8px;background:#0ea5e9;border-radius:2px;margin-right:4px;"></span>Outbound <strong>{{ data.kpis.outboundBoxes }}</strong></span>
          </div>
        </div>
        <div style="height:175px; display:flex; align-items:flex-end; justify-content:space-between; gap:10px; padding:12px 6px 0; border-bottom:1px solid #e2e8f0;">
          <div *ngFor="let p of data.movementTrend" style="flex:1; display:flex; flex-direction:column; align-items:center; height:100%; justify-content:flex-end;">
            <div style="display:flex; align-items:flex-end; gap:3px; width:100%; justify-content:center; height:142px;">
              <div [style.height.%]="(p.inbound / maxTrend) * 100" [title]="'Inbound: ' + p.inbound"
                   style="width:11px; background:#10b981; border-radius:3px 3px 0 0; transition:height 0.3s;"></div>
              <div [style.height.%]="(p.outbound / maxTrend) * 100" [title]="'Outbound: ' + p.outbound"
                   style="width:11px; background:#0ea5e9; border-radius:3px 3px 0 0; transition:height 0.3s;"></div>
            </div>
            <span style="font-size:10px; color:#64748b; margin-top:5px;">{{ p.label }}</span>
          </div>
        </div>
      </div>

      <!-- Dual Donut: Cold Store Inventory & Dwell Monitoring -->
      <div class="panel-card">
        <div class="panel-head">
          <h3>Cold Store Inventory &amp; Dwell Monitoring</h3>
          <button class="panel-link" (click)="navigate.emit('inventory')">View More</button>
        </div>
        <div style="display:grid; grid-template-columns:1fr 1fr; gap:10px; align-items:center;">
          <!-- Left Donut: Chamber Status -->
          <div style="display:flex; align-items:center; gap:12px;">
            <svg viewBox="0 0 100 100" style="width:98px; height:98px; flex-shrink:0;">
              <circle cx="50" cy="50" r="38" fill="none" stroke="#e2e8f0" stroke-width="12"/>
              <circle cx="50" cy="50" r="38" fill="none" stroke="#10b981" stroke-width="12"
                      stroke-dasharray="180 240" transform="rotate(-90 50 50)"/>
              <circle cx="50" cy="50" r="38" fill="none" stroke="#3b82f6" stroke-width="12"
                      stroke-dasharray="42 240" stroke-dashoffset="-180" transform="rotate(-90 50 50)"/>
              <circle cx="50" cy="50" r="38" fill="none" stroke="#ef4444" stroke-width="12"
                      stroke-dasharray="18 240" stroke-dashoffset="-222" transform="rotate(-90 50 50)"/>
              <text x="50" y="48" text-anchor="middle" font-size="14" font-weight="800" fill="#0f172a">{{ data.kpis.palletsInColdStore }}</text>
              <text x="50" y="61" text-anchor="middle" font-size="8" font-weight="600" fill="#64748b">Pallets</text>
            </svg>
            <div style="font-size:11px; display:flex; flex-direction:column; gap:5px;">
              <div><span style="display:inline-block;width:7px;height:7px;border-radius:50%;background:#10b981;margin-right:5px;"></span>Nominal <strong>{{ data.kpis.roomsNominal }}/{{ data.kpis.totalRooms }}</strong></div>
              <div><span style="display:inline-block;width:7px;height:7px;border-radius:50%;background:#3b82f6;margin-right:5px;"></span>FEFO <strong>{{ data.kpis.fefoCompliancePct }}%</strong></div>
              <div><span style="display:inline-block;width:7px;height:7px;border-radius:50%;background:#f59e0b;margin-right:5px;"></span>QC Hold <strong>{{ data.kpis.qcHolds }} lots</strong></div>
              <div><span style="display:inline-block;width:7px;height:7px;border-radius:50%;background:#ef4444;margin-right:5px;"></span>Alerts <strong>{{ data.kpis.activeAlerts }}</strong></div>
            </div>
          </div>

          <!-- Right Donut: Dwell Monitoring -->
          <div style="display:flex; align-items:center; gap:12px;">
            <svg viewBox="0 0 100 100" style="width:98px; height:98px; flex-shrink:0;">
              <circle cx="50" cy="50" r="38" fill="none" stroke="#10b981" stroke-width="12" stroke-dasharray="74 240" transform="rotate(-90 50 50)"/>
              <circle cx="50" cy="50" r="38" fill="none" stroke="#3b82f6" stroke-width="12" stroke-dasharray="58 240" stroke-dashoffset="-74" transform="rotate(-90 50 50)"/>
              <circle cx="50" cy="50" r="38" fill="none" stroke="#f59e0b" stroke-width="12" stroke-dasharray="46 240" stroke-dashoffset="-132" transform="rotate(-90 50 50)"/>
              <circle cx="50" cy="50" r="38" fill="none" stroke="#f97316" stroke-width="12" stroke-dasharray="36 240" stroke-dashoffset="-178" transform="rotate(-90 50 50)"/>
              <circle cx="50" cy="50" r="38" fill="none" stroke="#ef4444" stroke-width="12" stroke-dasharray="26 240" stroke-dashoffset="-214" transform="rotate(-90 50 50)"/>
              <text x="50" y="48" text-anchor="middle" font-size="13" font-weight="800" fill="#0f172a">{{ data.kpis.avgTempC }}°C</text>
              <text x="50" y="61" text-anchor="middle" font-size="8" font-weight="600" fill="#64748b">Avg Temp</text>
            </svg>
            <div style="font-size:10.5px; display:flex; flex-direction:column; gap:3px;">
              <div *ngFor="let d of data.dwellBuckets" style="display:flex; justify-content:space-between; gap:8px;">
                <span><span [style.background]="d.color" style="display:inline-block;width:7px;height:7px;border-radius:50%;margin-right:4px;"></span>{{ d.label }}</span>
                <strong>{{ d.count }}</strong>
              </div>
            </div>
          </div>
        </div>
      </div>

      <!-- Gate & Packhouse Summary -->
      <div class="panel-card" style="display:flex; flex-direction:column; justify-content:space-between;">
        <div class="panel-head" style="margin-bottom:8px;">
          <h3>Operations Summary</h3>
          <span style="font-size:11px; color:#64748b;">Total <strong>{{ data.kpis.totalGateEvents }}</strong></span>
        </div>
        <div style="display:flex; flex-direction:column; gap:10px;">
          <div style="display:flex; align-items:center; justify-content:space-between; padding:10px 12px; background:#f0fdf4; border-radius:9px; border:1px solid #dcfce7;">
            <div style="display:flex; align-items:center; gap:10px;">
              <div style="width:32px;height:32px;border-radius:8px;background:#dcfce7;color:#15803d;display:flex;align-items:center;justify-content:center;">
                <i class="fa-solid fa-boxes-packing"></i>
              </div>
              <div>
                <div style="font-size:16px;font-weight:800;">{{ data.kpis.packhouseMtHr }} <span style="font-size:11px;font-weight:600;">MT/hr</span></div>
                <div style="font-size:10.5px;color:#64748b;">Packhouse Output</div>
              </div>
            </div>
            <span class="t-badge success">IN</span>
          </div>

          <div style="display:flex; align-items:center; justify-content:space-between; padding:10px 12px; background:#eff6ff; border-radius:9px; border:1px solid #dbeafe;">
            <div style="display:flex; align-items:center; gap:10px;">
              <div style="width:32px;height:32px;border-radius:8px;background:#dbeafe;color:#1d4ed8;display:flex;align-items:center;justify-content:center;">
                <i class="fa-solid fa-flask"></i>
              </div>
              <div>
                <div style="font-size:16px;font-weight:800;">{{ data.kpis.qcPassRate }}%</div>
                <div style="font-size:10.5px;color:#64748b;">QC / Lab Pass Rate</div>
              </div>
            </div>
            <span class="t-badge info">QC</span>
          </div>

          <div style="display:flex; align-items:center; justify-content:space-between; padding:10px 12px; background:#fefce8; border-radius:9px; border:1px solid #fef08a;">
            <div style="display:flex; align-items:center; gap:10px;">
              <div style="width:32px;height:32px;border-radius:8px;background:#fef9c3;color:#a16207;display:flex;align-items:center;justify-content:center;">
                <i class="fa-solid fa-eye"></i>
              </div>
              <div>
                <div style="font-size:16px;font-weight:800;">{{ data.kpis.forkliftMovesToday }}</div>
                <div style="font-size:10.5px;color:#64748b;">Vision AI Forklift Moves</div>
              </div>
            </div>
            <span class="t-badge warning">AI</span>
          </div>
        </div>
      </div>
    </div>

    <!-- ROW 3: Product-wise Inventory | Chamber-wise with Empty Slots | Live Cold Store Map -->
    <div class="grid-3-row" *ngIf="data">
      <!-- Product-wise Inventory -->
      <div class="panel-card">
        <div class="panel-head">
          <h3>Product-wise Inventory (Boxes)</h3>
          <button class="panel-link" (click)="navigate.emit('inventory')">View All</button>
        </div>
        <div style="display:flex; gap:14px; justify-content:center; font-size:11px; margin-bottom:10px; color:#475569;">
          <span><span style="display:inline-block;width:9px;height:9px;background:#0c1e35;margin-right:4px;border-radius:2px;"></span>On Hand</span>
          <span><span style="display:inline-block;width:9px;height:9px;background:#0ea5e9;margin-right:4px;border-radius:2px;"></span>Available</span>
          <span><span style="display:inline-block;width:9px;height:9px;background:#6366f1;margin-right:4px;border-radius:2px;"></span>Allocated</span>
        </div>
        <div style="height:175px; display:flex; align-items:flex-end; justify-content:space-around; gap:8px; border-bottom:1px solid #e2e8f0; padding-bottom:4px;">
          <div *ngFor="let c of data.categoryInventory" style="flex:1; display:flex; flex-direction:column; align-items:center;">
            <div style="display:flex; align-items:flex-end; gap:2px; height:142px;">
              <div [style.height.%]="(c.onhand / maxCat) * 100" [title]="'On Hand: ' + c.onhand" style="width:9px; background:#0c1e35; border-radius:2px 2px 0 0;"></div>
              <div [style.height.%]="(c.available / maxCat) * 100" [title]="'Available: ' + c.available" style="width:9px; background:#0ea5e9; border-radius:2px 2px 0 0;"></div>
              <div [style.height.%]="(c.allocated / maxCat) * 100" [title]="'Allocated: ' + c.allocated" style="width:9px; background:#6366f1; border-radius:2px 2px 0 0;"></div>
            </div>
            <span style="font-size:10px; color:#475569; margin-top:5px; white-space:nowrap; overflow:hidden; text-overflow:ellipsis; max-width:58px;">{{ c.category }}</span>
          </div>
        </div>
      </div>

      <!-- Chamber-wise Inventory with Empty Slots -->
      <div class="panel-card">
        <div class="panel-head">
          <h3>Chamber-wise Inventory with Empty Slots</h3>
          <div class="switch-wrap" (click)="showEmptySlots = !showEmptySlots">
            <div class="switch-track" [class.on]="showEmptySlots"><div class="switch-thumb"></div></div>
            <span>Empty slots</span>
          </div>
        </div>
        <div style="display:flex; gap:14px; justify-content:center; font-size:11px; margin-bottom:10px; color:#475569;">
          <span><span style="display:inline-block;width:9px;height:9px;background:#0c1e35;margin-right:4px;border-radius:2px;"></span>Occupied</span>
          <span *ngIf="showEmptySlots"><span style="display:inline-block;width:9px;height:9px;background:#f59e0b;margin-right:4px;border-radius:2px;"></span>Empty Slots</span>
        </div>
        <div style="height:175px; display:flex; align-items:flex-end; justify-content:space-around; gap:16px; border-bottom:1px solid #e2e8f0; padding:0 10px 4px;">
          <div *ngFor="let r of data.chamberSlots" style="flex:1; display:flex; flex-direction:column; align-items:center;">
            <div style="display:flex; align-items:flex-end; gap:6px; height:136px;">
              <div [style.height.%]="(r.occupied / r.capacity) * 100" [title]="'Occupied: ' + r.occupied"
                   style="width:22px; background:#0c1e35; border-radius:4px 4px 0 0; position:relative;">
                <span style="position:absolute;top:-15px;left:50%;transform:translateX(-50%);font-size:9.5px;font-weight:700;color:#0f172a;">{{ r.occupied }}</span>
              </div>
              <div *ngIf="showEmptySlots" [style.height.%]="(r.empty / r.capacity) * 100" [title]="'Empty: ' + r.empty"
                   style="width:22px; background:#f59e0b; border-radius:4px 4px 0 0; position:relative;">
                <span style="position:absolute;top:-15px;left:50%;transform:translateX(-50%);font-size:9.5px;font-weight:700;color:#b45309;">{{ r.empty }}</span>
              </div>
            </div>
            <span style="font-size:11px; font-weight:700; color:#0f172a; margin-top:5px;">{{ r.roomCode }} ({{ r.tempC }}°C)</span>
          </div>
        </div>
      </div>

      <!-- Live Cold Storage & Yard Map -->
      <div class="panel-card">
        <div class="panel-head">
          <h3>Cold Store Map (Live)</h3>
          <button class="panel-link" (click)="navigate.emit('cold-chain')">View Larger</button>
        </div>
        <div style="display:grid; grid-template-columns:1fr 1fr; gap:8px; background:#f1f5f9; padding:10px; border-radius:10px;">
          <div *ngFor="let r of data.chamberSlots"
               (click)="navigate.emit('cold-chain')"
               style="padding:9px; border-radius:8px; cursor:pointer; color:#fff;"
               [style.background]="r.status === 'Nominal' ? (r.roomCode === 'C-03' ? '#1e3a8a' : '#0b63ce') : '#d97706'">
            <div style="display:flex; justify-content:space-between; font-size:11px; font-weight:800;">
              <span>{{ r.roomCode }}</span>
              <span>{{ r.tempC }}°C</span>
            </div>
            <div style="font-size:10px; opacity:0.9; margin-top:3px;">{{ r.occupied }}/{{ r.capacity }} Plts</div>
            <div style="height:4px; background:rgba(255,255,255,0.3); border-radius:4px; margin-top:5px; overflow:hidden;">
              <div [style.width.%]="(r.occupied / r.capacity) * 100" style="height:100%; background:#f5b82e;"></div>
            </div>
          </div>
        </div>
        <div style="margin-top:8px; padding:7px 9px; background:#eef5ff; border-radius:7px; font-size:10.5px; display:flex; align-items:center; justify-content:space-between;">
          <span><i class="fa-solid fa-dolly text-blue"></i> <strong>TRD78432</strong> → Staging B3-12</span>
          <span class="t-badge success" style="padding:1px 6px; font-size:9.5px;">AI 99.1%</span>
        </div>
      </div>
    </div>

    <!-- ROW 4: Active Exceptions & Trident One Quick Modules -->
    <div class="grid-2-1" *ngIf="data">
      <div class="panel-card">
        <div class="panel-head">
          <h3><i class="fa-solid fa-bell" style="color:#dc2626;"></i> Recent Exceptions &amp; Alerts</h3>
          <button class="panel-link" (click)="navigate.emit('reports')">Manage All Alerts</button>
        </div>
        <div class="table-wrap">
          <table class="t-table">
            <thead>
              <tr>
                <th>Code</th>
                <th>Category</th>
                <th>Source</th>
                <th>Message</th>
                <th>Severity</th>
                <th>Status</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let a of data.recentAlerts">
                <td><code class="code-pill">{{ a.alertCode }}</code></td>
                <td><strong>{{ a.category }}</strong></td>
                <td>{{ a.source }}</td>
                <td>{{ a.message }}</td>
                <td><span class="t-badge" [ngClass]="a.severity === 'Critical' ? 'danger' : (a.severity === 'Warning' ? 'warning' : 'info')">{{ a.severity }}</span></td>
                <td><span class="t-badge" [ngClass]="a.isResolved ? 'success' : 'neutral'">{{ a.isResolved ? 'Resolved' : 'Open' }}</span></td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <div class="panel-card">
        <div class="panel-head">
          <h3><i class="fa-solid fa-layer-group" style="color:#0b63ce;"></i> Trident One Pillars</h3>
        </div>
        <div style="display:grid; grid-template-columns:1fr 1fr; gap:9px;">
          <div (click)="navigate.emit('processing')" style="padding:12px; border-radius:9px; background:#fff7ed; border:1px solid #fed7aa; cursor:pointer;">
            <i class="fa-solid fa-industry" style="color:#ea580c; font-size:18px;"></i>
            <div style="font-weight:700; font-size:12px; margin-top:6px;">Processing &amp; Packhouse</div>
            <div style="font-size:10.5px; color:#64748b;">Intake, grading &amp; packing</div>
          </div>
          <div (click)="navigate.emit('quality')" style="padding:12px; border-radius:9px; background:#f5f3ff; border:1px solid #ddd6fe; cursor:pointer;">
            <i class="fa-solid fa-flask-vial" style="color:#7c3aed; font-size:18px;"></i>
            <div style="font-weight:700; font-size:12px; margin-top:6px;">Quality &amp; Laboratory</div>
            <div style="font-size:10.5px; color:#64748b;">QC checks &amp; compliance</div>
          </div>
          <div (click)="navigate.emit('cold-chain')" style="padding:12px; border-radius:9px; background:#eff6ff; border:1px solid #bfdbfe; cursor:pointer;">
            <i class="fa-solid fa-snowflake" style="color:#0284c7; font-size:18px;"></i>
            <div style="font-weight:700; font-size:12px; margin-top:6px;">Cold Chain WMS</div>
            <div style="font-size:10.5px; color:#64748b;">IoT temp &amp; FEFO stock</div>
          </div>
          <div (click)="navigate.emit('vision-ai')" style="padding:12px; border-radius:9px; background:#ecfdf5; border:1px solid #a7f3d0; cursor:pointer;">
            <i class="fa-solid fa-camera" style="color:#059669; font-size:18px;"></i>
            <div style="font-weight:700; font-size:12px; margin-top:6px;">Forklift Vision AI</div>
            <div style="font-size:10.5px; color:#64748b;">Camera pallet moves</div>
          </div>
        </div>
      </div>
    </div>
  `
})
export class DashboardComponent implements OnInit {
  @Output() navigate = new EventEmitter<string>();
  data: any = null;
  showEmptySlots = true;
  maxTrend = 100;
  maxCat = 160;

  constructor(private api: TridentApiService) {}

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.api.getDashboard().subscribe({
      next: (res) => {
        this.data = res;
        this.maxTrend = Math.max(10, ...res.movementTrend.map((x: any) => Math.max(x.inbound, x.outbound)));
        this.maxCat = Math.max(20, ...res.categoryInventory.map((x: any) => x.onhand));
      }
    });
  }
}
