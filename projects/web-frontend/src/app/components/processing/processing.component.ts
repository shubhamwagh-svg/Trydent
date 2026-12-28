import { Component, OnInit } from '@angular/core';
import { TridentApiService } from '../../services/trident-api.service';

@Component({
  selector: 'app-processing',
  template: `
    <div class="page-header-row">
      <div>
        <h2 class="page-title">Processing &amp; Packhouse</h2>
        <p class="page-subtitle">Intake, grading, packing and live production visibility — farm to release-ready pallet</p>
      </div>
      <div style="display:flex; gap:8px;">
        <button class="t-btn t-btn-outline t-btn-sm" (click)="load()"><i class="fa-solid fa-rotate"></i> Refresh</button>
        <button class="t-btn t-btn-amber t-btn-sm" (click)="showModal = true"><i class="fa-solid fa-plus"></i> New Intake Batch</button>
      </div>
    </div>

    <!-- KPI Row -->
    <div class="kpi-strip-4" *ngIf="data">
      <div class="kpi-pastel-card blue">
        <div class="kpi-top"><i class="fa-solid fa-scale-balanced" style="color:#0b63ce;"></i><span class="kpi-value">{{ (data.summary.totalIntakeKg / 1000) | number:'1.1-1' }}<span class="kpi-unit">MT</span></span></div>
        <span class="kpi-label">Total Intake Weight</span>
      </div>
      <div class="kpi-pastel-card green">
        <div class="kpi-top"><i class="fa-solid fa-gears" style="color:#10b981;"></i><span class="kpi-value">{{ data.summary.totalThroughputMtHr }}<span class="kpi-unit">MT/hr</span></span></div>
        <span class="kpi-label">Line Throughput ({{ data.summary.activeLines }} Running)</span>
      </div>
      <div class="kpi-pastel-card yellow">
        <div class="kpi-top"><i class="fa-solid fa-box" style="color:#d97706;"></i><span class="kpi-value">{{ data.summary.boxesPackedToday | number }}</span></div>
        <span class="kpi-label">Boxes Packed Today ({{ data.summary.palletsPackedToday }} Plts)</span>
      </div>
      <div class="kpi-pastel-card purple">
        <div class="kpi-top"><i class="fa-solid fa-chart-line" style="color:#6366f1;"></i><span class="kpi-value">{{ data.summary.avgYieldPct }}%</span></div>
        <span class="kpi-label">Average Grading Yield</span>
      </div>
    </div>

    <!-- Packing Lines Visibility Cards -->
    <div class="panel-card" *ngIf="data">
      <div class="panel-head">
        <h3><i class="fa-solid fa-industry" style="color:#ea580c;"></i> Live Packhouse Lines</h3>
      </div>
      <div class="kpi-strip-4">
        <div *ngFor="let line of data.packingLines" style="border:1px solid #e2e8f0; border-radius:10px; padding:12px; background:#f8fafc;">
          <div style="display:flex; justify-content:space-between; align-items:center;">
            <code class="code-pill">{{ line.lineCode }}</code>
            <span class="t-badge" [ngClass]="line.status === 'Running' ? 'success' : 'warning'">{{ line.status }}</span>
          </div>
          <div style="font-weight:700; font-size:12.5px; margin-top:8px;">{{ line.lineName }}</div>
          <div style="font-size:11px; color:#475569; margin-top:2px;">{{ line.activeProduct }} • {{ line.activeBatch }}</div>
          <div style="display:flex; justify-content:space-between; font-size:11.5px; margin-top:10px; font-weight:600;">
            <span>{{ line.throughputMtHr }} / {{ line.targetMtHr }} MT/hr</span>
            <span style="color:#10b981;">Yield {{ line.yieldPct }}%</span>
          </div>
          <div style="height:6px; background:#e2e8f0; border-radius:4px; margin-top:5px; overflow:hidden;">
            <div [style.width.%]="(line.throughputMtHr / line.targetMtHr) * 100 > 100 ? 100 : (line.throughputMtHr / line.targetMtHr) * 100"
                 style="height:100%; background:#0b63ce;"></div>
          </div>
          <div style="font-size:10.5px; color:#64748b; margin-top:6px;">{{ line.palletsPackedToday }} Pallets • {{ line.boxesPackedToday }} Boxes</div>
        </div>
      </div>
    </div>

    <!-- Intake & Grading Batches -->
    <div class="panel-card" *ngIf="data">
      <div class="panel-head">
        <h3><i class="fa-solid fa-seedling" style="color:#10b981;"></i> Intake &amp; Grading Batches (Genealogy)</h3>
      </div>
      <div class="table-wrap">
        <table class="t-table">
          <thead>
            <tr>
              <th>Batch Code</th>
              <th>Grower / Origin</th>
              <th>Product &amp; Variety</th>
              <th>Net Wt (kg)</th>
              <th>Crates</th>
              <th>Temp</th>
              <th>Grade</th>
              <th>Stage</th>
              <th>Action</th>
            </tr>
          </thead>
          <tbody>
            <tr *ngFor="let b of data.intakeBatches">
              <td><code class="code-pill">{{ b.batchCode }}</code></td>
              <td><strong>{{ b.growerName }}</strong><div style="font-size:10.5px;color:#64748b;">{{ b.farmOrigin }}</div></td>
              <td>{{ b.productName }} <span style="color:#64748b;">({{ b.variety }})</span></td>
              <td>{{ b.netWeightKg | number }}</td>
              <td>{{ b.crateCount }}</td>
              <td><span class="t-badge info">{{ b.arrivalTempC }}°C</span></td>
              <td><span class="t-badge" [ngClass]="b.gradeAssigned === 'Pending' ? 'neutral' : 'success'">{{ b.gradeAssigned }}</span></td>
              <td><span class="t-badge purple">{{ b.stage }}</span></td>
              <td>
                <button class="t-btn t-btn-primary t-btn-sm" [disabled]="b.stage === 'Released'" (click)="advance(b)">
                  {{ b.stage === 'Released' ? 'Done' : 'Next Stage' }}
                </button>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <!-- Packing Orders & Export Grading Breakdown -->
    <div class="grid-2-1" *ngIf="data">
      <div class="panel-card">
        <div class="panel-head">
          <h3><i class="fa-solid fa-boxes-packing" style="color:#0b63ce;"></i> Active Packing Orders</h3>
        </div>
        <div class="table-wrap">
          <table class="t-table">
            <thead><tr><th>Order</th><th>Batch</th><th>Product &amp; Format</th><th>Line</th><th>Packed / Target</th><th>Target Cold Room</th><th>Status</th></tr></thead>
            <tbody>
              <tr *ngFor="let o of data.packingOrders">
                <td><code class="code-pill">{{ o.orderCode }}</code></td>
                <td>{{ o.batchCode }}</td>
                <td><strong>{{ o.productName }}</strong><div style="font-size:10px;color:#64748b;">{{ o.packFormat }}</div></td>
                <td>{{ o.lineCode }}</td>
                <td><strong>{{ o.packedBoxes }}</strong> / {{ o.targetBoxes }}</td>
                <td><span class="t-badge info">{{ o.targetColdRoom }}</span></td>
                <td><span class="t-badge" [ngClass]="o.status === 'Completed' ? 'success' : 'warning'">{{ o.status }}</span></td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <div class="panel-card">
        <div class="panel-head">
          <h3><i class="fa-solid fa-chart-pie" style="color:#10b981;"></i> Export Grading Split</h3>
        </div>
        <div style="display:flex; flex-direction:column; gap:10px; font-size:12px;">
          <div>
            <div style="display:flex; justify-content:space-between; margin-bottom:3px;"><span><strong>Grade A (Export)</strong></span><span>78%</span></div>
            <div style="height:8px; background:#e2e8f0; border-radius:4px; overflow:hidden;"><div style="width:78%; height:100%; background:#10b981;"></div></div>
          </div>
          <div>
            <div style="display:flex; justify-content:space-between; margin-bottom:3px;"><span><strong>Grade B (Domestic Retail)</strong></span><span>14%</span></div>
            <div style="height:8px; background:#e2e8f0; border-radius:4px; overflow:hidden;"><div style="width:14%; height:100%; background:#0b63ce;"></div></div>
          </div>
          <div>
            <div style="display:flex; justify-content:space-between; margin-bottom:3px;"><span><strong>Processing / Pulp</strong></span><span>5%</span></div>
            <div style="height:8px; background:#e2e8f0; border-radius:4px; overflow:hidden;"><div style="width:5%; height:100%; background:#f59e0b;"></div></div>
          </div>
          <div>
            <div style="display:flex; justify-content:space-between; margin-bottom:3px;"><span><strong>Reject / Cull</strong></span><span>3%</span></div>
            <div style="height:8px; background:#e2e8f0; border-radius:4px; overflow:hidden;"><div style="width:3%; height:100%; background:#dc2626;"></div></div>
          </div>
        </div>
      </div>
    </div>

    <!-- Add Intake Modal -->
    <div class="modal-backdrop" *ngIf="showModal">
      <div class="modal-card">
        <div class="modal-head">
          <h3>Register New Farm Intake Batch</h3>
          <button class="icon-btn" (click)="showModal = false"><i class="fa-solid fa-xmark"></i></button>
        </div>
        <div class="modal-body form-grid-2">
          <div class="form-field"><label>Grower Name</label><input class="t-input" [(ngModel)]="form.growerName" placeholder="e.g. Sahyadri Farms"></div>
          <div class="form-field"><label>Farm Origin</label><input class="t-input" [(ngModel)]="form.farmOrigin" placeholder="e.g. Nashik, MH"></div>
          <div class="form-field"><label>Product</label><input class="t-input" [(ngModel)]="form.productName" placeholder="Apples, Grapes..."></div>
          <div class="form-field"><label>Variety</label><input class="t-input" [(ngModel)]="form.variety" placeholder="Royal Gala"></div>
          <div class="form-field"><label>Net Weight (kg)</label><input class="t-input" type="number" [(ngModel)]="form.netWeightKg"></div>
          <div class="form-field"><label>Crate Count</label><input class="t-input" type="number" [(ngModel)]="form.crateCount"></div>
          <div class="form-field"><label>Arrival Temp (°C)</label><input class="t-input" type="number" step="0.1" [(ngModel)]="form.arrivalTempC"></div>
          <div class="form-field"><label>Vehicle No</label><input class="t-input" [(ngModel)]="form.vehicleNo" placeholder="MH15TR1234"></div>
        </div>
        <div class="modal-foot">
          <button class="t-btn t-btn-outline" (click)="showModal = false">Cancel</button>
          <button class="t-btn t-btn-primary" (click)="saveIntake()">Save Batch</button>
        </div>
      </div>
    </div>
  `
})
export class ProcessingComponent implements OnInit {
  data: any = null;
  showModal = false;
  form: any = { growerName: 'Sahyadri Farms', farmOrigin: 'Nashik, MH', productName: 'Apples', variety: 'Fuji', netWeightKg: 8500, crateCount: 400, arrivalTempC: 4.5, vehicleNo: 'MH15AB9988', stage: 'Intake', gradeAssigned: 'Pending' };

  constructor(private api: TridentApiService) {}

  ngOnInit(): void { this.load(); }

  load(): void {
    this.api.getProcessingOverview().subscribe(res => this.data = res);
  }

  advance(b: any): void {
    this.api.advanceIntakeStage(b.id).subscribe(() => this.load());
  }

  saveIntake(): void {
    this.form.grossWeightKg = Math.round(this.form.netWeightKg * 1.08);
    this.api.createIntakeBatch(this.form).subscribe(() => {
      this.showModal = false;
      this.load();
    });
  }
}
