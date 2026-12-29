import { Component } from '@angular/core';

@Component({
  selector: 'app-invoices',
  template: `
    <div class="page-header">
      <div>
        <h1>Customer Tax Invoices & Bilty / Challan Generation</h1>
        <p class="page-subtitle">Automated intra-state CGST/SGST & inter-state IGST tax invoices with one-click Lorry Receipt (Bilty) generation</p>
      </div>
      <button class="btn" (click)="showCreateInvoiceModal = true">
        <span class="material-icons">receipt</span> + Create Tax Invoice
      </button>
    </div>

    <!-- Data Table -->
    <table class="data-table">
      <thead>
        <tr>
          <th>Tax Invoice No</th>
          <th>Customer (GSTIN)</th>
          <th>Base Freight</th>
          <th>GST Tax Breakdown</th>
          <th>Total Invoice Amount</th>
          <th>Bilty Status</th>
          <th>Actions</th>
        </tr>
      </thead>
      <tbody>
        <tr *ngFor="let inv of invoices">
          <td><strong>{{ inv.invoiceNumber }}</strong></td>
          <td>{{ inv.customerName }} ({{ inv.gstin }})</td>
          <td>₹ {{ inv.baseFreight | number }}</td>
          <td>{{ inv.taxBreakdown }}</td>
          <td><strong style="color: var(--primary);">₹ {{ inv.totalAmount | number }}</strong></td>
          <td>
            <span *ngIf="inv.lrNumber" style="color: var(--success); font-weight: 700;">
              LR Generated ({{ inv.lrNumber }})
            </span>
            <span *ngIf="!inv.lrNumber" style="color: var(--warning); font-weight: 700;">
              Bilty Pending
            </span>
          </td>
          <td>
            <button class="btn" style="padding: 6px 12px; font-size: 11px; background: #8B5CF6;" (click)="generateBiltyForInvoice(inv)">
              <span class="material-icons" style="font-size: 14px;">description</span> Generate Bilty / Challan
            </button>
          </td>
        </tr>
      </tbody>
    </table>

    <!-- Bilty / Challan Generation Modal -->
    <div *ngIf="showBiltyGenModal && selectedInvoice" style="position: fixed; inset: 0; background: rgba(0,0,0,0.85); display: flex; align-items: center; justify-content: center; z-index: 1000; padding: 20px;">
      <div style="background: var(--surface-card); border: 1px solid var(--border); color: #FFF; padding: 24px; border-radius: 12px; max-width: 650px; width: 100%;">
        <div style="display: flex; justify-content: space-between; align-items: center; margin-bottom: 20px; border-bottom: 1px solid var(--border); padding-bottom: 12px;">
          <h2 style="font-size: 18px; font-weight: 800;">Generate Legal Bilty / Challan for Invoice {{ selectedInvoice.invoiceNumber }}</h2>
          <button (click)="showBiltyGenModal = false" style="background: none; border: none; color: #FFF; font-size: 20px; cursor: pointer;">✕</button>
        </div>

        <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 14px; font-size: 13px;">
          <div>
            <label style="color: var(--text-muted); display: block; margin-bottom: 4px;">Lorry Receipt (LR) Number:</label>
            <input type="text" [(ngModel)]="biltyForm.lrNumber" style="width: 100%; padding: 8px; background: var(--background); border: 1px solid var(--border); color: #FFF; border-radius: 6px;" />
          </div>
          <div>
            <label style="color: var(--text-muted); display: block; margin-bottom: 4px;">Vehicle Registration No:</label>
            <input type="text" [(ngModel)]="biltyForm.vehicleNo" style="width: 100%; padding: 8px; background: var(--background); border: 1px solid var(--border); color: #FFF; border-radius: 6px;" />
          </div>
          <div>
            <label style="color: var(--text-muted); display: block; margin-bottom: 4px;">Driver Name & DL:</label>
            <input type="text" [(ngModel)]="biltyForm.driverInfo" style="width: 100%; padding: 8px; background: var(--background); border: 1px solid var(--border); color: #FFF; border-radius: 6px;" />
          </div>
          <div>
            <label style="color: var(--text-muted); display: block; margin-bottom: 4px;">E-Way Bill Number:</label>
            <input type="text" [(ngModel)]="biltyForm.ewayBillNo" style="width: 100%; padding: 8px; background: var(--background); border: 1px solid var(--border); color: #FFF; border-radius: 6px;" />
          </div>
          <div>
            <label style="color: var(--text-muted); display: block; margin-bottom: 4px;">From Branch / Hub:</label>
            <input type="text" [(ngModel)]="biltyForm.fromBranch" style="width: 100%; padding: 8px; background: var(--background); border: 1px solid var(--border); color: #FFF; border-radius: 6px;" />
          </div>
          <div>
            <label style="color: var(--text-muted); display: block; margin-bottom: 4px;">To Branch / Hub:</label>
            <input type="text" [(ngModel)]="biltyForm.toBranch" style="width: 100%; padding: 8px; background: var(--background); border: 1px solid var(--border); color: #FFF; border-radius: 6px;" />
          </div>
          <div>
            <label style="color: var(--text-muted); display: block; margin-bottom: 4px;">Freight Terms:</label>
            <select [(ngModel)]="biltyForm.paymentTerms" style="width: 100%; padding: 8px; background: var(--background); border: 1px solid var(--border); color: #FFF; border-radius: 6px;">
              <option value="To Pay (5% GST RCM)">To Pay (5% GST RCM)</option>
              <option value="Paid">Paid</option>
              <option value="Billed">Billed</option>
            </select>
          </div>
          <div>
            <label style="color: var(--text-muted); display: block; margin-bottom: 4px;">Total Packages:</label>
            <input type="number" [(ngModel)]="biltyForm.totalPackages" style="width: 100%; padding: 8px; background: var(--background); border: 1px solid var(--border); color: #FFF; border-radius: 6px;" />
          </div>
        </div>

        <div style="margin-top: 20px; display: flex; gap: 10px; justify-content: flex-end;">
          <button (click)="showBiltyGenModal = false" class="btn" style="background: #374151;">Cancel</button>
          <button (click)="confirmBiltyGeneration()" class="btn">Confirm & Issue Legal Bilty</button>
        </div>
      </div>
    </div>
  `
})
export class InvoicesComponent {
  showCreateInvoiceModal = false;
  showBiltyGenModal = false;
  selectedInvoice: any = null;

  invoices = [
    { invoiceNumber: 'INV-2026-BLR-001', customerName: 'ABC Pharma & FMCG India Pvt Ltd', gstin: '29ABCDE1234F1Z5', baseFreight: 35000, taxBreakdown: 'IGST 18% (₹ 6,300)', totalAmount: 41300, lrNumber: 'LR-BLR-2026-9041' },
    { invoiceNumber: 'INV-2026-PUN-002', customerName: 'Tata Motors Component Supply', gstin: '27TATA1234F1Z1', baseFreight: 60000, taxBreakdown: 'CGST 9% (₹ 5,400) + SGST 9% (₹ 5,400)', totalAmount: 70800, lrNumber: '' }
  ];

  biltyForm = {
    lrNumber: '',
    vehicleNo: '',
    driverInfo: '',
    ewayBillNo: '',
    fromBranch: 'Bengaluru Peenya Hub',
    toBranch: 'Chennai Guindy Warehouse',
    paymentTerms: 'To Pay (5% GST RCM)',
    totalPackages: 240
  };

  generateBiltyForInvoice(inv: any): void {
    this.selectedInvoice = inv;
    this.biltyForm.lrNumber = 'LR-' + inv.invoiceNumber.split('-')[2] + '-2026-' + Math.floor(1000 + Math.random() * 9000);
    this.biltyForm.vehicleNo = 'KA-01-EQ-' + Math.floor(1000 + Math.random() * 9000);
    this.biltyForm.driverInfo = 'Ramesh Kumar (DL-KA-2019-88123)';
    this.biltyForm.ewayBillNo = '2901-' + Math.floor(1000 + Math.random() * 9000) + '-9012';
    this.showBiltyGenModal = true;
  }

  confirmBiltyGeneration(): void {
    if (this.selectedInvoice) {
      this.selectedInvoice.lrNumber = this.biltyForm.lrNumber;
      alert(`Legal Lorry Receipt (Bilty) ${this.biltyForm.lrNumber} generated successfully for Invoice ${this.selectedInvoice.invoiceNumber}!`);
    }
    this.showBiltyGenModal = false;
  }
}
