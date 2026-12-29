import { Component, OnInit } from '@angular/core';
import { TridentApiService } from '../../services/trident-api.service';

@Component({
  selector: 'app-wms-masters',
  template: `
    <div class="page-header-row">
      <div>
        <h2 class="page-title">Master Data, Attributes &amp; Tariff Billing</h2>
        <p class="page-subtitle">All GreaterWMS Django modules consolidated: goods, unit/class/brand/origin/specs, suppliers, customers, drivers, staff, capital, payment &amp; company</p>
      </div>
      <div class="sub-tabs">
        <button class="sub-tab" [class.active]="tab === 'goods'" (click)="tab = 'goods'">Goods / SKUs</button>
        <button class="sub-tab" [class.active]="tab === 'attrs'" (click)="tab = 'attrs'">Attributes (Unit/Class/Brand)</button>
        <button class="sub-tab" [class.active]="tab === 'suppliers'" (click)="tab = 'suppliers'">Suppliers</button>
        <button class="sub-tab" [class.active]="tab === 'customers'" (click)="tab = 'customers'">Customers</button>
        <button class="sub-tab" [class.active]="tab === 'drivers'" (click)="tab = 'drivers'">Drivers</button>
        <button class="sub-tab" [class.active]="tab === 'staff'" (click)="tab = 'staff'">Staff</button>
        <button class="sub-tab" [class.active]="tab === 'capital'" (click)="tab = 'capital'">Capital</button>
        <button class="sub-tab" [class.active]="tab === 'tariff'" (click)="tab = 'tariff'">Freight Tariff</button>
        <button class="sub-tab" [class.active]="tab === 'company'" (click)="tab = 'company'">Company</button>
      </div>
    </div>

    <div class="panel-card" *ngIf="masters">
      <!-- GOODS -->
      <div class="table-wrap" *ngIf="tab === 'goods'">
        <table class="t-table">
          <thead><tr><th>SKU</th><th>Code</th><th>Description</th><th>Class</th><th>Temp Band</th><th>Shelf Life</th><th>Specs</th><th>Supplier</th><th>Price</th></tr></thead>
          <tbody>
            <tr *ngFor="let g of masters.goods">
              <td><code class="code-pill">{{ g.sku }}</code></td>
              <td>{{ g.goodsCode }}</td>
              <td><strong>{{ g.goodsDesc }}</strong></td>
              <td>{{ g.goodsClass }}</td>
              <td><span class="t-badge info">{{ g.storageTempBand }}</span></td>
              <td>{{ g.shelfLifeDays }} days</td>
              <td>{{ g.goodsSpecs }}</td>
              <td>{{ g.goodsSupplier }}</td>
              <td>\${{ g.goodsPrice }}</td>
            </tr>
          </tbody>
        </table>
      </div>

      <!-- GOODS ATTRIBUTES (goodsunit, goodsclass, goodsbrand, goodsorigin, goodsspecs, goodsshape) -->
      <div class="grid-3-equal" *ngIf="tab === 'attrs'">
        <div style="border:1px solid #e2e8f0; border-radius:9px; padding:12px;">
          <h4 style="margin-bottom:8px;">Units (goodsunit)</h4>
          <div style="display:flex; flex-wrap:wrap; gap:6px;">
            <span class="t-badge info" *ngFor="let u of ['Box','Bag','Crate','Pallet','Carton','Punnet','Kg','MT']">{{ u }}</span>
          </div>
        </div>
        <div style="border:1px solid #e2e8f0; border-radius:9px; padding:12px;">
          <h4 style="margin-bottom:8px;">Classes (goodsclass)</h4>
          <div style="display:flex; flex-wrap:wrap; gap:6px;">
            <span class="t-badge success" *ngFor="let c of ['Fresh Fruit','Frozen Produce','Dry Fruits & Nuts','Grains & Spices','Processed Pulp']">{{ c }}</span>
          </div>
        </div>
        <div style="border:1px solid #e2e8f0; border-radius:9px; padding:12px;">
          <h4 style="margin-bottom:8px;">Brands &amp; Origins</h4>
          <div style="display:flex; flex-wrap:wrap; gap:6px;">
            <span class="t-badge purple" *ngFor="let b of ['Trident Fruits','ColdTrace','Nashik MH','Nagpur MH','Sangli MH','Ratnagiri MH','Kashmir','Punjab']">{{ b }}</span>
          </div>
        </div>
      </div>

      <!-- SUPPLIERS -->
      <div class="table-wrap" *ngIf="tab === 'suppliers'">
        <table class="t-table">
          <thead><tr><th>Supplier Name</th><th>City</th><th>Manager</th><th>Contact</th><th>Certification</th><th>Level</th></tr></thead>
          <tbody>
            <tr *ngFor="let s of masters.suppliers">
              <td><strong>{{ s.supplierName }}</strong></td><td>{{ s.city }}</td><td>{{ s.manager }}</td><td>{{ s.contact }}</td>
              <td><span class="t-badge success">{{ s.certification }}</span></td><td>Tier {{ s.level }}</td>
            </tr>
          </tbody>
        </table>
      </div>

      <!-- CUSTOMERS -->
      <div class="table-wrap" *ngIf="tab === 'customers'">
        <table class="t-table">
          <thead><tr><th>Customer Name</th><th>City</th><th>Market</th><th>Manager</th><th>Contact</th><th>Tier</th></tr></thead>
          <tbody>
            <tr *ngFor="let c of masters.customers">
              <td><strong>{{ c.customerName }}</strong></td><td>{{ c.city }}</td>
              <td><span class="t-badge purple">{{ c.marketType }}</span></td>
              <td>{{ c.manager }}</td><td>{{ c.contact }}</td><td>Tier {{ c.level }}</td>
            </tr>
          </tbody>
        </table>
      </div>

      <!-- DRIVERS -->
      <div class="table-wrap" *ngIf="tab === 'drivers'">
        <table class="t-table">
          <thead><tr><th>Driver Name</th><th>License Plate</th><th>Vehicle Type</th><th>Contact</th><th>Status</th></tr></thead>
          <tbody>
            <tr *ngFor="let d of masters.drivers">
              <td><strong>{{ d.driverName }}</strong></td><td><code class="code-pill">{{ d.licensePlate }}</code></td><td>{{ d.vehicleType }}</td><td>{{ d.contact }}</td>
              <td><span class="t-badge" [ngClass]="d.status === 'Available' ? 'success' : 'info'">{{ d.status }}</span></td>
            </tr>
          </tbody>
        </table>
      </div>

      <!-- STAFF -->
      <div class="table-wrap" *ngIf="tab === 'staff'">
        <table class="t-table">
          <thead><tr><th>Name</th><th>Role / Type</th><th>Shift</th><th>Check Code</th><th>Status</th></tr></thead>
          <tbody>
            <tr *ngFor="let s of masters.staff">
              <td><strong>{{ s.staffName }}</strong></td><td>{{ s.staffType }}</td><td>{{ s.shift }}</td><td><code class="code-pill">{{ s.checkCode }}</code></td>
              <td><span class="t-badge success">{{ s.isActive ? 'Active' : 'Inactive' }}</span></td>
            </tr>
          </tbody>
        </table>
      </div>

      <!-- CAPITAL -->
      <div class="table-wrap" *ngIf="tab === 'capital'">
        <table class="t-table">
          <thead><tr><th>Asset Name</th><th>Category</th><th>Quantity</th><th>Valuation</th></tr></thead>
          <tbody>
            <tr *ngFor="let c of masters.capitals">
              <td><strong>{{ c.capitalName }}</strong></td><td><span class="t-badge info">{{ c.category }}</span></td><td>{{ c.capitalQty | number }}</td><td>\${{ c.capitalCost | number }}</td>
            </tr>
          </tbody>
        </table>
      </div>

      <!-- FREIGHT TARIFF (payment) -->
      <div class="table-wrap" *ngIf="tab === 'tariff'">
        <table class="t-table">
          <thead><tr><th>Route (From → To)</th><th>Transporter</th><th>Weight Fee (/kg)</th><th>Volume Fee (/cbm)</th><th>Cold-Chain Surcharge</th><th>Min Charge</th></tr></thead>
          <tbody>
            <tr *ngFor="let t of tariffs">
              <td><strong>{{ t.route }}</strong></td><td>{{ t.transporter }}</td><td>\${{ t.wtFee }}</td><td>\${{ t.volFee }}</td><td>\${{ t.coldFee }}</td><td><strong>\${{ t.minPay }}</strong></td>
            </tr>
          </tbody>
        </table>
      </div>

      <!-- COMPANY PROFILE -->
      <div *ngIf="tab === 'company'" style="display:grid; grid-template-columns:1fr 1fr; gap:14px; font-size:12.5px;">
        <div style="background:#f8fafc; border:1px solid #e2e8f0; border-radius:10px; padding:14px;">
          <h4 style="margin-bottom:8px; color:#0c1e35;">Trident Fruits / Trident One CFS</h4>
          <div><strong>Facility:</strong> Nashik Packhouse, Cold Store &amp; JNPA Export CFS</div>
          <div><strong>Capacity:</strong> 1,300 Pallets across 4 Temperature Zones (-18°C to 16°C)</div>
          <div><strong>Certifications:</strong> GlobalGAP, BRCGS, HACCP, ISO 22000, APEDA</div>
        </div>
        <div style="background:#f8fafc; border:1px solid #e2e8f0; border-radius:10px; padding:14px;">
          <h4 style="margin-bottom:8px; color:#0c1e35;">Technology Partner</h4>
          <div><strong>Platform:</strong> Trident One v2.0 (Angular 16 + .NET 8 + PostgreSQL)</div>
          <div><strong>Partner:</strong> Prosper Infotech — AI-Powered Logistics Solutions</div>
          <div><strong>Integrations:</strong> Android RFID/BC Handheld, Vision AI Forklift, IoT Sensors</div>
        </div>
      </div>
    </div>
  `
})
export class WmsMastersComponent implements OnInit {
  tab: 'goods' | 'attrs' | 'suppliers' | 'customers' | 'drivers' | 'staff' | 'capital' | 'tariff' | 'company' = 'goods';
  masters: any = null;
  tariffs = [
    { route: 'Nashik → JNPA Port Terminal', transporter: 'Bharat Cold Carriers', wtFee: 0.12, volFee: 18, coldFee: 35, minPay: 120 },
    { route: 'Nagpur → Nashik Cold Store', transporter: 'Prosper Agro Fleet', wtFee: 0.15, volFee: 22, coldFee: 40, minPay: 180 },
    { route: 'JNPA Port → Rotterdam (Sea Reefer)', transporter: 'Maersk Reefer Line', wtFee: 0.55, volFee: 68, coldFee: 120, minPay: 650 }
  ];

  constructor(private api: TridentApiService) {}
  ngOnInit(): void { this.api.getMasters().subscribe(res => this.masters = res); }
}
