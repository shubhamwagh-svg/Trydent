import { Component, OnInit } from '@angular/core';
import { TridentApiService } from '../../services/trident-api.service';

@Component({
  selector: 'app-wms-ops',
  template: `
    <div class="page-header-row">
      <div>
        <h2 class="page-title">Cycle Count &amp; Returns</h2>
        <p class="page-subtitle">Stock reconciliation &amp; customer returns ported from GreaterWMS (cyclecount &amp; returns modules)</p>
      </div>
      <div class="sub-tabs">
        <button class="sub-tab" [class.active]="tab === 'cycle'" (click)="tab = 'cycle'">Cycle Counts</button>
        <button class="sub-tab" [class.active]="tab === 'returns'" (click)="tab = 'returns'">Customer Returns</button>
      </div>
    </div>

    <div class="panel-card" *ngIf="tab === 'cycle'">
      <div class="panel-head"><h3><i class="fa-solid fa-clipboard-list" style="color:#0b63ce;"></i> Inventory Cycle Count Tasks</h3></div>
      <div class="table-wrap">
        <table class="t-table">
          <thead><tr><th>Code</th><th>Room / Bin</th><th>Goods</th><th>System Qty</th><th>Physical Qty</th><th>Variance</th><th>Counter</th><th>Status</th><th>Action</th></tr></thead>
          <tbody>
            <tr *ngFor="let c of counts">
              <td><code class="code-pill">{{ c.countCode }}</code></td>
              <td><strong>{{ c.roomCode }}</strong> • {{ c.binName }}</td>
              <td>{{ c.goodsDesc }}</td>
              <td>{{ c.systemQty }}</td>
              <td><strong>{{ c.physicalQty }}</strong></td>
              <td><span class="t-badge" [ngClass]="c.variance === 0 ? 'success' : 'warning'">{{ c.variance }}</span></td>
              <td>{{ c.counterName }}</td>
              <td><span class="t-badge" [ngClass]="c.status === 'Reconciled' ? 'success' : 'info'">{{ c.status }}</span></td>
              <td><button class="t-btn t-btn-success t-btn-sm" [disabled]="c.status === 'Reconciled'" (click)="reconcile(c.id)">Reconcile</button></td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <div class="panel-card" *ngIf="tab === 'returns'">
      <div class="panel-head"><h3><i class="fa-solid fa-rotate-left" style="color:#d97706;"></i> Returns Processing</h3></div>
      <div class="table-wrap">
        <table class="t-table">
          <thead><tr><th>Return Code</th><th>Original DN</th><th>Customer</th><th>Goods</th><th>Qty</th><th>Reason</th><th>Status</th><th>Action</th></tr></thead>
          <tbody>
            <tr *ngFor="let r of returns">
              <td><code class="code-pill">{{ r.returnCode }}</code></td>
              <td>{{ r.originalDnCode }}</td>
              <td><strong>{{ r.customer }}</strong></td>
              <td>{{ r.goodsDesc }}</td>
              <td>{{ r.totalQty }}</td>
              <td>{{ r.reason }}</td>
              <td><span class="t-badge" [ngClass]="r.status === 'Restocked' ? 'success' : (r.status.includes('Damaged') ? 'danger' : 'warning')">{{ r.status }}</span></td>
              <td style="display:flex; gap:4px;">
                <button class="t-btn t-btn-success t-btn-sm" (click)="setReturn(r.id, 'Restocked')">Restock</button>
                <button class="t-btn t-btn-outline t-btn-sm" (click)="setReturn(r.id, 'Damaged/Disposed')">Dispose</button>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>
  `
})
export class WmsOpsComponent implements OnInit {
  tab: 'cycle' | 'returns' = 'cycle';
  counts: any[] = [];
  returns: any[] = [];

  constructor(private api: TridentApiService) {}
  ngOnInit(): void { this.load(); }
  load(): void {
    this.api.getCycleCounts().subscribe(c => this.counts = c);
    this.api.getReturns().subscribe(r => this.returns = r);
  }
  reconcile(id: number): void { this.api.reconcileCycleCount(id).subscribe(() => this.load()); }
  setReturn(id: number, status: string): void { this.api.updateReturnStatus(id, status).subscribe(() => this.load()); }
}
