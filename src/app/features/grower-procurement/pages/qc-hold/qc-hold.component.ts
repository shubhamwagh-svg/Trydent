import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  OPERATORS,
  QC_APPEARANCES,
  QC_FIRMNESSS,
  QC_STAGES,
  STATUS_REASONS,
} from '../../data/master-options';
import { QcInspection } from '../../models/gp.models';
import { GpStoreService } from '../../services/gp-store.service';
import { downloadCsv, nowTimestamp, statusBadgeClass } from '../../utils/format.util';

@Component({
  selector: 'app-gp-qc-hold',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="gp-page">
      <div class="gp-head">
        <div>
          <h2 class="gp-title">Quality & Holds</h2>
        </div>
        <div class="gp-actions">
          <button type="button" class="gp-btn outline" (click)="exportHoldCsv()">Export Hold Report CSV</button>
          <button type="button" class="gp-btn primary" (click)="openForm()">+ Log Manual QC Check</button>
        </div>
      </div>

      <section class="gp-kpis">
        <div class="gp-kpi t-amber"><span class="gp-kpi-lbl">Pending Inspection</span><span class="gp-kpi-val">{{ pendingCount() }}</span></div>
        <div class="gp-kpi t-emerald"><span class="gp-kpi-lbl">Cleared / Passed</span><span class="gp-kpi-val">{{ clearedCount() }}</span></div>
        <div class="gp-kpi t-rose"><span class="gp-kpi-lbl">Currently On Hold</span><span class="gp-kpi-val" style="color:#be123c;">{{ holdCount() }}</span></div>
        <div class="gp-kpi t-navy"><span class="gp-kpi-lbl">Rejected</span><span class="gp-kpi-val">{{ rejectedCount() }}</span></div>
      </section>

      <div class="gp-toolbar">
        <button type="button" class="gp-btn sm" [class.primary]="tab() === 'all'" [class.outline]="tab() !== 'all'" (click)="tab.set('all')">All Batches & QC Queue</button>
        <button type="button" class="gp-btn sm" [class.danger]="tab() === 'holds'" [class.outline]="tab() !== 'holds'" (click)="tab.set('holds')">Active Holds & Rejected ({{ holdCount() + rejectedCount() }})</button>
        <button type="button" class="gp-btn sm" [class.primary]="tab() === 'history'" [class.outline]="tab() !== 'history'" (click)="tab.set('history')">Inspection History ({{ store.qcInspections().length }})</button>
        <input type="search" class="gp-input gp-search" placeholder="Search Batch ID, grower, inspector..." [ngModel]="search()" (ngModelChange)="search.set($event)" />
      </div>

      @if (tab() !== 'history') {
        <div class="gp-card">
          <div class="gp-table-wrap">
            <table class="gp-table">
              <thead>
                <tr>
                  <th>Batch ID</th>
                  <th>Grower & Crop</th>
                  <th>Latest QC (Brix / Defect)</th>
                  <th>MRL Lab Result</th>
                  <th>Status</th>
                  <th>Active Hold / Latest Remark</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                @for (b of visibleBatches(); track b.id) {
                  <tr>
                    <td><button type="button" class="gp-id" (click)="store.traceDrawerBatchId.set(b.id)">{{ b.id }}</button></td>
                    <td><strong>{{ growerName(b.growerId) }}</strong><div class="gp-muted">{{ b.crop }} &middot; {{ b.netMt.toFixed(2) }} MT</div></td>
                    <td>
                      @if (latestQc(b.id); as q) {
                        <span class="gp-num"><strong>{{ q.brix }}°</strong> Brix &middot; {{ q.defectPct }}% def</span>
                        <div class="gp-muted">{{ q.stage }}</div>
                      } @else {
                        <span class="gp-muted">Not inspected</span>
                      }
                    </td>
                    <td>
                      @if (latestQc(b.id); as q) {
                        <span class="gp-badge" [class]="badge(q.mrlResult)">{{ q.mrlResult }}</span>
                        @if (q.mrlPpm !== undefined) {
                          <div class="gp-muted">{{ q.mrlPpm }} / {{ q.mrlLimitPpm }} ppm</div>
                        }
                      } @else {
                        <span class="gp-muted">—</span>
                      }
                    </td>
                    <td><span class="gp-badge" [class]="badge(b.status)">{{ b.status }}</span></td>
                    <td style="max-width:240px;">
                      @if (b.currentHoldReason) {
                        <div style="font-size:11px;font-weight:700;color:#be123c;">{{ b.currentHoldReason }}</div>
                      }
                      <div class="gp-muted">{{ b.latestRemark ?? '—' }}</div>
                    </td>
                    <td>
                      <div class="gp-row-acts">
                        <button type="button" class="gp-btn outline sm" (click)="openForm(b.id)">Log QC</button>
                        <button type="button" class="gp-btn primary sm" (click)="store.statusModalBatchId.set(b.id)">Status</button>
                        <button type="button" class="gp-btn ghost sm" (click)="store.traceDrawerBatchId.set(b.id)">Audit</button>
                      </div>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      } @else {
        <div class="gp-card">
          <div class="gp-table-wrap">
            <table class="gp-table">
              <thead>
                <tr>
                  <th>QC ID</th>
                  <th>Batch ID</th>
                  <th>Date & Inspector</th>
                  <th>Stage</th>
                  <th>Brix / Defect</th>
                  <th>MRL Result</th>
                  <th>Outcome</th>
                  <th>Remarks</th>
                </tr>
              </thead>
              <tbody>
                @for (q of store.qcInspections(); track q.id) {
                  <tr>
                    <td><strong>{{ q.id }}</strong></td>
                    <td><button type="button" class="gp-id" (click)="store.traceDrawerBatchId.set(q.batchId)">{{ q.batchId }}</button></td>
                    <td>{{ q.inspectedAt }}<div class="gp-muted">{{ q.inspectorName }}</div></td>
                    <td>{{ q.stage }}</td>
                    <td class="gp-num">{{ q.brix }}° / {{ q.defectPct }}%</td>
                    <td><span class="gp-badge" [class]="badge(q.mrlResult)">{{ q.mrlResult }}</span></td>
                    <td><span class="gp-badge" [class]="badge(q.outcome)">{{ q.outcome }}</span></td>
                    <td style="max-width:240px;">{{ q.remarks }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      }

      @if (formOpen()) {
        <div class="gp-modal-bg" (click)="formOpen.set(false)">
          <div class="gp-modal wide" (click)="$event.stopPropagation()">
            <div class="gp-modal-hd">
              <h3>Log Manual QC Inspection</h3>
              <button type="button" class="gp-btn ghost sm" (click)="formOpen.set(false)">Close</button>
            </div>
            <div class="gp-modal-bd">
              <div class="gp-form-grid cols-3">
                <div class="gp-field">
                  <label>Batch / GRN ID *</label>
                  <select class="gp-select" [(ngModel)]="draft.batchId">
                    @for (b of store.batches(); track b.id) {
                      <option [value]="b.id">{{ b.id }} · {{ b.crop }} ({{ b.status }})</option>
                    }
                  </select>
                </div>
                <div class="gp-field"><label>Inspector *</label><select class="gp-select" [(ngModel)]="draft.inspectorName">@for (o of operators; track o) { <option [value]="o">{{ o }}</option> }</select></div>
                <div class="gp-field"><label>Inspection Stage *</label><select class="gp-select" [(ngModel)]="draft.stage">@for (s of stages; track s) { <option [value]="s">{{ s }}</option> }</select></div>

                <div class="gp-section-lbl">Physical Quality Checks</div>
                <div class="gp-field"><label>Sweetness (Brix°)</label><input type="number" step="0.1" class="gp-input" [(ngModel)]="draft.brix" /></div>
                <div class="gp-field"><label>Visual Defect %</label><input type="number" step="0.1" class="gp-input" [(ngModel)]="draft.defectPct" /></div>
                <div class="gp-field"><label>Decay %</label><input type="number" step="0.1" class="gp-input" [(ngModel)]="draft.decayPct" /></div>
                <div class="gp-field"><label>Appearance</label><select class="gp-select" [(ngModel)]="draft.appearance">@for (a of appearances; track a) { <option [value]="a">{{ a }}</option> }</select></div>
                <div class="gp-field"><label>Firmness</label><select class="gp-select" [(ngModel)]="draft.firmness">@for (f of firmnesses; track f) { <option [value]="f">{{ f }}</option> }</select></div>
                <div class="gp-field"><label>Sample Size</label><input class="gp-input" [(ngModel)]="draft.sampleSize" /></div>

                <div class="gp-section-lbl">Residue Lab Entry (Manual)</div>
                <div class="gp-field"><label>Lab Name / Ref No</label><input class="gp-input" [(ngModel)]="draft.labRefNo" placeholder="GC-NSK-..." /></div>
                <div class="gp-field"><label>MRL Chemical / ppm</label><input type="number" step="0.001" class="gp-input" [(ngModel)]="draft.mrlPpm" /></div>
                <div class="gp-field">
                  <label>MRL Result *</label>
                  <select class="gp-select" [(ngModel)]="draft.mrlResult">
                    <option value="Pass">Pass</option>
                    <option value="Pending">Pending</option>
                    <option value="Warning / Exceeded">Warning / Exceeded</option>
                    <option value="N/A">N/A</option>
                  </select>
                </div>

                <div class="gp-section-lbl">Decision & Mandatory Hold Remarks</div>
                <div class="gp-field">
                  <label>Outcome *</label>
                  <select class="gp-select" [(ngModel)]="draft.outcome">
                    <option value="Cleared">Cleared</option>
                    <option value="Conditional Pass">Conditional Pass</option>
                    <option value="On Hold">On Hold</option>
                    <option value="Rejected">Rejected</option>
                  </select>
                </div>
                <div class="gp-field">
                  <label>Reason {{ draft.outcome === 'On Hold' || draft.outcome === 'Rejected' ? '*' : '' }}</label>
                  <select class="gp-select" [(ngModel)]="draft.reason">
                    <option value="">-- Select Reason --</option>
                    @for (r of reasons; track r) { <option [value]="r">{{ r }}</option> }
                  </select>
                </div>
                <div class="gp-field" style="justify-content:center;">
                  <label style="display:flex;gap:6px;align-items:center;margin-top:16px;">
                    <input type="checkbox" [(ngModel)]="updateBatchStatus" /> Update Batch Status Now
                  </label>
                </div>
                <div class="gp-field full"><label>Inspector Remarks *</label><textarea rows="2" class="gp-textarea" [(ngModel)]="draft.remarks"></textarea></div>
              </div>
            </div>
            <div class="gp-modal-ft">
              <button type="button" class="gp-btn outline" (click)="formOpen.set(false)">Cancel</button>
              <button type="button" class="gp-btn primary" (click)="save()">Save QC Inspection</button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
})
export class GpQcHoldComponent {
  readonly store = inject(GpStoreService);
  readonly operators = OPERATORS;
  readonly stages = QC_STAGES;
  readonly appearances = QC_APPEARANCES;
  readonly firmnesses = QC_FIRMNESSS;
  readonly reasons = STATUS_REASONS;

  readonly tab = signal<'all' | 'holds' | 'history'>('all');
  readonly search = signal('');
  readonly formOpen = signal(false);
  updateBatchStatus = true;
  draft: QcInspection = this.emptyDraft();

  readonly pendingCount = computed(() => this.store.batches().filter((b) => b.status === 'Received' || b.status === 'Under QC').length);
  readonly clearedCount = computed(() => this.store.batches().filter((b) => ['Cleared', 'Graded', 'In Packing', 'Palletized', 'Ready for Dispatch', 'Dispatched'].includes(b.status)).length);
  readonly holdCount = computed(() => this.store.batches().filter((b) => b.status === 'On Hold').length);
  readonly rejectedCount = computed(() => this.store.batches().filter((b) => b.status === 'Rejected').length);

  readonly visibleBatches = computed(() => {
    const q = this.search().trim().toLowerCase();
    return this.store.batches().filter((b) => {
      if (this.tab() === 'holds' && b.status !== 'On Hold' && b.status !== 'Rejected') return false;
      if (q) return `${b.id} ${this.growerName(b.growerId)} ${b.crop} ${b.latestRemark ?? ''}`.toLowerCase().includes(q);
      return true;
    });
  });

  growerName(id: string): string {
    return this.store.getGrower(id)?.name ?? id;
  }
  latestQc(batchId: string): QcInspection | undefined {
    return this.store.qcInspections().find((q) => q.batchId === batchId);
  }
  badge(s: string): string {
    return statusBadgeClass(s);
  }
  openForm(batchId?: string): void {
    this.draft = this.emptyDraft(batchId);
    this.updateBatchStatus = true;
    this.formOpen.set(true);
  }
  save(): void {
    if (!this.draft.remarks.trim()) {
      this.store.notify('Please enter inspector remarks.', 'error');
      return;
    }
    if ((this.draft.outcome === 'On Hold' || this.draft.outcome === 'Rejected') && !this.draft.reason) {
      this.store.notify('Please select a Reason for Hold or Rejection.', 'error');
      return;
    }
    this.store.saveQcInspection({ ...this.draft }, false, this.updateBatchStatus);
    this.formOpen.set(false);
  }
  exportHoldCsv(): void {
    const holds = this.store.batches().filter((b) => b.status === 'On Hold' || b.status === 'Rejected');
    downloadCsv(
      'hold-rejection-report.csv',
      ['Batch ID', 'Grower', 'Crop', 'Net MT', 'Status', 'Reason', 'Latest Remark'],
      holds.map((b) => [b.id, this.growerName(b.growerId), b.crop, b.netMt, b.status, b.currentHoldReason, b.latestRemark]),
    );
    this.store.notify('Hold & Rejection CSV exported.', 'info');
  }
  private emptyDraft(batchId?: string): QcInspection {
    return {
      id: this.store.nextQcId(),
      batchId: batchId ?? this.store.batches()[0]?.id ?? '',
      inspectedAt: nowTimestamp(),
      inspectorName: this.store.activeOperator(),
      stage: QC_STAGES[0],
      brix: 17.5,
      defectPct: 2.0,
      decayPct: 0.2,
      appearance: QC_APPEARANCES[0],
      firmness: QC_FIRMNESSS[0],
      sampleSize: '5 crates / 10 kg',
      mrlLimitPpm: 0.01,
      mrlResult: 'Pass',
      outcome: 'Cleared',
      reason: '',
      remarks: '',
    };
  }
}
