import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { downloadCsv, nowTime, statusBadgeClass, todayIso } from '../../../grower-procurement/utils/format.util';
import {
  GATE_DOCKS,
  GATE_HOLD_REASONS,
  GATE_VEHICLE_TYPES,
  VEHICLE_PURPOSES,
  VEHICLE_STATUSES,
} from '../../data/gate-seed.data';
import { GatePassRecord, VehicleStatus } from '../../models/gate.models';
import { GateStoreService } from '../../services/gate-store.service';

@Component({
  selector: 'app-gate-entries',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="gp-page">
      <div class="gp-head">
        <div><h2 class="gp-title">Gate Entries & Passes</h2></div>
        <div class="gp-actions">
          <button type="button" class="gp-btn outline" (click)="exportCsv()">Export CSV</button>
          <button type="button" class="gp-btn primary" (click)="openForm()">+ New Gate Entry</button>
        </div>
      </div>

      <div class="gp-toolbar">
        <input type="search" class="gp-input gp-search" placeholder="Search pass, vehicle, driver, party..." [ngModel]="search()" (ngModelChange)="search.set($event)" />
        <select class="gp-select" [ngModel]="filterStatus()" (ngModelChange)="filterStatus.set($event)">
          <option value="">All Statuses</option>
          @for (s of statuses; track s) { <option [value]="s">{{ s }}</option> }
        </select>
        <select class="gp-select" [ngModel]="filterPurpose()" (ngModelChange)="filterPurpose.set($event)">
          <option value="">All Purposes</option>
          @for (p of purposes; track p) { <option [value]="p">{{ p }}</option> }
        </select>
      </div>

      <div class="gp-card">
        <div class="gp-table-wrap">
          <table class="gp-table">
            <thead>
              <tr>
                <th>Pass No</th>
                <th>Vehicle & Type</th>
                <th>Party & Cargo</th>
                <th>Driver</th>
                <th>Dock / Bay</th>
                <th>Entry / Exit</th>
                <th>Status</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (p of filtered(); track p.id) {
                <tr>
                  <td><button type="button" class="gp-id" (click)="store.printPass.set(p)">{{ p.passNo }}</button></td>
                  <td><strong>{{ p.vehicleNo }}</strong><div class="gp-muted">{{ p.vehicleType }}</div></td>
                  <td>{{ p.partyName }}<div class="gp-muted">{{ p.cropOrCargo }}</div></td>
                  <td>{{ p.driverName }}<div class="gp-muted">{{ p.driverMobile }}</div></td>
                  <td>{{ p.dockBay }}</td>
                  <td class="gp-num">
                    {{ p.entryTime }} / {{ p.exitTime ?? 'Inside' }}
                    @if (p.turnaroundMin) { <div class="gp-muted">{{ p.turnaroundMin }} min</div> }
                  </td>
                  <td><span class="gp-badge" [class]="badge(p.status)">{{ p.status }}</span></td>
                  <td>
                    <div class="gp-row-acts">
                      <button type="button" class="gp-btn outline sm" (click)="openStatus(p)">Status</button>
                      <button type="button" class="gp-btn ghost sm" (click)="openForm(p)">Edit</button>
                      <button type="button" class="gp-btn ghost sm" (click)="store.printPass.set(p)">Pass</button>
                      @if (p.status !== 'Exited') {
                        <button type="button" class="gp-btn success sm" (click)="markExit(p)">Exit</button>
                      }
                    </div>
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </div>

      <!-- Create / Edit Entry Modal -->
      @if (formOpen()) {
        <div class="gp-modal-bg" (click)="formOpen.set(false)">
          <div class="gp-modal wide" (click)="$event.stopPropagation()">
            <div class="gp-modal-hd">
              <h3>{{ editingId() ? 'Edit Gate Entry · ' + draft.passNo : 'New Manual Gate Entry' }}</h3>
              <button type="button" class="gp-btn ghost sm" (click)="formOpen.set(false)">Close</button>
            </div>
            <div class="gp-modal-bd">
              <div class="gp-form-grid cols-3">
                <div class="gp-field"><label>Vehicle Number *</label><input class="gp-input" [(ngModel)]="draft.vehicleNo" placeholder="MH15 EG 4821" /></div>
                <div class="gp-field"><label>Vehicle Type</label><select class="gp-select" [(ngModel)]="draft.vehicleType">@for (t of vehicleTypes; track t) { <option [value]="t">{{ t }}</option> }</select></div>
                <div class="gp-field"><label>Purpose</label><select class="gp-select" [(ngModel)]="draft.purpose">@for (p of purposes; track p) { <option [value]="p">{{ p }}</option> }</select></div>
                <div class="gp-field"><label>Grower / Party *</label><input class="gp-input" [(ngModel)]="draft.partyName" /></div>
                <div class="gp-field"><label>Crop / Cargo</label><input class="gp-input" [(ngModel)]="draft.cropOrCargo" /></div>
                <div class="gp-field"><label>Dock / Bay</label><select class="gp-select" [(ngModel)]="draft.dockBay">@for (d of docks; track d) { <option [value]="d">{{ d }}</option> }</select></div>
                <div class="gp-field"><label>Driver Name *</label><input class="gp-input" [(ngModel)]="draft.driverName" /></div>
                <div class="gp-field"><label>Driver Mobile</label><input class="gp-input" [(ngModel)]="draft.driverMobile" /></div>
                <div class="gp-field"><label>License No</label><input class="gp-input" [(ngModel)]="draft.licenseNo" /></div>
                <div class="gp-field"><label>Entry Date</label><input type="date" class="gp-input" [(ngModel)]="draft.entryDate" /></div>
                <div class="gp-field"><label>Entry Time</label><input type="time" class="gp-input" [(ngModel)]="draft.entryTime" /></div>
                <div class="gp-field"><label>Exit Time (Optional)</label><input type="time" class="gp-input" [(ngModel)]="draft.exitTime" /></div>
                <div class="gp-field"><label>Seal No (Export)</label><input class="gp-input" [(ngModel)]="draft.sealNo" /></div>
                <div class="gp-field"><label>Vehicle Status</label><select class="gp-select" [(ngModel)]="draft.status">@for (s of statuses; track s) { <option [value]="s">{{ s }}</option> }</select></div>
                <div class="gp-field" style="justify-content:center;">
                  <label style="display:flex;gap:6px;align-items:center;margin-top:16px;">
                    <input type="checkbox" [(ngModel)]="draft.securityCheckOk" /> Security Check OK
                  </label>
                </div>
                <div class="gp-field full"><label>Remarks</label><textarea rows="2" class="gp-textarea" [(ngModel)]="draft.remarks"></textarea></div>
              </div>
            </div>
            <div class="gp-modal-ft">
              <button type="button" class="gp-btn outline" (click)="formOpen.set(false)">Cancel</button>
              <button type="button" class="gp-btn primary" (click)="save()">Save Entry & Issue Pass</button>
            </div>
          </div>
        </div>
      }

      <!-- Status Change Modal -->
      @if (statusTarget(); as st) {
        <div class="gp-modal-bg" (click)="statusTarget.set(null)">
          <div class="gp-modal narrow" (click)="$event.stopPropagation()">
            <div class="gp-modal-hd">
              <h3>Update Vehicle Status · {{ st.vehicleNo }}</h3>
              <button type="button" class="gp-btn ghost sm" (click)="statusTarget.set(null)">Close</button>
            </div>
            <div class="gp-modal-bd">
              <div class="gp-field"><label>New Status</label><select class="gp-select" [(ngModel)]="nextStatus">@for (s of statuses; track s) { <option [value]="s">{{ s }}</option> }</select></div>
              @if (nextStatus === 'On Hold') {
                <div class="gp-field"><label>Hold Reason *</label><select class="gp-select" [(ngModel)]="holdReason">@for (r of holdReasons; track r) { <option [value]="r">{{ r }}</option> }</select></div>
              }
              <div class="gp-field"><label>Remarks</label><textarea rows="2" class="gp-textarea" [(ngModel)]="statusRemarks"></textarea></div>
            </div>
            <div class="gp-modal-ft">
              <button type="button" class="gp-btn outline" (click)="statusTarget.set(null)">Cancel</button>
              <button type="button" class="gp-btn primary" (click)="confirmStatus()">Update Status</button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
})
export class GateEntriesComponent {
  readonly store = inject(GateStoreService);
  readonly statuses = VEHICLE_STATUSES;
  readonly purposes = VEHICLE_PURPOSES;
  readonly vehicleTypes = GATE_VEHICLE_TYPES;
  readonly docks = GATE_DOCKS;
  readonly holdReasons = GATE_HOLD_REASONS;

  readonly search = signal('');
  readonly filterStatus = signal('');
  readonly filterPurpose = signal('');
  readonly formOpen = signal(false);
  readonly editingId = signal<string | null>(null);
  readonly statusTarget = signal<GatePassRecord | null>(null);

  draft: GatePassRecord = this.emptyDraft();
  nextStatus: VehicleStatus = 'Checked In';
  holdReason: string = GATE_HOLD_REASONS[0];
  statusRemarks = '';

  readonly filtered = computed(() => {
    const q = this.search().trim().toLowerCase();
    return this.store.passes().filter((p) => {
      if (this.filterStatus() && p.status !== this.filterStatus()) return false;
      if (this.filterPurpose() && p.purpose !== this.filterPurpose()) return false;
      if (q) return `${p.passNo} ${p.vehicleNo} ${p.driverName} ${p.partyName} ${p.cropOrCargo}`.toLowerCase().includes(q);
      return true;
    });
  });

  openForm(existing?: GatePassRecord): void {
    this.editingId.set(existing?.id ?? null);
    this.draft = existing ? { ...existing } : this.emptyDraft();
    this.formOpen.set(true);
  }
  save(): void {
    if (!this.draft.vehicleNo.trim() || !this.draft.driverName.trim()) {
      this.store.notify('Please enter Vehicle Number and Driver Name.', 'warning');
      return;
    }
    this.draft.vehicleNo = this.draft.vehicleNo.toUpperCase();
    this.store.savePass({ ...this.draft }, !!this.editingId());
    this.formOpen.set(false);
  }
  openStatus(p: GatePassRecord): void {
    this.statusTarget.set(p);
    this.nextStatus = p.status;
    this.holdReason = p.statusReason ?? GATE_HOLD_REASONS[0];
    this.statusRemarks = p.remarks ?? '';
  }
  confirmStatus(): void {
    const target = this.statusTarget();
    if (!target) return;
    this.store.updateVehicleStatus(target.id, this.nextStatus, this.holdReason, this.statusRemarks);
    this.statusTarget.set(null);
  }
  markExit(p: GatePassRecord): void {
    this.store.updateVehicleStatus(p.id, 'Exited', undefined, 'Marked exited from Gate desk.');
  }
  badge(s: string): string { return statusBadgeClass(s); }
  exportCsv(): void {
    downloadCsv(
      'gate-entries.csv',
      ['Pass No', 'Vehicle', 'Type', 'Purpose', 'Party', 'Driver', 'Dock', 'Entry', 'Exit', 'Status'],
      this.filtered().map((p) => [p.passNo, p.vehicleNo, p.vehicleType, p.purpose, p.partyName, p.driverName, p.dockBay, p.entryTime, p.exitTime, p.status]),
    );
    this.store.notify('Gate entries CSV exported.', 'info');
  }
  private emptyDraft(): GatePassRecord {
    const ids = this.store.nextPassIds();
    return {
      id: ids.id,
      passNo: ids.passNo,
      vehicleNo: '',
      vehicleType: GATE_VEHICLE_TYPES[0],
      purpose: 'Inbound Produce',
      cropOrCargo: '',
      partyName: '',
      driverName: '',
      driverMobile: '+91 ',
      licenseNo: '',
      dockBay: GATE_DOCKS[0],
      entryDate: todayIso(),
      entryTime: nowTime(),
      securityCheckOk: true,
      status: 'Checked In',
    };
  }
}
