import { Component, OnInit } from '@angular/core';
import { Router } from '@angular/router';

export interface DeliveryChallan {
  id: string;
  challanNumber: string; // e.g. DC-BLR-2026-9041
  challanDate: string;
  lrNumber: string; // e.g. LR-BLR-2026-9041
  ewayBillNo: string;
  vehicleNumber: string;
  transporterName: string;
  driverName: string;
  driverPhone: string;
  driverDl: string;
  consignorName: string;
  consignorGstin: string;
  originAddress: string;
  consigneeName: string;
  consigneeGstin: string;
  destinationAddress: string;
  items: {
    itemCode: string;
    description: string;
    hsnCode: string;
    quantity: number;
    unit: string;
    grossWeightKg: number;
    ratePerUnit: number;
    taxableValue: number;
  }[];
  totalQuantity: number;
  totalWeightKg: number;
  totalValue: number;
  challanType: 'SUPPLY_ON_APPROVAL' | 'JOB_WORK' | 'TRANSFER_TO_BRANCH' | 'SALE_TRANSPORT';
  status: 'ISSUED' | 'DISPATCHED' | 'DELIVERED_ACKNOWLEDGED';
}

@Component({
  selector: 'app-challans',
  template: `
    <div class="page-header">
      <div>
        <div style="display: flex; align-items: center; gap: 8px;">
          <span class="badge" style="background: #EEF2FF; color: var(--primary); font-size: 11px;">GST RULE 55 COMPLIANT</span>
          <span class="badge" style="background: #DCFCE7; color: #15803D; font-size: 11px;">LEGAL DISPATCH PASS</span>
        </div>
        <h1 style="margin-top: 6px;">Delivery Challans & Material Dispatch Notes</h1>
        <p class="page-subtitle">Generate official GST Rule 55 Delivery Challans, itemized material dispatch manifests, gate passes & printable documents</p>
      </div>
      <div style="display: flex; gap: 10px;">
        <button class="btn" style="background: #059669;" (click)="openCreateModal()">
          <span class="material-icons">post_add</span> + Generate Delivery Challan
        </button>
      </div>
    </div>

    <!-- Quick Analytics Stats Row -->
    <div class="card-grid" style="grid-template-columns: repeat(4, 1fr); margin-bottom: 24px;">
      <div class="card" style="border-left: 4px solid var(--primary); padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Total Challans Issued</div>
        <div style="font-size: 26px; font-weight: 900; color: var(--text-primary); margin-top: 4px;">{{ challans.length }} Challans</div>
        <div style="font-size: 11px; color: #059669; font-weight: 700;">100% GST Rule 55 Verified</div>
      </div>

      <div class="card" style="border-left: 4px solid #0891B2; padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Total Dispatched Weight</div>
        <div style="font-size: 26px; font-weight: 900; color: #0891B2; margin-top: 4px;">{{ getTotalWeight() / 1000 | number:'1.1-1' }} MT</div>
        <div style="font-size: 11px; color: var(--text-muted); margin-top: 4px;">{{ getTotalWeight() | number }} Kg Cargo</div>
      </div>

      <div class="card" style="border-left: 4px solid #D97706; padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Total Manifest Value</div>
        <div style="font-size: 26px; font-weight: 900; color: #D97706; margin-top: 4px;">₹ {{ getTotalValue() | number:'1.0-0' }}</div>
        <div style="font-size: 11px; color: #D97706; font-weight: 700;">Insured Material Value</div>
      </div>

      <div class="card" style="border-left: 4px solid #059669; padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Delivered & Acknowledged</div>
        <div style="font-size: 26px; font-weight: 900; color: #059669; margin-top: 4px;">{{ getDeliveredCount() }} Challans</div>
        <div style="font-size: 11px; color: #059669; font-weight: 700;">Gate Exit Cleared</div>
      </div>
    </div>

    <!-- Challans Data Table -->
    <div class="card" style="padding: 0; overflow: hidden;">
      <div style="padding: 16px 24px; border-bottom: 1px solid var(--border-light); background: #FAF5FF; display: flex; justify-content: space-between; align-items: center;">
        <h3 style="font-size: 16px; font-weight: 800; color: var(--text-primary); margin: 0; display: flex; align-items: center; gap: 8px;">
          <span class="material-icons" style="color: var(--primary);">receipt</span>
          Official Delivery Challan & Dispatch Note Registry
        </h3>
        <span style="font-size: 13px; color: var(--text-secondary);">Showing <strong>{{ challans.length }}</strong> issued challans</span>
      </div>

      <table class="data-table" style="margin-top: 0;">
        <thead>
          <tr>
            <th>Challan No & Date</th>
            <th>LR / Bilty Number</th>
            <th>Consignor → Consignee</th>
            <th>Vehicle & Carrier</th>
            <th>Itemized Packages & Weight</th>
            <th>Total Value (₹)</th>
            <th>Status</th>
            <th>Actions</th>
          </tr>
        </thead>
        <tbody>
          <tr *ngFor="let c of challans">
            <td>
              <strong style="color: var(--primary); font-size: 14px;">{{ c.challanNumber }}</strong>
              <div style="font-size: 11px; color: var(--text-muted); margin-top: 2px;">{{ c.challanDate }}</div>
              <span class="badge" style="background: #EEF2FF; color: var(--primary); font-size: 9px; margin-top: 4px;">{{ c.challanType }}</span>
            </td>
            <td>
              <strong style="font-size: 13px;">{{ c.lrNumber }}</strong>
              <div style="font-size: 10px; color: #059669; font-weight: 700; margin-top: 2px;">EWB: {{ c.ewayBillNo }}</div>
            </td>
            <td>
              <strong style="display: block; font-size: 13px; color: var(--text-primary);">{{ c.consignorName }}</strong>
              <span style="font-size: 11px; color: var(--text-secondary);">↳ {{ c.consigneeName }}</span>
              <div style="font-size: 10px; color: var(--text-muted); margin-top: 2px;">{{ c.destinationAddress }}</div>
            </td>
            <td>
              <strong style="color: var(--text-primary);">{{ c.vehicleNumber }}</strong>
              <div style="font-size: 11px; color: var(--text-secondary);">{{ c.driverName }}</div>
              <div style="font-size: 10px; color: var(--text-muted);">{{ c.transporterName }}</div>
            </td>
            <td>
              <strong>{{ c.totalWeightKg | number }} Kg Total</strong>
              <div style="font-size: 11px; color: var(--text-secondary);">{{ c.totalQuantity }} Units / Packages</div>
            </td>
            <td>
              <strong style="color: #D97706; font-size: 14px;">₹ {{ c.totalValue | number:'1.2-2' }}</strong>
              <div style="font-size: 10px; color: var(--text-muted);">GST Included</div>
            </td>
            <td>
              <span [style.background]="c.status === 'DELIVERED_ACKNOWLEDGED' ? '#DCFCE7' : '#E0E7FF'" [style.color]="c.status === 'DELIVERED_ACKNOWLEDGED' ? '#15803D' : '#3730A3'" class="badge">
                {{ c.status }}
              </span>
            </td>
            <td>
              <button class="btn" style="padding: 6px 12px; font-size: 12px; background: #4F46E5;" (click)="openPrintModal(c)">
                <span class="material-icons" style="font-size: 16px;">print</span> Print Challan
              </button>
            </td>
          </tr>
        </tbody>
      </table>
    </div>

    <!-- CREATE DELIVERY CHALLAN MODAL (Corporate White UI) -->
    <div *ngIf="showCreateModal" class="modal-overlay">
      <div class="modal-card" style="max-width: 860px;">
        <div class="modal-header">
          <div style="display: flex; align-items: center; gap: 10px;">
            <div style="background: var(--primary-light); color: var(--primary); width: 38px; height: 38px; border-radius: 10px; display: flex; align-items: center; justify-content: center;">
              <span class="material-icons">post_add</span>
            </div>
            <div>
              <h2 style="font-size: 18px; font-weight: 800; color: var(--text-primary); margin: 0;">Generate Delivery Challan (GST Rule 55)</h2>
              <p style="font-size: 12px; color: var(--text-secondary); margin: 0;">Material dispatch note with statutory serial number & itemized manifest</p>
            </div>
          </div>
          <button class="close-btn" (click)="showCreateModal = false"><span class="material-icons">close</span></button>
        </div>

        <div class="modal-body" style="max-height: 70vh; overflow-y: auto; padding: 24px;">
          <!-- Section 1: Challan & Transport Details -->
          <div class="form-section-title">1. Challan Identification & Reason for Transportation</div>
          <div style="display: grid; grid-template-columns: repeat(3, 1fr); gap: 14px; margin-bottom: 18px;">
            <div>
              <label class="form-label">Delivery Challan No *</label>
              <input type="text" [(ngModel)]="newChallan.challanNumber" class="form-control" />
            </div>
            <div>
              <label class="form-label">Linked LR / Bilty No *</label>
              <input type="text" [(ngModel)]="newChallan.lrNumber" class="form-control" />
            </div>
            <div>
              <label class="form-label">Challan Type (GST Rule 55)</label>
              <select [(ngModel)]="newChallan.challanType" class="form-control">
                <option value="SALE_TRANSPORT">Supply on Sale / Transport</option>
                <option value="JOB_WORK">Job Work Processing</option>
                <option value="TRANSFER_TO_BRANCH">Branch Transfer / Stock Relocation</option>
                <option value="SUPPLY_ON_APPROVAL">Supply on Approval / Exhibition</option>
              </select>
            </div>
          </div>

          <!-- Section 2: Consignor & Consignee -->
          <div class="form-section-title">2. Consignor (Supplier) & Consignee (Recipient)</div>
          <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 16px; margin-bottom: 18px;">
            <div style="background: #F8FAFC; border: 1px solid var(--border-light); border-radius: 10px; padding: 14px;">
              <strong style="display: block; font-size: 12px; color: var(--primary); text-transform: uppercase; margin-bottom: 8px;">Consignor (From)</strong>
              <div style="margin-bottom: 10px;">
                <label class="form-label">Consignor Business Name *</label>
                <input type="text" [(ngModel)]="newChallan.consignorName" class="form-control" />
              </div>
              <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 10px;">
                <div>
                  <label class="form-label">GSTIN *</label>
                  <input type="text" [(ngModel)]="newChallan.consignorGstin" class="form-control" />
                </div>
                <div>
                  <label class="form-label">Dispatch Facility *</label>
                  <input type="text" [(ngModel)]="newChallan.originAddress" class="form-control" />
                </div>
              </div>
            </div>

            <div style="background: #F8FAFC; border: 1px solid var(--border-light); border-radius: 10px; padding: 14px;">
              <strong style="display: block; font-size: 12px; color: #0891B2; text-transform: uppercase; margin-bottom: 8px;">Consignee (To)</strong>
              <div style="margin-bottom: 10px;">
                <label class="form-label">Consignee Business Name *</label>
                <input type="text" [(ngModel)]="newChallan.consigneeName" class="form-control" />
              </div>
              <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 10px;">
                <div>
                  <label class="form-label">GSTIN *</label>
                  <input type="text" [(ngModel)]="newChallan.consigneeGstin" class="form-control" />
                </div>
                <div>
                  <label class="form-label">Delivery Destination *</label>
                  <input type="text" [(ngModel)]="newChallan.destinationAddress" class="form-control" />
                </div>
              </div>
            </div>
          </div>

          <!-- Section 3: Vehicle & Driver -->
          <div class="form-section-title">3. Vehicle & Carrier Details</div>
          <div style="display: grid; grid-template-columns: repeat(4, 1fr); gap: 14px; margin-bottom: 18px;">
            <div>
              <label class="form-label">Vehicle Registration No *</label>
              <input type="text" [(ngModel)]="newChallan.vehicleNumber" class="form-control" />
            </div>
            <div>
              <label class="form-label">Transporter Agency (GTA)</label>
              <input type="text" [(ngModel)]="newChallan.transporterName" class="form-control" />
            </div>
            <div>
              <label class="form-label">Driver Name *</label>
              <input type="text" [(ngModel)]="newChallan.driverName" class="form-control" />
            </div>
            <div>
              <label class="form-label">Driver DL No *</label>
              <input type="text" [(ngModel)]="newChallan.driverDl" class="form-control" />
            </div>
          </div>

          <!-- Section 4: Itemized Cargo -->
          <div class="form-section-title">4. Itemized Goods Manifest & Value</div>
          <div style="background: #EEF2FF; border-radius: 10px; padding: 14px; margin-bottom: 10px;">
            <div style="display: grid; grid-template-columns: 2fr 1fr 1fr 1fr 1fr; gap: 10px;">
              <div>
                <label class="form-label">Item Description</label>
                <input type="text" [(ngModel)]="newItem.description" class="form-control" placeholder="e.g. Industrial Automation Units" />
              </div>
              <div>
                <label class="form-label">HSN Code</label>
                <input type="text" [(ngModel)]="newItem.hsnCode" class="form-control" placeholder="8537.10" />
              </div>
              <div>
                <label class="form-label">Quantity</label>
                <input type="number" [(ngModel)]="newItem.quantity" (ngModelChange)="calcItemTotal()" class="form-control" />
              </div>
              <div>
                <label class="form-label">Weight (Kg)</label>
                <input type="number" [(ngModel)]="newItem.grossWeightKg" class="form-control" />
              </div>
              <div>
                <label class="form-label">Rate / Value (₹)</label>
                <input type="number" [(ngModel)]="newItem.taxableValue" class="form-control" />
              </div>
            </div>
          </div>
        </div>

        <div class="modal-footer">
          <button class="btn" style="background: #F1F5F9; color: #475569;" (click)="showCreateModal = false">Cancel</button>
          <button class="btn" style="background: #059669;" (click)="saveChallan()">
            <span class="material-icons">check_circle</span> Save & Issue Delivery Challan
          </button>
        </div>
      </div>
    </div>

    <!-- PRINT OFFICIAL DELIVERY CHALLAN MODAL -->
    <div *ngIf="showPrintModal && printChallan" class="modal-overlay">
      <div class="modal-card" style="max-width: 900px; max-height: 90vh; overflow-y: auto;">
        <div class="modal-header">
          <div style="display: flex; align-items: center; gap: 10px;">
            <span class="material-icons" style="color: var(--primary); font-size: 28px;">receipt_long</span>
            <div>
              <h2 style="font-size: 18px; font-weight: 800; margin: 0;">Official Delivery Challan & Dispatch Note</h2>
              <p style="font-size: 12px; color: var(--text-secondary); margin: 0;">Challan No: <strong>{{ printChallan.challanNumber }}</strong> | Rule 55 GST Compliant</p>
            </div>
          </div>
          <div style="display: flex; gap: 8px;">
            <button class="btn" style="padding: 6px 14px; font-size: 12px; background: var(--primary);" onclick="window.print()">
              <span class="material-icons" style="font-size: 16px;">print</span> Print Document
            </button>
            <button class="close-btn" (click)="showPrintModal = false"><span class="material-icons">close</span></button>
          </div>
        </div>

        <div class="modal-body" style="padding: 24px;">
          <!-- Printable Sheet Container -->
          <div style="border: 2px solid #0F172A; padding: 24px; background: white; border-radius: 8px;">
            <!-- Document Title -->
            <div style="text-align: center; border-bottom: 2px solid #0F172A; padding-bottom: 12px; margin-bottom: 16px;">
              <h1 style="font-size: 20px; font-weight: 900; text-transform: uppercase; margin: 0; color: #0F172A;">DELIVERY CHALLAN & DISPATCH PASS</h1>
              <div style="font-size: 12px; font-weight: 700; color: #475569; margin-top: 2px;">(Issued under Rule 55 of Central Goods and Services Tax Rules, 2017)</div>
            </div>

            <!-- Top Header Meta Grid -->
            <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 16px; margin-bottom: 16px; font-size: 12px; border-bottom: 1px solid #CBD5E1; padding-bottom: 12px;">
              <div>
                <div>Challan No: <strong style="font-size: 14px; color: #0F172A;">{{ printChallan.challanNumber }}</strong></div>
                <div>Challan Date: <strong>{{ printChallan.challanDate }}</strong></div>
                <div>Purpose: <strong>{{ printChallan.challanType }}</strong></div>
              </div>
              <div style="text-align: right;">
                <div>Lorry Receipt (LR) No: <strong style="font-size: 14px; color: #0F172A;">{{ printChallan.lrNumber }}</strong></div>
                <div>E-Way Bill Number: <strong>{{ printChallan.ewayBillNo }}</strong></div>
                <div>Vehicle Registration: <strong>{{ printChallan.vehicleNumber }}</strong></div>
              </div>
            </div>

            <!-- Consignor & Consignee Box -->
            <div style="display: grid; grid-template-columns: 1fr 1fr; border: 1px solid #CBD5E1; margin-bottom: 16px; font-size: 12px;">
              <div style="padding: 12px; border-right: 1px solid #CBD5E1;">
                <div style="font-size: 10px; font-weight: 800; color: #64748B; text-transform: uppercase;">Consignor (Supplier / Dispatch From)</div>
                <strong style="font-size: 14px; display: block; margin-top: 2px; color: #0F172A;">{{ printChallan.consignorName }}</strong>
                <div style="color: #334155; margin-top: 2px;">{{ printChallan.originAddress }}</div>
                <div style="font-weight: 700; margin-top: 4px;">GSTIN: {{ printChallan.consignorGstin }}</div>
              </div>
              <div style="padding: 12px;">
                <div style="font-size: 10px; font-weight: 800; color: #64748B; text-transform: uppercase;">Consignee (Recipient / Ship To)</div>
                <strong style="font-size: 14px; display: block; margin-top: 2px; color: #0F172A;">{{ printChallan.consigneeName }}</strong>
                <div style="color: #334155; margin-top: 2px;">{{ printChallan.destinationAddress }}</div>
                <div style="font-weight: 700; margin-top: 4px;">GSTIN: {{ printChallan.consigneeGstin }}</div>
              </div>
            </div>

            <!-- Itemized Table -->
            <table style="width: 100%; border-collapse: collapse; border: 1px solid #CBD5E1; font-size: 12px; margin-bottom: 16px;">
              <thead>
                <tr style="background: #F1F5F9; text-align: left;">
                  <th style="padding: 8px 12px; border: 1px solid #CBD5E1;">Item Description</th>
                  <th style="padding: 8px 12px; border: 1px solid #CBD5E1;">HSN Code</th>
                  <th style="padding: 8px 12px; border: 1px solid #CBD5E1;">Quantity</th>
                  <th style="padding: 8px 12px; border: 1px solid #CBD5E1;">Gross Weight</th>
                  <th style="padding: 8px 12px; border: 1px solid #CBD5E1; text-align: right;">Taxable Value (₹)</th>
                </tr>
              </thead>
              <tbody>
                <tr *ngFor="let item of printChallan.items">
                  <td style="padding: 8px 12px; border: 1px solid #CBD5E1;"><strong>{{ item.description }}</strong></td>
                  <td style="padding: 8px 12px; border: 1px solid #CBD5E1;">{{ item.hsnCode }}</td>
                  <td style="padding: 8px 12px; border: 1px solid #CBD5E1;">{{ item.quantity }} {{ item.unit }}</td>
                  <td style="padding: 8px 12px; border: 1px solid #CBD5E1;">{{ item.grossWeightKg | number }} Kg</td>
                  <td style="padding: 8px 12px; border: 1px solid #CBD5E1; text-align: right; font-weight: 700;">₹ {{ item.taxableValue | number:'1.2-2' }}</td>
                </tr>
                <tr style="background: #F8FAFC; font-weight: 800;">
                  <td colspan="2" style="padding: 8px 12px; border: 1px solid #CBD5E1; text-align: right;">TOTAL MANIFEST:</td>
                  <td style="padding: 8px 12px; border: 1px solid #CBD5E1;">{{ printChallan.totalQuantity }} Units</td>
                  <td style="padding: 8px 12px; border: 1px solid #CBD5E1;">{{ printChallan.totalWeightKg | number }} Kg</td>
                  <td style="padding: 8px 12px; border: 1px solid #CBD5E1; text-align: right; font-size: 13px; color: #0F172A;">₹ {{ printChallan.totalValue | number:'1.2-2' }}</td>
                </tr>
              </tbody>
            </table>

            <!-- Carrier & Statutory Declarations -->
            <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 14px; font-size: 11px; margin-bottom: 24px; border: 1px solid #CBD5E1; padding: 12px;">
              <div>
                <strong>Carrier Name:</strong> {{ printChallan.transporterName }}<br/>
                <strong>Driver Name:</strong> {{ printChallan.driverName }} (DL: {{ printChallan.driverDl }})<br/>
                <strong>Driver Phone:</strong> {{ printChallan.driverPhone }}
              </div>
              <div>
                <strong>Statutory Declaration:</strong> We declare that this delivery challan shows the actual quantity of goods dispatched and particulars are true and correct.
              </div>
            </div>

            <!-- Signatures Grid -->
            <div style="display: grid; grid-template-columns: repeat(3, 1fr); text-align: center; font-size: 11px; color: #334155; margin-top: 30px;">
              <div>
                <div style="height: 35px;"></div>
                <div style="border-top: 1px solid #94A3B8; padding-top: 4px; font-weight: 700;">Warehouse Staging Supervisor</div>
              </div>
              <div>
                <div style="height: 35px;"></div>
                <div style="border-top: 1px solid #94A3B8; padding-top: 4px; font-weight: 700;">Driver Receipt Signature</div>
              </div>
              <div>
                <div style="height: 35px;"></div>
                <div style="border-top: 1px solid #94A3B8; padding-top: 4px; font-weight: 700;">Security Gate Exit Officer</div>
              </div>
            </div>
          </div>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .modal-overlay {
      position: fixed;
      inset: 0;
      background: rgba(15, 23, 42, 0.6);
      backdrop-filter: blur(4px);
      display: flex;
      align-items: center;
      justify-content: center;
      z-index: 1000;
      padding: 20px;
    }
    .modal-card {
      background: #FFFFFF;
      border-radius: 16px;
      width: 100%;
      box-shadow: 0 25px 50px -12px rgba(0, 0, 0, 0.25);
      border: 1px solid var(--border-light);
    }
    .modal-header {
      padding: 20px 24px;
      border-bottom: 1px solid var(--border-light);
      display: flex;
      justify-content: space-between;
      align-items: center;
    }
    .modal-footer {
      padding: 16px 24px;
      border-top: 1px solid var(--border-light);
      display: flex;
      justify-content: flex-end;
      gap: 12px;
      background: #F8FAFC;
      border-bottom-left-radius: 16px;
      border-bottom-right-radius: 16px;
    }
    .form-section-title {
      font-size: 12px;
      font-weight: 800;
      text-transform: uppercase;
      letter-spacing: 0.5px;
      color: var(--primary);
      margin-bottom: 10px;
      border-bottom: 1px solid var(--border-light);
      padding-bottom: 4px;
    }
    .form-label {
      display: block;
      font-size: 11px;
      font-weight: 700;
      color: var(--text-secondary);
      margin-bottom: 4px;
    }
    .form-control {
      width: 100%;
      padding: 8px 12px;
      border: 1px solid var(--border-light);
      border-radius: 8px;
      font-size: 13px;
      outline: none;
      transition: border-color 0.2s;
    }
    .form-control:focus {
      border-color: var(--primary);
    }
    .close-btn {
      background: transparent;
      border: none;
      cursor: pointer;
      color: var(--text-muted);
    }
  `]
})
export class ChallansComponent implements OnInit {
  showCreateModal = false;
  showPrintModal = false;
  printChallan: DeliveryChallan | null = null;

  challans: DeliveryChallan[] = [
    {
      id: 'dc-1',
      challanNumber: 'DC-BLR-2026-9041',
      challanDate: 'Today, 09:30 AM',
      lrNumber: 'LR-BLR-2026-9041',
      ewayBillNo: 'EWAY-2901-8841-9012',
      vehicleNumber: 'KA-01-EQ-4491',
      transporterName: 'Royal India Transports (GTA)',
      driverName: 'Ramesh Kumar',
      driverPhone: '+91 98765 43210',
      driverDl: 'DL-KA-2019-88123',
      consignorName: 'ABC Pharma & FMCG India Pvt Ltd',
      consignorGstin: '29ABCDE1234F1Z5',
      originAddress: 'Bengaluru Peenya Logistics Hub, Gate 2',
      consigneeName: 'XYZ Healthcare Distribution Ltd',
      consigneeGstin: '33XYZDE5678F1Z9',
      destinationAddress: 'Chennai Guindy Central Depot, Tamil Nadu',
      items: [
        { itemCode: 'MED-01', description: 'Pharmaceutical Vaccines & Antibiotics', hsnCode: '3002.90', quantity: 240, unit: 'Cartons', grossWeightKg: 4500, ratePerUnit: 1500, taxableValue: 360000.00 }
      ],
      totalQuantity: 240,
      totalWeightKg: 4500,
      totalValue: 360000.00,
      challanType: 'SALE_TRANSPORT',
      status: 'DISPATCHED'
    },
    {
      id: 'dc-2',
      challanNumber: 'DC-PUN-2026-8812',
      challanDate: 'Today, 10:45 AM',
      lrNumber: 'LR-PUN-2026-8812',
      ewayBillNo: 'EWAY-2702-9912-4410',
      vehicleNumber: 'MH-12-PQ-9876',
      transporterName: 'VRL Logistics Ltd',
      driverName: 'Suresh Patil',
      driverPhone: '+91 91234 56789',
      driverDl: 'DL-MH-2018-99412',
      consignorName: 'Tata Motors Component Supply',
      consignorGstin: '27TATA1234F1Z1',
      originAddress: 'Pune Chakan MIDC Zone A',
      consigneeName: 'Sanand Assembly Depot Complex',
      consigneeGstin: '24TATA9912G1Z8',
      destinationAddress: 'Ahmedabad Sanand Depot, Gujarat',
      items: [
        { itemCode: 'AUTO-04', description: 'Engine Transmission Assemblies & Housings', hsnCode: '8708.29', quantity: 18, unit: 'Pallets', grossWeightKg: 8900, ratePerUnit: 45000, taxableValue: 810000.00 }
      ],
      totalQuantity: 18,
      totalWeightKg: 8900,
      totalValue: 810000.00,
      challanType: 'SALE_TRANSPORT',
      status: 'DISPATCHED'
    }
  ];

  newChallan: DeliveryChallan = {
    id: 'dc-' + Date.now(),
    challanNumber: 'DC-2026-IND-9045',
    challanDate: 'Today, 12:00 PM',
    lrNumber: 'LR-IND-2026-9045',
    ewayBillNo: 'EWAY-2901-7712-4491',
    vehicleNumber: 'KA-04-TR-9901',
    transporterName: 'TCI Freight Logistics',
    driverName: 'Gurdeep Singh',
    driverPhone: '+91 98441 55667',
    driverDl: 'DL-KA-2020-44912',
    consignorName: 'Schneider Electric Hub',
    consignorGstin: '29AAACS8812K1ZT',
    originAddress: 'Bengaluru Electronic City Facility',
    consigneeName: 'Reliance Retail Fulfilment Hub',
    consigneeGstin: '27AABCR9912L1ZV',
    destinationAddress: 'Mumbai Bhiwandi Logistics Park',
    items: [
      { itemCode: 'ELEC-01', description: 'Industrial Power Inverters & Switchgear', hsnCode: '8504.40', quantity: 120, unit: 'Boxes', grossWeightKg: 6200, ratePerUnit: 8500, taxableValue: 1020000.00 }
    ],
    totalQuantity: 120,
    totalWeightKg: 6200,
    totalValue: 1020000.00,
    challanType: 'SALE_TRANSPORT',
    status: 'ISSUED'
  };

  newItem = {
    description: 'Industrial Power Inverters & Switchgear',
    hsnCode: '8504.40',
    quantity: 120,
    grossWeightKg: 6200,
    taxableValue: 1020000.00
  };

  constructor(private router: Router) {}

  ngOnInit(): void {}

  getTotalWeight(): number {
    return this.challans.reduce((acc, curr) => acc + curr.totalWeightKg, 0);
  }

  getTotalValue(): number {
    return this.challans.reduce((acc, curr) => acc + curr.totalValue, 0);
  }

  getDeliveredCount(): number {
    return this.challans.filter(c => c.status === 'DELIVERED_ACKNOWLEDGED').length;
  }

  calcItemTotal(): void {
    this.newChallan.totalQuantity = this.newItem.quantity;
    this.newChallan.totalWeightKg = this.newItem.grossWeightKg;
    this.newChallan.totalValue = this.newItem.taxableValue;
  }

  openCreateModal(): void {
    this.newChallan.challanNumber = 'DC-2026-IND-' + Math.floor(1000 + Math.random() * 9000);
    this.newChallan.lrNumber = 'LR-IND-2026-' + Math.floor(1000 + Math.random() * 9000);
    this.showCreateModal = true;
  }

  saveChallan(): void {
    const created: DeliveryChallan = {
      ...this.newChallan,
      id: 'dc-' + Date.now(),
      items: [{
        itemCode: 'ITM-01',
        description: this.newItem.description,
        hsnCode: this.newItem.hsnCode,
        quantity: this.newItem.quantity,
        unit: 'Units',
        grossWeightKg: this.newItem.grossWeightKg,
        ratePerUnit: Math.round(this.newItem.taxableValue / this.newItem.quantity),
        taxableValue: this.newItem.taxableValue
      }]
    };
    this.challans.unshift(created);
    this.showCreateModal = false;
  }

  openPrintModal(c: DeliveryChallan): void {
    this.printChallan = c;
    this.showPrintModal = true;
  }
}
