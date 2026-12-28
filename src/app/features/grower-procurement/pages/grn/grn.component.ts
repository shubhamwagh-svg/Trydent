import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  BATCH_STATUSES,
  COLD_CHAMBERS,
  CRATE_TYPES,
  CROP_CONFIG,
  CROPS,
  RECEIVING_BAYS,
  VEHICLE_TYPES,
} from '../../data/master-options';
import { BatchGRN, CropType } from '../../models/gp.models';
import { GpStoreService } from '../../services/gp-store.service';
import { downloadCsv, nowTime, statusBadgeClass, todayIso } from '../../utils/format.util';

@Component({
  selector: 'app-gp-grn',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="gp-page">
      <div class="gp-head">
        <div>
          <h2 class="gp-title">Inbound GRN</h2>
        </div>
        <div class="gp-actions">
          <button type="button" class="gp-btn outline" (click)="exportCsv()">Export CSV</button>
          <button type="button" class="gp-btn primary" (click)="openForm()">+ Log New Inbound GRN</button>
        </div>
      </div>

      <section class="gp-kpis">
        <div class="gp-kpi t-navy"><span class="gp-kpi-lbl">Total GRNs</span><span class="gp-kpi-val">{{ store.batches().length }}</span></div>
        <div class="gp-kpi"><span class="gp-kpi-lbl">Total Net Weight</span><span class="gp-kpi-val">{{ totalNetMt().toFixed(2) }} MT</span></div>
        <div class="gp-kpi t-amber"><span class="gp-kpi-lbl">Pending QC Check</span><span class="gp-kpi-val">{{ pendingQcCount() }}</span></div>
        <div class="gp-kpi t-emerald"><span class="gp-kpi-lbl">Total Crates</span><span class="gp-kpi-val">{{ totalCrates() }}</span></div>
      </section>

      <div class="gp-toolbar">
        <input type="search" class="gp-input gp-search" placeholder="Search Batch ID, GRN, vehicle, grower..." [ngModel]="search()" (ngModelChange)="search.set($event)" />
        <select class="gp-select" [ngModel]="filterStatus()" (ngModelChange)="filterStatus.set($event)">
          <option value="">All Statuses</option>
          @for (s of statuses; track s) { <option [value]="s">{{ s }}</option> }
        </select>
        <select class="gp-select" [ngModel]="filterCrop()" (ngModelChange)="filterCrop.set($event)">
          <option value="">All Crops</option>
          @for (c of crops; track c) { <option [value]="c">{{ c }}</option> }
        </select>
      </div>

      <div class="gp-card">
        <div class="gp-table-wrap">
          <table class="gp-table">
            <thead>
              <tr>
                <th>Batch / GRN ID</th>
                <th>Received</th>
                <th>Grower & Plot</th>
                <th>Crop / Variety</th>
                <th>Vehicle & Driver</th>
                <th>Net MT (Crates)</th>
                <th>Temp / Cold Room</th>
                <th>Status</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (b of filtered(); track b.id) {
                <tr>
                  <td>
                    <button type="button" class="gp-id" (click)="store.traceDrawerBatchId.set(b.id)">{{ b.id }}</button>
                    <div class="gp-muted">{{ b.grnNo }} &middot; {{ b.sourceType }}</div>
                  </td>
                  <td>{{ b.receivedDate }}<div class="gp-muted">{{ b.receivedTime }}</div></td>
                  <td>{{ growerName(b.growerId) }}<div class="gp-muted">Plot {{ b.plotId }}</div></td>
                  <td>{{ b.crop }}<div class="gp-muted">{{ b.variety }}</div></td>
                  <td><strong>{{ b.vehicleNo }}</strong><div class="gp-muted">{{ b.driverName }}</div></td>
                  <td class="gp-num"><strong>{{ b.netMt.toFixed(2) }} MT</strong><div class="gp-muted">{{ b.cratesCount }} crates</div></td>
                  <td>
                    <span class="gp-num" [style.color]="isTempWarning(b) ? '#be123c' : '#047857'">
                      <strong>{{ b.arrivalTempC }}°C</strong>
                    </span>
                    <div class="gp-muted">{{ b.coldRoom }}</div>
                  </td>
                  <td><span class="gp-badge" [class]="badge(b.status)">{{ b.status }}</span></td>
                  <td>
                    <div class="gp-row-acts">
                      <button type="button" class="gp-btn outline sm" (click)="store.statusModalBatchId.set(b.id)">Status</button>
                      <button type="button" class="gp-btn ghost sm" (click)="openForm(b)">Edit</button>
                      <button type="button" class="gp-btn ghost sm" (click)="openQr(b)">QR</button>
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
              <h3>{{ editingId() ? 'Edit GRN · ' + editingId() : 'Log New Inbound GRN' }}</h3>
              <button type="button" class="gp-btn ghost sm" (click)="formOpen.set(false)">Close</button>
            </div>
            <div class="gp-modal-bd">
              <div class="gp-form-grid cols-3">
                @if (!editingId()) {
                  <div class="gp-field full">
                    <label>Link to Harvest Plan (Optional — leave blank for Walk-in)</label>
                    <select class="gp-select" [(ngModel)]="draft.harvestPlanId" (ngModelChange)="onPlanSelect($event)">
                      <option value="">-- Walk-in / Direct Grower --</option>
                      @for (p of unconvertedPlans(); track p.id) {
                        <option [value]="p.id">{{ p.id }} · {{ growerName(p.growerId) }} · {{ p.crop }} ({{ p.expectedMt }} MT)</option>
                      }
                    </select>
                  </div>
                }

                <div class="gp-section-lbl">Grower & Crop</div>
                <div class="gp-field">
                  <label>Grower *</label>
                  <select class="gp-select" [(ngModel)]="draft.growerId" (ngModelChange)="onGrowerChange($event)">
                    @for (g of store.growers(); track g.id) { <option [value]="g.id">{{ g.name }}</option> }
                  </select>
                </div>
                <div class="gp-field"><label>Plot ID *</label><input class="gp-input" [(ngModel)]="draft.plotId" /></div>
                <div class="gp-field"><label>APEDA ID</label><input class="gp-input" [(ngModel)]="draft.apedaId" /></div>
                <div class="gp-field">
                  <label>Crop *</label>
                  <select class="gp-select" [(ngModel)]="draft.crop" (ngModelChange)="onCropChange($event)">
                    @for (c of crops; track c) { <option [value]="c">{{ c }}</option> }
                  </select>
                </div>
                <div class="gp-field"><label>Variety *</label><select class="gp-select" [(ngModel)]="draft.variety">@for (v of varieties(); track v) { <option [value]="v">{{ v }}</option> }</select></div>
                <div class="gp-field"><label>Cold Room *</label><select class="gp-select" [(ngModel)]="draft.coldRoom">@for (cr of coldRooms; track cr) { <option [value]="cr">{{ cr }}</option> }</select></div>

                <div class="gp-section-lbl">Arrival & Vehicle</div>
                <div class="gp-field"><label>GRN Date *</label><input type="date" class="gp-input" [(ngModel)]="draft.receivedDate" /></div>
                <div class="gp-field"><label>Arrival Time *</label><input type="time" class="gp-input" [(ngModel)]="draft.receivedTime" /></div>
                <div class="gp-field"><label>Receiving Bay</label><select class="gp-select" [(ngModel)]="draft.receivingBay">@for (b of bays; track b) { <option [value]="b">{{ b }}</option> }</select></div>
                <div class="gp-field"><label>Vehicle Number *</label><input class="gp-input" [(ngModel)]="draft.vehicleNo" placeholder="MH15 EG 4821" /></div>
                <div class="gp-field"><label>Driver Name *</label><input class="gp-input" [(ngModel)]="draft.driverName" /></div>
                <div class="gp-field"><label>Driver Mobile</label><input class="gp-input" [(ngModel)]="draft.driverMobile" /></div>

                <div class="gp-section-lbl">Weighbridge Readings (Manual Entry — Hardware Integration Ready)</div>
                <div class="gp-field"><label>Gross Weight (MT) *</label><input type="number" step="0.01" class="gp-input" [(ngModel)]="draft.grossMt" (ngModelChange)="recalcNet()" /></div>
                <div class="gp-field"><label>Tare Weight (MT) *</label><input type="number" step="0.01" class="gp-input" [(ngModel)]="draft.tareMt" (ngModelChange)="recalcNet()" /></div>
                <div class="gp-field"><label>Net Weight (Auto)</label><div class="gp-calc-box">{{ draft.netMt.toFixed(2) }} MT ({{ Math.round(draft.netMt * 1000) }} kg)</div></div>
                <div class="gp-field"><label>Crates Count *</label><input type="number" class="gp-input" [(ngModel)]="draft.cratesCount" /></div>
                <div class="gp-field"><label>Arrival Pulp Temp (°C) *</label><input type="number" step="0.1" class="gp-input" [(ngModel)]="draft.arrivalTempC" /></div>
                <div class="gp-field"><label>Initial Status</label><select class="gp-select" [(ngModel)]="draft.status">@for (st of statuses; track st) { <option [value]="st">{{ st }}</option> }</select></div>

                <div class="gp-field full" style="flex-direction:row;flex-wrap:wrap;gap:14px;padding-top:4px;">
                  <label style="display:flex;gap:5px;align-items:center;"><input type="checkbox" [(ngModel)]="draft.docsChecked.challan" /> Delivery Challan</label>
                  <label style="display:flex;gap:5px;align-items:center;"><input type="checkbox" [(ngModel)]="draft.docsChecked.sprayDiary" /> Spray Diary</label>
                  <label style="display:flex;gap:5px;align-items:center;"><input type="checkbox" [(ngModel)]="draft.docsChecked.apedaForm" /> APEDA Form</label>
                  <label style="display:flex;gap:5px;align-items:center;"><input type="checkbox" [(ngModel)]="draft.docsChecked.hygieneOk" /> Vehicle Hygiene OK</label>
                </div>
                <div class="gp-field full"><label>Receiving Remarks</label><textarea rows="2" class="gp-textarea" [(ngModel)]="draft.remarks"></textarea></div>
              </div>
            </div>
            <div class="gp-modal-ft">
              <button type="button" class="gp-btn outline" (click)="formOpen.set(false)">Cancel</button>
              <button type="button" class="gp-btn primary" (click)="save()">Save Inbound GRN</button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
})
export class GpGrnComponent {
  readonly store = inject(GpStoreService);
  readonly Math = Math;
  readonly crops = CROPS;
  readonly statuses = BATCH_STATUSES;
  readonly coldRooms = COLD_CHAMBERS;
  readonly bays = RECEIVING_BAYS;
  readonly vehicleTypes = VEHICLE_TYPES;
  readonly crateTypes = CRATE_TYPES;

  readonly search = signal('');
  readonly filterStatus = signal('');
  readonly filterCrop = signal('');
  readonly formOpen = signal(false);
  readonly editingId = signal<string | null>(null);
  draft: BatchGRN = this.emptyDraft();

  readonly unconvertedPlans = computed(() =>
    this.store.harvestPlans().filter((p) => !p.convertedBatchId && p.status !== 'Cancelled'),
  );
  readonly totalNetMt = computed(() => this.store.batches().reduce((s, b) => s + b.netMt, 0));
  readonly totalCrates = computed(() => this.store.batches().reduce((s, b) => s + b.cratesCount, 0));
  readonly pendingQcCount = computed(
    () => this.store.batches().filter((b) => b.status === 'Received' || b.status === 'Under QC').length,
  );
  readonly filtered = computed(() => {
    const q = this.search().trim().toLowerCase();
    return this.store.batches().filter((b) => {
      if (this.filterStatus() && b.status !== this.filterStatus()) return false;
      if (this.filterCrop() && b.crop !== this.filterCrop()) return false;
      if (q) return `${b.id} ${b.grnNo} ${b.vehicleNo} ${b.driverName} ${this.growerName(b.growerId)}`.toLowerCase().includes(q);
      return true;
    });
  });

  constructor() {
    effect(() => {
      const planId = this.store.pendingHarvestToGrnId();
      if (planId) {
        this.openForm();
        this.draft.harvestPlanId = planId;
        this.onPlanSelect(planId);
        this.store.pendingHarvestToGrnId.set(null);
      }
    });
  }

  growerName(id: string): string {
    return this.store.getGrower(id)?.name ?? id;
  }
  varieties(): readonly string[] {
    return CROP_CONFIG[this.draft.crop]?.varieties ?? [];
  }
  isTempWarning(b: BatchGRN): boolean {
    const cfg = CROP_CONFIG[b.crop];
    return b.arrivalTempC < cfg.safeTempMin || b.arrivalTempC > cfg.safeTempMax;
  }
  onPlanSelect(planId: string): void {
    const p = this.store.harvestPlans().find((x) => x.id === planId);
    if (!p) {
      this.draft.sourceType = 'Walk-in';
      return;
    }
    this.draft.sourceType = 'Harvest Plan';
    this.draft.growerId = p.growerId;
    this.onGrowerChange(p.growerId);
    this.draft.plotId = p.plotId;
    this.draft.crop = p.crop;
    this.draft.variety = p.variety;
    this.draft.cratesCount = p.estimatedCrates;
    this.draft.coldRoom = p.targetColdRoom;
    this.draft.grossMt = Number((p.expectedMt + 5.5).toFixed(2));
    this.draft.tareMt = 5.5;
    this.recalcNet();
  }
  onGrowerChange(id: string): void {
    const g = this.store.getGrower(id);
    if (!g) return;
    this.draft.plotId = g.plotId;
    this.draft.crop = g.primaryCrop;
    this.draft.variety = g.variety;
    this.draft.scheme = g.scheme;
    this.draft.apedaId = g.apedaId;
    this.draft.coldRoom = CROP_CONFIG[g.primaryCrop].defaultColdRoom;
  }
  onCropChange(crop: CropType): void {
    const cfg = CROP_CONFIG[crop];
    this.draft.variety = cfg.varieties[0];
    this.draft.scheme = cfg.scheme;
    this.draft.coldRoom = cfg.defaultColdRoom;
  }
  recalcNet(): void {
    this.draft.netMt = Math.max(0, Number((this.draft.grossMt - this.draft.tareMt).toFixed(2)));
  }
  openForm(existing?: BatchGRN): void {
    this.editingId.set(existing?.id ?? null);
    this.draft = existing
      ? { ...existing, docsChecked: { ...existing.docsChecked } }
      : this.emptyDraft();
    this.formOpen.set(true);
  }
  save(): void {
    if (!this.draft.vehicleNo.trim() || !this.draft.driverName.trim()) {
      this.store.notify('Please enter Vehicle Number and Driver Name.', 'error');
      return;
    }
    this.recalcNet();
    if (!this.editingId()) {
      const ids = this.store.nextBatchIds(CROP_CONFIG[this.draft.crop].code);
      this.draft.id = ids.id;
      this.draft.grnNo = ids.grnNo;
    }
    this.draft.vehicleNo = this.draft.vehicleNo.toUpperCase();
    this.store.saveBatch({ ...this.draft, docsChecked: { ...this.draft.docsChecked } }, !!this.editingId());
    this.formOpen.set(false);
  }
  openQr(b: BatchGRN): void {
    const g = this.store.getGrower(b.growerId);
    this.store.qrModalPayload.set({
      title: `Batch QR Tag · ${b.id}`,
      subtitle: `${b.crop} (${b.variety})`,
      code: `${b.id}|${b.plotId}|${b.apedaId}|${b.netMt}MT`,
      fields: [
        { label: 'GRN No', value: b.grnNo },
        { label: 'Grower', value: g?.name ?? b.growerId },
        { label: 'Plot / District', value: `${b.plotId} (${g?.district ?? ''})` },
        { label: 'APEDA ID', value: `${b.scheme}: ${b.apedaId}` },
        { label: 'Net Weight', value: `${b.netMt.toFixed(2)} MT (${b.cratesCount} crates)` },
        { label: 'Status', value: b.status },
      ],
    });
  }
  badge(s: string): string {
    return statusBadgeClass(s);
  }
  exportCsv(): void {
    downloadCsv(
      'inbound-grn-register.csv',
      ['Batch ID', 'GRN No', 'Date', 'Time', 'Grower', 'Plot', 'Crop', 'Variety', 'Vehicle', 'Driver', 'Crates', 'Gross MT', 'Tare MT', 'Net MT', 'Temp C', 'Cold Room', 'Status'],
      this.filtered().map((b) => [b.id, b.grnNo, b.receivedDate, b.receivedTime, this.growerName(b.growerId), b.plotId, b.crop, b.variety, b.vehicleNo, b.driverName, b.cratesCount, b.grossMt, b.tareMt, b.netMt, b.arrivalTempC, b.coldRoom, b.status]),
    );
    this.store.notify('Inbound GRN CSV exported.', 'info');
  }
  private emptyDraft(): BatchGRN {
    const g = this.store.growers()[0];
    return {
      id: '',
      grnNo: '',
      harvestPlanId: '',
      sourceType: 'Walk-in',
      growerId: g?.id ?? 'GRW-001',
      plotId: g?.plotId ?? 'NSK-PB-12B',
      crop: g?.primaryCrop ?? 'Table Grapes',
      variety: g?.variety ?? 'Thompson Seedless',
      scheme: g?.scheme ?? 'GrapeNet',
      apedaId: g?.apedaId ?? '',
      receivedDate: todayIso(),
      receivedTime: nowTime(),
      vehicleNo: '',
      vehicleType: 'Reefer 12 MT',
      driverName: '',
      driverMobile: '+91 ',
      receivingBay: RECEIVING_BAYS[0],
      crateType: CRATE_TYPES[0].label,
      cratesCount: 400,
      grossMt: 13.5,
      tareMt: 5.5,
      netMt: 8.0,
      arrivalTempC: 2.5,
      coldRoom: COLD_CHAMBERS[0],
      docsChecked: { challan: true, sprayDiary: true, apedaForm: true, hygieneOk: true },
      status: 'Received',
    };
  }
}
