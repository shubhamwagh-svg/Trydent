import { Component, OnInit } from '@angular/core';
import { TridentApiService } from '../../services/trident-api.service';

@Component({
  selector: 'app-wms-bins',
  template: `
    <div class="page-header-row">
      <div>
        <h2 class="page-title">Cold Chambers, Racks &amp; Bins</h2>
        <p class="page-subtitle">Warehouse bin management ported from GreaterWMS (binset, binsize, binproperty) with RFID EPC coordinates</p>
      </div>
      <div style="display:flex; gap:8px;">
        <button class="t-btn t-btn-outline t-btn-sm" (click)="onlyEmpty = !onlyEmpty">
          <i class="fa-solid fa-filter"></i> {{ onlyEmpty ? 'Show All Bins' : 'Show Empty Only' }}
        </button>
        <button class="t-btn t-btn-amber t-btn-sm" (click)="showModal = true"><i class="fa-solid fa-plus"></i> Add Bin</button>
      </div>
    </div>

    <div class="kpi-strip-4" *ngIf="bins.length">
      <div class="kpi-pastel-card blue"><div class="kpi-top"><span class="kpi-value">{{ bins.length }}</span></div><span class="kpi-label">Total Bins Configured</span></div>
      <div class="kpi-pastel-card green"><div class="kpi-top"><span class="kpi-value">{{ emptyCount }}</span></div><span class="kpi-label">Empty / Available Slots</span></div>
      <div class="kpi-pastel-card yellow"><div class="kpi-top"><span class="kpi-value">{{ bins.length - emptyCount }}</span></div><span class="kpi-label">Occupied Slots</span></div>
      <div class="kpi-pastel-card purple"><div class="kpi-top"><span class="kpi-value">{{ (((bins.length - emptyCount) / bins.length) * 100) | number:'1.0-0' }}%</span></div><span class="kpi-label">Rack Utilization</span></div>
    </div>

    <div class="panel-card">
      <div class="table-wrap">
        <table class="t-table">
          <thead>
            <tr><th>Bin Code</th><th>Room</th><th>Bin Property</th><th>Size</th><th>Current Pallet / Goods</th><th>Qty</th><th>RFID EPC</th><th>Status</th></tr>
          </thead>
          <tbody>
            <tr *ngFor="let b of visibleBins">
              <td><code class="code-pill">{{ b.binName }}</code></td>
              <td><strong>{{ b.roomCode }}</strong></td>
              <td>{{ b.binProperty }}</td>
              <td>{{ b.binSize }}</td>
              <td>{{ b.emptyLabel ? '—' : (b.currentPalletId + ' • ' + b.currentGoods) }}</td>
              <td>{{ b.currentQty || '—' }}</td>
              <td><code style="font-size:10.5px; color:#64748b;">{{ b.rfidEpc }}</code></td>
              <td><span class="t-badge" [ngClass]="b.emptyLabel ? 'success' : 'info'">{{ b.emptyLabel ? 'Empty' : 'Occupied' }}</span></td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <div class="modal-backdrop" *ngIf="showModal">
      <div class="modal-card">
        <div class="modal-head"><h3>Add Cold Storage Bin</h3><button class="icon-btn" (click)="showModal = false"><i class="fa-solid fa-xmark"></i></button></div>
        <div class="modal-body form-grid-2">
          <div class="form-field"><label>Bin Name</label><input class="t-input" [(ngModel)]="form.binName" placeholder="C-01-R3-B1"></div>
          <div class="form-field"><label>Room Code</label><select class="t-select" [(ngModel)]="form.roomCode"><option>C-01</option><option>C-02</option><option>C-03</option><option>C-04</option><option>STG</option></select></div>
          <div class="form-field"><label>Bin Property</label><input class="t-input" [(ngModel)]="form.binProperty"></div>
          <div class="form-field"><label>RFID EPC</label><input class="t-input" [(ngModel)]="form.rfidEpc"></div>
        </div>
        <div class="modal-foot">
          <button class="t-btn t-btn-outline" (click)="showModal = false">Cancel</button>
          <button class="t-btn t-btn-primary" (click)="save()">Save Bin</button>
        </div>
      </div>
    </div>
  `
})
export class WmsBinsComponent implements OnInit {
  bins: any[] = [];
  onlyEmpty = false;
  showModal = false;
  form = { binName: 'C-01-R3-B1', roomCode: 'C-01', binSize: 'Standard Pallet (120x100cm)', binProperty: 'Chilled 2-5°C', emptyLabel: true, rfidEpc: 'E200470E524068214B049901' };

  get emptyCount(): number { return this.bins.filter(b => b.emptyLabel).length; }
  get visibleBins(): any[] { return this.onlyEmpty ? this.bins.filter(b => b.emptyLabel) : this.bins; }

  constructor(private api: TridentApiService) {}
  ngOnInit(): void { this.load(); }
  load(): void { this.api.getBins().subscribe(res => this.bins = res); }
  save(): void { this.api.createBin(this.form).subscribe(() => { this.showModal = false; this.load(); }); }
}
