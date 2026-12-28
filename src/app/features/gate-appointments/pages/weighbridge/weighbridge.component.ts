import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { downloadCsv, nowTime, statusBadgeClass, todayIso } from '../../../grower-procurement/utils/format.util';
import { GATE_OPERATORS, WEIGH_LANES, WEIGH_STATUSES } from '../../data/gate-seed.data';
import { WeighTicketRecord } from '../../models/gate.models';
import { GateStoreService } from '../../services/gate-store.service';

@Component({
  selector: 'app-gate-weighbridge',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="gp-page">
      <div class="gp-head">
        <div><h2 class="gp-title">Weighbridge & Verification</h2></div>
        <div class="gp-actions">
          <button type="button" class="gp-btn outline" (click)="exportCsv()">Export CSV</button>
          <button type="button" class="gp-btn primary" (click)="openForm()">+ Record Weight</button>
        </div>
      </div>

      <section class="gp-kpis">
        <div class="gp-kpi t-navy"><span class="gp-kpi-lbl">Total Tickets</span><span class="gp-kpi-val">{{ store.tickets().length }}</span></div>
        <div class="gp-kpi t-emerald"><span class="gp-kpi-lbl">Verified</span><span class="gp-kpi-val">{{ verifiedCount() }}</span></div>
        <div class="gp-kpi t-amber"><span class="gp-kpi-lbl">Pending / Gross Only</span><span class="gp-kpi-val">{{ pendingCount() }}</span></div>
        <div class="gp-kpi t-rose"><span class="gp-kpi-lbl">Discrepancies</span><span class="gp-kpi-val" style="color:#be123c;">{{ discrepancyCount() }}</span></div>
        <div class="gp-kpi"><span class="gp-kpi-lbl">Total Net Weight</span><span class="gp-kpi-val">{{ totalNetMt().toFixed(2) }} MT</span></div>
      </section>

      <div class="gp-toolbar">
        <input type="search" class="gp-input gp-search" placeholder="Search ticket, vehicle, party..." [ngModel]="search()" (ngModelChange)="search.set($event)" />
        <select class="gp-select" [ngModel]="filterStatus()" (ngModelChange)="filterStatus.set($event)">
          <option value="">All Statuses</option>
          @for (s of statuses; track s) { <option [value]="s">{{ s }}</option> }
        </select>
      </div>

      <div class="gp-card">
        <div class="gp-table-wrap">
          <table class="gp-table">
            <thead>
              <tr>
                <th>Ticket ID</th>
                <th>Vehicle & Pass</th>
                <th>Cargo</th>
                <th>Gross / Tare</th>
                <th>Net MT</th>
                <th>Variance</th>
                <th>Status</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (t of filtered(); track t.id) {
                <tr>
                  <td><button type="button" class="gp-id" (click)="store.printTicket.set(t)">{{ t.id }}</button><div class="gp-muted">{{ t.lane }}</div></td>
                  <td><strong>{{ t.vehicleNo }}</strong><div class="gp-muted">{{ t.gatePassId }}</div></td>
                  <td>{{ t.cropOrCargo }}<div class="gp-muted">{{ t.partyName }}</div></td>
                  <td class="gp-num">{{ t.grossMt.toFixed(2) }} / {{ t.tareMt.toFixed(2) }} MT</td>
                  <td class="gp-num"><strong>{{ t.netMt.toFixed(2) }} MT</strong></td>
                  <td class="gp-num">
                    <span [style.color]="Math.abs(t.variancePct) > 2 ? '#be123c' : '#047857'" style="font-weight:600;">
                      {{ t.netMt > 0 ? t.variancePct.toFixed(1) + '%' : '—' }}
                    </span>
                  </td>
                  <td><span class="gp-badge" [class]="badge(t.status)">{{ t.status }}</span></td>
                  <td>
                    <div class="gp-row-acts">
                      @if (t.status !== 'Verified' && t.netMt > 0) {
                        <button type="button" class="gp-btn success sm" (click)="store.verifyTicket(t.id, 'Verified')">Verify</button>
                      }
                      <button type="button" class="gp-btn ghost sm" (click)="openForm(t)">Edit</button>
                      <button type="button" class="gp-btn outline sm" (click)="store.printTicket.set(t)">Slip</button>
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
              <h3>{{ editingId() ? 'Edit Weight Ticket · ' + editingId() : 'Record Manual Weight Ticket' }}</h3>
              <button type="button" class="gp-btn ghost sm" (click)="formOpen.set(false)">Close</button>
            </div>
            <div class="gp-modal-bd">
              <div class="gp-form-grid cols-3">
                <div class="gp-field">
                  <label>Link Gate Pass *</label>
                  <select class="gp-select" [(ngModel)]="draft.gatePassId" (ngModelChange)="onPassChange($event)">
                    @for (p of store.passes(); track p.id) { <option [value]="p.id">{{ p.passNo }} · {{ p.vehicleNo }}</option> }
                  </select>
                </div>
                <div class="gp-field"><label>Weighbridge Lane</label><select class="gp-select" [(ngModel)]="draft.lane">@for (l of lanes; track l) { <option [value]="l">{{ l }}</option> }</select></div>
                <div class="gp-field"><label>Operator</label><select class="gp-select" [(ngModel)]="draft.operator">@for (o of operators; track o) { <option [value]="o">{{ o }}</option> }</select></div>
                <div class="gp-field"><label>Gross Weight (MT) *</label><input type="number" step="0.01" class="gp-input" [(ngModel)]="draft.grossMt" (ngModelChange)="recalc()" /></div>
                <div class="gp-field"><label>Tare Weight (MT)</label><input type="number" step="0.01" class="gp-input" [(ngModel)]="draft.tareMt" (ngModelChange)="recalc()" /></div>
                <div class="gp-field"><label>Expected Weight (MT)</label><input type="number" step="0.01" class="gp-input" [(ngModel)]="draft.expectedMt" (ngModelChange)="recalc()" /></div>
                <div class="gp-field full">
                  <div class="gp-calc-box">
                    Net Weight: <strong>{{ draft.netMt.toFixed(2) }} MT ({{ Math.round(draft.netMt * 1000) }} kg)</strong> &middot;
                    Variance: <strong>{{ draft.varianceMt.toFixed(2) }} MT ({{ draft.variancePct.toFixed(2) }}%)</strong>
                  </div>
                </div>
                <div class="gp-field"><label>Verification Status</label><select class="gp-select" [(ngModel)]="draft.status">@for (s of statuses; track s) { <option [value]="s">{{ s }}</option> }</select></div>
                <div class="gp-field"><label>Date</label><input type="date" class="gp-input" [(ngModel)]="draft.weighedDate" /></div>
                <div class="gp-field"><label>Time</label><input type="time" class="gp-input" [(ngModel)]="draft.weighedTime" /></div>
                <div class="gp-field full"><label>Remarks</label><textarea rows="2" class="gp-textarea" [(ngModel)]="draft.remarks"></textarea></div>
              </div>
            </div>
            <div class="gp-modal-ft">
              <button type="button" class="gp-btn outline" (click)="formOpen.set(false)">Cancel</button>
              <button type="button" class="gp-btn primary" (click)="save()">Save Ticket</button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
})
export class GateWeighbridgeComponent {
  readonly store = inject(GateStoreService);
  readonly Math = Math;
  readonly statuses = WEIGH_STATUSES;
  readonly lanes = WEIGH_LANES;
  readonly operators = GATE_OPERATORS;

  readonly search = signal('');
  readonly filterStatus = signal('');
  readonly formOpen = signal(false);
  readonly editingId = signal<string | null>(null);
  draft: WeighTicketRecord = this.emptyDraft();

  readonly verifiedCount = computed(() => this.store.tickets().filter((t) => t.status === 'Verified').length);
  readonly pendingCount = computed(() => this.store.tickets().filter((t) => t.status === 'Pending' || t.status === 'Gross Recorded').length);
  readonly discrepancyCount = computed(() => this.store.tickets().filter((t) => t.status === 'Discrepancy' || t.status === 'Re-weigh Required').length);
  readonly totalNetMt = computed(() => this.store.tickets().reduce((s, t) => s + t.netMt, 0));

  readonly filtered = computed(() => {
    const q = this.search().trim().toLowerCase();
    return this.store.tickets().filter((t) => {
      if (this.filterStatus() && t.status !== this.filterStatus()) return false;
      if (q) return `${t.id} ${t.vehicleNo} ${t.partyName} ${t.cropOrCargo}`.toLowerCase().includes(q);
      return true;
    });
  });

  onPassChange(passId: string): void {
    const p = this.store.passes().find((x) => x.id === passId);
    if (!p) return;
    this.draft.vehicleNo = p.vehicleNo;
    this.draft.partyName = p.partyName;
    this.draft.cropOrCargo = p.cropOrCargo;
  }
  recalc(): void {
    this.draft.netMt = this.draft.grossMt > 0 && this.draft.tareMt > 0
      ? Math.max(0, Number((this.draft.grossMt - this.draft.tareMt).toFixed(2)))
      : 0;
    this.draft.varianceMt = this.draft.netMt > 0 && this.draft.expectedMt > 0
      ? Number((this.draft.netMt - this.draft.expectedMt).toFixed(2))
      : 0;
    this.draft.variancePct = this.draft.expectedMt > 0 && this.draft.netMt > 0
      ? Number(((this.draft.varianceMt / this.draft.expectedMt) * 100).toFixed(2))
      : 0;
    if (this.draft.netMt > 0 && Math.abs(this.draft.variancePct) > 2 && this.draft.status !== 'Verified') {
      this.draft.status = 'Discrepancy';
    }
  }
  openForm(existing?: WeighTicketRecord): void {
    this.editingId.set(existing?.id ?? null);
    this.draft = existing ? { ...existing } : this.emptyDraft();
    this.formOpen.set(true);
  }
  save(): void {
    this.recalc();
    this.store.saveTicket({ ...this.draft }, !!this.editingId());
    this.formOpen.set(false);
  }
  badge(s: string): string { return statusBadgeClass(s); }
  exportCsv(): void {
    downloadCsv(
      'weighbridge-register.csv',
      ['Ticket ID', 'Gate Pass', 'Vehicle', 'Party', 'Gross MT', 'Tare MT', 'Net MT', 'Expected MT', 'Variance %', 'Status'],
      this.filtered().map((t) => [t.id, t.gatePassId, t.vehicleNo, t.partyName, t.grossMt, t.tareMt, t.netMt, t.expectedMt, t.variancePct, t.status]),
    );
    this.store.notify('Weighbridge CSV exported.', 'info');
  }
  private emptyDraft(): WeighTicketRecord {
    const p = this.store.passes()[0];
    return {
      id: this.store.nextTicketId(),
      gatePassId: p?.id ?? '',
      vehicleNo: p?.vehicleNo ?? '',
      partyName: p?.partyName ?? '',
      cropOrCargo: p?.cropOrCargo ?? '',
      lane: WEIGH_LANES[0],
      operator: GATE_OPERATORS[2],
      weighedDate: todayIso(),
      weighedTime: nowTime(),
      expectedMt: 10,
      grossMt: 15.5,
      tareMt: 5.5,
      netMt: 10,
      varianceMt: 0,
      variancePct: 0,
      status: 'Gross Recorded',
    };
  }
}
