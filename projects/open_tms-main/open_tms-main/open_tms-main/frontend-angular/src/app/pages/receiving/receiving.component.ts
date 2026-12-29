import { Component, OnInit } from '@angular/core';

export interface GoodsReceiptNote {
  id: string;
  grnNumber: string; // e.g. GRN-BLR-2026-881
  grnDate: string;
  poNumber: string; // e.g. PO-IND-2026-4412
  asnNumber: string; // e.g. ASN-2026-0041
  vehicleNo: string;
  supplierName: string;
  supplierGstin: string;
  warehouseDock: string;
  itemDescription: string;
  invoicedQuantity: number;
  receivedQuantity: number;
  damagedQuantity: number;
  shortageQuantity: number;
  lpnBarcodeRange: string;
  qcInspectionStatus: 'PASSED_QC' | 'CONDITIONAL_PASS' | 'REJECTED';
  inspectorName: string;
  putawayBinAssigned: string;
}

@Component({
  selector: 'app-receiving',
  template: `
    <div class="page-header">
      <div>
        <div style="display: flex; align-items: center; gap: 8px;">
          <span class="badge" style="background: #EEF2FF; color: var(--primary); font-size: 11px;">INBOUND QUALITY ASSURANCE</span>
          <span class="badge" style="background: #DCFCE7; color: #15803D; font-size: 11px;">BARCODE & LPN TRACKING</span>
        </div>
        <h1 style="margin-top: 6px;">Goods Receiving (GRN) & Inbound Quality Inspection</h1>
        <p class="page-subtitle">Goods Receipt Note verification against PO/ASN, damage & shortage tally, LPN pallet barcoding & putaway routing</p>
      </div>
      <div style="display: flex; gap: 10px;">
        <button class="btn" style="background: #059669;" (click)="openCreateModal()">
          <span class="material-icons">inventory_2</span> + Generate Inbound GRN
        </button>
      </div>
    </div>

    <!-- Quick Stats Cards -->
    <div class="card-grid" style="grid-template-columns: repeat(4, 1fr); margin-bottom: 24px;">
      <div class="card" style="border-left: 4px solid var(--primary); padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Total GRNs Processed</div>
        <div style="font-size: 26px; font-weight: 900; color: var(--text-primary); margin-top: 4px;">{{ grnList.length }} GRNs</div>
        <div style="font-size: 11px; color: #059669; font-weight: 700;">100% Barcoded</div>
      </div>
      <div class="card" style="border-left: 4px solid #059669; padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Total Units Received</div>
        <div style="font-size: 26px; font-weight: 900; color: #059669; margin-top: 4px;">{{ getTotalReceivedUnits() | number }} Units</div>
        <div style="font-size: 11px; color: var(--text-muted); margin-top: 4px;">Cartons, Pallets & Boxes</div>
      </div>
      <div class="card" style="border-left: 4px solid #D97706; padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">QC Acceptance Rate</div>
        <div style="font-size: 26px; font-weight: 900; color: #D97706; margin-top: 4px;">99.4% Pass</div>
        <div style="font-size: 11px; color: #059669; font-weight: 700;">Zero Major Defects</div>
      </div>
      <div class="card" style="border-left: 4px solid #0891B2; padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Pending Putaway</div>
        <div style="font-size: 26px; font-weight: 900; color: #0891B2; margin-top: 4px;">120 Units</div>
        <div style="font-size: 11px; color: #0891B2; font-weight: 700;">Staging Bay Active</div>
      </div>
    </div>

    <!-- GRN Data Table -->
    <div class="card" style="padding: 0; overflow: hidden;">
      <div style="padding: 16px 24px; border-bottom: 1px solid var(--border-light); background: #FAF5FF; display: flex; justify-content: space-between; align-items: center;">
        <h3 style="font-size: 16px; font-weight: 800; color: var(--text-primary); margin: 0; display: flex; align-items: center; gap: 8px;">
          <span class="material-icons" style="color: var(--primary);">fact_check</span>
          Goods Receipt Notes & Material Inspection Tally
        </h3>
        <span style="font-size: 13px; color: var(--text-secondary);">Showing <strong>{{ grnList.length }}</strong> active GRNs</span>
      </div>

      <table class="data-table" style="margin-top: 0;">
        <thead>
          <tr>
            <th>GRN Number & Date</th>
            <th>PO / ASN Ref</th>
            <th>Supplier & Dock</th>
            <th>Material Description</th>
            <th>Invoiced vs Received</th>
            <th>Damage / Shortage</th>
            <th>LPN Barcode Series</th>
            <th>QC Status</th>
            <th>Actions</th>
          </tr>
        </thead>
        <tbody>
          <tr *ngFor="let g of grnList">
            <td>
              <strong style="color: var(--primary); font-size: 14px;">{{ g.grnNumber }}</strong>
              <div style="font-size: 11px; color: var(--text-muted); margin-top: 2px;">{{ g.grnDate }}</div>
            </td>
            <td>
              <strong>{{ g.poNumber }}</strong>
              <div style="font-size: 11px; color: var(--text-secondary);">{{ g.asnNumber }}</div>
              <div style="font-size: 10px; color: #0891B2;">Truck: {{ g.vehicleNo }}</div>
            </td>
            <td>
              <strong style="display: block; font-size: 13px;">{{ g.supplierName }}</strong>
              <span class="badge" style="background: #FEF3C7; color: #92400E; font-size: 9px; margin-top: 3px;">{{ g.warehouseDock }}</span>
            </td>
            <td>
              <strong style="font-size: 13px;">{{ g.itemDescription }}</strong>
              <div style="font-size: 10px; color: var(--primary); margin-top: 2px;">Bin: {{ g.putawayBinAssigned }}</div>
            </td>
            <td>
              <strong style="color: #059669;">{{ g.receivedQuantity }} Units</strong>
              <div style="font-size: 11px; color: var(--text-muted);">Inv: {{ g.invoicedQuantity }} Units</div>
            </td>
            <td>
              <span [style.color]="g.damagedQuantity > 0 ? '#EF4444' : 'var(--text-muted)'" style="font-weight: 700;">
                {{ g.damagedQuantity }} Damaged
              </span>
              <div style="font-size: 10px; color: var(--text-muted);">Short: {{ g.shortageQuantity }}</div>
            </td>
            <td>
              <div style="font-family: monospace; font-size: 11px; font-weight: 700; color: #334155;">{{ g.lpnBarcodeRange }}</div>
            </td>
            <td>
              <span [style.background]="g.qcInspectionStatus === 'PASSED_QC' ? '#DCFCE7' : '#FEF3C7'" [style.color]="g.qcInspectionStatus === 'PASSED_QC' ? '#15803D' : '#92400E'" class="badge">
                {{ g.qcInspectionStatus }}
              </span>
            </td>
            <td>
              <button class="btn" style="padding: 6px 12px; font-size: 12px; background: #4F46E5;" (click)="openPrintModal(g)">
                <span class="material-icons" style="font-size: 15px;">print</span> Print GRN
              </button>
            </td>
          </tr>
        </tbody>
      </table>
    </div>

    <!-- CREATE GRN MODAL -->
    <div *ngIf="showCreateModal" class="modal-overlay">
      <div class="modal-card" style="max-width: 820px;">
        <div class="modal-header">
          <div style="display: flex; align-items: center; gap: 10px;">
            <div style="background: var(--primary-light); color: var(--primary); width: 38px; height: 38px; border-radius: 10px; display: flex; align-items: center; justify-content: center;">
              <span class="material-icons">inventory_2</span>
            </div>
            <div>
              <h2 style="font-size: 18px; font-weight: 800; color: var(--text-primary); margin: 0;">Generate Inbound Goods Receipt Note (GRN)</h2>
              <p style="font-size: 12px; color: var(--text-secondary); margin: 0;">Record quantity received against purchase order, log QC inspection & LPN series</p>
            </div>
          </div>
          <button class="close-btn" (click)="showCreateModal = false"><span class="material-icons">close</span></button>
        </div>

        <div class="modal-body" style="max-height: 70vh; overflow-y: auto; padding: 24px;">
          <!-- Section 1: PO & Vehicle Info -->
          <div class="form-section-title">1. Purchase Order & Inbound Gate Linkage</div>
          <div style="display: grid; grid-template-columns: repeat(3, 1fr); gap: 14px; margin-bottom: 18px;">
            <div>
              <label class="form-label">GRN Number *</label>
              <input type="text" [(ngModel)]="newGrn.grnNumber" class="form-control" />
            </div>
            <div>
              <label class="form-label">Purchase Order (PO) Ref *</label>
              <input type="text" [(ngModel)]="newGrn.poNumber" class="form-control" />
            </div>
            <div>
              <label class="form-label">Inbound Vehicle No *</label>
              <input type="text" [(ngModel)]="newGrn.vehicleNo" class="form-control" />
            </div>
          </div>

          <!-- Section 2: Supplier & Unloading Dock -->
          <div class="form-section-title">2. Supplier & Warehouse Dock</div>
          <div style="display: grid; grid-template-columns: 1.5fr 1fr; gap: 14px; margin-bottom: 18px;">
            <div>
              <label class="form-label">Supplier Business Name *</label>
              <input type="text" [(ngModel)]="newGrn.supplierName" class="form-control" />
            </div>
            <div>
              <label class="form-label">Unloading Dock</label>
              <select [(ngModel)]="newGrn.warehouseDock" class="form-control">
                <option value="DOCK-A01">DOCK-A01 (FMCG High-Velocity Bay)</option>
                <option value="DOCK-A02">DOCK-A02 (Automotive Heavy Bay)</option>
                <option value="DOCK-B01">DOCK-B01 (Pharmaceutical Cold Chamber)</option>
                <option value="DOCK-B04">DOCK-B04 (Bulk Material Siding)</option>
              </select>
            </div>
          </div>

          <!-- Section 3: Quantity & QC Tally -->
          <div class="form-section-title">3. Received Quantity Tally & Quality Inspection</div>
          <div style="margin-bottom: 14px;">
            <label class="form-label">Material / Item Description *</label>
            <input type="text" [(ngModel)]="newGrn.itemDescription" class="form-control" />
          </div>

          <div style="display: grid; grid-template-columns: repeat(4, 1fr); gap: 14px; background: #EEF2FF; padding: 16px; border-radius: 10px; margin-bottom: 18px;">
            <div>
              <label class="form-label">Invoiced Quantity</label>
              <input type="number" [(ngModel)]="newGrn.invoicedQuantity" class="form-control" style="background: white;" />
            </div>
            <div>
              <label class="form-label" style="color: #059669; font-weight: 800;">Received Quantity *</label>
              <input type="number" [(ngModel)]="newGrn.receivedQuantity" class="form-control" style="background: white; font-weight: 800; color: #059669;" />
            </div>
            <div>
              <label class="form-label" style="color: #DC2626; font-weight: 800;">Damaged Units</label>
              <input type="number" [(ngModel)]="newGrn.damagedQuantity" class="form-control" style="background: white;" />
            </div>
            <div>
              <label class="form-label">Shortage Units</label>
              <input type="number" [(ngModel)]="newGrn.shortageQuantity" class="form-control" style="background: white;" />
            </div>
          </div>

          <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 14px;">
            <div>
              <label class="form-label">Quality Inspection Result</label>
              <select [(ngModel)]="newGrn.qcInspectionStatus" class="form-control">
                <option value="PASSED_QC">PASSED QC (100% Conforming)</option>
                <option value="CONDITIONAL_PASS">CONDITIONAL PASS (Minor Packaging Wear)</option>
                <option value="REJECTED">REJECTED (Returned to Supplier)</option>
              </select>
            </div>
            <div>
              <label class="form-label">Assign Putaway Bin Code</label>
              <input type="text" [(ngModel)]="newGrn.putawayBinAssigned" class="form-control" placeholder="ZONE-A-RACK-04-BIN-12" />
            </div>
          </div>
        </div>

        <div class="modal-footer">
          <button class="btn" style="background: #F1F5F9; color: #475569;" (click)="showCreateModal = false">Cancel</button>
          <button class="btn" style="background: #059669;" (click)="saveGrn()">
            <span class="material-icons">check_circle</span> Approve & Issue Inbound GRN
          </button>
        </div>
      </div>
    </div>

    <!-- PRINT GRN MODAL -->
    <div *ngIf="showPrintModal && printGrn" class="modal-overlay">
      <div class="modal-card" style="max-width: 860px; max-height: 90vh; overflow-y: auto;">
        <div class="modal-header">
          <div style="display: flex; align-items: center; gap: 10px;">
            <span class="material-icons" style="color: var(--primary); font-size: 28px;">fact_check</span>
            <div>
              <h2 style="font-size: 18px; font-weight: 800; margin: 0;">Goods Receipt Note (GRN Document)</h2>
              <p style="font-size: 12px; color: var(--text-secondary); margin: 0;">GRN No: <strong>{{ printGrn.grnNumber }}</strong> | PO: <strong>{{ printGrn.poNumber }}</strong></p>
            </div>
          </div>
          <div style="display: flex; gap: 8px;">
            <button class="btn" style="padding: 6px 14px; font-size: 12px; background: var(--primary);" onclick="window.print()">
              <span class="material-icons" style="font-size: 16px;">print</span> Print GRN
            </button>
            <button class="close-btn" (click)="showPrintModal = false"><span class="material-icons">close</span></button>
          </div>
        </div>

        <div class="modal-body" style="padding: 24px;">
          <div style="border: 2px solid #0F172A; padding: 24px; background: white; border-radius: 8px;">
            <div style="text-align: center; border-bottom: 2px solid #0F172A; padding-bottom: 12px; margin-bottom: 16px;">
              <h1 style="font-size: 20px; font-weight: 900; text-transform: uppercase; margin: 0;">GOODS RECEIPT NOTE (GRN)</h1>
              <div style="font-size: 12px; font-weight: 700; color: #475569; margin-top: 2px;">Inbound Quality & Warehouse Inventory Ledger</div>
            </div>

            <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 16px; margin-bottom: 16px; font-size: 12px; border-bottom: 1px solid #CBD5E1; padding-bottom: 12px;">
              <div>
                <div>GRN Number: <strong style="font-size: 14px; color: #0F172A;">{{ printGrn.grnNumber }}</strong></div>
                <div>Date & Time: <strong>{{ printGrn.grnDate }}</strong></div>
                <div>Supplier: <strong>{{ printGrn.supplierName }}</strong></div>
              </div>
              <div style="text-align: right;">
                <div>PO Ref: <strong>{{ printGrn.poNumber }}</strong></div>
                <div>Vehicle No: <strong>{{ printGrn.vehicleNo }}</strong></div>
                <div>Dock: <strong>{{ printGrn.warehouseDock }}</strong></div>
              </div>
            </div>

            <table style="width: 100%; border-collapse: collapse; border: 1px solid #CBD5E1; font-size: 12px; margin-bottom: 16px;">
              <thead>
                <tr style="background: #F1F5F9; text-align: left;">
                  <th style="padding: 8px 12px; border: 1px solid #CBD5E1;">Material Description</th>
                  <th style="padding: 8px 12px; border: 1px solid #CBD5E1;">Invoiced</th>
                  <th style="padding: 8px 12px; border: 1px solid #CBD5E1;">Received</th>
                  <th style="padding: 8px 12px; border: 1px solid #CBD5E1;">Damaged</th>
                  <th style="padding: 8px 12px; border: 1px solid #CBD5E1;">QC Result</th>
                  <th style="padding: 8px 12px; border: 1px solid #CBD5E1;">Putaway Bin</th>
                </tr>
              </thead>
              <tbody>
                <tr>
                  <td style="padding: 8px 12px; border: 1px solid #CBD5E1;"><strong>{{ printGrn.itemDescription }}</strong></td>
                  <td style="padding: 8px 12px; border: 1px solid #CBD5E1;">{{ printGrn.invoicedQuantity }}</td>
                  <td style="padding: 8px 12px; border: 1px solid #CBD5E1; font-weight: 800; color: #059669;">{{ printGrn.receivedQuantity }}</td>
                  <td style="padding: 8px 12px; border: 1px solid #CBD5E1; color: #DC2626;">{{ printGrn.damagedQuantity }}</td>
                  <td style="padding: 8px 12px; border: 1px solid #CBD5E1;"><strong>{{ printGrn.qcInspectionStatus }}</strong></td>
                  <td style="padding: 8px 12px; border: 1px solid #CBD5E1; font-weight: 700;">{{ printGrn.putawayBinAssigned }}</td>
                </tr>
              </tbody>
            </table>

            <div style="font-size: 11px; color: #475569; margin-bottom: 24px;">
              LPN Barcode Series: <strong>{{ printGrn.lpnBarcodeRange }}</strong> | Inspected By: <strong>{{ printGrn.inspectorName }}</strong>
            </div>

            <div style="display: grid; grid-template-columns: repeat(2, 1fr); text-align: center; font-size: 11px; color: #334155; margin-top: 30px;">
              <div>
                <div style="height: 35px;"></div>
                <div style="border-top: 1px solid #94A3B8; padding-top: 4px; font-weight: 700;">Inbound Quality Inspector</div>
              </div>
              <div>
                <div style="height: 35px;"></div>
                <div style="border-top: 1px solid #94A3B8; padding-top: 4px; font-weight: 700;">Warehouse Inventory Manager</div>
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
export class ReceivingComponent implements OnInit {
  showCreateModal = false;
  showPrintModal = false;
  printGrn: GoodsReceiptNote | null = null;

  grnList: GoodsReceiptNote[] = [
    {
      id: 'grn-1',
      grnNumber: 'GRN-BLR-2026-881',
      grnDate: 'Today, 09:45 AM',
      poNumber: 'PO-IND-2026-4412',
      asnNumber: 'ASN-2026-0041',
      vehicleNo: 'KA-01-EQ-4491',
      supplierName: 'ABC Pharma & FMCG India Pvt Ltd',
      supplierGstin: '29ABCDE1234F1Z5',
      warehouseDock: 'DOCK-A01',
      itemDescription: 'Pharmaceutical Formulations & Cartons',
      invoicedQuantity: 240,
      receivedQuantity: 240,
      damagedQuantity: 0,
      shortageQuantity: 0,
      lpnBarcodeRange: 'LPN-2901-8841-001 TO 240',
      qcInspectionStatus: 'PASSED_QC',
      inspectorName: 'Anil Deshmukh',
      putawayBinAssigned: 'ZONE-A-RACK-02-BIN-08'
    },
    {
      id: 'grn-2',
      grnNumber: 'GRN-PUN-2026-902',
      grnDate: 'Today, 11:15 AM',
      poNumber: 'PO-IND-2026-8891',
      asnNumber: 'ASN-2026-0092',
      vehicleNo: 'MH-12-PQ-9876',
      supplierName: 'Tata Motors Component Supply',
      supplierGstin: '27TATA1234F1Z1',
      warehouseDock: 'DOCK-A02',
      itemDescription: 'Engine Transmission Assemblies & Housings',
      invoicedQuantity: 18,
      receivedQuantity: 18,
      damagedQuantity: 1,
      shortageQuantity: 0,
      lpnBarcodeRange: 'LPN-2702-9912-001 TO 018',
      qcInspectionStatus: 'CONDITIONAL_PASS',
      inspectorName: 'Vikas Jadhav',
      putawayBinAssigned: 'ZONE-B-RACK-01-BIN-04'
    }
  ];

  newGrn: GoodsReceiptNote = {
    id: 'grn-' + Date.now(),
    grnNumber: 'GRN-2026-IND-905',
    grnDate: 'Today, 12:30 PM',
    poNumber: 'PO-IND-2026-7712',
    asnNumber: 'ASN-2026-0114',
    vehicleNo: 'KA-04-TR-9901',
    supplierName: 'Schneider Electric Components',
    supplierGstin: '29AAACS8812K1ZT',
    warehouseDock: 'DOCK-A01',
    itemDescription: 'Industrial Power Inverters & Switchgear',
    invoicedQuantity: 120,
    receivedQuantity: 120,
    damagedQuantity: 0,
    shortageQuantity: 0,
    lpnBarcodeRange: 'LPN-2901-9045-001 TO 120',
    qcInspectionStatus: 'PASSED_QC',
    inspectorName: 'Sunil Rao',
    putawayBinAssigned: 'ZONE-A-RACK-04-BIN-12'
  };

  constructor() {}

  ngOnInit(): void {}

  getTotalReceivedUnits(): number {
    return this.grnList.reduce((acc, curr) => acc + curr.receivedQuantity, 0);
  }

  openCreateModal(): void {
    this.newGrn.grnNumber = 'GRN-2026-IND-' + Math.floor(100 + Math.random() * 900);
    this.newGrn.lpnBarcodeRange = 'LPN-2026-' + Math.floor(1000 + Math.random() * 9000) + '-001 TO ' + this.newGrn.receivedQuantity;
    this.showCreateModal = true;
  }

  saveGrn(): void {
    this.grnList.unshift({ ...this.newGrn, id: 'grn-' + Date.now() });
    this.showCreateModal = false;
  }

  openPrintModal(g: GoodsReceiptNote): void {
    this.printGrn = g;
    this.showPrintModal = true;
  }
}
