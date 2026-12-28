import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { CROPS } from '../../data/master-options';
import { CropType } from '../../models/gp.models';
import { GpStoreService } from '../../services/gp-store.service';
import { daysUntil, formatInr, statusBadgeClass } from '../../utils/format.util';

@Component({
  selector: 'app-gp-overview',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    .gp-clean-page { display: flex; flex-direction: column; gap: 18px; }
    .clean-hd { display: flex; justify-content: space-between; align-items: center; flex-wrap: wrap; gap: 12px; }
    .clean-hd h2 { margin: 0; font-size: 20px; font-weight: 700; color: #0b1f3a; letter-spacing: -0.02em; }
    .kpi-row { display: grid; grid-template-columns: repeat(6, minmax(0, 1fr)); gap: 12px; }
    .flow-row { display: grid; grid-template-columns: repeat(6, minmax(0, 1fr)); gap: 10px; }
    .flow-card {
      padding: 12px 14px; background: #fff; border: 1px solid #e2e8f0; border-radius: 10px;
      text-decoration: none; color: #0f172a; display: flex; align-items: center; justify-content: space-between;
      transition: border-color 140ms;
      &:hover { border-color: #1d63dc; }
    }
    .flow-lbl { font-size: 12.5px; font-weight: 600; color: #334155; }
    .flow-num { font-size: 15px; font-weight: 700; color: #0b1f3a; font-variant-numeric: tabular-nums; }
    .two-col { display: grid; grid-template-columns: 1.35fr 1fr; gap: 14px; }
    .crop-item { display: flex; flex-direction: column; gap: 6px; padding: 8px 0; cursor: pointer; }
    .crop-top { display: flex; justify-content: space-between; font-size: 13px; }
    .crop-bar { height: 8px; border-radius: 999px; background: #f1f5f9; overflow: hidden; display: flex; }
    .c-ok { background: #10b981; } .c-hold { background: #e11d48; } .c-pend { background: #3b82f6; }
    .attn-row {
      display: flex; align-items: center; justify-content: space-between; gap: 10px;
      padding: 10px 12px; border: 1px solid #f1f5f9; border-radius: 9px; background: #f8fafc; margin-bottom: 8px;
    }
    .attn-main { min-width: 0; }
    .attn-title { font-size: 13px; font-weight: 600; color: #0f172a; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    @media (max-width: 1280px) { .kpi-row, .flow-row { grid-template-columns: repeat(3, 1fr); } }
    @media (max-width: 960px) { .two-col { grid-template-columns: 1fr; } }
    @media (max-width: 600px) { .kpi-row, .flow-row { grid-template-columns: repeat(2, 1fr); } }
  `,
  template: `
    <div class="gp-clean-page">
      <div class="clean-hd">
        <h2>Grower & Procurement</h2>
        <div class="gp-actions">
          <a routerLink="../growers" class="gp-btn outline sm">+ Grower</a>
          <a routerLink="../harvest" class="gp-btn outline sm">+ Harvest Plan</a>
          <a routerLink="../grn" class="gp-btn primary sm">+ New GRN</a>
        </div>
      </div>

      <section class="kpi-row" aria-label="Procurement KPIs">
        <a routerLink="../growers" class="gp-kpi t-emerald is-click" style="text-decoration:none;">
          <span class="gp-kpi-lbl">Active Growers</span>
          <span class="gp-kpi-val">{{ activeGrowers() }}</span>
        </a>
        <a routerLink="../harvest" class="gp-kpi t-navy is-click" style="text-decoration:none;">
          <span class="gp-kpi-lbl">Harvest Lots</span>
          <span class="gp-kpi-val">{{ store.harvestPlans().length }}</span>
        </a>
        <a routerLink="../grn" class="gp-kpi is-click" style="text-decoration:none;">
          <span class="gp-kpi-lbl">Inbound Weight</span>
          <span class="gp-kpi-val">{{ totalReceivedMt().toFixed(1) }} MT</span>
        </a>
        <a routerLink="../qc-hold" class="gp-kpi t-rose is-click" style="text-decoration:none;">
          <span class="gp-kpi-lbl">Active Holds</span>
          <span class="gp-kpi-val" style="color:#be123c;">{{ holdBatches().length }}</span>
        </a>
        <a routerLink="../packing" class="gp-kpi t-purple is-click" style="text-decoration:none;">
          <span class="gp-kpi-lbl">Pallets Ready</span>
          <span class="gp-kpi-val">{{ store.pallets().length }}</span>
        </a>
        <a routerLink="../settlement" class="gp-kpi t-amber is-click" style="text-decoration:none;">
          <span class="gp-kpi-lbl">Pending Payout</span>
          <span class="gp-kpi-val">{{ formatInr(pendingPayout()) }}</span>
        </a>
      </section>

      <section class="flow-row" aria-label="Module stages">
        <a routerLink="../growers" class="flow-card"><span class="flow-lbl">Growers</span><span class="flow-num">{{ store.growers().length }}</span></a>
        <a routerLink="../harvest" class="flow-card"><span class="flow-lbl">Harvest</span><span class="flow-num">{{ totalPlannedMt().toFixed(0) }} MT</span></a>
        <a routerLink="../grn" class="flow-card"><span class="flow-lbl">GRN</span><span class="flow-num">{{ store.batches().length }}</span></a>
        <a routerLink="../qc-hold" class="flow-card"><span class="flow-lbl">QC Holds</span><span class="flow-num">{{ holdBatches().length }}</span></a>
        <a routerLink="../settlement" class="flow-card"><span class="flow-lbl">Settlement</span><span class="flow-num">{{ store.settlements().length }}</span></a>
        <a routerLink="../packing" class="flow-card"><span class="flow-lbl">Pallets</span><span class="flow-num">{{ store.pallets().length }}</span></a>
      </section>

      <div class="two-col">
        <section class="gp-card">
          <div class="gp-card-hd">
            <h3>Volume by Crop</h3>
            @if (cropFilter()) {
              <button type="button" class="gp-btn ghost sm" (click)="cropFilter.set(null)">Show All</button>
            }
          </div>
          <div class="gp-card-bd">
            @for (row of cropBreakdown(); track row.crop) {
              <div class="crop-item" (click)="cropFilter.set(row.crop)">
                <div class="crop-top">
                  <strong>{{ row.crop }}</strong>
                  <span class="gp-num">{{ row.total.toFixed(1) }} MT</span>
                </div>
                <div class="crop-bar">
                  <div class="c-ok" [style.width.%]="row.clearPct"></div>
                  <div class="c-hold" [style.width.%]="row.holdPct"></div>
                  <div class="c-pend" [style.width.%]="row.otherPct"></div>
                </div>
              </div>
            }
          </div>
        </section>

        <section class="gp-card">
          <div class="gp-card-hd"><h3>Needs Attention</h3></div>
          <div class="gp-card-bd">
            @for (h of holdBatches(); track h.id) {
              <div class="attn-row">
                <div class="attn-main">
                  <div class="attn-title">{{ h.id }} · {{ h.crop }}</div>
                  <span class="gp-badge b-rose">{{ h.status }}</span>
                </div>
                <button type="button" class="gp-btn outline sm" (click)="store.statusModalBatchId.set(h.id)">Review</button>
              </div>
            }
            @for (g of expiringCerts(); track g.id) {
              <div class="attn-row">
                <div class="attn-main">
                  <div class="attn-title">{{ g.name }}</div>
                  <span class="gp-badge b-amber">Cert {{ daysLeft(g.globalGapExpiry) }}d left</span>
                </div>
                <a routerLink="../growers" class="gp-btn ghost sm">Open</a>
              </div>
            }
          </div>
        </section>
      </div>

      <section class="gp-card">
        <div class="gp-card-hd">
          <h3>Recent Batches</h3>
          <a routerLink="../grn" class="gp-btn ghost sm">View All</a>
        </div>
        <div class="gp-table-wrap">
          <table class="gp-table">
            <thead>
              <tr>
                <th>Batch ID</th>
                <th>Grower</th>
                <th>Crop</th>
                <th>Weight</th>
                <th>Status</th>
                <th>Action</th>
              </tr>
            </thead>
            <tbody>
              @for (b of visibleBatches(); track b.id) {
                <tr>
                  <td><button type="button" class="gp-id" (click)="store.traceDrawerBatchId.set(b.id)">{{ b.id }}</button></td>
                  <td>{{ growerName(b.growerId) }}</td>
                  <td>{{ b.crop }}</td>
                  <td class="gp-num">{{ b.netMt.toFixed(1) }} MT</td>
                  <td><span class="gp-badge" [class]="badge(b.status)">{{ b.status }}</span></td>
                  <td>
                    <div class="gp-row-acts">
                      <button type="button" class="gp-btn outline sm" (click)="store.statusModalBatchId.set(b.id)">Status</button>
                      <button type="button" class="gp-btn ghost sm" (click)="store.traceDrawerBatchId.set(b.id)">Trace</button>
                    </div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </section>
    </div>
  `,
})
export class GpOverviewComponent {
  readonly store = inject(GpStoreService);
  readonly cropFilter = signal<CropType | null>(null);

  readonly activeGrowers = computed(() => this.store.growers().filter((g) => g.status === 'Active').length);
  readonly expiringCerts = computed(() => this.store.growers().filter((g) => daysUntil(g.globalGapExpiry) <= 30 || g.bankStatus === 'Pending'));
  readonly totalPlannedMt = computed(() => this.store.harvestPlans().filter((p) => p.status !== 'Cancelled').reduce((s, p) => s + p.expectedMt, 0));
  readonly totalReceivedMt = computed(() => this.store.batches().reduce((s, b) => s + b.netMt, 0));
  readonly holdBatches = computed(() => this.store.batches().filter((b) => b.status === 'On Hold' || b.status === 'Rejected'));
  readonly pendingPayout = computed(() => this.store.settlements().filter((s) => s.settlementStatus !== 'Paid').reduce((s, x) => s + x.netPayable, 0));

  readonly cropBreakdown = computed(() => {
    const batches = this.store.batches();
    const maxMt = Math.max(1, ...CROPS.map((c) => batches.filter((b) => b.crop === c).reduce((s, b) => s + b.netMt, 0)));
    return CROPS.map((crop) => {
      const list = batches.filter((b) => b.crop === crop);
      const total = list.reduce((s, b) => s + b.netMt, 0);
      const hold = list.filter((b) => b.status === 'On Hold' || b.status === 'Rejected').reduce((s, b) => s + b.netMt, 0);
      const clear = list.filter((b) => ['Cleared', 'Graded', 'In Packing', 'Palletized', 'Ready for Dispatch', 'Dispatched'].includes(b.status)).reduce((s, b) => s + b.netMt, 0);
      const other = Math.max(0, total - hold - clear);
      return { crop, total, clearPct: (clear / maxMt) * 100, holdPct: (hold / maxMt) * 100, otherPct: (other / maxMt) * 100 };
    });
  });

  readonly visibleBatches = computed(() => {
    const f = this.cropFilter();
    return f ? this.store.batches().filter((b) => b.crop === f) : this.store.batches().slice(0, 6);
  });

  growerName(id: string): string { return this.store.getGrower(id)?.name ?? id; }
  badge(s: string): string { return statusBadgeClass(s); }
  formatInr(v: number): string { return formatInr(v); }
  daysLeft(d: string): number { return daysUntil(d); }
}
