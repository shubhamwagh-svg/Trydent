import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import {
  COLD_CHAMBERS,
  CRATE_TYPES,
  CROP_CONFIG,
  CROPS,
  HARVEST_TIME_SLOTS,
  MRL_STATUSES,
  OPERATORS,
  VEHICLE_TYPES,
} from '../../data/master-options';
import { CropType, HarvestPlan } from '../../models/gp.models';
import { GpStoreService } from '../../services/gp-store.service';
import { downloadCsv, statusBadgeClass, todayIso } from '../../utils/format.util';

@Component({
  selector: 'app-gp-harvest',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="gp-page">
      <div class="gp-head">
        <div>
          <h2 class="gp-title">Harvest Plans</h2>
        </div>
        <div class="gp-actions">
          <button type="button" class="gp-btn outline" (click)="exportCsv()">Export CSV</button>
          <button type="button" class="gp-btn primary" (click)="openForm()">+ New Harvest Plan</button>
        </div>
      </div>

      <section class="gp-kpis">
        <div class="gp-kpi t-navy"><span class="gp-kpi-lbl">Scheduled Lots</span><span class="gp-kpi-val">{{ store.harvestPlans().length }}</span></div>
        <div class="gp-kpi"><span class="gp-kpi-lbl">Expected Total MT</span><span class="gp-kpi-val">{{ totalExpectedMt().toFixed(1) }} MT</span></div>
        <div class="gp-kpi t-emerald"><span class="gp-kpi-lbl">MRL Ready %</span><span class="gp-kpi-val">{{ mrlReadyPct() }}%</span></div>
        <div class="gp-kpi t-amber"><span class="gp-kpi-lbl">Pending GRN Convert</span><span class="gp-kpi-val">{{ pendingConvert() }}</span></div>
      </section>

      <div class="gp-card">
        <div class="gp-card-bd" style="display:flex;align-items:center;gap:14px;flex-wrap:wrap;">
          <strong style="font-size:12.5px;">Hub Pre-Cooling Capacity:</strong>
          <div style="flex:1;min-width:180px;height:10px;background:#e2e8f0;border-radius:999px;overflow:hidden;">
            <div style="height:100%;background:#1d63dc;" [style.width.%]="capacityPct()"></div>
          </div>
          <span class="gp-num" style="font-size:12.5px;"><strong>{{ totalExpectedMt().toFixed(1) }}</strong> / 160 MT ({{ capacityPct() }}%)</span>
        </div>
      </div>

      <div class="gp-toolbar">
        <input type="search" class="gp-input gp-search" placeholder="Search Plan ID, grower, plot..." [ngModel]="search()" (ngModelChange)="search.set($event)" />
        <select class="gp-select" [ngModel]="filterStatus()" (ngModelChange)="filterStatus.set($event)">
          <option value="">All Statuses</option>
          @for (s of planStatuses; track s) { <option [value]="s">{{ s }}</option> }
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
                <th>Plan ID</th>
                <th>Harvest Date & Slot</th>
                <th>Grower & Plot</th>
                <th>Crop / Variety</th>
                <th>Expected MT / Crates</th>
                <th>Pre-Harvest MRL</th>
                <th>Status</th>
                <th>Linked GRN</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (p of filtered(); track p.id) {
                <tr>
                  <td><strong>{{ p.id }}</strong></td>
                  <td>{{ p.harvestDate }}<div class="gp-muted">{{ p.timeSlot }}</div></td>
                  <td>{{ growerName(p.growerId) }}<div class="gp-muted">Plot {{ p.plotId }}</div></td>
                  <td>{{ p.crop }}<div class="gp-muted">{{ p.variety }}</div></td>
                  <td class="gp-num"><strong>{{ p.expectedMt.toFixed(1) }} MT</strong><div class="gp-muted">{{ p.estimatedCrates }} crates</div></td>
                  <td><span class="gp-badge" [class]="badge(p.mrlStatus)">{{ p.mrlStatus }}</span></td>
                  <td><span class="gp-badge" [class]="badge(p.status)">{{ p.status }}</span></td>
                  <td>
                    @if (p.convertedBatchId) {
                      <button type="button" class="gp-id" (click)="store.traceDrawerBatchId.set(p.convertedBatchId)">{{ p.convertedBatchId }}</button>
                    } @else {
                      <span class="gp-muted">—</span>
                    }
                  </td>
                  <td>
                    <div class="gp-row-acts">
                      <button type="button" class="gp-btn ghost sm" (click)="openForm(p)">Edit</button>
                      @if (!p.convertedBatchId && p.status !== 'Cancelled') {
                        <button type="button" class="gp-btn primary sm" (click)="convertToGrn(p)">Convert to GRN</button>
                      }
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
              <h3>{{ editingId() ? 'Edit Harvest Plan · ' + editingId() : 'New Harvest Plan' }}</h3>
              <button type="button" class="gp-btn ghost sm" (click)="formOpen.set(false)">Close</button>
            </div>
            <div class="gp-modal-bd">
              <div class="gp-form-grid cols-3">
                <div class="gp-field">
                  <label>Grower *</label>
                  <select class="gp-select" [(ngModel)]="draft.growerId" (ngModelChange)="onGrowerChange($event)">
                    @for (g of store.growers(); track g.id) { <option [value]="g.id">{{ g.name }} ({{ g.district }})</option> }
                  </select>
                </div>
                <div class="gp-field"><label>Plot ID *</label><input class="gp-input" [(ngModel)]="draft.plotId" /></div>
                <div class="gp-field"><label>Field Officer *</label><select class="gp-select" [(ngModel)]="draft.fieldOfficer">@for (o of operators; track o) { <option [value]="o">{{ o }}</option> }</select></div>
                <div class="gp-field">
                  <label>Crop *</label>
                  <select class="gp-select" [(ngModel)]="draft.crop" (ngModelChange)="onCropChange($event)">
                    @for (c of crops; track c) { <option [value]="c">{{ c }}</option> }
                  </select>
                </div>
                <div class="gp-field">
                  <label>Variety *</label>
                  <select class="gp-select" [(ngModel)]="draft.variety">@for (v of varieties(); track v) { <option [value]="v">{{ v }}</option> }</select>
                </div>
                <div class="gp-field"><label>Harvest Date *</label><input type="date" class="gp-input" [(ngModel)]="draft.harvestDate" /></div>
                <div class="gp-field"><label>Time Slot *</label><select class="gp-select" [(ngModel)]="draft.timeSlot">@for (s of timeSlots; track s) { <option [value]="s">{{ s }}</option> }</select></div>
                <div class="gp-field"><label>Expected Qty (MT) *</label><input type="number" step="0.1" class="gp-input" [(ngModel)]="draft.expectedMt" (ngModelChange)="recalcCrates()" /></div>
                <div class="gp-field"><label>Crate Type</label><select class="gp-select" [(ngModel)]="draft.crateType" (ngModelChange)="recalcCrates()">@for (ct of crateTypes; track ct.label) { <option [value]="ct.label">{{ ct.label }}</option> }</select></div>
                <div class="gp-field"><label>Est. Crates (Auto)</label><input type="number" class="gp-input" [(ngModel)]="draft.estimatedCrates" /></div>
                <div class="gp-field"><label>Pre-Harvest MRL</label><select class="gp-select" [(ngModel)]="draft.mrlStatus">@for (m of mrlStatuses; track m) { <option [value]="m">{{ m }}</option> }</select></div>
                <div class="gp-field"><label>Vehicle Type</label><select class="gp-select" [(ngModel)]="draft.vehicleType">@for (vt of vehicleTypes; track vt) { <option [value]="vt">{{ vt }}</option> }</select></div>
                <div class="gp-field"><label>Target Cold Room</label><select class="gp-select" [(ngModel)]="draft.targetColdRoom">@for (cr of coldRooms; track cr) { <option [value]="cr">{{ cr }}</option> }</select></div>
                <div class="gp-field"><label>Plan Status</label><select class="gp-select" [(ngModel)]="draft.status">@for (st of planStatuses; track st) { <option [value]="st">{{ st }}</option> }</select></div>
                <div class="gp-field full"><label>Planning Remarks</label><textarea rows="2" class="gp-textarea" [(ngModel)]="draft.remarks"></textarea></div>
              </div>
            </div>
            <div class="gp-modal-ft">
              <button type="button" class="gp-btn outline" (click)="formOpen.set(false)">Cancel</button>
              <button type="button" class="gp-btn primary" (click)="save()">Save Harvest Plan</button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
})
export class GpHarvestComponent {
  readonly store = inject(GpStoreService);
  private readonly router = inject(Router);

  readonly crops = CROPS;
  readonly timeSlots = HARVEST_TIME_SLOTS;
  readonly crateTypes = CRATE_TYPES;
  readonly mrlStatuses = MRL_STATUSES;
  readonly vehicleTypes = VEHICLE_TYPES;
  readonly coldRooms = COLD_CHAMBERS;
  readonly operators = OPERATORS;
  readonly planStatuses = ['Planned', 'Confirmed', 'Harvested', 'Dispatched to Hub', 'Cancelled'] as const;

  readonly search = signal('');
  readonly filterStatus = signal('');
  readonly filterCrop = signal('');
  readonly formOpen = signal(false);
  readonly editingId = signal<string | null>(null);
  draft: HarvestPlan = this.emptyDraft();

  readonly totalExpectedMt = computed(() =>
    this.store.harvestPlans().filter((p) => p.status !== 'Cancelled').reduce((s, p) => s + p.expectedMt, 0),
  );
  readonly capacityPct = computed(() => Math.min(100, Math.round((this.totalExpectedMt() / 160) * 100)));
  readonly mrlReadyPct = computed(() => {
    const list = this.store.harvestPlans();
    if (!list.length) return 0;
    return Math.round((list.filter((p) => p.mrlStatus === 'Cleared / Ready').length / list.length) * 100);
  });
  readonly pendingConvert = computed(
    () => this.store.harvestPlans().filter((p) => !p.convertedBatchId && p.status !== 'Cancelled').length,
  );

  readonly filtered = computed(() => {
    const q = this.search().trim().toLowerCase();
    return this.store.harvestPlans().filter((p) => {
      if (this.filterStatus() && p.status !== this.filterStatus()) return false;
      if (this.filterCrop() && p.crop !== this.filterCrop()) return false;
      if (q) return `${p.id} ${this.growerName(p.growerId)} ${p.plotId}`.toLowerCase().includes(q);
      return true;
    });
  });

  growerName(id: string): string {
    return this.store.getGrower(id)?.name ?? id;
  }
  varieties(): readonly string[] {
    return CROP_CONFIG[this.draft.crop]?.varieties ?? [];
  }
  onGrowerChange(id: string): void {
    const g = this.store.getGrower(id);
    if (!g) return;
    this.draft.plotId = g.plotId;
    this.draft.crop = g.primaryCrop;
    this.draft.variety = g.variety;
    this.draft.targetColdRoom = CROP_CONFIG[g.primaryCrop].defaultColdRoom;
  }
  onCropChange(crop: CropType): void {
    const cfg = CROP_CONFIG[crop];
    this.draft.variety = cfg.varieties[0];
    this.draft.targetColdRoom = cfg.defaultColdRoom;
  }
  recalcCrates(): void {
    const ct = CRATE_TYPES.find((c) => c.label === this.draft.crateType);
    const kg = ct?.kgPerCrate ?? 20;
    this.draft.estimatedCrates = Math.round((this.draft.expectedMt * 1000) / kg);
  }
  openForm(existing?: HarvestPlan): void {
    this.editingId.set(existing?.id ?? null);
    this.draft = existing ? { ...existing } : this.emptyDraft();
    this.formOpen.set(true);
  }
  save(): void {
    this.store.saveHarvestPlan({ ...this.draft }, !!this.editingId());
    this.formOpen.set(false);
  }
  convertToGrn(p: HarvestPlan): void {
    this.store.pendingHarvestToGrnId.set(p.id);
    this.router.navigate(['/grower-procurement/grn']);
  }
  badge(s: string): string {
    return statusBadgeClass(s);
  }
  exportCsv(): void {
    downloadCsv(
      'harvest-plans.csv',
      ['Plan ID', 'Date', 'Slot', 'Grower', 'Plot', 'Crop', 'Variety', 'Expected MT', 'Crates', 'MRL', 'Status', 'GRN Batch'],
      this.filtered().map((p) => [p.id, p.harvestDate, p.timeSlot, this.growerName(p.growerId), p.plotId, p.crop, p.variety, p.expectedMt, p.estimatedCrates, p.mrlStatus, p.status, p.convertedBatchId]),
    );
    this.store.notify('Harvest plans CSV exported.', 'info');
  }
  private emptyDraft(): HarvestPlan {
    const g = this.store.growers()[0];
    return {
      id: this.store.nextHarvestPlanId(),
      growerId: g?.id ?? 'GRW-001',
      plotId: g?.plotId ?? 'NSK-PB-12B',
      crop: g?.primaryCrop ?? 'Table Grapes',
      variety: g?.variety ?? 'Thompson Seedless',
      harvestDate: todayIso(),
      timeSlot: '06:00 - 09:00',
      expectedMt: 10,
      crateType: CRATE_TYPES[0].label,
      estimatedCrates: 500,
      mrlStatus: 'Pending',
      vehicleType: 'Reefer 12 MT',
      targetColdRoom: COLD_CHAMBERS[0],
      fieldOfficer: OPERATORS[0],
      status: 'Planned',
    };
  }
}
