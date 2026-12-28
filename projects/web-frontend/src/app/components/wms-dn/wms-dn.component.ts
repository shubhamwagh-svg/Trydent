import { Component, OnInit } from '@angular/core';
import { TridentApiService } from '../../services/trident-api.service';

@Component({
  selector: 'app-wms-dn',
  template: `
    <div class="page-header-row">
      <div>
        <h2 class="page-title">Outbound Export CFS ERP, FEFO &amp; Dispatch</h2>
        <p class="page-subtitle">Sales Order → FEFO Allocation &amp; Pick List → Packing → Outbound Bilty / E-Way → Container Stuffing &amp; Seal → GST / Export Invoice → Dispatch &amp; POD</p>
      </div>
      <div style="display:flex; gap:8px;">
        <button class="t-btn t-btn-outline t-btn-sm" (click)="load()"><i class="fa-solid fa-rotate"></i> Refresh</button>
        <button class="t-btn t-btn-amber t-btn-sm" (click)="showModal = true"><i class="fa-solid fa-plus"></i> Create Sales Order / DN</button>
      </div>
    </div>

    <!-- Outbound KPI Strip -->
    <div class="kpi-strip-6">
      <div class="kpi-pastel-card blue"><div class="kpi-top"><span class="kpi-value">{{ dns.length }}</span></div><span class="kpi-label">Export Orders / DNs</span></div>
      <div class="kpi-pastel-card cyan"><div class="kpi-top"><span class="kpi-value">{{ fefoCount }}</span></div><span class="kpi-label">FEFO Allocated</span></div>
      <div class="kpi-pastel-card yellow"><div class="kpi-top"><span class="kpi-value">{{ pickingCount }}</span></div><span class="kpi-label">In Wave Picking</span></div>
      <div class="kpi-pastel-card purple"><div class="kpi-top"><span class="kpi-value">{{ containers.length }}</span></div><span class="kpi-label">Containers Stuffed</span></div>
      <div class="kpi-pastel-card green"><div class="kpi-top"><span class="kpi-value">{{ dispatchedCount }}</span></div><span class="kpi-label">Dispatched / POD</span></div>
      <div class="kpi-pastel-card red"><div class="kpi-top"><span class="kpi-value">{{ outboundBilties.length }}</span></div><span class="kpi-label">Outbound Bilties / LR</span></div>
    </div>

    <!-- Complete 7-Step Outbound ERP Pipeline -->
    <div class="panel-card">
      <div class="flow-stepper">
        <div class="flow-step done"><div class="flow-step-num">1</div><div class="flow-step-name">Sales Order</div><div class="flow-step-sub">Export booking</div></div>
        <i class="fa-solid fa-chevron-right flow-arrow"></i>
        <div class="flow-step active"><div class="flow-step-num">2</div><div class="flow-step-name">FEFO Allocate</div><div class="flow-step-sub">Earliest expiry bin</div></div>
        <i class="fa-solid fa-chevron-right flow-arrow"></i>
        <div class="flow-step active"><div class="flow-step-num">3</div><div class="flow-step-name">Wave Pick</div><div class="flow-step-sub">Forklift pick verify</div></div>
        <i class="fa-solid fa-chevron-right flow-arrow"></i>
        <div class="flow-step active"><div class="flow-step-num">4</div><div class="flow-step-name">Bilty &amp; E-Way</div><div class="flow-step-sub">LR / Transporter</div></div>
        <i class="fa-solid fa-chevron-right flow-arrow"></i>
        <div class="flow-step active"><div class="flow-step-num">5</div><div class="flow-step-name">Container Seal</div><div class="flow-step-sub">Stuffing &amp; LEO</div></div>
        <i class="fa-solid fa-chevron-right flow-arrow"></i>
        <div class="flow-step done"><div class="flow-step-num">6</div><div class="flow-step-name">GST / Exp Inv</div><div class="flow-step-sub">Commercial bill</div></div>
        <i class="fa-solid fa-chevron-right flow-arrow"></i>
        <div class="flow-step done"><div class="flow-step-num">7</div><div class="flow-step-name">Dispatch &amp; POD</div><div class="flow-step-sub">Gate out &amp; receipt</div></div>
      </div>
    </div>

    <div *ngIf="banner" style="padding:10px 14px; border-radius:8px; background:#dbeafe; color:#1e40af; font-weight:600; font-size:12px;">
      <i class="fa-solid fa-circle-info"></i> {{ banner }}
    </div>

    <!-- Product Name -> Exact Cold Storage Location Finder -->
    <div class="panel-card" style="border-top:3px solid #0891b2;">
      <div class="panel-head">
        <h3><i class="fa-solid fa-magnifying-glass-location" style="color:#0891b2;"></i> Search Inventory by Product Name → Exact Cold Storage Location (FEFO)</h3>
        <div style="display:flex; gap:8px;">
          <input class="t-input" style="width:260px;" [(ngModel)]="locSearch" (input)="searchLocation()" placeholder="Type Apples, Grapes, Oranges, Peas...">
          <button class="t-btn t-btn-primary t-btn-sm" (click)="searchLocation()">Find Location</button>
        </div>
      </div>
      <div class="table-wrap" *ngIf="foundLocations.length">
        <table class="t-table">
          <thead><tr><th>FEFO #</th><th>Product</th><th>Pallet BC</th><th>Batch</th><th>Location BC</th><th>Room</th><th>Available</th><th>Expiry</th><th>Quick Action</th></tr></thead>
          <tbody>
            <tr *ngFor="let f of foundLocations">
              <td><span class="t-badge" [ngClass]="f.fefoRank === 1 ? 'danger' : 'info'">#{{ f.fefoRank }}</span></td>
              <td><strong>{{ f.goodsDesc }}</strong></td>
              <td><code class="code-pill">{{ f.palletId }}</code></td>
              <td>{{ f.batchNo }}</td>
              <td><code class="code-pill">{{ f.locationBarcode }}</code></td>
              <td><strong>{{ f.roomCode }}</strong></td>
              <td style="color:#059669; font-weight:700;">{{ f.canOrderStock }} Boxes</td>
              <td><span class="t-badge" [ngClass]="f.daysToExpiry <= 10 ? 'danger' : 'success'">{{ f.expiryDate | date:'mediumDate' }} ({{ f.daysToExpiry }}d)</span></td>
              <td><button class="t-btn t-btn-amber t-btn-sm" (click)="quickCreateDn(f)">Create DN from Bin</button></td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <!-- Outbound ERP Sub-Tabs -->
    <div class="sub-tabs">
      <button class="sub-tab" [class.active]="tab === 'dn'" (click)="tab = 'dn'">Sales Orders &amp; DN ({{ dns.length }})</button>
      <button class="sub-tab" [class.active]="tab === 'stuffing'" (click)="tab = 'stuffing'">Container Stuffing &amp; Customs ({{ containers.length }})</button>
      <button class="sub-tab" [class.active]="tab === 'bilty'" (click)="tab = 'bilty'">Outbound Bilty / LR ({{ outboundBilties.length }})</button>
      <button class="sub-tab" [class.active]="tab === 'pod'" (click)="tab = 'pod'">Dispatch &amp; POD Register</button>
    </div>

    <!-- TAB 1: DN TABLE -->
    <div class="panel-card" *ngIf="tab === 'dn'">
      <div class="table-wrap">
        <table class="t-table">
          <thead><tr><th>DN Code</th><th>Customer</th><th>Goods</th><th>Qty</th><th>Wt / Cost</th><th>FEFO Batch / Bin</th><th>Driver / Truck</th><th>Status (1–6)</th><th>Actions</th></tr></thead>
          <tbody>
            <tr *ngFor="let d of dns">
              <td><code class="code-pill">{{ d.dnCode }}</code></td>
              <td><strong>{{ d.customer }}</strong></td>
              <td>{{ d.goodsDesc }}</td>
              <td><strong>{{ d.pickedQty }}</strong> / {{ d.orderedQty }}</td>
              <td>{{ d.totalWeight }} kg<div style="font-size:10px;color:#059669;font-weight:700;">\${{ d.totalCost }}</div></td>
              <td>
                <span *ngIf="d.allocatedBatch"><code class="code-pill">{{ d.allocatedBatch }}</code> → <strong>{{ d.allocatedBin }}</strong></span>
                <span *ngIf="!d.allocatedBatch" style="color:#94a3b8;">Pending FEFO</span>
              </td>
              <td>{{ d.driverName || '—' }}<div style="font-size:10px;color:#64748b;">{{ d.vehicleNo }}</div></td>
              <td><span class="t-badge" [ngClass]="d.dnStatus >= 5 ? 'success' : (d.dnStatus === 1 ? 'neutral' : 'info')">{{ d.dnStatus }}/6 • {{ d.statusLabel }}</span></td>
              <td style="display:flex; gap:5px; flex-wrap:wrap;">
                <button class="t-btn t-btn-primary t-btn-sm" [disabled]="d.dnStatus >= 6" (click)="advance(d.id)">
                  {{ d.dnStatus === 1 ? 'FEFO Confirm' : (d.dnStatus === 2 ? 'Wave Pick' : (d.dnStatus === 3 ? 'Verify Pick' : (d.dnStatus === 4 ? 'Dispatch' : (d.dnStatus === 5 ? 'POD' : 'Done')))) }}
                </button>
                <button class="t-btn t-btn-outline t-btn-sm" (click)="openInvoiceModal(d)"><i class="fa-solid fa-file-invoice-dollar"></i> Invoice</button>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <!-- TAB 2: CONTAINER STUFFING & CUSTOMS -->
    <div class="panel-card" *ngIf="tab === 'stuffing'">
      <div class="panel-head"><h3><i class="fa-solid fa-boxes-packing" style="color:#6366f1;"></i> Reefer Container Stuffing, Seal &amp; Customs LEO</h3></div>
      <div class="table-wrap">
        <table class="t-table">
          <thead><tr><th>Container No</th><th>Type</th><th>Seal No</th><th>Linked DN</th><th>Shipping Bill</th><th>Set Temp</th><th>POL → POD</th><th>Customs Status</th></tr></thead>
          <tbody>
            <tr *ngFor="let c of containers">
              <td><code class="code-pill">{{ c.containerNo }}</code></td>
              <td>{{ c.type }}</td>
              <td><strong>{{ c.sealNo }}</strong></td>
              <td>{{ c.dnCode }}</td>
              <td>{{ c.shippingBill }}</td>
              <td><span class="t-badge info">{{ c.setTemp }}</span></td>
              <td>{{ c.route }}</td>
              <td><span class="t-badge" [ngClass]="c.customs === 'LEO Granted' ? 'success' : 'warning'">{{ c.customs }}</span></td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <!-- TAB 3: OUTBOUND BILTY / LR -->
    <div class="panel-card" *ngIf="tab === 'bilty'">
      <div class="panel-head"><h3><i class="fa-solid fa-file-signature" style="color:#0b63ce;"></i> Outbound Bilty / LR &amp; E-Way Bills</h3></div>
      <div class="table-wrap">
        <table class="t-table">
          <thead><tr><th>Bilty / LR No</th><th>E-Way Bill</th><th>Consignee</th><th>Transporter / Truck</th><th>Pkgs / Wt</th><th>Freight</th><th>Status</th></tr></thead>
          <tbody>
            <tr *ngFor="let b of outboundBilties">
              <td><code class="code-pill">{{ b.biltyNo }}</code></td>
              <td>{{ b.eWayBillNo }}</td>
              <td><strong>{{ b.consignee }}</strong></td>
              <td>{{ b.transporter }} • {{ b.vehicleNo }}</td>
              <td>{{ b.packages }} pkgs • {{ b.actualWeightKg }} kg</td>
              <td><strong>\${{ b.freightAmount }} ({{ b.freightBasis }})</strong></td>
              <td><span class="t-badge info">{{ b.status }}</span></td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <!-- TAB 4: DISPATCH & POD -->
    <div class="panel-card" *ngIf="tab === 'pod'">
      <div class="panel-head"><h3><i class="fa-solid fa-clipboard-check" style="color:#10b981;"></i> Dispatch Gate-Out &amp; Proof of Delivery (POD)</h3></div>
      <div class="table-wrap">
        <table class="t-table">
          <thead><tr><th>DN Code</th><th>Customer</th><th>Vehicle / Driver</th><th>Gate Out</th><th>POD Receiver</th><th>Claim / Damage</th><th>Status</th></tr></thead>
          <tbody>
            <tr *ngFor="let d of dispatchedList">
              <td><code class="code-pill">{{ d.dnCode }}</code></td>
              <td><strong>{{ d.customer }}</strong></td>
              <td>{{ d.vehicleNo }} • {{ d.driverName }}</td>
              <td>{{ d.updateTime | date:'short' }}</td>
              <td>{{ d.dnStatus === 6 ? 'Port Supervisor (Signed)' : 'In Transit' }}</td>
              <td><span class="t-badge success">Nil</span></td>
              <td><span class="t-badge" [ngClass]="d.dnStatus === 6 ? 'success' : 'info'">{{ d.statusLabel }}</span></td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <!-- Create DN Modal -->
    <div class="modal-backdrop" *ngIf="showModal">
      <div class="modal-card">
        <div class="modal-head"><h3>Create Export Delivery Notice (DN)</h3><button class="icon-btn" (click)="showModal = false"><i class="fa-solid fa-xmark"></i></button></div>
        <div class="modal-body form-grid-2">
          <div class="form-field"><label>Export Customer</label><input class="t-input" [(ngModel)]="form.customer"></div>
          <div class="form-field"><label>Goods Code</label><input class="t-input" [(ngModel)]="form.goodsCode"></div>
          <div class="form-field"><label>Product Name</label><input class="t-input" [(ngModel)]="form.goodsDesc"></div>
          <div class="form-field"><label>Ordered Qty (Boxes)</label><input class="t-input" type="number" [(ngModel)]="form.orderedQty"></div>
          <div class="form-field"><label>Driver Name</label><input class="t-input" [(ngModel)]="form.driverName"></div>
          <div class="form-field"><label>Reefer Truck No</label><input class="t-input" [(ngModel)]="form.vehicleNo"></div>
        </div>
        <div class="modal-foot">
          <button class="t-btn t-btn-outline" (click)="showModal = false">Cancel</button>
          <button class="t-btn t-btn-primary" (click)="save()">Create DN</button>
        </div>
      </div>
    </div>

    <!-- Generate Export Invoice Modal -->
    <div class="modal-backdrop" *ngIf="invDn">
      <div class="modal-card">
        <div class="modal-head"><h3>Generate Export Commercial Invoice — {{ invDn.dnCode }}</h3><button class="icon-btn" (click)="invDn = null"><i class="fa-solid fa-xmark"></i></button></div>
        <div class="modal-body form-grid-2">
          <div class="form-field"><label>Container No</label><input class="t-input" [(ngModel)]="invForm.containerNo"></div>
          <div class="form-field"><label>Security Seal No</label><input class="t-input" [(ngModel)]="invForm.sealNo"></div>
          <div class="form-field"><label>Incoterms</label><select class="t-select" [(ngModel)]="invForm.incoterms"><option>CIF</option><option>FOB</option><option>EXW</option><option>DAP</option></select></div>
          <div class="form-field"><label>Port of Discharge</label><input class="t-input" [(ngModel)]="invForm.portOfDischarge"></div>
          <div class="form-field"><label>Ocean / Reefer Freight (USD)</label><input class="t-input" type="number" [(ngModel)]="invForm.freightAmount"></div>
        </div>
        <div class="modal-foot">
          <button class="t-btn t-btn-outline" (click)="invDn = null">Cancel</button>
          <button class="t-btn t-btn-success" (click)="generateInvoice()">Generate Commercial Invoice</button>
        </div>
      </div>
    </div>
  `
})
export class WmsDnComponent implements OnInit {
  tab: 'dn' | 'stuffing' | 'bilty' | 'pod' = 'dn';
  dns: any[] = [];
  bilties: any[] = [];
  foundLocations: any[] = [];
  locSearch = '';
  banner = '';
  showModal = false;
  invDn: any = null;

  containers = [
    { containerNo: 'MSKU7748219', type: '40ft Reefer HC', sealNo: 'TRD-SEAL-88412', dnCode: 'DN2026122801', shippingBill: 'SB-9084412', setTemp: '-18.0°C', route: 'INNSA → NLRTM', customs: 'LEO Granted' },
    { containerNo: 'CMAU5521094', type: '20ft Reefer', sealNo: 'TRD-SEAL-88455', dnCode: 'DN2026122802', shippingBill: 'SB-9084488', setTemp: '1.0°C', route: 'INNSA → AEJEA', customs: 'Pending Appraisal' }
  ];

  form = { customer: 'EuroFresh Imports BV', goodsCode: 'G-APP-GALA', goodsDesc: 'Apples (Royal Gala)', orderedQty: 24, driverName: 'Rajesh Verma', vehicleNo: 'MH12AB1234' };
  invForm = { dnCode: '', containerNo: 'MSKU7748219', sealNo: 'TRD-SEAL-88412', incoterms: 'CIF', portOfDischarge: 'NLRTM (Rotterdam)', freightAmount: 650 };

  get fefoCount(): number { return this.dns.filter(d => !!d.allocatedBatch).length; }
  get pickingCount(): number { return this.dns.filter(d => d.dnStatus === 3).length; }
  get dispatchedCount(): number { return this.dns.filter(d => d.dnStatus >= 5).length; }
  get outboundBilties(): any[] { return this.bilties.filter(b => b.direction === 'Outbound'); }
  get dispatchedList(): any[] { return this.dns.filter(d => d.dnStatus >= 5); }

  constructor(private api: TridentApiService) {}
  ngOnInit(): void { this.load(); }

  load(): void {
    this.api.getDns().subscribe(res => this.dns = res);
    this.api.getBilties().subscribe(b => this.bilties = b);
    this.searchLocation();
  }
  searchLocation(): void { this.api.searchInventoryLocation(this.locSearch).subscribe(r => this.foundLocations = r); }
  quickCreateDn(f: any): void {
    this.form.goodsCode = f.goodsCode;
    this.form.goodsDesc = f.goodsDesc;
    this.form.orderedQty = Math.min(24, f.canOrderStock || 10);
    this.showModal = true;
  }
  advance(id: number): void {
    this.api.advanceDn(id).subscribe(d => {
      this.banner = `DN ${d.dnCode} advanced to ${d.dnStatus}/6 (${d.statusLabel})${d.allocatedBin ? ' • Allocated from Bin ' + d.allocatedBin : ''}`;
      this.load();
    });
  }
  save(): void { this.api.createDn(this.form).subscribe(() => { this.showModal = false; this.load(); }); }
  openInvoiceModal(d: any): void { this.invDn = d; this.invForm.dnCode = d.dnCode; }
  generateInvoice(): void {
    this.api.generateOutboundInvoice(this.invForm).subscribe(inv => {
      this.banner = `Commercial Export Invoice ${inv.invoiceNo} generated for ${inv.refDocCode} ($${inv.grandTotal}). View & print in Invoices & Barcodes menu!`;
      this.invDn = null;
    });
  }
}
