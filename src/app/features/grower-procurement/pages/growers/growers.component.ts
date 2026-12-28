import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  APEDA_SCHEMES,
  BANK_STATUSES,
  CROP_CONFIG,
  CROPS,
  DISTRICT_TALUKAS,
  DISTRICTS,
  GROWER_STATUSES,
  GROWER_TYPES,
} from '../../data/master-options';
import { CropType, Grower } from '../../models/gp.models';
import { GpStoreService } from '../../services/gp-store.service';
import { daysUntil, downloadCsv, statusBadgeClass, todayIso } from '../../utils/format.util';

@Component({
  selector: 'app-gp-growers',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="gp-page">
      <div class="gp-head">
        <div>
          <h2 class="gp-title">Growers & Farms</h2>
        </div>
        <div class="gp-actions">
          <button type="button" class="gp-btn outline" (click)="exportCsv()">Export CSV</button>
          <button type="button" class="gp-btn primary" (click)="openForm()">+ Onboard New Grower</button>
        </div>
      </div>

      <section class="gp-kpis">
        <div class="gp-kpi t-navy"><span class="gp-kpi-lbl">Total Growers</span><span class="gp-kpi-val">{{ store.growers().length }}</span></div>
        <div class="gp-kpi t-emerald"><span class="gp-kpi-lbl">Active & Verified</span><span class="gp-kpi-val">{{ activeCount() }}</span></div>
        <div class="gp-kpi t-amber"><span class="gp-kpi-lbl">Cert Expiring ≤ 30d</span><span class="gp-kpi-val">{{ expiringCount() }}</span></div>
        <div class="gp-kpi"><span class="gp-kpi-lbl">Total Acreage</span><span class="gp-kpi-val">{{ totalAcreage() }} ac</span></div>
      </section>

      <div class="gp-toolbar">
        <input type="search" class="gp-input gp-search" placeholder="Search name, phone, APEDA, plot..." [ngModel]="search()" (ngModelChange)="search.set($event)" />
        <select class="gp-select" [ngModel]="filterDistrict()" (ngModelChange)="filterDistrict.set($event)">
          <option value="">All Districts</option>
          @for (d of districts; track d) { <option [value]="d">{{ d }}</option> }
        </select>
        <select class="gp-select" [ngModel]="filterCrop()" (ngModelChange)="filterCrop.set($event)">
          <option value="">All Crops</option>
          @for (c of crops; track c) { <option [value]="c">{{ c }}</option> }
        </select>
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
                <th>Grower</th>
                <th>Contact</th>
                <th>District / Taluka</th>
                <th>Crop & Plot</th>
                <th>APEDA ID</th>
                <th>GlobalG.A.P.</th>
                <th>Bank KYC</th>
                <th>Status</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (g of filtered(); track g.id) {
                <tr>
                  <td>
                    <button type="button" class="gp-id" (click)="viewing.set(g)">{{ g.id }}</button>
                    <div><strong>{{ g.name }}</strong></div>
                    <span class="gp-muted">{{ g.type }} &middot; {{ g.acreage }} ac</span>
                  </td>
                  <td><div>{{ g.contactPerson }}</div><div class="gp-muted">{{ g.phone }}</div></td>
                  <td>{{ g.district }}<div class="gp-muted">{{ g.taluka }}</div></td>
                  <td>{{ g.primaryCrop }}<div class="gp-muted">{{ g.variety }} &middot; {{ g.plotId }}</div></td>
                  <td><strong>{{ g.scheme }}</strong><div class="gp-muted">{{ g.apedaId }}</div></td>
                  <td>
                    <span class="gp-badge" [class]="certBadge(g.globalGapExpiry)">
                      {{ certLabel(g.globalGapExpiry) }}
                    </span>
                    <div class="gp-muted">{{ g.globalGapExpiry }}</div>
                  </td>
                  <td><span class="gp-badge" [class]="badge(g.bankStatus)">{{ g.bankStatus }}</span></td>
                  <td><span class="gp-badge" [class]="badge(g.status)">{{ g.status }}</span></td>
                  <td>
                    <div class="gp-row-acts">
                      <button type="button" class="gp-btn outline sm" (click)="viewing.set(g)">View</button>
                      <button type="button" class="gp-btn ghost sm" (click)="openForm(g)">Edit</button>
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
              <h3>{{ editingId() ? 'Edit Grower · ' + editingId() : 'Onboard New Grower' }}</h3>
              <button type="button" class="gp-btn ghost sm" (click)="formOpen.set(false)">Close</button>
            </div>
            <div class="gp-modal-bd">
              <div class="gp-form-grid cols-3">
                <div class="gp-section-lbl">Section A · Grower Identity</div>
                <div class="gp-field"><label>Grower / FPO Name *</label><input class="gp-input" [(ngModel)]="draft.name" /></div>
                <div class="gp-field"><label>Grower Type *</label><select class="gp-select" [(ngModel)]="draft.type">@for (t of growerTypes; track t) { <option [value]="t">{{ t }}</option> }</select></div>
                <div class="gp-field"><label>Status *</label><select class="gp-select" [(ngModel)]="draft.status">@for (s of statuses; track s) { <option [value]="s">{{ s }}</option> }</select></div>
                <div class="gp-field"><label>Contact Person *</label><input class="gp-input" [(ngModel)]="draft.contactPerson" /></div>
                <div class="gp-field"><label>Mobile Number *</label><input class="gp-input" [(ngModel)]="draft.phone" placeholder="+91 ..." /></div>
                <div class="gp-field"><label>Email</label><input class="gp-input" [(ngModel)]="draft.email" /></div>

                <div class="gp-section-lbl">Section B · Farm & Plot Location (Manual)</div>
                <div class="gp-field">
                  <label>District *</label>
                  <select class="gp-select" [(ngModel)]="draft.district" (ngModelChange)="onDistrictChange($event)">
                    @for (d of districts; track d) { <option [value]="d">{{ d }}</option> }
                  </select>
                </div>
                <div class="gp-field">
                  <label>Taluka *</label>
                  <select class="gp-select" [(ngModel)]="draft.taluka">
                    @for (t of talukasForDraft(); track t) { <option [value]="t">{{ t }}</option> }
                  </select>
                </div>
                <div class="gp-field"><label>Village / Area</label><input class="gp-input" [(ngModel)]="draft.village" /></div>
                <div class="gp-field"><label>Primary Plot ID *</label><input class="gp-input" [(ngModel)]="draft.plotId" placeholder="NSK-PB-12B" /></div>
                <div class="gp-field"><label>Farm Acreage *</label><input type="number" class="gp-input" [(ngModel)]="draft.acreage" /></div>
                <div class="gp-field"><label>GPS Coordinates (Manual)</label><input class="gp-input" [(ngModel)]="draft.gps" placeholder="20.1684, 73.9876" /></div>

                <div class="gp-section-lbl">Section C · Crop & Export Compliance</div>
                <div class="gp-field">
                  <label>Primary Crop *</label>
                  <select class="gp-select" [(ngModel)]="draft.primaryCrop" (ngModelChange)="onCropChange($event)">
                    @for (c of crops; track c) { <option [value]="c">{{ c }}</option> }
                  </select>
                </div>
                <div class="gp-field">
                  <label>Variety *</label>
                  <select class="gp-select" [(ngModel)]="draft.variety">
                    @for (v of varietiesForDraft(); track v) { <option [value]="v">{{ v }}</option> }
                  </select>
                </div>
                <div class="gp-field"><label>APEDA Scheme</label><select class="gp-select" [(ngModel)]="draft.scheme">@for (sc of schemes; track sc) { <option [value]="sc">{{ sc }}</option> }</select></div>
                <div class="gp-field"><label>APEDA Registration ID *</label><input class="gp-input" [(ngModel)]="draft.apedaId" /></div>
                <div class="gp-field"><label>GlobalG.A.P. Cert No</label><input class="gp-input" [(ngModel)]="draft.globalGapCert" /></div>
                <div class="gp-field"><label>GlobalG.A.P. Expiry</label><input type="date" class="gp-input" [(ngModel)]="draft.globalGapExpiry" /></div>

                <div class="gp-section-lbl">Section D · Bank & Payout KYC</div>
                <div class="gp-field"><label>Bank Name</label><input class="gp-input" [(ngModel)]="draft.bankName" /></div>
                <div class="gp-field"><label>UPI ID</label><input class="gp-input" [(ngModel)]="draft.upiId" /></div>
                <div class="gp-field"><label>Bank Verification</label><select class="gp-select" [(ngModel)]="draft.bankStatus">@for (bs of bankStatuses; track bs) { <option [value]="bs">{{ bs }}</option> }</select></div>
                <div class="gp-field full"><label>Internal Remarks</label><textarea rows="2" class="gp-textarea" [(ngModel)]="draft.remarks"></textarea></div>
              </div>
            </div>
            <div class="gp-modal-ft">
              <button type="button" class="gp-btn outline" (click)="formOpen.set(false)">Cancel</button>
              <button type="button" class="gp-btn primary" (click)="save()">Save Grower</button>
            </div>
          </div>
        </div>
      }

      @if (viewing(); as g) {
        <div class="gp-modal-bg" (click)="viewing.set(null)">
          <div class="gp-modal" (click)="$event.stopPropagation()">
            <div class="gp-modal-hd">
              <h3>{{ g.name }} ({{ g.id }})</h3>
              <button type="button" class="gp-btn ghost sm" (click)="viewing.set(null)">Close</button>
            </div>
            <div class="gp-modal-bd" style="font-size:12.5px;">
              <div class="gp-form-grid cols-3">
                <div><div class="gp-muted">Contact</div><strong>{{ g.contactPerson }}</strong> ({{ g.phone }})</div>
                <div><div class="gp-muted">Location</div><strong>{{ g.district }}, {{ g.taluka }}</strong></div>
                <div><div class="gp-muted">Plot / Acreage</div><strong>{{ g.plotId }}</strong> ({{ g.acreage }} ac)</div>
                <div><div class="gp-muted">Crop</div><strong>{{ g.primaryCrop }}</strong> &middot; {{ g.variety }}</div>
                <div><div class="gp-muted">APEDA ({{ g.scheme }})</div><strong>{{ g.apedaId }}</strong></div>
                <div><div class="gp-muted">GlobalG.A.P.</div><strong>{{ g.globalGapCert }}</strong> (exp {{ g.globalGapExpiry }})</div>
                <div><div class="gp-muted">Bank / UPI</div><strong>{{ g.upiId }}</strong> ({{ g.bankStatus }})</div>
                <div><div class="gp-muted">Linked GRNs</div><strong>{{ linkedBatchCount(g.id) }} batches</strong></div>
                <div><div class="gp-muted">Harvest Plans</div><strong>{{ linkedPlanCount(g.id) }} plans</strong></div>
              </div>
            </div>
            <div class="gp-modal-ft">
              <button type="button" class="gp-btn primary" (click)="viewing.set(null); openForm(g)">Edit Grower</button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
})
export class GpGrowersComponent {
  readonly store = inject(GpStoreService);
  readonly districts = DISTRICTS;
  readonly crops = CROPS;
  readonly schemes = APEDA_SCHEMES;
  readonly growerTypes = GROWER_TYPES;
  readonly statuses = GROWER_STATUSES;
  readonly bankStatuses = BANK_STATUSES;

  readonly search = signal('');
  readonly filterDistrict = signal('');
  readonly filterCrop = signal('');
  readonly filterStatus = signal('');
  readonly formOpen = signal(false);
  readonly editingId = signal<string | null>(null);
  readonly viewing = signal<Grower | null>(null);

  draft: Grower = this.emptyDraft();

  readonly activeCount = computed(() => this.store.growers().filter((g) => g.status === 'Active').length);
  readonly expiringCount = computed(() => this.store.growers().filter((g) => daysUntil(g.globalGapExpiry) <= 30).length);
  readonly totalAcreage = computed(() => this.store.growers().reduce((s, g) => s + g.acreage, 0));

  readonly filtered = computed(() => {
    const q = this.search().trim().toLowerCase();
    return this.store.growers().filter((g) => {
      if (this.filterDistrict() && g.district !== this.filterDistrict()) return false;
      if (this.filterCrop() && g.primaryCrop !== this.filterCrop()) return false;
      if (this.filterStatus() && g.status !== this.filterStatus()) return false;
      if (q) {
        return `${g.id} ${g.name} ${g.contactPerson} ${g.phone} ${g.apedaId} ${g.plotId}`.toLowerCase().includes(q);
      }
      return true;
    });
  });

  talukasForDraft(): readonly string[] {
    return DISTRICT_TALUKAS[this.draft.district] ?? [];
  }
  varietiesForDraft(): readonly string[] {
    return CROP_CONFIG[this.draft.primaryCrop]?.varieties ?? [];
  }
  onDistrictChange(district: string): void {
    this.draft.taluka = (DISTRICT_TALUKAS[district] ?? [''])[0] ?? '';
  }
  onCropChange(crop: CropType): void {
    const cfg = CROP_CONFIG[crop];
    this.draft.variety = cfg.varieties[0];
    this.draft.scheme = cfg.scheme;
  }

  openForm(existing?: Grower): void {
    if (existing) {
      this.editingId.set(existing.id);
      this.draft = { ...existing };
    } else {
      this.editingId.set(null);
      this.draft = this.emptyDraft();
    }
    this.formOpen.set(true);
  }

  save(): void {
    if (!this.draft.name.trim() || !this.draft.contactPerson.trim() || !this.draft.plotId.trim()) {
      this.store.notify('Please fill Grower Name, Contact Person, and Plot ID.', 'error');
      return;
    }
    this.store.saveGrower({ ...this.draft }, !!this.editingId());
    this.formOpen.set(false);
  }

  linkedBatchCount(id: string): number {
    return this.store.batches().filter((b) => b.growerId === id).length;
  }
  linkedPlanCount(id: string): number {
    return this.store.harvestPlans().filter((p) => p.growerId === id).length;
  }
  badge(s: string): string {
    return statusBadgeClass(s);
  }
  certBadge(expiry: string): string {
    const d = daysUntil(expiry);
    return d <= 0 ? 'b-rose' : d <= 30 ? 'b-amber' : 'b-emerald';
  }
  certLabel(expiry: string): string {
    const d = daysUntil(expiry);
    return d <= 0 ? 'Expired' : d <= 30 ? `Expiring (${d}d)` : 'Valid';
  }

  exportCsv(): void {
    downloadCsv(
      'grower-master.csv',
      ['ID', 'Name', 'Type', 'Contact', 'Phone', 'District', 'Taluka', 'Plot', 'Crop', 'Variety', 'APEDA', 'GlobalGAP Expiry', 'KYC', 'Status'],
      this.filtered().map((g) => [g.id, g.name, g.type, g.contactPerson, g.phone, g.district, g.taluka, g.plotId, g.primaryCrop, g.variety, g.apedaId, g.globalGapExpiry, g.bankStatus, g.status]),
    );
    this.store.notify('Grower master CSV exported.', 'info');
  }

  private emptyDraft(): Grower {
    return {
      id: this.store.nextGrowerId(),
      name: '',
      type: 'FPO',
      contactPerson: '',
      phone: '+91 ',
      district: 'Nashik',
      taluka: 'Pimpalgaon Baswant',
      plotId: '',
      acreage: 10,
      primaryCrop: 'Table Grapes',
      variety: 'Thompson Seedless',
      scheme: 'GrapeNet',
      apedaId: '',
      globalGapCert: '',
      globalGapExpiry: '2027-06-30',
      organicCertified: false,
      upiId: '',
      bankStatus: 'Pending',
      status: 'Active',
      createdAt: todayIso(),
    };
  }
}
