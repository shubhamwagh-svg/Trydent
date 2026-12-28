import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { CROP_CONFIG, CROPS, DEDUCTION_TYPES, OPERATORS, PAYMENT_MODES } from '../../data/master-options';
import { GradeSettlement } from '../../models/gp.models';
import { GpStoreService } from '../../services/gp-store.service';
import { downloadCsv, formatInr, statusBadgeClass, todayIso } from '../../utils/format.util';

@Component({
  selector: 'app-gp-settlement',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="gp-page">
      <div class="gp-head">
        <div>
          <h2 class="gp-title">Grading & Settlement</h2>
        </div>
        <div class="gp-actions">
          <button type="button" class="gp-btn outline" (click)="exportCsv()">Export CSV</button>
          <button type="button" class="gp-btn primary" (click)="openForm()">+ Record Grading & Settlement</button>
        </div>
      </div>

      <div class="gp-card">
        <div class="gp-card-bd" style="display:flex;flex-wrap:wrap;gap:12px;align-items:center;font-size:12px;">
          <strong>Contract Reference Rates (INR/kg):</strong>
          @for (c of crops; track c) {
            <span class="gp-badge b-slate">{{ c }}: ₹{{ cropConfig[c].defaultRatePerKg }}</span>
          }
        </div>
      </div>

      <section class="gp-kpis">
        <div class="gp-kpi t-navy"><span class="gp-kpi-lbl">Total Contracted Value</span><span class="gp-kpi-val">{{ formatInr(totalValue()) }}</span></div>
        <div class="gp-kpi t-amber"><span class="gp-kpi-lbl">Pending Settlement</span><span class="gp-kpi-val">{{ formatInr(pendingValue()) }}</span></div>
        <div class="gp-kpi t-emerald"><span class="gp-kpi-lbl">Settled / Paid</span><span class="gp-kpi-val">{{ formatInr(paidValue()) }}</span></div>
        <div class="gp-kpi"><span class="gp-kpi-lbl">Avg Grade-A Recovery</span><span class="gp-kpi-val">{{ avgGradeA() }}%</span></div>
      </section>

      <div class="gp-card">
        <div class="gp-table-wrap">
          <table class="gp-table">
            <thead>
              <tr>
                <th>Voucher / Batch</th>
                <th>Grower</th>
                <th>Grade Split (A / B / Rej)</th>
                <th>Rate & Deductions</th>
                <th>Net Payable</th>
                <th>Status</th>
                <th>Payment Ref</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (s of store.settlements(); track s.id) {
                <tr>
                  <td><strong>{{ s.voucherNo }}</strong><div><button type="button" class="gp-id" (click)="store.traceDrawerBatchId.set(s.batchId)">{{ s.batchId }}</button></div></td>
                  <td>{{ growerNameForBatch(s.batchId) }}<div class="gp-muted">{{ s.gradingDate }}</div></td>
                  <td class="gp-num">A: {{ s.gradeAPct }}% &middot; B: {{ s.gradeBPct }}% &middot; Rej: {{ s.rejectPct }}%<div class="gp-muted">{{ s.gradeAKg }} / {{ s.gradeBKg }} / {{ s.rejectKg }} kg</div></td>
                  <td class="gp-num">₹{{ s.contractRatePerKg }}/kg<div class="gp-muted">Ded: {{ formatInr(s.deductionAmount) }}</div></td>
                  <td class="gp-num"><strong>{{ formatInr(s.netPayable) }}</strong></td>
                  <td><span class="gp-badge" [class]="badge(s.settlementStatus)">{{ s.settlementStatus }}</span></td>
                  <td>{{ s.paymentMode }}<div class="gp-muted">{{ s.utrRefNo ?? '—' }}</div></td>
                  <td>
                    <div class="gp-row-acts">
                      <button type="button" class="gp-btn ghost sm" (click)="openForm(s)">Edit</button>
                      <button type="button" class="gp-btn outline sm" (click)="voucher.set(s)">Voucher</button>
                    </div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </div>

      @if (formOpen()) {
        <div class="gp-modal-bg" (click)="formOpen.set(false)">
          <div class="gp-modal wide" (click)="$event.stopPropagation()">
            <div class="gp-modal-hd">
              <h3>{{ editingId() ? 'Edit Settlement · ' + draft.voucherNo : 'Record Grading & Settlement' }}</h3>
              <button type="button" class="gp-btn ghost sm" (click)="formOpen.set(false)">Close</button>
            </div>
            <div class="gp-modal-bd">
              <div class="gp-form-grid cols-3">
                <div class="gp-field">
                  <label>Batch ID *</label>
                  <select class="gp-select" [(ngModel)]="draft.batchId" (ngModelChange)="onBatchChange($event)">
                    @for (b of store.batches(); track b.id) { <option [value]="b.id">{{ b.id }} ({{ (b.netMt * 1000).toFixed(0) }} kg)</option> }
                  </select>
                </div>
                <div class="gp-field"><label>Grading Date</label><input type="date" class="gp-input" [(ngModel)]="draft.gradingDate" /></div>
                <div class="gp-field"><label>Supervisor</label><select class="gp-select" [(ngModel)]="draft.supervisor">@for (o of operators; track o) { <option [value]="o">{{ o }}</option> }</select></div>

                <div class="gp-section-lbl">Grade Split (%) — Auto computes kg & payout</div>
                <div class="gp-field"><label>Grade A % (Export)</label><input type="number" class="gp-input" [(ngModel)]="draft.gradeAPct" (ngModelChange)="recalc()" /></div>
                <div class="gp-field"><label>Grade B % (Domestic)</label><input type="number" class="gp-input" [(ngModel)]="draft.gradeBPct" (ngModelChange)="recalc()" /></div>
                <div class="gp-field"><label>Reject %</label><input type="number" class="gp-input" [(ngModel)]="draft.rejectPct" (ngModelChange)="recalc()" /></div>

                <div class="gp-section-lbl">Pricing & Deductions</div>
                <div class="gp-field"><label>Rate A (INR/kg)</label><input type="number" class="gp-input" [(ngModel)]="draft.contractRatePerKg" (ngModelChange)="recalc()" /></div>
                <div class="gp-field"><label>Deduction Type</label><select class="gp-select" [(ngModel)]="draft.deductionType">@for (d of deductionTypes; track d) { <option [value]="d">{{ d }}</option> }</select></div>
                <div class="gp-field"><label>Deduction Amount (INR)</label><input type="number" class="gp-input" [(ngModel)]="draft.deductionAmount" (ngModelChange)="recalc()" /></div>

                <div class="gp-field full">
                  <div class="gp-calc-box">
                    Gross: {{ formatInr(draft.grossPayable) }} &minus; Deductions: {{ formatInr(draft.deductionAmount) }} = <strong>Net Payable: {{ formatInr(draft.netPayable) }}</strong>
                  </div>
                </div>

                <div class="gp-field"><label>Settlement Status</label>
                  <select class="gp-select" [(ngModel)]="draft.settlementStatus">
                    <option value="Pending Grading">Pending Grading</option>
                    <option value="Ready for Approval">Ready for Approval</option>
                    <option value="Approved">Approved</option>
                    <option value="Paid">Paid</option>
                  </select>
                </div>
                <div class="gp-field"><label>Payment Mode</label><select class="gp-select" [(ngModel)]="draft.paymentMode">@for (m of paymentModes; track m) { <option [value]="m">{{ m }}</option> }</select></div>
                <div class="gp-field"><label>UTR / Ref No</label><input class="gp-input" [(ngModel)]="draft.utrRefNo" /></div>
              </div>
            </div>
            <div class="gp-modal-ft">
              <button type="button" class="gp-btn outline" (click)="formOpen.set(false)">Cancel</button>
              <button type="button" class="gp-btn primary" (click)="save()">Save Settlement</button>
            </div>
          </div>
        </div>
      }

      @if (voucher(); as v) {
        <div class="gp-modal-bg" (click)="voucher.set(null)">
          <div class="gp-modal" (click)="$event.stopPropagation()">
            <div class="gp-modal-hd no-print">
              <h3>Payment Voucher · {{ v.voucherNo }}</h3>
              <button type="button" class="gp-btn ghost sm" (click)="voucher.set(null)">Close</button>
            </div>
            <div class="gp-modal-bd" style="font-size:13px;">
              <div style="text-align:center;border-bottom:2px solid #0b1f3a;padding-bottom:8px;">
                <h3 style="margin:0;color:#0b1f3a;">TRIDENT ONE · GROWER PAYMENT VOUCHER</h3>
                <div class="gp-muted">Voucher {{ v.voucherNo }} &middot; Date {{ v.gradingDate }}</div>
              </div>
              <div class="gp-form-grid">
                <div><span class="gp-muted">Grower</span><div><strong>{{ growerNameForBatch(v.batchId) }}</strong></div></div>
                <div><span class="gp-muted">Batch ID</span><div><strong>{{ v.batchId }}</strong></div></div>
                <div><span class="gp-muted">Grade A / B / Reject</span><div><strong>{{ v.gradeAKg }} / {{ v.gradeBKg }} / {{ v.rejectKg }} kg</strong></div></div>
                <div><span class="gp-muted">Contract Rate</span><div><strong>₹{{ v.contractRatePerKg }}/kg</strong></div></div>
                <div><span class="gp-muted">Gross Amount</span><div><strong>{{ formatInr(v.grossPayable) }}</strong></div></div>
                <div><span class="gp-muted">Deductions ({{ v.deductionType }})</span><div><strong>{{ formatInr(v.deductionAmount) }}</strong></div></div>
              </div>
              <div class="gp-calc-box" style="font-size:15px;text-align:right;">
                Net Payable: <strong>{{ formatInr(v.netPayable) }}</strong> ({{ v.settlementStatus }})
              </div>
            </div>
            <div class="gp-modal-ft no-print">
              <button type="button" class="gp-btn outline" (click)="voucher.set(null)">Close</button>
              <button type="button" class="gp-btn navy" (click)="print()">Print Voucher</button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
})
export class GpSettlementComponent {
  readonly store = inject(GpStoreService);
  readonly crops = CROPS;
  readonly cropConfig = CROP_CONFIG;
  readonly operators = OPERATORS;
  readonly deductionTypes = DEDUCTION_TYPES;
  readonly paymentModes = PAYMENT_MODES;

  readonly formOpen = signal(false);
  readonly editingId = signal<string | null>(null);
  readonly voucher = signal<GradeSettlement | null>(null);
  draft: GradeSettlement = this.emptyDraft();

  readonly totalValue = computed(() => this.store.settlements().reduce((s, x) => s + x.netPayable, 0));
  readonly pendingValue = computed(() => this.store.settlements().filter((x) => x.settlementStatus !== 'Paid').reduce((s, x) => s + x.netPayable, 0));
  readonly paidValue = computed(() => this.store.settlements().filter((x) => x.settlementStatus === 'Paid').reduce((s, x) => s + x.netPayable, 0));
  readonly avgGradeA = computed(() => {
    const l = this.store.settlements();
    return l.length ? Math.round(l.reduce((s, x) => s + x.gradeAPct, 0) / l.length) : 0;
  });

  growerNameForBatch(batchId: string): string {
    const b = this.store.getBatch(batchId);
    return b ? this.store.getGrower(b.growerId)?.name ?? b.growerId : batchId;
  }
  onBatchChange(batchId: string): void {
    const b = this.store.getBatch(batchId);
    if (!b) return;
    this.draft.contractRatePerKg = CROP_CONFIG[b.crop].defaultRatePerKg;
    this.recalc();
  }
  recalc(): void {
    const b = this.store.getBatch(this.draft.batchId);
    const netKg = b ? b.netMt * 1000 : 0;
    this.draft.gradeAKg = Math.round((netKg * this.draft.gradeAPct) / 100);
    this.draft.gradeBKg = Math.round((netKg * this.draft.gradeBPct) / 100);
    this.draft.rejectKg = Math.round((netKg * this.draft.rejectPct) / 100);
    this.draft.grossPayable = Math.round(
      this.draft.gradeAKg * this.draft.contractRatePerKg +
        this.draft.gradeBKg * this.draft.contractRatePerKg * this.draft.gradeBFactor,
    );
    this.draft.netPayable = Math.max(0, this.draft.grossPayable - (this.draft.deductionAmount || 0));
  }
  openForm(existing?: GradeSettlement): void {
    this.editingId.set(existing?.id ?? null);
    this.draft = existing ? { ...existing } : this.emptyDraft();
    this.recalc();
    this.formOpen.set(true);
  }
  save(): void {
    this.recalc();
    this.store.saveSettlement({ ...this.draft }, !!this.editingId());
    this.formOpen.set(false);
  }
  print(): void {
    window.print();
  }
  badge(s: string): string {
    return statusBadgeClass(s);
  }
  formatInr(v: number): string {
    return formatInr(v);
  }
  exportCsv(): void {
    downloadCsv(
      'grower-settlements.csv',
      ['Voucher', 'Batch ID', 'Grower', 'Grade A%', 'Grade B%', 'Reject%', 'Rate', 'Deductions', 'Net Payable', 'Status', 'Payment Mode'],
      this.store.settlements().map((s) => [s.voucherNo, s.batchId, this.growerNameForBatch(s.batchId), s.gradeAPct, s.gradeBPct, s.rejectPct, s.contractRatePerKg, s.deductionAmount, s.netPayable, s.settlementStatus, s.paymentMode]),
    );
    this.store.notify('Settlement CSV exported.', 'info');
  }
  private emptyDraft(): GradeSettlement {
    const ids = this.store.nextSettlementIds();
    const b = this.store.batches()[0];
    return {
      id: ids.id,
      voucherNo: ids.voucherNo,
      batchId: b?.id ?? '',
      gradingDate: todayIso(),
      supervisor: this.store.activeOperator(),
      gradeAKg: 0,
      gradeBKg: 0,
      rejectKg: 0,
      gradeAPct: 88,
      gradeBPct: 9,
      rejectPct: 3,
      contractRatePerKg: b ? CROP_CONFIG[b.crop].defaultRatePerKg : 115,
      gradeBFactor: 0.7,
      deductionType: 'None',
      deductionAmount: 0,
      grossPayable: 0,
      netPayable: 0,
      settlementStatus: 'Ready for Approval',
      paymentMode: 'Pending',
    };
  }
}
