import { Component, OnInit } from '@angular/core';
import { TridentApiService } from '../../services/trident-api.service';

@Component({
  selector: 'app-wms-asn',
  template: `
    <div class="page-header-row">
      <div>
        <h2 class="page-title">Inbound Warehouse ERP, Bilty (LR) &amp; GRN</h2>
        <p class="page-subtitle">PO / Procurement → Bilty / LR &amp; E-Way Bill → Gate &amp; Weighbridge → GRN / ASN (Short/Excess) → QC &amp; Lab → Putaway (Handheld Sync) → Vendor GST Bill</p>
      </div>
      <div style="display:flex; gap:8px;">
        <button class="t-btn t-btn-outline t-btn-sm" (click)="load()"><i class="fa-solid fa-rotate"></i> Refresh</button>
        <button class="t-btn t-btn-primary t-btn-sm" (click)="showWeighModal = true"><i class="fa-solid fa-weight-scale"></i> Log Weighbridge</button>
        <button class="t-btn t-btn-amber t-btn-sm" (click)="showBiltyModal = true"><i class="fa-solid fa-file-lines"></i> Generate Bilty / LR</button>
      </div>
    </div>

    <!-- ERP KPI Summary Strip -->
    <div class="kpi-strip-6">
      <div class="kpi-pastel-card blue"><div class="kpi-top"><span class="kpi-value">{{ asns.length }}</span></div><span class="kpi-label">Active POs / ASNs</span></div>
      <div class="kpi-pastel-card yellow"><div class="kpi-top"><span class="kpi-value">{{ inboundBilties.length }}</span></div><span class="kpi-label">Inbound Bilties / LR</span></div>
      <div class="kpi-pastel-card cyan"><div class="kpi-top"><span class="kpi-value">{{ weighSlips.length }}</span></div><span class="kpi-label">Weighbridge Slips</span></div>
      <div class="kpi-pastel-card green"><div class="kpi-top"><span class="kpi-value">{{ storedCount }}</span></div><span class="kpi-label">Pallets Putaway Done</span></div>
      <div class="kpi-pastel-card purple"><div class="kpi-top"><span class="kpi-value">{{ pendingQty }}</span></div><span class="kpi-label">Pending Receive Qty</span></div>
      <div class="kpi-pastel-card red"><div class="kpi-top"><span class="kpi-value">{{ pendingQcCount }}</span></div><span class="kpi-label">Awaiting QC / GRN</span></div>
    </div>

    <!-- Complete 7-Step Warehouse Inbound ERP Pipeline -->
    <div class="panel-card">
      <div class="panel-head">
        <h3><i class="fa-solid fa-diagram-next" style="color:#0b63ce;"></i> Complete Inbound Warehouse ERP Flow</h3>
        <span class="t-badge info"><i class="fa-solid fa-mobile-screen-button"></i> Barcode Scanning runs on Android Handheld Device</span>
      </div>
      <div class="flow-stepper">
        <div class="flow-step done"><div class="flow-step-num">1</div><div class="flow-step-name">PO / Booking</div><div class="flow-step-sub">Supplier order &amp; terms</div></div>
        <i class="fa-solid fa-chevron-right flow-arrow"></i>
        <div class="flow-step active"><div class="flow-step-num">2</div><div class="flow-step-name">Bilty / LR</div><div class="flow-step-sub">Consignment &amp; E-Way</div></div>
        <i class="fa-solid fa-chevron-right flow-arrow"></i>
        <div class="flow-step active"><div class="flow-step-num">3</div><div class="flow-step-name">Gate &amp; Weigh</div><div class="flow-step-sub">Gross/Tare/Net</div></div>
        <i class="fa-solid fa-chevron-right flow-arrow"></i>
        <div class="flow-step active"><div class="flow-step-num">4</div><div class="flow-step-name">GRN / ASN</div><div class="flow-step-sub">Tally, short/excess</div></div>
        <i class="fa-solid fa-chevron-right flow-arrow"></i>
        <div class="flow-step done"><div class="flow-step-num">5</div><div class="flow-step-name">QC &amp; Lab</div><div class="flow-step-sub">Grade, Brix, MRL</div></div>
        <i class="fa-solid fa-chevron-right flow-arrow"></i>
        <div class="flow-step done"><div class="flow-step-num">6</div><div class="flow-step-name">Putaway Sync</div><div class="flow-step-sub">Handheld/Forklift</div></div>
        <i class="fa-solid fa-chevron-right flow-arrow"></i>
        <div class="flow-step done"><div class="flow-step-num">7</div><div class="flow-step-name">GST Bill</div><div class="flow-step-sub">Vendor ledger/pay</div></div>
      </div>
    </div>

    <div *ngIf="banner" style="padding:10px 14px; border-radius:8px; background:#dcfce7; color:#166534; font-weight:600; font-size:12px;">
      <i class="fa-solid fa-circle-check"></i> {{ banner }}
    </div>

    <!-- Sub-Tabs for Brief ERP Views -->
    <div class="sub-tabs">
      <button class="sub-tab" [class.active]="tab === 'asn'" (click)="tab = 'asn'">GRN / ASN &amp; PO Details ({{ asns.length }})</button>
      <button class="sub-tab" [class.active]="tab === 'bilty'" (click)="tab = 'bilty'">Bilty / LR &amp; E-Way Bill ({{ bilties.length }})</button>
      <button class="sub-tab" [class.active]="tab === 'weigh'" (click)="tab = 'weigh'">Gate Pass &amp; Weighbridge ({{ weighSlips.length }})</button>
      <button class="sub-tab" [class.active]="tab === 'sync'" (click)="tab = 'sync'">Handheld &amp; Camera Sync ({{ stickers.length }})</button>
    </div>

    <!-- TAB 1: DETAILED GRN / ASN & PO ORDERS -->
    <div class="panel-card" *ngIf="tab === 'asn'">
      <div class="panel-head">
        <h3><i class="fa-solid fa-truck-ramp-box" style="color:#0b63ce;"></i> GRN / ASN Orders — Full ERP Line &amp; Variance Details</h3>
      </div>
      <div class="table-wrap">
        <table class="t-table">
          <thead>
            <tr>
              <th>ASN / GRN Code</th><th>Supplier</th><th>Goods &amp; Batch</th><th>Expected / Recv</th><th>Variance</th>
              <th>Wt (kg) / Cost</th><th>Inward Temp</th><th>Expiry</th><th>Target Bin</th><th>Status (1–5)</th><th>Action</th>
            </tr>
          </thead>
          <tbody>
            <tr *ngFor="let a of asns">
              <td><code class="code-pill">{{ a.asnCode }}</code><div style="font-size:9.5px;color:#64748b;">PO: {{ a.barCode || 'PO-2026' }}</div></td>
              <td><strong>{{ a.supplier }}</strong></td>
              <td>{{ a.goodsDesc }}<div style="font-size:10px;color:#64748b;">{{ a.goodsCode }} • {{ a.batchNo }}</div></td>
              <td><strong>{{ a.receivedQty }}</strong> / {{ a.expectedQty }}</td>
              <td>
                <span class="t-badge" [ngClass]="(a.receivedQty - a.expectedQty) === 0 ? 'success' : 'warning'">
                  {{ a.receivedQty - a.expectedQty }}
                </span>
              </td>
              <td>{{ a.totalWeight }} kg<div style="font-size:10px;color:#059669;font-weight:700;">\${{ a.totalCost }}</div></td>
              <td><span class="t-badge info">{{ a.arrivalTempC }}°C</span></td>
              <td style="font-size:11px;">{{ a.expiryDate | date:'mediumDate' }}</td>
              <td><code class="code-pill">{{ a.targetBin }}</code></td>
              <td><span class="t-badge" [ngClass]="a.asnStatus >= 4 ? 'success' : 'warning'">{{ a.asnStatus }}/5 • {{ a.statusLabel }}</span></td>
              <td><button class="t-btn t-btn-primary t-btn-sm" [disabled]="a.asnStatus >= 5" (click)="advanceAsn(a.id)">Next Step</button></td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <!-- TAB 2: BILTY / LR REGISTER -->
    <div class="panel-card" *ngIf="tab === 'bilty'">
      <div class="panel-head"><h3><i class="fa-solid fa-file-signature" style="color:#0b63ce;"></i> Bilty / LR (Lorry Receipt) &amp; E-Way Bill Register</h3></div>
      <div class="table-wrap">
        <table class="t-table">
          <thead><tr><th>Bilty / LR No</th><th>Direction</th><th>E-Way Bill</th><th>Consignor → Consignee</th><th>Transporter / Vehicle</th><th>Pkgs / Wt (kg)</th><th>Freight</th><th>Basis</th><th>Status</th><th>Action</th></tr></thead>
          <tbody>
            <tr *ngFor="let b of bilties">
              <td><code class="code-pill">{{ b.biltyNo }}</code></td>
              <td><span class="t-badge" [ngClass]="b.direction === 'Inbound' ? 'info' : 'purple'">{{ b.direction }}</span></td>
              <td>{{ b.eWayBillNo }}</td>
              <td><strong>{{ b.consignor }}</strong> → {{ b.consignee }}</td>
              <td>{{ b.transporter }}<div style="font-size:10.5px;color:#64748b;">{{ b.vehicleNo }} • {{ b.driverName }}</div></td>
              <td>{{ b.packages }} pkgs • {{ b.actualWeightKg }} kg</td>
              <td><strong>\${{ b.freightAmount }}</strong></td>
              <td><span class="t-badge neutral">{{ b.freightBasis }}</span></td>
              <td><span class="t-badge" [ngClass]="b.status === 'Unloaded' || b.status === 'Delivered' ? 'success' : 'warning'">{{ b.status }}</span></td>
              <td><button class="t-btn t-btn-outline t-btn-sm" (click)="viewBilty = b"><i class="fa-solid fa-print"></i> Print LR</button></td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <!-- TAB 3: WEIGHBRIDGE & GATE PASS -->
    <div class="panel-card" *ngIf="tab === 'weigh'">
      <div class="panel-head"><h3><i class="fa-solid fa-weight-scale" style="color:#0891b2;"></i> Weighbridge Slips &amp; Gate Passes</h3></div>
      <div class="table-wrap">
        <table class="t-table">
          <thead><tr><th>Slip No</th><th>Gate Pass</th><th>Bilty / LR</th><th>Vehicle No</th><th>Direction</th><th>Gross (kg)</th><th>Tare (kg)</th><th>Net (kg)</th><th>Recorded</th></tr></thead>
          <tbody>
            <tr *ngFor="let w of weighSlips">
              <td><code class="code-pill">{{ w.slipNo }}</code></td>
              <td><code class="code-pill">{{ w.gatePassNo }}</code></td>
              <td>{{ w.biltyNo }}</td>
              <td><strong>{{ w.vehicleNo }}</strong></td>
              <td><span class="t-badge" [ngClass]="w.direction === 'Inbound' ? 'info' : 'purple'">{{ w.direction }}</span></td>
              <td>{{ w.grossWeightKg | number }}</td>
              <td>{{ w.tareWeightKg | number }}</td>
              <td><strong style="color:#059669;">{{ w.netWeightKg | number }}</strong></td>
              <td>{{ w.recordedAt | date:'short' }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <!-- TAB 4: READ-ONLY SYNC STATUS FROM HANDHELD & FORKLIFT CAMERA -->
    <div class="panel-card" *ngIf="tab === 'sync'">
      <div class="panel-head">
        <h3><i class="fa-solid fa-mobile-screen-button" style="color:#10b981;"></i> Live Putaway Sync Status (Read-Only from Handheld Device &amp; Forklift Camera)</h3>
        <span class="t-badge success">Auto-Synced</span>
      </div>
      <div class="table-wrap">
        <table class="t-table">
          <thead><tr><th>Gate Barcode</th><th>ASN / Vehicle</th><th>Supplier</th><th>Product &amp; Batch</th><th>Qty / Temp</th><th>Mapped Pallet BC</th><th>Stored Location BC</th><th>Sync Status</th></tr></thead>
          <tbody>
            <tr *ngFor="let g of stickers">
              <td><code class="code-pill">{{ g.gateBarcode }}</code></td>
              <td>{{ g.asnCode }}<div style="font-size:10.5px;color:#64748b;">{{ g.vehicleNo }}</div></td>
              <td><strong>{{ g.supplier }}</strong></td>
              <td>{{ g.goodsDesc }}<div style="font-size:10.5px;color:#64748b;">{{ g.batchNo }}</div></td>
              <td>{{ g.boxQty }} Boxes • {{ g.arrivalTempC }}°C</td>
              <td><code class="code-pill" *ngIf="g.mappedPalletBarcode">{{ g.mappedPalletBarcode }}</code><span *ngIf="!g.mappedPalletBarcode" style="color:#94a3b8;">Awaiting Handheld</span></td>
              <td><code class="code-pill" *ngIf="g.storedLocationBarcode">{{ g.storedLocationBarcode }}</code><span *ngIf="!g.storedLocationBarcode" style="color:#94a3b8;">Awaiting Camera</span></td>
              <td><span class="t-badge" [ngClass]="g.status === 'Stored' ? 'success' : (g.status === 'Mapped to Pallet' ? 'info' : 'warning')">{{ g.status }}</span></td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <!-- Modals -->
    <div class="modal-backdrop" *ngIf="showBiltyModal">
      <div class="modal-card" style="max-width:640px;">
        <div class="modal-head"><h3>Generate Bilty / LR (Consignment Note)</h3><button class="icon-btn" (click)="showBiltyModal = false"><i class="fa-solid fa-xmark"></i></button></div>
        <div class="modal-body form-grid-2">
          <div class="form-field"><label>Direction</label><select class="t-select" [(ngModel)]="biltyForm.direction"><option>Inbound</option><option>Outbound</option></select></div>
          <div class="form-field"><label>Ref PO / ASN / DN</label><input class="t-input" [(ngModel)]="biltyForm.refDocCode"></div>
          <div class="form-field"><label>Consignor</label><input class="t-input" [(ngModel)]="biltyForm.consignor"></div>
          <div class="form-field"><label>Consignee</label><input class="t-input" [(ngModel)]="biltyForm.consignee"></div>
          <div class="form-field"><label>Transporter</label><input class="t-input" [(ngModel)]="biltyForm.transporter"></div>
          <div class="form-field"><label>Vehicle No</label><input class="t-input" [(ngModel)]="biltyForm.vehicleNo"></div>
          <div class="form-field"><label>Driver Name</label><input class="t-input" [(ngModel)]="biltyForm.driverName"></div>
          <div class="form-field"><label>Goods Description</label><input class="t-input" [(ngModel)]="biltyForm.goodsDesc"></div>
          <div class="form-field"><label>Packages</label><input class="t-input" type="number" [(ngModel)]="biltyForm.packages"></div>
          <div class="form-field"><label>Actual Weight (kg)</label><input class="t-input" type="number" [(ngModel)]="biltyForm.actualWeightKg"></div>
          <div class="form-field"><label>Freight Amount</label><input class="t-input" type="number" [(ngModel)]="biltyForm.freightAmount"></div>
          <div class="form-field"><label>Freight Basis</label><select class="t-select" [(ngModel)]="biltyForm.freightBasis"><option>To Pay</option><option>Paid</option><option>TBB</option></select></div>
        </div>
        <div class="modal-foot">
          <button class="t-btn t-btn-outline" (click)="showBiltyModal = false">Cancel</button>
          <button class="t-btn t-btn-amber" (click)="saveBilty()">Generate Bilty / LR</button>
        </div>
      </div>
    </div>

    <div class="modal-backdrop" *ngIf="showWeighModal">
      <div class="modal-card">
        <div class="modal-head"><h3>Log Weighbridge Slip &amp; Gate Pass</h3><button class="icon-btn" (click)="showWeighModal = false"><i class="fa-solid fa-xmark"></i></button></div>
        <div class="modal-body form-grid-2">
          <div class="form-field"><label>Bilty / LR No</label><input class="t-input" [(ngModel)]="weighForm.biltyNo"></div>
          <div class="form-field"><label>Vehicle No</label><input class="t-input" [(ngModel)]="weighForm.vehicleNo"></div>
          <div class="form-field"><label>Direction</label><select class="t-select" [(ngModel)]="weighForm.direction"><option>Inbound</option><option>Outbound</option></select></div>
          <div class="form-field"><label>Gross Weight (kg)</label><input class="t-input" type="number" [(ngModel)]="weighForm.grossWeightKg"></div>
          <div class="form-field"><label>Tare Weight (kg)</label><input class="t-input" type="number" [(ngModel)]="weighForm.tareWeightKg"></div>
        </div>
        <div class="modal-foot">
          <button class="t-btn t-btn-outline" (click)="showWeighModal = false">Cancel</button>
          <button class="t-btn t-btn-primary" (click)="saveWeigh()">Save Weighbridge Slip</button>
        </div>
      </div>
    </div>

    <div class="modal-backdrop" *ngIf="viewBilty">
      <div class="modal-card" style="max-width:660px;">
        <div class="modal-head"><h3>Lorry Receipt (Bilty) — {{ viewBilty.biltyNo }}</h3><button class="icon-btn" (click)="viewBilty = null"><i class="fa-solid fa-xmark"></i></button></div>
        <div class="modal-body" style="display:flex; flex-direction:column; gap:10px; font-size:12px;">
          <div style="display:flex; justify-content:space-between; border-bottom:1px solid #e2e8f0; padding-bottom:8px;">
            <div><strong style="font-size:15px;color:#0c1e35;">{{ viewBilty.transporter }}</strong><div style="color:#64748b;font-size:11px;">Trident One Cold-Chain Consignment Note</div></div>
            <div style="text-align:right;"><div><strong>LR No:</strong> {{ viewBilty.biltyNo }}</div><div><strong>E-Way Bill:</strong> {{ viewBilty.eWayBillNo }}</div></div>
          </div>
          <div style="display:grid; grid-template-columns:1fr 1fr; gap:10px; background:#f8fafc; padding:10px; border-radius:8px;">
            <div><strong>Consignor:</strong> {{ viewBilty.consignor }}</div><div><strong>Consignee:</strong> {{ viewBilty.consignee }}</div>
            <div><strong>Vehicle No:</strong> {{ viewBilty.vehicleNo }}</div><div><strong>Driver:</strong> {{ viewBilty.driverName }}</div>
            <div><strong>Route:</strong> {{ viewBilty.fromCity }} → {{ viewBilty.toCity }}</div><div><strong>Ref Doc:</strong> {{ viewBilty.refDocCode }}</div>
          </div>
          <table class="t-table">
            <thead><tr><th>Description</th><th>Packages</th><th>Actual Wt</th><th>Charged Wt</th><th>Declared Val</th><th>Freight</th></tr></thead>
            <tbody><tr><td>{{ viewBilty.goodsDesc }}</td><td>{{ viewBilty.packages }}</td><td>{{ viewBilty.actualWeightKg }} kg</td><td>{{ viewBilty.chargedWeightKg }} kg</td><td>\${{ viewBilty.declaredValue }}</td><td><strong>\${{ viewBilty.freightAmount }} ({{ viewBilty.freightBasis }})</strong></td></tr></tbody>
          </table>
        </div>
        <div class="modal-foot">
          <button class="t-btn t-btn-outline" (click)="viewBilty = null">Close</button>
          <button class="t-btn t-btn-primary" (click)="printSlip()"><i class="fa-solid fa-print"></i> Print Bilty / LR</button>
        </div>
      </div>
    </div>
  `
})
export class WmsAsnComponent implements OnInit {
  tab: 'asn' | 'bilty' | 'weigh' | 'sync' = 'asn';
  bilties: any[] = [];
  weighSlips: any[] = [];
  asns: any[] = [];
  stickers: any[] = [];
  banner = '';
  showBiltyModal = false;
  showWeighModal = false;
  viewBilty: any = null;

  get inboundBilties(): any[] { return this.bilties.filter(b => b.direction === 'Inbound'); }
  get storedCount(): number { return this.stickers.filter(s => s.status === 'Stored').length; }
  get pendingQty(): number { return this.asns.reduce((a, b) => a + Math.max(0, b.expectedQty - b.receivedQty), 0); }
  get pendingQcCount(): number { return this.asns.filter(a => a.asnStatus < 4).length; }

  biltyForm = { direction: 'Inbound', refDocCode: 'ASN2026122804', consignor: 'Kaveri Agro Produce, Solapur', consignee: 'Trident One Cold Store C-02', transporter: 'Bharat Cold Carriers', vehicleNo: 'MH13KL9012', driverName: 'Vikram Kale', goodsDesc: 'Pomegranates (Bhagwa)', packages: 90, actualWeightKg: 450, chargedWeightKg: 500, declaredValue: 990, freightAmount: 95, freightBasis: 'To Pay', fromCity: 'Solapur', toCity: 'JNPA Cold CFS' };
  weighForm = { biltyNo: 'LR-IN-2026-002', vehicleNo: 'MH12AB1234', direction: 'Inbound', grossWeightKg: 13800, tareWeightKg: 12950 };

  constructor(private api: TridentApiService) {}
  ngOnInit(): void { this.load(); }

  load(): void {
    this.api.getBilties().subscribe(r => this.bilties = r);
    this.api.getWeighbridge().subscribe(w => this.weighSlips = w);
    this.api.getAsns().subscribe(a => this.asns = a);
    this.api.getGateStickers().subscribe(s => this.stickers = s);
  }
  saveBilty(): void {
    this.api.createBilty(this.biltyForm).subscribe(b => {
      this.showBiltyModal = false;
      this.banner = `Bilty / LR ${b.biltyNo} & E-Way Bill ${b.eWayBillNo} generated successfully!`;
      this.load();
    });
  }
  saveWeigh(): void {
    this.api.createWeighbridge(this.weighForm).subscribe(w => {
      this.showWeighModal = false;
      this.banner = `Weighbridge Slip ${w.slipNo} & Gate Pass ${w.gatePassNo} recorded (Net: ${w.netWeightKg} kg).`;
      this.tab = 'weigh';
      this.load();
    });
  }
  advanceAsn(id: number): void { this.api.advanceAsn(id).subscribe(() => this.load()); }
  printSlip(): void { window.print(); }
}
