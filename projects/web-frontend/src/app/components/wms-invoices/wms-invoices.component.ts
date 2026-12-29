import { Component, OnInit } from '@angular/core';
import { TridentApiService } from '../../services/trident-api.service';

@Component({
  selector: 'app-wms-invoices',
  template: `
    <div class="page-header-row">
      <div>
        <h2 class="page-title">GST Billing, Tax Invoices &amp; Barcode Traceability</h2>
        <p class="page-subtitle">Full Indian GST &amp; Export ERP billing: CGST / SGST / IGST / CESS / TCS / RCM, HSN/SAC summary, Cold Storage &amp; Lab charges, IRN &amp; E-Way Bill</p>
      </div>
      <div style="display:flex; gap:8px; align-items:center;">
        <div class="sub-tabs">
          <button class="sub-tab" [class.active]="tab === 'gst'" (click)="tab = 'gst'">GST &amp; Export Invoices ({{ invoices.length }})</button>
          <button class="sub-tab" [class.active]="tab === 'trace'" (click)="tab = 'trace'">Barcode Traceability ({{ trail.length }})</button>
        </div>
        <button class="t-btn t-btn-amber t-btn-sm" (click)="openCreate()"><i class="fa-solid fa-plus"></i> Create Tax Invoice</button>
      </div>
    </div>

    <!-- Billing KPI Strip -->
    <div class="kpi-strip-5" *ngIf="invoices.length">
      <div class="kpi-pastel-card blue"><div class="kpi-top"><i class="fa-solid fa-file-invoice-dollar" style="color:#0b63ce;"></i><span class="kpi-value">{{ invoices.length }}</span></div><span class="kpi-label">Total Tax Invoices</span></div>
      <div class="kpi-pastel-card purple"><div class="kpi-top"><span class="kpi-value">{{ sumField('totalTaxable') | number:'1.0-0' }}</span></div><span class="kpi-label">Taxable Value (Mixed)</span></div>
      <div class="kpi-pastel-card green"><div class="kpi-top"><span class="kpi-value">{{ (sumField('totalCgst') + sumField('totalSgst')) | number:'1.0-0' }}</span></div><span class="kpi-label">CGST + SGST Total</span></div>
      <div class="kpi-pastel-card cyan"><div class="kpi-top"><span class="kpi-value">{{ sumField('totalIgst') | number:'1.0-0' }}</span></div><span class="kpi-label">IGST Total</span></div>
      <div class="kpi-pastel-card red"><div class="kpi-top"><span class="kpi-value">{{ unpaidCount }}</span></div><span class="kpi-label">Unpaid / Partial Invoices</span></div>
    </div>

    <!-- TAB 1: GST INVOICES REGISTER -->
    <div class="panel-card" *ngIf="tab === 'gst'">
      <div class="table-wrap">
        <table class="t-table">
          <thead>
            <tr>
              <th>Invoice No</th><th>Type / Tax Mode</th><th>Party &amp; GSTIN</th><th>Ref / LR / E-Way</th>
              <th>Taxable</th><th>CGST</th><th>SGST</th><th>IGST</th><th>TCS</th><th>Grand Total</th><th>Status</th><th>Action</th>
            </tr>
          </thead>
          <tbody>
            <tr *ngFor="let i of invoices">
              <td><code class="code-pill">{{ i.invoiceNo }}</code><div style="font-size:9.5px;color:#64748b;">{{ i.invoiceDate | date:'mediumDate' }}</div></td>
              <td><strong>{{ i.invoiceType }}</strong><div style="font-size:10px;color:#0b63ce;">{{ i.taxMode }} • {{ i.currency }}</div></td>
              <td><strong>{{ i.partyName }}</strong><div style="font-size:10px;color:#64748b;">{{ i.partyGstin }}</div></td>
              <td style="font-size:10.5px;">{{ i.refDocNo }}<br>{{ i.biltyLrNo }}</td>
              <td>{{ i.totalTaxable | number:'1.2-2' }}</td>
              <td>{{ i.totalCgst | number:'1.2-2' }}</td>
              <td>{{ i.totalSgst | number:'1.2-2' }}</td>
              <td>{{ i.totalIgst | number:'1.2-2' }}</td>
              <td>{{ i.tcsAmount | number:'1.2-2' }}</td>
              <td><strong>{{ i.currency }} {{ i.grandTotal | number:'1.2-2' }}</strong></td>
              <td><span class="t-badge" [ngClass]="i.paymentStatus === 'Paid' ? 'success' : (i.paymentStatus === 'Partial' ? 'warning' : 'danger')">{{ i.paymentStatus }}</span></td>
              <td style="display:flex; gap:4px;">
                <button class="t-btn t-btn-outline t-btn-sm" (click)="selectedInv = i"><i class="fa-solid fa-print"></i> View</button>
                <button class="t-btn t-btn-success t-btn-sm" *ngIf="i.paymentStatus !== 'Paid'" (click)="markPaid(i.id)">Pay</button>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <!-- TAB 2: BARCODE TRACEABILITY -->
    <div class="panel-card" *ngIf="tab === 'trace'">
      <div class="panel-head"><h3><i class="fa-solid fa-timeline" style="color:#10b981;"></i> Complete Barcode Audit Trail (Gate → Handheld → Forklift Camera → Dispatch)</h3></div>
      <div class="table-wrap">
        <table class="t-table">
          <thead><tr><th>Time</th><th>Stage</th><th>Device</th><th>Gate BC</th><th>Pallet BC</th><th>Location BC</th><th>Product</th><th>Details</th></tr></thead>
          <tbody>
            <tr *ngFor="let e of trail">
              <td>{{ e.timestamp | date:'short' }}</td>
              <td><span class="t-badge info">{{ e.stage }}</span></td>
              <td>{{ e.device }}</td>
              <td><code class="code-pill" *ngIf="e.gateBarcode">{{ e.gateBarcode }}</code></td>
              <td><code class="code-pill" *ngIf="e.palletBarcode">{{ e.palletBarcode }}</code></td>
              <td><code class="code-pill" *ngIf="e.locationBarcode">{{ e.locationBarcode }}</code></td>
              <td><strong>{{ e.productName }}</strong> ({{ e.qty }})</td>
              <td style="font-size:11px; color:#475569;">{{ e.details }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>

    <!-- CREATE TAX INVOICE MODAL -->
    <div class="modal-backdrop" *ngIf="showCreate">
      <div class="modal-card" style="max-width:960px; max-height:92vh; overflow-y:auto;">
        <div class="modal-head">
          <h3>Create GST / Export Tax Invoice</h3>
          <button class="icon-btn" (click)="showCreate = false"><i class="fa-solid fa-xmark"></i></button>
        </div>
        <div class="modal-body" style="display:flex; flex-direction:column; gap:12px;">
          <div style="display:grid; grid-template-columns:repeat(4,1fr); gap:10px;">
            <div class="form-field">
              <label>Invoice Type</label>
              <select class="t-select" [(ngModel)]="form.invoiceType" (change)="syncTaxMode()">
                <option>Intra-State Tax Invoice</option>
                <option>Inter-State Tax Invoice</option>
                <option>Export Invoice (LUT)</option>
                <option>Cold Storage Service Bill</option>
                <option>Purchase Invoice (GRN)</option>
                <option>Credit Note</option>
                <option>Debit Note</option>
              </select>
            </div>
            <div class="form-field">
              <label>Tax Mode</label>
              <select class="t-select" [(ngModel)]="form.taxMode">
                <option value="INTRA">INTRA (CGST + SGST)</option>
                <option value="INTER">INTER (IGST)</option>
                <option value="EXPORT">EXPORT (0% LUT)</option>
              </select>
            </div>
            <div class="form-field"><label>Currency</label><select class="t-select" [(ngModel)]="form.currency"><option>INR</option><option>USD</option><option>EUR</option></select></div>
            <div class="form-field"><label>Payment Terms</label><select class="t-select" [(ngModel)]="form.paymentTerms"><option>Net 30 Days</option><option>Net 15 Days</option><option>Advance</option><option>LC at Sight</option></select></div>

            <div class="form-field"><label>Buyer / Party Name</label><input class="t-input" [(ngModel)]="form.partyName"></div>
            <div class="form-field"><label>Party GSTIN</label><input class="t-input" [(ngModel)]="form.partyGstin"></div>
            <div class="form-field"><label>Place of Supply</label><input class="t-input" [(ngModel)]="form.placeOfSupply"></div>
            <div class="form-field"><label>Ref ASN / DN No</label><input class="t-input" [(ngModel)]="form.refDocNo"></div>

            <div class="form-field"><label>Bilty / LR No</label><input class="t-input" [(ngModel)]="form.biltyLrNo"></div>
            <div class="form-field"><label>E-Way Bill No</label><input class="t-input" [(ngModel)]="form.eWayBillNo"></div>
            <div class="form-field"><label>Vehicle / Container No</label><input class="t-input" [(ngModel)]="form.vehicleNo"></div>
            <div class="form-field"><label>TCS %</label><select class="t-select" [(ngModel)]="form.tcsPct"><option [ngValue]="0">0%</option><option [ngValue]="0.1">0.1% (Sec 206C(1H))</option><option [ngValue]="1">1%</option></select></div>
          </div>

          <!-- Line Items -->
          <div>
            <div style="display:flex; justify-content:space-between; align-items:center; margin-bottom:6px;">
              <strong style="font-size:12px;">Line Items (HSN / SAC, Discount, GST % &amp; Cess %)</strong>
              <button class="t-btn t-btn-outline t-btn-sm" (click)="addLine()"><i class="fa-solid fa-plus"></i> Add Line</button>
            </div>
            <table class="t-table">
              <thead><tr><th>Description</th><th>HSN/SAC</th><th>Qty</th><th>Unit</th><th>Rate</th><th>Disc %</th><th>GST %</th><th>Cess %</th><th></th></tr></thead>
              <tbody>
                <tr *ngFor="let l of form.lines; let idx = index">
                  <td><input class="t-input" [(ngModel)]="l.description"></td>
                  <td><input class="t-input" style="width:90px;" [(ngModel)]="l.hsnSac"></td>
                  <td><input class="t-input" style="width:65px;" type="number" [(ngModel)]="l.qty"></td>
                  <td><input class="t-input" style="width:65px;" [(ngModel)]="l.unit"></td>
                  <td><input class="t-input" style="width:80px;" type="number" [(ngModel)]="l.rate"></td>
                  <td><input class="t-input" style="width:60px;" type="number" [(ngModel)]="l.discountPct"></td>
                  <td>
                    <select class="t-select" style="width:68px;" [(ngModel)]="l.gstRatePct">
                      <option [ngValue]="0">0%</option><option [ngValue]="5">5%</option><option [ngValue]="12">12%</option><option [ngValue]="18">18%</option><option [ngValue]="28">28%</option>
                    </select>
                  </td>
                  <td><input class="t-input" style="width:55px;" type="number" [(ngModel)]="l.cessRatePct"></td>
                  <td><button class="t-btn t-btn-outline t-btn-sm" (click)="removeLine(idx)" *ngIf="form.lines.length > 1"><i class="fa-solid fa-trash"></i></button></td>
                </tr>
              </tbody>
            </table>
          </div>

          <!-- Extra Warehouse & Lab Charges (18% GST auto-applied if Domestic) -->
          <div style="display:grid; grid-template-columns:repeat(5,1fr); gap:10px; background:#f8fafc; padding:10px; border-radius:8px; border:1px solid #e2e8f0;">
            <div class="form-field"><label>Cold Storage Rent</label><input class="t-input" type="number" [(ngModel)]="form.coldStorageCharge"></div>
            <div class="form-field"><label>Loading / Handling</label><input class="t-input" type="number" [(ngModel)]="form.handlingCharge"></div>
            <div class="form-field"><label>QC / Lab Test Fee</label><input class="t-input" type="number" [(ngModel)]="form.labQcCharge"></div>
            <div class="form-field"><label>Reefer Freight</label><input class="t-input" type="number" [(ngModel)]="form.freightCharge"></div>
            <div class="form-field"><label>Insurance</label><input class="t-input" type="number" [(ngModel)]="form.insuranceCharge"></div>
          </div>

          <label style="font-size:11.5px; display:flex; align-items:center; gap:6px; font-weight:600;">
            <input type="checkbox" [(ngModel)]="form.reverseCharge"> Tax Payable Under Reverse Charge Mechanism (RCM)
          </label>
        </div>
        <div class="modal-foot">
          <button class="t-btn t-btn-outline" (click)="showCreate = false">Cancel</button>
          <button class="t-btn t-btn-primary" (click)="saveInvoice()"><i class="fa-solid fa-check"></i> Calculate Taxes &amp; Generate Invoice</button>
        </div>
      </div>
    </div>

    <!-- PRINTABLE INDIAN GST / EXPORT TAX INVOICE MODAL -->
    <div class="modal-backdrop" *ngIf="selectedInv">
      <div class="modal-card" style="max-width:860px; max-height:94vh; overflow-y:auto;">
        <div class="modal-head">
          <h3>{{ selectedInv.invoiceType }} — {{ selectedInv.invoiceNo }}</h3>
          <button class="icon-btn" (click)="selectedInv = null"><i class="fa-solid fa-xmark"></i></button>
        </div>
        <div class="modal-body" style="display:flex; flex-direction:column; gap:10px; font-size:11.5px;">
          <!-- Header Block -->
          <div style="display:flex; justify-content:space-between; border-bottom:2px solid #0c1e35; padding-bottom:10px;">
            <div>
              <div style="font-size:17px; font-weight:800; color:#0c1e35;">{{ selectedInv.supplierName }}</div>
              <div>GSTIN: <strong>{{ selectedInv.supplierGstin }}</strong> • PAN: <strong>{{ selectedInv.supplierPan }}</strong> • State: {{ selectedInv.supplierState }}</div>
              <div style="color:#475569;">FSSAI: {{ selectedInv.supplierFssai }} • IEC: {{ selectedInv.supplierIec }}</div>
            </div>
            <div style="text-align:right;">
              <div style="font-size:14px; font-weight:800; color:#0b63ce;">{{ selectedInv.invoiceType | uppercase }}</div>
              <div><strong>Invoice No:</strong> {{ selectedInv.invoiceNo }}</div>
              <div><strong>Date:</strong> {{ selectedInv.invoiceDate | date:'mediumDate' }} • <strong>Due:</strong> {{ selectedInv.dueDate | date:'mediumDate' }}</div>
              <div style="font-size:10px; color:#64748b;">IRN: {{ selectedInv.irnNumber }}</div>
            </div>
          </div>

          <!-- Party & Transport Details -->
          <div style="display:grid; grid-template-columns:1fr 1fr; gap:10px; background:#f8fafc; padding:10px; border-radius:8px; border:1px solid #e2e8f0;">
            <div>
              <div style="font-weight:700; color:#0c1e35; margin-bottom:2px;">BILL TO / CONSIGNEE</div>
              <div><strong>{{ selectedInv.partyName }}</strong></div>
              <div>{{ selectedInv.partyAddress }}</div>
              <div>GSTIN: <strong>{{ selectedInv.partyGstin }}</strong> • Place of Supply: {{ selectedInv.placeOfSupply }}</div>
            </div>
            <div>
              <div style="font-weight:700; color:#0c1e35; margin-bottom:2px;">LOGISTICS &amp; STATUTORY</div>
              <div>PO: {{ selectedInv.poNumber || '—' }} • Ref: {{ selectedInv.refDocNo }} • LR/Bilty: {{ selectedInv.biltyLrNo }}</div>
              <div>E-Way Bill: {{ selectedInv.eWayBillNo || '—' }} • Vehicle/Container: {{ selectedInv.vehicleNo || selectedInv.containerNo }}</div>
              <div>RCM: <strong>{{ selectedInv.reverseCharge ? 'YES' : 'NO' }}</strong> • Incoterms: {{ selectedInv.incoterms }}</div>
            </div>
          </div>

          <!-- Itemized Table -->
          <table class="t-table">
            <thead>
              <tr><th>Description</th><th>HSN/SAC</th><th>Qty</th><th>Rate</th><th>Disc%</th><th>Taxable</th><th>GST%</th><th>CGST</th><th>SGST</th><th>IGST</th><th>Total</th></tr>
            </thead>
            <tbody>
              <tr *ngFor="let l of selectedInv.lines">
                <td><strong>{{ l.description }}</strong><div style="font-size:9.5px;color:#64748b;">{{ l.batchNo }} {{ l.palletId }}</div></td>
                <td><code class="code-pill">{{ l.hsnSac }}</code></td>
                <td>{{ l.qty }} {{ l.unit }}</td>
                <td>{{ l.rate | number:'1.2-2' }}</td>
                <td>{{ l.discountPct }}%</td>
                <td>{{ l.taxableValue | number:'1.2-2' }}</td>
                <td>{{ l.gstRatePct }}%</td>
                <td>{{ l.cgstAmount | number:'1.2-2' }}</td>
                <td>{{ l.sgstAmount | number:'1.2-2' }}</td>
                <td>{{ l.igstAmount | number:'1.2-2' }}</td>
                <td><strong>{{ l.lineTotal | number:'1.2-2' }}</strong></td>
              </tr>
            </tbody>
          </table>

          <!-- Additional Charges & Grand Total Summary -->
          <div style="display:grid; grid-template-columns:1.2fr 1fr; gap:14px; border-top:1px solid #e2e8f0; padding-top:10px;">
            <div style="font-size:11px; color:#475569;">
              <div><strong>Additional Services (GST 18% Domestic):</strong></div>
              <div>Cold Storage Rent: {{ selectedInv.coldStorageCharge | number:'1.2-2' }} • Handling: {{ selectedInv.handlingCharge | number:'1.2-2' }}</div>
              <div>QC / Lab Fee: {{ selectedInv.labQcCharge | number:'1.2-2' }} • Freight: {{ selectedInv.freightCharge | number:'1.2-2' }} • Insurance: {{ selectedInv.insuranceCharge | number:'1.2-2' }}</div>
              <div style="margin-top:8px;"><strong>Bank Details:</strong> HDFC Bank • A/C: 50200088441122 • IFSC: HDFC0000123 • SWIFT: HDFCINBB</div>
              <div style="margin-top:4px; font-style:italic;">{{ selectedInv.notes }}</div>
            </div>
            <div style="text-align:right; font-size:12px; display:flex; flex-direction:column; gap:3px;">
              <div>Total Taxable Value: <strong>{{ selectedInv.totalTaxable | number:'1.2-2' }}</strong></div>
              <div>CGST: <strong>{{ selectedInv.totalCgst | number:'1.2-2' }}</strong> | SGST: <strong>{{ selectedInv.totalSgst | number:'1.2-2' }}</strong></div>
              <div>IGST: <strong>{{ selectedInv.totalIgst | number:'1.2-2' }}</strong> | CESS: <strong>{{ selectedInv.totalCess | number:'1.2-2' }}</strong></div>
              <div>TCS ({{ selectedInv.tcsPct }}%): <strong>{{ selectedInv.tcsAmount | number:'1.2-2' }}</strong> • Round Off: <strong>{{ selectedInv.RoundOff || selectedInv.roundOff | number:'1.2-2' }}</strong></div>
              <div style="font-size:16px; color:#0b63ce; border-top:2px solid #0c1e35; padding-top:6px; margin-top:4px;">
                Grand Total: <strong>{{ selectedInv.currency }} {{ selectedInv.grandTotal | number:'1.2-2' }}</strong>
              </div>
              <div style="font-size:10.5px; color:#64748b; margin-top:6px;">For {{ selectedInv.supplierName }} — Authorized Signatory</div>
            </div>
          </div>
        </div>
        <div class="modal-foot">
          <button class="t-btn t-btn-outline" (click)="selectedInv = null">Close</button>
          <button class="t-btn t-btn-primary" (click)="printInv()"><i class="fa-solid fa-print"></i> Print / Save PDF</button>
        </div>
      </div>
    </div>
  `
})
export class WmsInvoicesComponent implements OnInit {
  tab: 'gst' | 'trace' = 'gst';
  invoices: any[] = [];
  trail: any[] = [];
  selectedInv: any = null;
  showCreate = false;
  form: any = {};

  get unpaidCount(): number { return this.invoices.filter(i => i.paymentStatus !== 'Paid').length; }

  constructor(private api: TridentApiService) {}
  ngOnInit(): void { this.load(); this.resetForm(); }

  load(): void {
    this.api.getGstInvoices().subscribe(r => this.invoices = r);
    this.api.getBarcodeTrail().subscribe(t => this.trail = t);
  }
  sumField(k: string): number { return this.invoices.reduce((a, b) => a + (Number(b[k]) || 0), 0); }

  resetForm(): void {
    this.form = {
      invoiceType: 'Intra-State Tax Invoice', taxMode: 'INTRA', currency: 'INR', paymentTerms: 'Net 30 Days',
      partyName: 'Deccan Orchards Pvt. Ltd.', partyGstin: '27AAACD4421M1Z8', partyAddress: 'Nagpur Agro Zone, MH',
      placeOfSupply: '27 - Maharashtra', refDocNo: 'ASN2026122802', poNumber: 'PO-2026-412',
      biltyLrNo: 'LR-IN-2026-002', eWayBillNo: 'EWB-24100988744', vehicleNo: 'MH12AB1234',
      coldStorageCharge: 12000, handlingCharge: 4500, labQcCharge: 3200, freightCharge: 6000, insuranceCharge: 500,
      tcsPct: 0, reverseCharge: false,
      lines: [
        { description: 'Cold Storage Handling & Pre-Cooling', hsnSac: '996721', batchNo: 'BATCH-2026-082', palletId: 'TRD78418', qty: 80, unit: 'Boxes', rate: 180, discountPct: 0, gstRatePct: 18, cessRatePct: 0 }
      ]
    };
  }
  openCreate(): void { this.resetForm(); this.showCreate = true; }
  syncTaxMode(): void {
    if (this.form.invoiceType.includes('Export')) { this.form.taxMode = 'EXPORT'; this.form.currency = 'USD'; }
    else if (this.form.invoiceType.includes('Inter-State')) { this.form.taxMode = 'INTER'; this.form.currency = 'INR'; }
    else { this.form.taxMode = 'INTRA'; this.form.currency = 'INR'; }
  }
  addLine(): void {
    this.form.lines.push({ description: 'Additional Item / Service', hsnSac: '996721', batchNo: '', palletId: '', qty: 1, unit: 'Units', rate: 1000, discountPct: 0, gstRatePct: 18, cessRatePct: 0 });
  }
  removeLine(i: number): void { this.form.lines.splice(i, 1); }
  saveInvoice(): void {
    this.api.createGstInvoice(this.form).subscribe(inv => {
      this.showCreate = false;
      this.selectedInv = inv;
      this.load();
    });
  }
  markPaid(id: number): void { this.api.markGstInvoicePaid(id).subscribe(() => this.load()); }
  printInv(): void { window.print(); }
}
