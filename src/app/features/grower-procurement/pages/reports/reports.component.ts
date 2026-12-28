import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { GpStoreService } from '../../services/gp-store.service';
import { daysUntil, downloadCsv, formatInr, statusBadgeClass } from '../../utils/format.util';

type ReportTab = 'grn' | 'holds' | 'trace' | 'growers' | 'packing' | 'compliance';

@Component({
  selector: 'app-gp-reports',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="gp-page">
      <div class="gp-head">
        <div>
          <h2 class="gp-title">Reports & Registers</h2>
        </div>
        <div class="gp-actions no-print">
          <button type="button" class="gp-btn outline" (click)="exportActiveCsv()">Export CSV</button>
          <button type="button" class="gp-btn navy" (click)="print()">Print / Save PDF</button>
        </div>
      </div>

      <div class="gp-toolbar no-print">
        <button type="button" class="gp-btn sm" [class.primary]="tab() === 'grn'" [class.outline]="tab() !== 'grn'" (click)="tab.set('grn')">1. Daily GRN Register</button>
        <button type="button" class="gp-btn sm" [class.danger]="tab() === 'holds'" [class.outline]="tab() !== 'holds'" (click)="tab.set('holds')">2. Hold & Rejection History</button>
        <button type="button" class="gp-btn sm" [class.primary]="tab() === 'trace'" [class.outline]="tab() !== 'trace'" (click)="tab.set('trace')">3. Traceability Dossier</button>
        <button type="button" class="gp-btn sm" [class.primary]="tab() === 'growers'" [class.outline]="tab() !== 'growers'" (click)="tab.set('growers')">4. Grower Payout Summary</button>
        <button type="button" class="gp-btn sm" [class.primary]="tab() === 'packing'" [class.outline]="tab() !== 'packing'" (click)="tab.set('packing')">5. Packing Register</button>
        <button type="button" class="gp-btn sm" [class.primary]="tab() === 'compliance'" [class.outline]="tab() !== 'compliance'" (click)="tab.set('compliance')">6. Compliance & Expiry</button>
      </div>

      @if (tab() === 'grn') {
        <div class="gp-card">
          <div class="gp-card-hd"><h3>Daily Inbound GRN Register</h3></div>
          <div class="gp-table-wrap">
            <table class="gp-table">
              <thead><tr><th>GRN No</th><th>Batch ID</th><th>Date</th><th>Grower</th><th>Crop</th><th>Vehicle</th><th>Crates</th><th>Net MT</th><th>Temp</th><th>Status</th></tr></thead>
              <tbody>
                @for (b of store.batches(); track b.id) {
                  <tr>
                    <td>{{ b.grnNo }}</td><td><strong>{{ b.id }}</strong></td><td>{{ b.receivedDate }}</td>
                    <td>{{ growerName(b.growerId) }}</td><td>{{ b.crop }}</td><td>{{ b.vehicleNo }}</td>
                    <td class="gp-num">{{ b.cratesCount }}</td><td class="gp-num">{{ b.netMt.toFixed(2) }}</td>
                    <td class="gp-num">{{ b.arrivalTempC }}°C</td><td><span class="gp-badge" [class]="badge(b.status)">{{ b.status }}</span></td>
                  </tr>
                }
              </tbody>
              <tfoot><tr><td colspan="6">Totals ({{ store.batches().length }} GRNs)</td><td class="gp-num">{{ totalCrates() }}</td><td class="gp-num">{{ totalNetMt().toFixed(2) }} MT</td><td colspan="2"></td></tr></tfoot>
            </table>
          </div>
        </div>
      }

      @if (tab() === 'holds') {
        <div class="gp-card">
          <div class="gp-card-hd"><h3>Hold & Rejection Report (with Audit Trail History)</h3></div>
          <div class="gp-table-wrap">
            <table class="gp-table">
              <thead><tr><th>Batch ID</th><th>Grower & Crop</th><th>Net MT</th><th>Status</th><th>Hold / Reject Reason</th><th>Latest Remark</th><th>History</th></tr></thead>
              <tbody>
                @for (b of holdBatches(); track b.id) {
                  <tr>
                    <td><button type="button" class="gp-id" (click)="store.traceDrawerBatchId.set(b.id)">{{ b.id }}</button></td>
                    <td>{{ growerName(b.growerId) }}<div class="gp-muted">{{ b.crop }}</div></td>
                    <td class="gp-num">{{ b.netMt.toFixed(2) }}</td>
                    <td><span class="gp-badge" [class]="badge(b.status)">{{ b.status }}</span></td>
                    <td><strong>{{ b.currentHoldReason ?? '—' }}</strong></td>
                    <td style="max-width:260px;">{{ b.latestRemark }}</td>
                    <td><button type="button" class="gp-btn ghost sm" (click)="store.traceDrawerBatchId.set(b.id)">View ({{ logCount(b.id) }})</button></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      }

      @if (tab() === 'trace') {
        <div class="gp-card">
          <div class="gp-card-hd">
            <h3>End-to-End Batch Traceability Dossier (Farm → Pallet)</h3>
            <select class="gp-select no-print" [ngModel]="traceBatchId()" (ngModelChange)="traceBatchId.set($event)">
              @for (b of store.batches(); track b.id) { <option [value]="b.id">{{ b.id }} · {{ b.crop }}</option> }
            </select>
          </div>
          @if (selectedTraceBatch(); as b) {
            <div class="gp-card-bd" style="display:grid;grid-template-columns:repeat(auto-fit,minmax(220px,1fr));gap:12px;font-size:12.5px;">
              <div class="gp-calc-box"><strong>1. Grower & Plot</strong><div>{{ growerName(b.growerId) }}</div><div>Plot {{ b.plotId }} &middot; {{ b.apedaId }}</div></div>
              <div class="gp-calc-box"><strong>2. Harvest Plan</strong><div>{{ b.harvestPlanId ?? 'Walk-in Direct' }}</div><div>Received {{ b.receivedDate }}</div></div>
              <div class="gp-calc-box"><strong>3. Inbound GRN</strong><div>{{ b.grnNo }} &middot; {{ b.netMt.toFixed(2) }} MT</div><div>{{ b.vehicleNo }} ({{ b.arrivalTempC }}°C)</div></div>
              <div class="gp-calc-box"><strong>4. QC & Status</strong><div>Status: {{ b.status }}</div><div>{{ qcCount(b.id) }} inspections logged</div></div>
              <div class="gp-calc-box"><strong>5. Pallets Linked</strong><div>{{ palletCount(b.id) }} pallets built</div><div>{{ store.getPackedKgForBatch(b.id) }} kg packed</div></div>
            </div>
          }
        </div>
      }

      @if (tab() === 'growers') {
        <div class="gp-card">
          <div class="gp-card-hd"><h3>Grower-wise Procurement & Payout Summary</h3></div>
          <div class="gp-table-wrap">
            <table class="gp-table">
              <thead><tr><th>Grower</th><th>District</th><th>GRNs</th><th>Net MT</th><th>Contract Value</th><th>Paid</th><th>GlobalG.A.P.</th></tr></thead>
              <tbody>
                @for (row of growerSummary(); track row.id) {
                  <tr>
                    <td><strong>{{ row.name }}</strong></td><td>{{ row.district }}</td>
                    <td class="gp-num">{{ row.grns }}</td><td class="gp-num">{{ row.netMt.toFixed(2) }}</td>
                    <td class="gp-num">{{ formatInr(row.totalValue) }}</td><td class="gp-num">{{ formatInr(row.paid) }}</td>
                    <td><span class="gp-badge" [class]="row.certBadge">{{ row.certLabel }}</span></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      }

      @if (tab() === 'packing') {
        <div class="gp-card">
          <div class="gp-card-hd"><h3>Packing & Palletization Register</h3></div>
          <div class="gp-table-wrap">
            <table class="gp-table">
              <thead><tr><th>Pallet ID</th><th>Batch</th><th>Date</th><th>Box Type</th><th>Cartons</th><th>Packed kg</th><th>Destination</th><th>Rack</th><th>Status</th></tr></thead>
              <tbody>
                @for (p of store.pallets(); track p.id) {
                  <tr>
                    <td><strong>{{ p.id }}</strong></td><td>{{ p.batchId }}</td><td>{{ p.packingDate }}</td>
                    <td>{{ p.boxType }}</td><td class="gp-num">{{ p.cartonsPacked }}</td>
                    <td class="gp-num">{{ p.totalPackedKg }}</td><td>{{ p.destination }}</td>
                    <td>{{ p.rackLocation }}</td><td><span class="gp-badge" [class]="badge(p.status)">{{ p.status }}</span></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      }

      @if (tab() === 'compliance') {
        <div class="gp-card">
          <div class="gp-card-hd"><h3>Grower Compliance & Certificate Expiry Register</h3></div>
          <div class="gp-table-wrap">
            <table class="gp-table">
              <thead><tr><th>Grower</th><th>District</th><th>APEDA</th><th>GlobalG.A.P. Cert</th><th>Expiry</th><th>Days Left</th><th>KYC</th><th>Status</th></tr></thead>
              <tbody>
                @for (g of store.growers(); track g.id) {
                  <tr>
                    <td><strong>{{ g.name }}</strong></td><td>{{ g.district }}</td>
                    <td>{{ g.scheme }} · {{ g.apedaId }}</td><td>{{ g.globalGapCert }}</td>
                    <td>{{ g.globalGapExpiry }}</td>
                    <td><span class="gp-badge" [class]="certBadge(g.globalGapExpiry)">{{ daysLeft(g.globalGapExpiry) }}d</span></td>
                    <td><span class="gp-badge" [class]="badge(g.bankStatus)">{{ g.bankStatus }}</span></td>
                    <td><span class="gp-badge" [class]="badge(g.status)">{{ g.status }}</span></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      }
    </div>
  `,
})
export class GpReportsComponent {
  readonly store = inject(GpStoreService);
  readonly tab = signal<ReportTab>('grn');
  readonly traceBatchId = signal<string>(this.store.batches()[0]?.id ?? '');

  readonly totalCrates = computed(() => this.store.batches().reduce((s, b) => s + b.cratesCount, 0));
  readonly totalNetMt = computed(() => this.store.batches().reduce((s, b) => s + b.netMt, 0));
  readonly holdBatches = computed(() => this.store.batches().filter((b) => b.status === 'On Hold' || b.status === 'Rejected'));
  readonly selectedTraceBatch = computed(() => this.store.getBatch(this.traceBatchId()) ?? this.store.batches()[0] ?? null);

  readonly growerSummary = computed(() =>
    this.store.growers().map((g) => {
      const batches = this.store.batches().filter((b) => b.growerId === g.id);
      const batchIds = new Set(batches.map((b) => b.id));
      const sets = this.store.settlements().filter((s) => batchIds.has(s.batchId));
      const d = daysUntil(g.globalGapExpiry);
      return {
        id: g.id,
        name: g.name,
        district: g.district,
        grns: batches.length,
        netMt: batches.reduce((s, b) => s + b.netMt, 0),
        totalValue: sets.reduce((s, x) => s + x.netPayable, 0),
        paid: sets.filter((x) => x.settlementStatus === 'Paid').reduce((s, x) => s + x.netPayable, 0),
        certBadge: d <= 0 ? 'b-rose' : d <= 30 ? 'b-amber' : 'b-emerald',
        certLabel: d <= 0 ? 'Expired' : d <= 30 ? `${d}d left` : 'Valid',
      };
    }),
  );

  growerName(id: string): string { return this.store.getGrower(id)?.name ?? id; }
  logCount(id: string): number { return this.store.auditLogs().filter((l) => l.batchId === id).length; }
  qcCount(id: string): number { return this.store.qcInspections().filter((q) => q.batchId === id).length; }
  palletCount(id: string): number { return this.store.pallets().filter((p) => p.batchId === id).length; }
  daysLeft(d: string): number { return daysUntil(d); }
  badge(s: string): string { return statusBadgeClass(s); }
  certBadge(d: string): string { const n = daysUntil(d); return n <= 0 ? 'b-rose' : n <= 30 ? 'b-amber' : 'b-emerald'; }
  formatInr(v: number): string { return formatInr(v); }
  print(): void { window.print(); }

  exportActiveCsv(): void {
    const t = this.tab();
    if (t === 'grn') {
      downloadCsv('grn-register.csv', ['GRN', 'Batch', 'Date', 'Grower', 'Crop', 'Net MT', 'Status'], this.store.batches().map((b) => [b.grnNo, b.id, b.receivedDate, this.growerName(b.growerId), b.crop, b.netMt, b.status]));
    } else if (t === 'holds') {
      downloadCsv('hold-report.csv', ['Batch', 'Grower', 'Status', 'Reason', 'Remark'], this.holdBatches().map((b) => [b.id, this.growerName(b.growerId), b.status, b.currentHoldReason, b.latestRemark]));
    } else if (t === 'compliance') {
      downloadCsv('compliance-report.csv', ['Grower', 'District', 'APEDA', 'GlobalGAP', 'Expiry', 'KYC', 'Status'], this.store.growers().map((g) => [g.name, g.district, g.apedaId, g.globalGapCert, g.globalGapExpiry, g.bankStatus, g.status]));
    } else {
      downloadCsv('packing-report.csv', ['Pallet', 'Batch', 'Cartons', 'Packed kg', 'Destination', 'Status'], this.store.pallets().map((p) => [p.id, p.batchId, p.cartonsPacked, p.totalPackedKg, p.destination, p.status]));
    }
    this.store.notify('Report CSV exported.', 'info');
  }
}
