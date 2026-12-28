import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  BOX_TYPES,
  COLD_CHAMBERS,
  DESTINATIONS,
  OPERATORS,
  PACKHOUSE_LINES,
  PACKING_STATUSES,
  PALLET_TYPES,
  SHIFTS,
} from '../../data/master-options';
import { PackingPalletRecord } from '../../models/gp.models';
import { GpStoreService } from '../../services/gp-store.service';
import { downloadCsv, statusBadgeClass, todayIso } from '../../utils/format.util';

@Component({
  selector: 'app-gp-packing',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="gp-page">
      <div class="gp-head">
        <div>
          <h2 class="gp-title">Packing & Pallets</h2>
        </div>
        <div class="gp-actions">
          <button type="button" class="gp-btn outline" (click)="exportCsv()">Export CSV</button>
          <button type="button" class="gp-btn primary" (click)="openForm()">+ New Packing / Pallet Entry</button>
        </div>
      </div>

      <section class="gp-kpis">
        <div class="gp-kpi t-navy"><span class="gp-kpi-lbl">Total Pallets Built</span><span class="gp-kpi-val">{{ store.pallets().length }}</span></div>
        <div class="gp-kpi"><span class="gp-kpi-lbl">Total Cartons Packed</span><span class="gp-kpi-val">{{ totalCartons() }}</span></div>
        <div class="gp-kpi t-emerald"><span class="gp-kpi-lbl">Total Packed Weight</span><span class="gp-kpi-val">{{ (totalPackedKg() / 1000).toFixed(2) }} MT</span></div>
        <div class="gp-kpi t-amber"><span class="gp-kpi-lbl">Total Wastage</span><span class="gp-kpi-val">{{ totalWastageKg() }} kg</span></div>
      </section>

      <div class="gp-card">
        <div class="gp-table-wrap">
          <table class="gp-table">
            <thead>
              <tr>
                <th>Pallet ID</th>
                <th>Source Batch & Grower</th>
                <th>Line / Shift</th>
                <th>Carton Type & Count</th>
                <th>Packed / Wastage kg</th>
                <th>Destination</th>
                <th>Cold Room / Rack</th>
                <th>Status</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (p of store.pallets(); track p.id) {
                <tr>
                  <td><strong>{{ p.id }}</strong><div class="gp-muted">{{ p.packingDate }}</div></td>
                  <td>
                    <button type="button" class="gp-id" (click)="store.traceDrawerBatchId.set(p.batchId)">{{ p.batchId }}</button>
                    <div class="gp-muted">{{ growerForBatch(p.batchId) }}</div>
                  </td>
                  <td>{{ p.line }}<div class="gp-muted">{{ p.shift }}</div></td>
                  <td>{{ p.boxType }}<div class="gp-muted">{{ p.cartonsPacked }} cartons</div></td>
                  <td class="gp-num"><strong>{{ p.totalPackedKg }} kg</strong><div class="gp-muted">Wastage: {{ p.wastageKg }} kg</div></td>
                  <td>{{ p.destination }}<div class="gp-muted">{{ p.buyerPoRef ?? '—' }}</div></td>
                  <td>{{ p.coldRoom }}<div class="gp-muted">{{ p.rackLocation }}</div></td>
                  <td><span class="gp-badge" [class]="badge(p.status)">{{ p.status }}</span></td>
                  <td>
                    <div class="gp-row-acts">
                      <button type="button" class="gp-btn ghost sm" (click)="openForm(p)">Edit</button>
                      <button type="button" class="gp-btn outline sm" (click)="openQr(p)">QR Tag</button>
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
              <h3>{{ editingId() ? 'Edit Pallet · ' + editingId() : 'New Packing / Pallet Entry' }}</h3>
              <button type="button" class="gp-btn ghost sm" (click)="formOpen.set(false)">Close</button>
            </div>
            <div class="gp-modal-bd">
              <div class="gp-form-grid cols-3">
                <div class="gp-section-lbl">Source Batch Link</div>
                <div class="gp-field">
                  <label>Source Batch ID *</label>
                  <select class="gp-select" [(ngModel)]="draft.batchId">
                    @for (b of store.batches(); track b.id) { <option [value]="b.id">{{ b.id }} · {{ b.crop }} ({{ b.status }})</option> }
                  </select>
                </div>
                <div class="gp-field"><label>Packing Date</label><input type="date" class="gp-input" [(ngModel)]="draft.packingDate" /></div>
                <div class="gp-field"><label>Shift</label><select class="gp-select" [(ngModel)]="draft.shift">@for (s of shifts; track s) { <option [value]="s">{{ s }}</option> }</select></div>
                <div class="gp-field full">
                  <div class="gp-calc-box">
                    Remaining Unpacked Balance for {{ draft.batchId }}: <strong>{{ remainingKg() }} kg</strong>
                  </div>
                </div>

                <div class="gp-section-lbl">Carton Packing Entry</div>
                <div class="gp-field"><label>Box Type *</label><select class="gp-select" [(ngModel)]="draft.boxType" (ngModelChange)="onBoxChange($event)">@for (b of boxTypes; track b.label) { <option [value]="b.label">{{ b.label }}</option> }</select></div>
                <div class="gp-field"><label>Cartons Packed *</label><input type="number" class="gp-input" [(ngModel)]="draft.cartonsPacked" (ngModelChange)="recalc()" /></div>
                <div class="gp-field"><label>Wastage (kg)</label><input type="number" class="gp-input" [(ngModel)]="draft.wastageKg" /></div>
                <div class="gp-field"><label>Packhouse Line</label><select class="gp-select" [(ngModel)]="draft.line">@for (l of lines; track l) { <option [value]="l">{{ l }}</option> }</select></div>
                <div class="gp-field"><label>Supervisor</label><select class="gp-select" [(ngModel)]="draft.supervisor">@for (o of operators; track o) { <option [value]="o">{{ o }}</option> }</select></div>
                <div class="gp-field"><label>Packed Net Wt (Auto)</label><div class="gp-calc-box">{{ draft.totalPackedKg }} kg</div></div>

                @if (draft.totalPackedKg > remainingKg()) {
                  <div class="gp-field full"><div class="gp-warn-box">Warning: Packed weight ({{ draft.totalPackedKg }} kg) exceeds remaining batch balance ({{ remainingKg() }} kg). Manual override allowed for demo.</div></div>
                }

                <div class="gp-section-lbl">Palletization & Storage</div>
                <div class="gp-field"><label>Pallet Type</label><select class="gp-select" [(ngModel)]="draft.palletType">@for (pt of palletTypes; track pt) { <option [value]="pt">{{ pt }}</option> }</select></div>
                <div class="gp-field"><label>Export Destination</label><select class="gp-select" [(ngModel)]="draft.destination">@for (d of destinations; track d) { <option [value]="d">{{ d }}</option> }</select></div>
                <div class="gp-field"><label>Cold Room</label><select class="gp-select" [(ngModel)]="draft.coldRoom">@for (cr of coldRooms; track cr) { <option [value]="cr">{{ cr }}</option> }</select></div>
                <div class="gp-field"><label>Rack / Bin Location</label><input class="gp-input" [(ngModel)]="draft.rackLocation" placeholder="Rack A-04" /></div>
                <div class="gp-field"><label>Status</label><select class="gp-select" [(ngModel)]="draft.status">@for (st of statuses; track st) { <option [value]="st">{{ st }}</option> }</select></div>
                <div class="gp-field"><label>Buyer PO Ref</label><input class="gp-input" [(ngModel)]="draft.buyerPoRef" /></div>
              </div>
            </div>
            <div class="gp-modal-ft">
              <button type="button" class="gp-btn outline" (click)="formOpen.set(false)">Cancel</button>
              <button type="button" class="gp-btn primary" (click)="save()">Save Pallet Entry</button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
})
export class GpPackingComponent {
  readonly store = inject(GpStoreService);
  readonly shifts = SHIFTS;
  readonly lines = PACKHOUSE_LINES;
  readonly operators = OPERATORS;
  readonly boxTypes = BOX_TYPES;
  readonly palletTypes = PALLET_TYPES;
  readonly destinations = DESTINATIONS;
  readonly coldRooms = COLD_CHAMBERS;
  readonly statuses = PACKING_STATUSES;

  readonly formOpen = signal(false);
  readonly editingId = signal<string | null>(null);
  draft: PackingPalletRecord = this.emptyDraft();

  readonly totalCartons = computed(() => this.store.pallets().reduce((s, p) => s + p.cartonsPacked, 0));
  readonly totalPackedKg = computed(() => this.store.pallets().reduce((s, p) => s + p.totalPackedKg, 0));
  readonly totalWastageKg = computed(() => this.store.pallets().reduce((s, p) => s + p.wastageKg, 0));

  remainingKg(): number {
    return this.store.getRemainingBatchKg(this.draft.batchId, this.editingId() ?? undefined);
  }
  growerForBatch(batchId: string): string {
    const b = this.store.getBatch(batchId);
    return b ? this.store.getGrower(b.growerId)?.name ?? b.growerId : batchId;
  }
  onBoxChange(label: string): void {
    const bt = BOX_TYPES.find((x) => x.label === label);
    this.draft.netWtPerCartonKg = bt?.netKg ?? 5;
    this.recalc();
  }
  recalc(): void {
    this.draft.totalPackedKg = Math.round(this.draft.cartonsPacked * this.draft.netWtPerCartonKg);
    this.draft.grossPalletKg = Math.round(this.draft.totalPackedKg * 1.06);
  }
  openForm(existing?: PackingPalletRecord): void {
    this.editingId.set(existing?.id ?? null);
    this.draft = existing ? { ...existing } : this.emptyDraft();
    this.recalc();
    this.formOpen.set(true);
  }
  save(): void {
    this.recalc();
    this.store.savePallet({ ...this.draft }, !!this.editingId());
    this.formOpen.set(false);
  }
  openQr(p: PackingPalletRecord): void {
    const b = this.store.getBatch(p.batchId);
    const g = b ? this.store.getGrower(b.growerId) : undefined;
    this.store.qrModalPayload.set({
      title: `Pallet QR Tag · ${p.id}`,
      subtitle: `${p.destination} · ${p.cartonsPacked} cartons`,
      code: `${p.id}|${p.batchId}|${b?.plotId ?? ''}|${p.destination}`,
      fields: [
        { label: 'Source Batch', value: p.batchId },
        { label: 'Grower / Plot', value: `${g?.name ?? ''} (${b?.plotId ?? ''})` },
        { label: 'Box Type', value: p.boxType },
        { label: 'Net / Gross kg', value: `${p.totalPackedKg} / ${p.grossPalletKg} kg` },
        { label: 'Cold Room / Rack', value: `${p.coldRoom} · ${p.rackLocation}` },
        { label: 'Status', value: p.status },
      ],
    });
  }
  badge(s: string): string {
    return statusBadgeClass(s);
  }
  exportCsv(): void {
    downloadCsv(
      'packing-pallet-register.csv',
      ['Pallet ID', 'Batch ID', 'Date', 'Line', 'Box Type', 'Cartons', 'Packed kg', 'Wastage kg', 'Destination', 'Cold Room', 'Rack', 'Status'],
      this.store.pallets().map((p) => [p.id, p.batchId, p.packingDate, p.line, p.boxType, p.cartonsPacked, p.totalPackedKg, p.wastageKg, p.destination, p.coldRoom, p.rackLocation, p.status]),
    );
    this.store.notify('Packing register CSV exported.', 'info');
  }
  private emptyDraft(): PackingPalletRecord {
    const b = this.store.batches()[0];
    return {
      id: this.store.nextPalletId(),
      batchId: b?.id ?? '',
      packingDate: todayIso(),
      shift: SHIFTS[0],
      line: PACKHOUSE_LINES[0],
      supervisor: this.store.activeOperator(),
      boxType: BOX_TYPES[0].label,
      netWtPerCartonKg: BOX_TYPES[0].netKg,
      cartonsPacked: 200,
      totalPackedKg: 900,
      wastageKg: 15,
      lotCode: b ? b.id.slice(-7) : 'LOT-01',
      palletType: PALLET_TYPES[0],
      grossPalletKg: 954,
      strappingOk: true,
      phytoStampOk: true,
      destination: DESTINATIONS[0],
      coldRoom: b?.coldRoom ?? COLD_CHAMBERS[0],
      rackLocation: 'Rack A-05',
      status: 'Palletized',
    };
  }
}
