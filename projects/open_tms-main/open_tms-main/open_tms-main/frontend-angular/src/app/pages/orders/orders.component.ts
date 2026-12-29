import { Component, OnInit } from '@angular/core';
import { Router } from '@angular/router';
import { TmsService } from '../../services/tms.service';

export interface SalesOrder {
  orderNumber: string;
  lrNumber: string;
  consignorName: string;
  consignorGstin: string;
  originCity: string;
  consigneeName: string;
  consigneeGstin: string;
  destinationCity: string;
  hsnCode: string;
  commodityType: string;
  packageQuantity: number;
  packageType: string;
  weightKg: number;
  freightAmount: number;
  status: 'BOOKED' | 'DISPATCHED' | 'IN_TRANSIT' | 'DELIVERED';
  createdAt: string;
}

@Component({
  selector: 'app-orders',
  template: `
    <div class="page-header">
      <div>
        <div style="display: flex; align-items: center; gap: 8px;">
          <span class="badge" style="background: #EEF2FF; color: var(--primary); font-size: 11px;">SALES & DISPATCH MANAGEMENT</span>
          <span class="badge" style="background: #DCFCE7; color: #15803D; font-size: 11px;">GST HSN COMPLIANT</span>
        </div>
        <h1 style="margin-top: 6px;">Customer Sales Orders & Commodity Dispatch Hub</h1>
        <p class="page-subtitle">Ingest sales orders, calculate freight rates, map HSN commodity codes & trigger automated shipment dispatches</p>
      </div>
      <div style="display: flex; gap: 10px;">
        <button class="btn" (click)="openCreateModal()" style="background: var(--primary);">
          <span class="material-icons">add_circle</span> Create New Sales Order
        </button>
      </div>
    </div>

    <!-- Quick Stats Cards -->
    <div class="card-grid" style="grid-template-columns: repeat(4, 1fr); margin-bottom: 24px;">
      <div class="card" style="border-left: 4px solid var(--primary); padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Total Orders Ingested</div>
        <div style="font-size: 26px; font-weight: 900; color: var(--text-primary); margin-top: 4px;">{{ orders.length }} Orders</div>
        <div style="font-size: 11px; color: #059669; font-weight: 700;">100% Invoiced</div>
      </div>
      <div class="card" style="border-left: 4px solid #0891B2; padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Total Tonnage Booked</div>
        <div style="font-size: 26px; font-weight: 900; color: #0891B2; margin-top: 4px;">{{ getTotalWeight() / 1000 | number:'1.1-1' }} MT</div>
        <div style="font-size: 11px; color: var(--text-muted); margin-top: 4px;">{{ getTotalWeight() | number }} Kg Total Cargo</div>
      </div>
      <div class="card" style="border-left: 4px solid #D97706; padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Total Order Freight Value</div>
        <div style="font-size: 26px; font-weight: 900; color: #D97706; margin-top: 4px;">₹ {{ getTotalFreight() | number:'1.0-0' }}</div>
        <div style="font-size: 11px; color: #D97706; font-weight: 700;">GTA 5% RCM Terms</div>
      </div>
      <div class="card" style="border-left: 4px solid #059669; padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Dispatched & Active Trips</div>
        <div style="font-size: 26px; font-weight: 900; color: #059669; margin-top: 4px;">{{ getDispatchedCount() }} Trips</div>
        <div style="font-size: 11px; color: #059669; font-weight: 700;">Live Highway Transit</div>
      </div>
    </div>

    <!-- Orders Data Table -->
    <div class="card" style="padding: 0; overflow: hidden;">
      <div style="padding: 16px 24px; border-bottom: 1px solid var(--border-light); background: #FAF5FF; display: flex; justify-content: space-between; align-items: center;">
        <h3 style="font-size: 16px; font-weight: 800; color: var(--text-primary); margin: 0; display: flex; align-items: center; gap: 8px;">
          <span class="material-icons" style="color: var(--primary);">receipt_long</span>
          All Sales Orders & Commodity Dispatch Registry
        </h3>
        <span style="font-size: 13px; color: var(--text-secondary);">Showing <strong>{{ orders.length }}</strong> active orders</span>
      </div>

      <table class="data-table" style="margin-top: 0;">
        <thead>
          <tr>
            <th>Order Ref & Date</th>
            <th>LR / Bilty No</th>
            <th>Consignor (Shipper) → Consignee</th>
            <th>Commodity & HSN</th>
            <th>Cargo Packaging & Wt</th>
            <th>Freight Amount</th>
            <th>Status</th>
            <th>Actions</th>
          </tr>
        </thead>
        <tbody>
          <tr *ngFor="let o of orders">
            <td>
              <strong style="color: var(--primary); font-size: 14px;">{{ o.orderNumber }}</strong>
              <div style="font-size: 11px; color: var(--text-muted); margin-top: 2px;">{{ o.createdAt }}</div>
            </td>
            <td>
              <strong style="font-size: 13px; color: var(--text-primary);">{{ o.lrNumber }}</strong>
              <span class="badge" style="background: #FEF3C7; color: #92400E; font-size: 9px; display: block; width: fit-content; margin-top: 4px;">E-WAY LINKED</span>
            </td>
            <td>
              <strong style="display: block; font-size: 13px; color: var(--text-primary);">{{ o.consignorName }}</strong>
              <span style="font-size: 11px; color: var(--text-secondary);">↳ {{ o.consigneeName }}</span>
              <div style="font-size: 10px; color: var(--primary); margin-top: 2px;">{{ o.originCity }} → {{ o.destinationCity }}</div>
            </td>
            <td>
              <span class="badge" style="background: #EEF2FF; color: var(--primary);">{{ o.commodityType }}</span>
              <div style="font-size: 11px; color: var(--text-muted); margin-top: 3px;">HSN: {{ o.hsnCode }}</div>
            </td>
            <td>
              <strong style="font-size: 13px;">{{ o.weightKg | number }} Kg</strong>
              <div style="font-size: 11px; color: var(--text-secondary);">{{ o.packageQuantity }} {{ o.packageType }}</div>
            </td>
            <td>
              <strong style="color: #D97706; font-size: 14px;">₹ {{ o.freightAmount | number:'1.2-2' }}</strong>
              <div style="font-size: 10px; color: var(--text-muted);">5% GST RCM</div>
            </td>
            <td>
              <span [style.background]="getStatusBadgeBg(o.status)" [style.color]="getStatusBadgeColor(o.status)" class="badge">
                {{ o.status }}
              </span>
            </td>
            <td>
              <button class="btn" style="padding: 6px 12px; font-size: 12px; background: #059669;" (click)="dispatchToBilty(o)">
                <span class="material-icons" style="font-size: 15px;">local_shipping</span> Dispatch
              </button>
            </td>
          </tr>
        </tbody>
      </table>
    </div>

    <!-- CREATE SALES ORDER MODAL (Crisp Corporate White UI) -->
    <div *ngIf="showCreateModal" class="modal-overlay">
      <div class="modal-card">
        <div class="modal-header">
          <div style="display: flex; align-items: center; gap: 10px;">
            <div style="background: var(--primary-light); color: var(--primary); width: 38px; height: 38px; border-radius: 10px; display: flex; align-items: center; justify-content: center;">
              <span class="material-icons">add_shopping_cart</span>
            </div>
            <div>
              <h2 style="font-size: 18px; font-weight: 800; color: var(--text-primary); margin: 0;">Create New Sales Order</h2>
              <p style="font-size: 12px; color: var(--text-secondary); margin: 0;">Automated HSN coding, weight calculation & freight rating</p>
            </div>
          </div>
          <button class="close-btn" (click)="showCreateModal = false"><span class="material-icons">close</span></button>
        </div>

        <div class="modal-body" style="max-height: 70vh; overflow-y: auto; padding: 24px;">
          <!-- Section 1: Order Identification -->
          <div class="form-section-title">1. Order Identification & Routing</div>
          <div style="display: grid; grid-template-columns: 1fr 1fr 1fr; gap: 14px; margin-bottom: 18px;">
            <div>
              <label class="form-label">Order Reference No *</label>
              <input type="text" [(ngModel)]="newOrder.orderNumber" class="form-control" />
            </div>
            <div>
              <label class="form-label">LR Bilty Number *</label>
              <input type="text" [(ngModel)]="newOrder.lrNumber" class="form-control" />
            </div>
            <div>
              <label class="form-label">Order Date</label>
              <input type="text" [(ngModel)]="newOrder.createdAt" class="form-control" />
            </div>
          </div>

          <!-- Section 2: Consignor & Consignee -->
          <div class="form-section-title">2. Consignor (Shipper) & Consignee (Receiver)</div>
          <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 16px; margin-bottom: 18px;">
            <div style="background: #F8FAFC; border: 1px solid var(--border-light); border-radius: 10px; padding: 14px;">
              <strong style="display: block; font-size: 12px; color: var(--primary); text-transform: uppercase; margin-bottom: 8px;">Consignor Details (Shipper)</strong>
              <div style="margin-bottom: 10px;">
                <label class="form-label">Consignor Business Name *</label>
                <input type="text" [(ngModel)]="newOrder.consignorName" class="form-control" placeholder="e.g. ABC Pharma & FMCG India Pvt Ltd" />
              </div>
              <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 10px;">
                <div>
                  <label class="form-label">Consignor GSTIN *</label>
                  <input type="text" [(ngModel)]="newOrder.consignorGstin" class="form-control" placeholder="29ABCDE1234F1Z5" />
                </div>
                <div>
                  <label class="form-label">Origin City / Facility *</label>
                  <input type="text" [(ngModel)]="newOrder.originCity" class="form-control" placeholder="Bengaluru Peenya" />
                </div>
              </div>
            </div>

            <div style="background: #F8FAFC; border: 1px solid var(--border-light); border-radius: 10px; padding: 14px;">
              <strong style="display: block; font-size: 12px; color: #0891B2; text-transform: uppercase; margin-bottom: 8px;">Consignee Details (Receiver)</strong>
              <div style="margin-bottom: 10px;">
                <label class="form-label">Consignee Business Name *</label>
                <input type="text" [(ngModel)]="newOrder.consigneeName" class="form-control" placeholder="e.g. XYZ Distribution & Retail Ltd" />
              </div>
              <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 10px;">
                <div>
                  <label class="form-label">Consignee GSTIN</label>
                  <input type="text" [(ngModel)]="newOrder.consigneeGstin" class="form-control" placeholder="33XYZDE5678F1Z9" />
                </div>
                <div>
                  <label class="form-label">Destination City / Warehouse *</label>
                  <input type="text" [(ngModel)]="newOrder.destinationCity" class="form-control" placeholder="Chennai Guindy" />
                </div>
              </div>
            </div>
          </div>

          <!-- Section 3: Commodity, Package & Freight -->
          <div class="form-section-title">3. Commodity, Packaging & Freight Amount</div>
          <div style="display: grid; grid-template-columns: repeat(4, 1fr); gap: 14px; margin-bottom: 18px;">
            <div>
              <label class="form-label">Commodity Description *</label>
              <input type="text" [(ngModel)]="newOrder.commodityType" class="form-control" placeholder="e.g. Pharmaceutical Formulations" />
            </div>
            <div>
              <label class="form-label">HSN Code *</label>
              <input type="text" [(ngModel)]="newOrder.hsnCode" class="form-control" placeholder="3004.90" />
            </div>
            <div>
              <label class="form-label">Package Quantity</label>
              <input type="number" [(ngModel)]="newOrder.packageQuantity" class="form-control" />
            </div>
            <div>
              <label class="form-label">Packaging Type</label>
              <select [(ngModel)]="newOrder.packageType" class="form-control">
                <option value="CARTONS">CARTONS</option>
                <option value="PALLETS">PALLETS</option>
                <option value="DRUMS">DRUMS</option>
                <option value="BULK LOAD">BULK LOAD (MT)</option>
                <option value="BOXES">BOXES</option>
              </select>
            </div>
          </div>

          <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 16px; background: #EEF2FF; padding: 16px; border-radius: 10px;">
            <div>
              <label class="form-label" style="color: var(--primary); font-weight: 800;">Total Weight (Kg) *</label>
              <input type="number" [(ngModel)]="newOrder.weightKg" class="form-control" style="background: white;" />
            </div>
            <div>
              <label class="form-label" style="color: var(--primary); font-weight: 800;">Agreed Freight Amount (₹) *</label>
              <input type="number" [(ngModel)]="newOrder.freightAmount" class="form-control" style="background: white; font-weight: 800; color: #D97706;" />
            </div>
          </div>
        </div>

        <div class="modal-footer">
          <button class="btn" style="background: #F1F5F9; color: #475569;" (click)="showCreateModal = false">Cancel</button>
          <button class="btn" style="background: #059669;" (click)="saveOrder()">
            <span class="material-icons">check_circle</span> Save & Book Sales Order
          </button>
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
      max-width: 820px;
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
export class OrdersComponent implements OnInit {
  showCreateModal = false;

  orders: SalesOrder[] = [
    {
      orderNumber: 'ORD-2026-BLR-8841',
      lrNumber: 'LR-BLR-2026-9041',
      consignorName: 'ABC Pharma & FMCG India Pvt Ltd',
      consignorGstin: '29ABCDE1234F1Z5',
      originCity: 'Bengaluru Peenya Hub',
      consigneeName: 'XYZ Healthcare Distribution Ltd',
      consigneeGstin: '33XYZDE5678F1Z9',
      destinationCity: 'Chennai Guindy Warehouse',
      hsnCode: '3002.90',
      commodityType: 'Essential Medicines & Vaccines',
      packageQuantity: 240,
      packageType: 'CARTONS',
      weightKg: 4500,
      freightAmount: 35000,
      status: 'IN_TRANSIT',
      createdAt: 'Today, 08:30 AM'
    },
    {
      orderNumber: 'ORD-2026-BOM-9912',
      lrNumber: 'LR-PUN-2026-8812',
      consignorName: 'Tata Motors Component Supply Ltd',
      consignorGstin: '27TATA1234F1Z1',
      originCity: 'Pune Chakan MIDC',
      consigneeName: 'Sanand Assembly Depot Complex',
      consigneeGstin: '24TATA9912G1Z8',
      destinationCity: 'Ahmedabad Sanand Depot',
      hsnCode: '8708.29',
      commodityType: 'Automotive Assemblies & Castings',
      packageQuantity: 18,
      packageType: 'PALLETS',
      weightKg: 8900,
      freightAmount: 60000,
      status: 'DISPATCHED',
      createdAt: 'Today, 10:15 AM'
    },
    {
      orderNumber: 'ORD-2026-DEL-4401',
      lrNumber: 'LR-DEL-2026-1102',
      consignorName: 'Havells Consumer Electricals',
      consignorGstin: '07AAACH1298K1ZB',
      originCity: 'Gurugram Warehouse',
      consigneeName: 'Eastern Power Grid Depot',
      consigneeGstin: '19AAACE4410M1Z3',
      destinationCity: 'Kolkata Dankuni Hub',
      hsnCode: '8537.10',
      commodityType: 'Switchgear & Cable Reels',
      packageQuantity: 64,
      packageType: 'CRATES',
      weightKg: 14200,
      freightAmount: 85000,
      status: 'BOOKED',
      createdAt: 'Yesterday, 16:45 PM'
    }
  ];

  newOrder: SalesOrder = {
    orderNumber: 'ORD-2026-BLR-9045',
    lrNumber: 'LR-KA-2026-9045',
    consignorName: 'Schneider Electric Components',
    consignorGstin: '29AAACS8812K1ZT',
    originCity: 'Bengaluru Electronic City',
    consigneeName: 'Reliance Retail Fulfilment Hub',
    consigneeGstin: '27AABCR9912L1ZV',
    destinationCity: 'Mumbai Bhiwandi Logistics Park',
    hsnCode: '8504.40',
    commodityType: 'Industrial Power Units',
    packageQuantity: 120,
    packageType: 'CARTONS',
    weightKg: 6200,
    freightAmount: 48000,
    status: 'BOOKED',
    createdAt: 'Today, 11:30 AM'
  };

  constructor(private tmsService: TmsService, private router: Router) {}

  ngOnInit(): void {}

  getTotalWeight(): number {
    return this.orders.reduce((acc, curr) => acc + curr.weightKg, 0);
  }

  getTotalFreight(): number {
    return this.orders.reduce((acc, curr) => acc + curr.freightAmount, 0);
  }

  getDispatchedCount(): number {
    return this.orders.filter(o => o.status === 'DISPATCHED' || o.status === 'IN_TRANSIT').length;
  }

  openCreateModal(): void {
    this.newOrder.orderNumber = 'ORD-2026-IND-' + Math.floor(1000 + Math.random() * 9000);
    this.newOrder.lrNumber = 'LR-IND-2026-' + Math.floor(1000 + Math.random() * 9000);
    this.showCreateModal = true;
  }

  saveOrder(): void {
    this.orders.unshift({ ...this.newOrder });
    this.showCreateModal = false;
  }

  dispatchToBilty(order: SalesOrder): void {
    order.status = 'DISPATCHED';
    this.router.navigate(['/bilty-management']);
  }

  getStatusBadgeBg(status: SalesOrder['status']): string {
    switch (status) {
      case 'IN_TRANSIT': return '#E0E7FF';
      case 'DISPATCHED': return '#DCFCE7';
      case 'DELIVERED': return '#D1FAE5';
      default: return '#FEF3C7';
    }
  }

  getStatusBadgeColor(status: SalesOrder['status']): string {
    switch (status) {
      case 'IN_TRANSIT': return '#3730A3';
      case 'DISPATCHED': return '#15803D';
      case 'DELIVERED': return '#065F46';
      default: return '#92400E';
    }
  }
}
