import { Component, OnInit } from '@angular/core';
import { TridentApiService } from '../../services/trident-api.service';

@Component({
  selector: 'app-vision-ai',
  template: `
    <div class="page-header-row">
      <div>
        <h2 class="page-title">Warehouse Forklift Vision AI &amp; Material Movement</h2>
        <p class="page-subtitle">Camera-based pallet movement automation for warehouse and cold-chain operations</p>
      </div>
      <div style="display:flex; gap:8px;">
        <button class="t-btn t-btn-outline t-btn-sm" (click)="load()"><i class="fa-solid fa-rotate"></i> Refresh</button>
        <button class="t-btn t-btn-amber t-btn-sm" (click)="showModal = true"><i class="fa-solid fa-plus"></i> Assign Forklift Task</button>
      </div>
    </div>

    <!-- 5-Step Vision AI Flow (Slide 8) -->
    <div class="panel-card">
      <div class="panel-head">
        <h3><i class="fa-solid fa-video" style="color:#0b63ce;"></i> Automated 5-Step Vision AI Movement Flow</h3>
        <span class="t-badge success" *ngIf="data">Avg Confidence {{ data.summary.avgConfidencePct }}%</span>
      </div>
      <div class="flow-stepper">
        <div class="flow-step done"><div class="flow-step-num">1</div><div class="flow-step-name">Task Assigned</div><div class="flow-step-sub">Move Pallet directive</div></div>
        <i class="fa-solid fa-chevron-right flow-arrow"></i>
        <div class="flow-step done"><div class="flow-step-num">2</div><div class="flow-step-name">Pallet / Load ID</div><div class="flow-step-sub">AI camera &amp; barcode</div></div>
        <i class="fa-solid fa-chevron-right flow-arrow"></i>
        <div class="flow-step done"><div class="flow-step-num">3</div><div class="flow-step-name">Pickup Verification</div><div class="flow-step-sub">Depth + rack confirm</div></div>
        <i class="fa-solid fa-chevron-right flow-arrow"></i>
        <div class="flow-step active"><div class="flow-step-num">4</div><div class="flow-step-name">Putaway / Staging Verify</div><div class="flow-step-sub">Destination B3-12</div></div>
        <i class="fa-solid fa-chevron-right flow-arrow"></i>
        <div class="flow-step"><div class="flow-step-num">5</div><div class="flow-step-name">Inventory Updated</div><div class="flow-step-sub">Real-time WMS sync</div></div>
      </div>
    </div>

    <!-- Live AI Vision HUD + KPI Summary -->
    <div class="grid-2-1" *ngIf="data">
      <!-- Featured Live AI Vision Card (Slide 8: TRD78432 Apples 56 Boxes) -->
      <div class="panel-card" style="background:linear-gradient(135deg,#0c1e35 0%,#15345c 100%); color:#fff; border:none;">
        <div style="display:flex; justify-content:space-between; align-items:center; margin-bottom:14px;">
          <div style="display:flex; align-items:center; gap:8px;">
            <span class="live-dot"></span>
            <strong style="font-size:13px; letter-spacing:0.6px;">LIVE AI VISION — FORKLIFT {{ featured?.forkliftId || 'FL-01' }}</strong>
          </div>
          <span class="t-badge success" style="background:#10b981; color:#fff;">Confidence {{ featured?.aiConfidencePct || 99.1 }}%</span>
        </div>

        <div style="display:grid; grid-template-columns:1.1fr 1fr; gap:16px; align-items:center;">
          <div style="background:rgba(255,255,255,0.08); border:1.5px solid #38bdf8; border-radius:12px; padding:16px;">
            <div style="font-size:11px; color:#7dd3fc; font-weight:700; letter-spacing:1px; margin-bottom:8px;">
              <i class="fa-solid fa-crosshairs"></i> AI VISION DETECTION
            </div>
            <div style="font-size:14px; display:flex; flex-direction:column; gap:6px;">
              <div><span style="color:#94a3b8;">Pallet :</span> <strong>{{ featured?.palletId || 'TRD78432' }}</strong></div>
              <div><span style="color:#94a3b8;">Product :</span> <strong>{{ featured?.productName || 'Apples' }}</strong></div>
              <div><span style="color:#94a3b8;">Qty :</span> <strong>{{ featured?.boxQty || 56 }} Boxes</strong></div>
              <div><span style="color:#94a3b8;">Destination :</span> <strong style="color:#f5b82e;">{{ featured?.toLocation || 'Staging B3-12' }}</strong></div>
            </div>
          </div>

          <div style="background:rgba(255,255,255,0.06); border:1px solid rgba(255,255,255,0.16); border-radius:12px; padding:14px;">
            <div style="font-size:11px; color:#cbd5e1; font-weight:700; margin-bottom:8px;">MOVE DIRECTIVE</div>
            <div style="font-size:12.5px; margin-bottom:6px;"><i class="fa-solid fa-circle-dot" style="color:#38bdf8;"></i> FROM <strong>{{ featured?.fromLocation || 'Cold Room A1' }}</strong></div>
            <div style="font-size:12.5px; margin-bottom:10px;"><i class="fa-solid fa-circle-check" style="color:#10b981;"></i> TO <strong>{{ featured?.toLocation || 'Staging B3-12' }}</strong></div>
            <div style="font-size:11px; color:#94a3b8;">Step {{ featured?.currentStep || 4 }}/5 — {{ featured?.stepLabel || 'Putaway / Staging Verification' }}</div>
            <button *ngIf="featured && featured.currentStep < 5"
                    class="t-btn t-btn-amber t-btn-sm" style="margin-top:10px; width:100%;"
                    (click)="advance(featured.id)">
              <i class="fa-solid fa-forward-step"></i> Confirm &amp; Advance Step
            </button>
          </div>
        </div>
      </div>

      <!-- Fleet KPIs & Solution Components -->
      <div class="panel-card">
        <div class="panel-head"><h3>Solution Components &amp; Outcomes</h3></div>
        <div style="display:grid; grid-template-columns:1fr 1fr; gap:8px; margin-bottom:12px;">
          <div style="padding:9px; background:#eff6ff; border-radius:8px; font-size:11.5px; font-weight:600;"><i class="fa-solid fa-camera text-blue"></i> AI Cameras</div>
          <div style="padding:9px; background:#ecfafd; border-radius:8px; font-size:11.5px; font-weight:600;"><i class="fa-solid fa-cube text-cyan"></i> Depth Sensing</div>
          <div style="padding:9px; background:#f0fdf4; border-radius:8px; font-size:11.5px; font-weight:600;"><i class="fa-solid fa-microchip text-green"></i> Edge AI</div>
          <div style="padding:9px; background:#fefce8; border-radius:8px; font-size:11.5px; font-weight:600;"><i class="fa-solid fa-barcode text-amber"></i> Barcode / Visual ID</div>
        </div>
        <div style="font-size:11.5px; color:#475569; display:flex; flex-direction:column; gap:6px; border-top:1px solid #e2e8f0; padding-top:10px;">
          <div><i class="fa-solid fa-check" style="color:#10b981;"></i> Manual scanning reduced by <strong>{{ data.summary.manualScanReductionPct }}%</strong></div>
          <div><i class="fa-solid fa-check" style="color:#10b981;"></i> <strong>{{ data.summary.totalMovesToday }}</strong> automated moves captured today</div>
          <div><i class="fa-solid fa-check" style="color:#10b981;"></i> Real-time rack &amp; staging visibility via WMS</div>
        </div>
      </div>
    </div>

    <!-- Active Forklift Tasks -->
    <div class="panel-card" *ngIf="data">
      <div class="panel-head">
        <h3><i class="fa-solid fa-list-check" style="color:#0b63ce;"></i> Forklift Movement Tasks</h3>
      </div>
      <div class="table-wrap">
        <table class="t-table">
          <thead>
            <tr>
              <th>Task</th><th>Forklift</th><th>Pallet</th><th>Product &amp; Qty</th><th>Route</th><th>Step (1-5)</th><th>AI Conf.</th><th>Status</th><th>Action</th>
            </tr>
          </thead>
          <tbody>
            <tr *ngFor="let t of data.tasks">
              <td><code class="code-pill">{{ t.taskCode }}</code></td>
              <td><strong>{{ t.forkliftId }}</strong><div style="font-size:10.5px;color:#64748b;">{{ t.operatorName }}</div></td>
              <td><code class="code-pill">{{ t.palletId }}</code></td>
              <td><strong>{{ t.productName }}</strong> ({{ t.boxQty }} Boxes)</td>
              <td>{{ t.fromLocation }} → <strong>{{ t.toLocation }}</strong></td>
              <td><span class="t-badge info">{{ t.currentStep }}/5 • {{ t.stepLabel }}</span></td>
              <td>{{ t.aiConfidencePct > 0 ? t.aiConfidencePct + '%' : '—' }}</td>
              <td><span class="t-badge" [ngClass]="t.status === 'Completed' ? 'success' : (t.status === 'In Progress' ? 'warning' : 'neutral')">{{ t.status }}</span></td>
              <td>
                <button class="t-btn t-btn-primary t-btn-sm" [disabled]="t.currentStep >= 5" (click)="advance(t.id)">
                  {{ t.currentStep >= 5 ? 'Updated' : 'Verify Next' }}
                </button>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <!-- Modal -->
    <div class="modal-backdrop" *ngIf="showModal">
      <div class="modal-card">
        <div class="modal-head">
          <h3>Assign Vision AI Forklift Task</h3>
          <button class="icon-btn" (click)="showModal = false"><i class="fa-solid fa-xmark"></i></button>
        </div>
        <div class="modal-body form-grid-2">
          <div class="form-field"><label>Forklift</label><select class="t-select" [(ngModel)]="form.forkliftId"><option>FL-01</option><option>FL-02</option><option>FL-03</option></select></div>
          <div class="form-field"><label>Operator</label><input class="t-input" [(ngModel)]="form.operatorName"></div>
          <div class="form-field"><label>Pallet ID</label><input class="t-input" [(ngModel)]="form.palletId"></div>
          <div class="form-field"><label>Product</label><input class="t-input" [(ngModel)]="form.productName"></div>
          <div class="form-field"><label>Box Qty</label><input class="t-input" type="number" [(ngModel)]="form.boxQty"></div>
          <div class="form-field"><label>From Location</label><input class="t-input" [(ngModel)]="form.fromLocation"></div>
          <div class="form-field"><label>To Location</label><input class="t-input" [(ngModel)]="form.toLocation"></div>
        </div>
        <div class="modal-foot">
          <button class="t-btn t-btn-outline" (click)="showModal = false">Cancel</button>
          <button class="t-btn t-btn-primary" (click)="saveTask()">Assign Task</button>
        </div>
      </div>
    </div>
  `
})
export class VisionAiComponent implements OnInit {
  data: any = null;
  featured: any = null;
  showModal = false;
  form = { forkliftId: 'FL-01', operatorName: 'Ramesh Pawar', palletId: 'TRD78490', productName: 'Apples', boxQty: 56, fromLocation: 'Cold Room A1 (C-01)', toLocation: 'Staging B3-12' };

  constructor(private api: TridentApiService) {}
  ngOnInit(): void { this.load(); }

  load(): void {
    this.api.getVisionAiOverview().subscribe(res => {
      this.data = res;
      this.featured = res.tasks.find((t: any) => t.palletId === 'TRD78432') || res.tasks[0];
    });
  }
  advance(id: number): void {
    this.api.advanceForkliftTask(id).subscribe(() => this.load());
  }
  saveTask(): void {
    this.api.createForkliftTask(this.form).subscribe(() => {
      this.showModal = false;
      this.load();
    });
  }
}
