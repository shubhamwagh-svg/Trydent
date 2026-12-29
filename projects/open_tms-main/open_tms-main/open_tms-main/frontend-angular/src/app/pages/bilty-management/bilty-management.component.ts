import { Component, OnInit } from '@angular/core';
import { TmsService, IndianBilty } from '../../services/tms.service';

@Component({
  selector: 'app-bilty-management',
  template: `
    <div class="page-header">
      <div>
        <div style="display: flex; align-items: center; gap: 10px;">
          <span class="badge" style="background: #EEF2FF; color: var(--primary); font-size: 11px;">GST RULE 138 & CARRIAGE BY ROAD ACT</span>
          <span class="badge" style="background: #DCFCE7; color: #15803D; font-size: 11px;">MULTI-INDUSTRY ERP ENGINE</span>
        </div>
        <h1 style="margin-top: 6px;">Indian Bilty (LR) & Consignment Management Hub</h1>
        <p class="page-subtitle">Standard 3-Copy Lorry Receipts, Weighbridge Gross/Tare Audit, E-Way Bill Integration & End-to-End Delivery Tracking</p>
      </div>
      <div style="display: flex; gap: 12px;">
        <button class="btn" style="background: #059669;" (click)="openCreateModal()">
          <span class="material-icons">post_add</span> Generate New Indian Bilty (LR)
        </button>
      </div>
    </div>

    <!-- Quick Analytics Stats Row -->
    <div class="card-grid" style="grid-template-columns: repeat(4, 1fr); margin-bottom: 24px;">
      <div class="card" style="border-left: 4px solid var(--primary); padding: 18px 20px;">
        <div style="font-size: 12px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Total Active Consignments</div>
        <div style="font-size: 26px; font-weight: 900; color: var(--text-primary); margin-top: 4px;">{{ bilties.length }} Bilties</div>
        <div style="font-size: 11px; color: #059669; margin-top: 4px; font-weight: 600;">100% E-Way Bill Compliant</div>
      </div>
      <div class="card" style="border-left: 4px solid #0891B2; padding: 18px 20px;">
        <div style="font-size: 12px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Total Cargo In-Transit</div>
        <div style="font-size: 26px; font-weight: 900; color: #0891B2; margin-top: 4px;">{{ getTotalInTransitWeight() }} MT</div>
        <div style="font-size: 11px; color: var(--text-muted); margin-top: 4px;">FMCG, Auto, Industrial & Bulk Loads</div>
      </div>
      <div class="card" style="border-left: 4px solid #D97706; padding: 18px 20px;">
        <div style="font-size: 12px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Freight Payable (To Pay)</div>
        <div style="font-size: 26px; font-weight: 900; color: #D97706; margin-top: 4px;">₹ {{ getTotalPendingFreight() | number:'1.2-2' }}</div>
        <div style="font-size: 11px; color: #D97706; margin-top: 4px; font-weight: 600;">GTA 5% GST RCM Applicable</div>
      </div>
      <div class="card" style="border-left: 4px solid #059669; padding: 18px 20px;">
        <div style="font-size: 12px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Delivered & ePOD Closed</div>
        <div style="font-size: 26px; font-weight: 900; color: #059669; margin-top: 4px;">{{ getDeliveredCount() }} Consignments</div>
        <div style="font-size: 11px; color: #059669; margin-top: 4px; font-weight: 600;">Digital Proof of Delivery Verified</div>
      </div>
    </div>

    <!-- Active Lifecycle Stepper Card for Selected Bilty -->
    <div *ngIf="selectedBilty" class="card" style="margin-bottom: 24px; border: 1.5px solid var(--primary); background: #FAF5FF;">
      <div style="display: flex; justify-content: space-between; align-items: center; margin-bottom: 16px;">
        <div style="display: flex; align-items: center; gap: 12px;">
          <div style="background: var(--primary); color: white; width: 40px; height: 40px; border-radius: 10px; display: flex; align-items: center; justify-content: center;">
            <span class="material-icons">receipt</span>
          </div>
          <div>
            <h3 style="font-size: 17px; font-weight: 800; color: var(--text-primary); margin: 0;">
              Live Tracking: {{ selectedBilty.biltyNumber }} ({{ selectedBilty.lrNumber }})
            </h3>
            <span style="font-size: 12px; color: var(--text-secondary);">
              Vehicle: <strong>{{ selectedBilty.vehicleNumber }}</strong> ({{ selectedBilty.driverName }}) | E-Way Bill: <strong>{{ selectedBilty.ewayBillNo }}</strong>
            </span>
          </div>
        </div>
        <div style="display: flex; gap: 8px;">
          <button class="btn" style="padding: 7px 14px; font-size: 12px; background: #4F46E5;" (click)="open3CopyModal(selectedBilty)">
            <span class="material-icons" style="font-size: 16px;">print</span> Print 3-Copy Bilty
          </button>
          <button class="btn" style="padding: 7px 14px; font-size: 12px; background: #059669;" (click)="advanceStatus(selectedBilty)">
            <span class="material-icons" style="font-size: 16px;">fast_forward</span> Next Stage Flow
          </button>
        </div>
      </div>

      <!-- 8-Stage Lifecycle Timeline -->
      <div class="stepper-container">
        <div class="step" [class.completed]="isStepCompleted(selectedBilty.status, 1)" [class.active]="selectedBilty.status === 'DRAFT'">
          <div class="circle"><span class="material-icons">edit_note</span></div>
          <div class="step-label">1. Bilty Draft</div>
          <div class="step-sub">Order & Terms</div>
        </div>
        <div class="step-line" [class.completed]="isStepCompleted(selectedBilty.status, 2)"></div>

        <div class="step" [class.completed]="isStepCompleted(selectedBilty.status, 2)" [class.active]="selectedBilty.status === 'WEIGHED'">
          <div class="circle"><span class="material-icons">scale</span></div>
          <div class="step-label">2. Weighbridge</div>
          <div class="step-sub">{{ selectedBilty.netWeightMt }} MT Net</div>
        </div>
        <div class="step-line" [class.completed]="isStepCompleted(selectedBilty.status, 3)"></div>

        <div class="step" [class.completed]="isStepCompleted(selectedBilty.status, 3)" [class.active]="selectedBilty.status === 'DISPATCHED'">
          <div class="circle"><span class="material-icons">verified</span></div>
          <div class="step-label">3. Dispatch Pass</div>
          <div class="step-sub">E-Way Approved</div>
        </div>
        <div class="step-line" [class.completed]="isStepCompleted(selectedBilty.status, 4)"></div>

        <div class="step" [class.completed]="isStepCompleted(selectedBilty.status, 4)" [class.active]="selectedBilty.status === 'GEOFENCE_EXIT'">
          <div class="circle"><span class="material-icons">logout</span></div>
          <div class="step-label">4. Gate Exit</div>
          <div class="step-sub">Geofence Cleared</div>
        </div>
        <div class="step-line" [class.completed]="isStepCompleted(selectedBilty.status, 5)"></div>

        <div class="step" [class.completed]="isStepCompleted(selectedBilty.status, 5)" [class.active]="selectedBilty.status === 'IN_TRANSIT'">
          <div class="circle"><span class="material-icons">gps_fixed</span></div>
          <div class="step-label">5. GPS In-Transit</div>
          <div class="step-sub">{{ selectedBilty.gpsSpeed || 45 }} Km/h Live</div>
        </div>
        <div class="step-line" [class.completed]="isStepCompleted(selectedBilty.status, 6)"></div>

        <div class="step" [class.completed]="isStepCompleted(selectedBilty.status, 6)" [class.active]="selectedBilty.status === 'ARRIVED_DESTINATION'">
          <div class="circle"><span class="material-icons">where_to_vote</span></div>
          <div class="step-label">6. Inbound Arrival</div>
          <div class="step-sub">Destination Gate</div>
        </div>
        <div class="step-line" [class.completed]="isStepCompleted(selectedBilty.status, 7)"></div>

        <div class="step" [class.completed]="isStepCompleted(selectedBilty.status, 7)" [class.active]="selectedBilty.status === 'UNLOADED_POD'">
          <div class="circle"><span class="material-icons">task_alt</span></div>
          <div class="step-label">7. Digital ePOD</div>
          <div class="step-sub">Signed & Stamped</div>
        </div>
        <div class="step-line" [class.completed]="isStepCompleted(selectedBilty.status, 8)"></div>

        <div class="step" [class.completed]="isStepCompleted(selectedBilty.status, 8)" [class.active]="selectedBilty.status === 'SETTLED'">
          <div class="circle"><span class="material-icons">account_balance_wallet</span></div>
          <div class="step-label">8. RCM Settlement</div>
          <div class="step-sub">Finance Cleared</div>
        </div>
      </div>
    </div>

    <!-- Bilty Records Table -->
    <div class="card" style="padding: 0; overflow: hidden;">
      <div style="padding: 18px 24px; border-bottom: 1px solid var(--border-light); display: flex; justify-content: space-between; align-items: center; background: #FAF5FF;">
        <h3 style="font-size: 16px; font-weight: 800; color: var(--text-primary); margin: 0; display: flex; align-items: center; gap: 8px;">
          <span class="material-icons" style="color: var(--primary);">table_chart</span> All Indian Lorry Receipts & Consignment Registers
        </h3>
        <div style="font-size: 13px; color: var(--text-secondary);">
          Showing <strong>{{ bilties.length }}</strong> active bilty records
        </div>
      </div>

      <table class="data-table" style="margin-top: 0;">
        <thead>
          <tr>
            <th>Bilty No / LR No</th>
            <th>Issue Date</th>
            <th>Consignor (Shipper) → Consignee</th>
            <th>Commodity / Cargo Type</th>
            <th>Gross / Tare / Net (MT)</th>
            <th>Vehicle & Driver</th>
            <th>Freight Terms (RCM)</th>
            <th>Current Stage</th>
            <th>Actions</th>
          </tr>
        </thead>
        <tbody>
          <tr *ngFor="let b of bilties" (click)="selectBilty(b)" [style.background]="selectedBilty?.id === b.id ? '#F5F3FF' : 'transparent'" style="cursor: pointer;">
            <td>
              <strong style="color: var(--primary); font-size: 14px;">{{ b.biltyNumber }}</strong>
              <div style="font-size: 11px; color: var(--text-secondary); margin-top: 2px;">LR: {{ b.lrNumber }}</div>
              <div style="font-size: 10px; color: #059669; font-weight: 700;">EWB: {{ b.ewayBillNo }}</div>
            </td>
            <td>
              <span style="font-weight: 600; font-size: 13px;">{{ b.issueDate }}</span>
              <div style="font-size: 11px; color: var(--text-muted);">Pass: {{ b.eravannaPassNo }}</div>
            </td>
            <td>
              <strong style="display: block; font-size: 13px; color: var(--text-primary);">{{ b.consignorName }}</strong>
              <span style="font-size: 11px; color: var(--text-secondary);">↳ {{ b.consigneeName }}</span>
            </td>
            <td>
              <span class="badge" style="background: #E0E7FF; color: #3730A3;">{{ b.commodityType }}</span>
              <div style="font-size: 11px; color: var(--text-muted); margin-top: 3px;">HSN: {{ b.hsnCode }}</div>
            </td>
            <td>
              <strong>{{ b.netWeightMt }} MT Net</strong>
              <div style="font-size: 11px; color: var(--text-muted);">G: {{ b.grossWeightMt }} MT | T: {{ b.tareWeightMt }} MT</div>
              <div style="font-size: 10px; color: #0891B2;">Slip: {{ b.weighbridgeSlipNo }}</div>
            </td>
            <td>
              <strong style="color: var(--text-primary);">{{ b.vehicleNumber }}</strong>
              <div style="font-size: 11px; color: var(--text-secondary);">{{ b.driverName }}</div>
              <div style="font-size: 10px; color: var(--text-muted);">{{ b.driverDl }}</div>
            </td>
            <td>
              <strong style="color: #D97706;">₹ {{ b.balanceToPay | number:'1.2-2' }}</strong>
              <div style="font-size: 11px; color: var(--text-secondary);">Adv: ₹ {{ b.advancePaid | number:'1.2-2' }}</div>
              <span class="badge" style="background: #FEF3C7; color: #92400E; font-size: 9px;">{{ b.paymentMode }}</span>
            </td>
            <td>
              <span [ngClass]="getStatusBadgeClass(b.status)">{{ formatStatus(b.status) }}</span>
            </td>
            <td>
              <div style="display: flex; gap: 6px;">
                <button class="action-btn" title="View 3-Copy Bilty" (click)="open3CopyModal(b); $event.stopPropagation();">
                  <span class="material-icons" style="font-size: 18px; color: var(--primary);">receipt</span>
                </button>
                <button class="action-btn" title="Advance Stage" (click)="advanceStatus(b); $event.stopPropagation();">
                  <span class="material-icons" style="font-size: 18px; color: #059669;">fast_forward</span>
                </button>
              </div>
            </td>
          </tr>
        </tbody>
      </table>
    </div>

    <!-- CREATE BILTY MODAL -->
    <div *ngIf="showCreateModal" class="modal-overlay">
      <div class="modal-card" style="max-width: 900px;">
        <div class="modal-header">
          <div style="display: flex; align-items: center; gap: 10px;">
            <div style="background: var(--primary); color: white; width: 36px; height: 36px; border-radius: 8px; display: flex; align-items: center; justify-content: center;">
              <span class="material-icons">note_add</span>
            </div>
            <div>
              <h2 style="font-size: 18px; font-weight: 800; margin: 0;">Generate Generic Indian Bilty (Lorry Receipt / Consignment Note)</h2>
              <p style="font-size: 12px; color: var(--text-secondary); margin: 0;">Indian GST Rule 138 & Carriage by Road Act 2007 Compliant</p>
            </div>
          </div>
          <button class="close-btn" (click)="showCreateModal = false"><span class="material-icons">close</span></button>
        </div>

        <div class="modal-body" style="max-height: 70vh; overflow-y: auto; padding: 24px;">
          <!-- Section 1: GTA & Permit Info -->
          <div class="form-section-title">1. Transport Agency & Permit Documentation</div>
          <div style="display: grid; grid-template-columns: repeat(3, 1fr); gap: 16px; margin-bottom: 20px;">
            <div>
              <label class="form-label">Bilty / LR Number *</label>
              <input type="text" [(ngModel)]="newBilty.biltyNumber" class="form-control" />
            </div>
            <div>
              <label class="form-label">E-Way Bill Number *</label>
              <input type="text" [(ngModel)]="newBilty.ewayBillNo" class="form-control" placeholder="EWAY-2901-XXXX-XXXX" />
            </div>
            <div>
              <label class="form-label">Transit Pass / Dispatch Challan No *</label>
              <input type="text" [(ngModel)]="newBilty.eravannaPassNo" class="form-control" placeholder="DC-2026-XXXX" />
            </div>
          </div>

          <!-- Section 2: Consignor & Consignee -->
          <div class="form-section-title">2. Consignor (Shipper) & Consignee (Receiver)</div>
          <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 16px; margin-bottom: 20px;">
            <div style="background: #F8FAFC; border: 1px solid var(--border-light); border-radius: 10px; padding: 14px;">
              <strong style="display: block; font-size: 12px; color: var(--primary); text-transform: uppercase; margin-bottom: 8px;">Consignor (Shipper / Origin Plant)</strong>
              <div style="margin-bottom: 10px;">
                <label class="form-label">Consignor Business Name *</label>
                <input type="text" [(ngModel)]="newBilty.consignorName" class="form-control" />
              </div>
              <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 10px;">
                <div>
                  <label class="form-label">Consignor GSTIN *</label>
                  <input type="text" [(ngModel)]="newBilty.consignorGstin" class="form-control" />
                </div>
                <div>
                  <label class="form-label">Origin Facility / City *</label>
                  <input type="text" [(ngModel)]="newBilty.originLocation" class="form-control" />
                </div>
              </div>
            </div>

            <div style="background: #F8FAFC; border: 1px solid var(--border-light); border-radius: 10px; padding: 14px;">
              <strong style="display: block; font-size: 12px; color: #0891B2; text-transform: uppercase; margin-bottom: 8px;">Consignee (Receiver / Destination Warehouse)</strong>
              <div style="margin-bottom: 10px;">
                <label class="form-label">Consignee Business Name *</label>
                <input type="text" [(ngModel)]="newBilty.consigneeName" class="form-control" />
              </div>
              <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 10px;">
                <div>
                  <label class="form-label">Consignee GSTIN *</label>
                  <input type="text" [(ngModel)]="newBilty.consigneeGstin" class="form-control" />
                </div>
                <div>
                  <label class="form-label">Destination Location / City *</label>
                  <input type="text" [(ngModel)]="newBilty.destinationLocation" class="form-control" />
                </div>
              </div>
            </div>
          </div>

          <!-- Section 3: Commodity, Goods & Weighbridge -->
          <div class="form-section-title">3. Commodity Details & Weight Calculation</div>
          <div style="display: grid; grid-template-columns: repeat(4, 1fr); gap: 14px; margin-bottom: 20px;">
            <div>
              <label class="form-label">Commodity / Material *</label>
              <input type="text" [(ngModel)]="newBilty.commodityType" class="form-control" placeholder="e.g. FMCG Goods, Auto Parts, Bulk" />
            </div>
            <div>
              <label class="form-label">HSN Code *</label>
              <input type="text" [(ngModel)]="newBilty.hsnCode" class="form-control" placeholder="e.g. 8708, 3004, 2601" />
            </div>
            <div>
              <label class="form-label">Packaging / Units</label>
              <input type="text" [(ngModel)]="newBilty.mineralGrade" class="form-control" placeholder="e.g. 240 Cartons / Bulk Load" />
            </div>
            <div>
              <label class="form-label">Weighbridge Token / Slip</label>
              <input type="text" [(ngModel)]="newBilty.weighbridgeSlipNo" class="form-control" />
            </div>
          </div>

          <div style="display: grid; grid-template-columns: repeat(3, 1fr); gap: 14px; background: #EEF2FF; padding: 14px; border-radius: 10px; margin-bottom: 20px;">
            <div>
              <label class="form-label">Gross Weight (MT / Tons) *</label>
              <input type="number" step="0.01" [(ngModel)]="newBilty.grossWeightMt" (ngModelChange)="recalcWeightsAndFreight()" class="form-control" />
            </div>
            <div>
              <label class="form-label">Tare Weight (MT / Tons) *</label>
              <input type="number" step="0.01" [(ngModel)]="newBilty.tareWeightMt" (ngModelChange)="recalcWeightsAndFreight()" class="form-control" />
            </div>
            <div>
              <label class="form-label" style="color: var(--primary); font-weight: 800;">Net Charged Weight (MT)</label>
              <input type="number" [value]="newBilty.netWeightMt" disabled class="form-control" style="background: white; font-weight: 800; color: var(--primary);" />
            </div>
          </div>

          <!-- Section 4: Vehicle & Driver -->
          <div class="form-section-title">4. Vehicle, Driver & Carrier</div>
          <div style="display: grid; grid-template-columns: repeat(4, 1fr); gap: 14px; margin-bottom: 20px;">
            <div>
              <label class="form-label">Vehicle Number *</label>
              <input type="text" [(ngModel)]="newBilty.vehicleNumber" class="form-control" placeholder="KA-01-EQ-XXXX" />
            </div>
            <div>
              <label class="form-label">Vehicle Type</label>
              <select [(ngModel)]="newBilty.vehicleType" class="form-control">
                <option value="10-Tyre Heavy Truck">10-Tyre Heavy Truck</option>
                <option value="Container Trailer (32 Ft)">Container Trailer (32 Ft)</option>
                <option value="Multi-Axle Cargo Hauler">Multi-Axle Cargo Hauler</option>
                <option value="Closed Body E-Commerce Van">Closed Body E-Commerce Van</option>
              </select>
            </div>
            <div>
              <label class="form-label">Driver Full Name *</label>
              <input type="text" [(ngModel)]="newBilty.driverName" class="form-control" />
            </div>
            <div>
              <label class="form-label">Driver DL Number *</label>
              <input type="text" [(ngModel)]="newBilty.driverDl" class="form-control" />
            </div>
          </div>

          <!-- Section 5: Freight & Financial Breakdown -->
          <div class="form-section-title">5. Freight Charges, Advance & GTA GST Terms</div>
          <div style="display: grid; grid-template-columns: repeat(4, 1fr); gap: 14px; margin-bottom: 16px;">
            <div>
              <label class="form-label">Freight Rate (₹ / MT)</label>
              <input type="number" [(ngModel)]="newBilty.freightRatePerMt" (ngModelChange)="recalcWeightsAndFreight()" class="form-control" />
            </div>
            <div>
              <label class="form-label">Base Freight Total (₹)</label>
              <input type="number" [(ngModel)]="newBilty.baseFreightAmount" (ngModelChange)="recalcWeightsAndFreight()" class="form-control" />
            </div>
            <div>
              <label class="form-label">Hamali / Loading (₹)</label>
              <input type="number" [(ngModel)]="newBilty.hamaliLoadingCharges" (ngModelChange)="recalcWeightsAndFreight()" class="form-control" />
            </div>
            <div>
              <label class="form-label">Advance Paid (₹)</label>
              <input type="number" [(ngModel)]="newBilty.advancePaid" (ngModelChange)="recalcWeightsAndFreight()" class="form-control" />
            </div>
          </div>

          <div style="display: flex; justify-content: space-between; align-items: center; background: #FEF3C7; padding: 14px 20px; border-radius: 10px;">
            <div>
              <span style="font-size: 13px; font-weight: 700; color: #92400E; display: block;">Balance Payable on Delivery:</span>
              <strong style="font-size: 22px; color: #78350F;">₹ {{ newBilty.balanceToPay | number:'1.2-2' }}</strong>
            </div>
            <div style="text-align: right;">
              <span class="badge" style="background: #F59E0B; color: white; font-size: 11px;">GTA 5% GST REVERSE CHARGE (RCM)</span>
              <div style="font-size: 11px; color: #92400E; margin-top: 4px;">Payable by Consignor / Consignee under GST Notification 13/2017</div>
            </div>
          </div>
        </div>

        <div class="modal-footer">
          <button class="btn" style="background: #64748B;" (click)="showCreateModal = false">Cancel</button>
          <button class="btn" style="background: #059669;" (click)="saveNewBilty()">
            <span class="material-icons">check_circle</span> Issue Official Indian Bilty
          </button>
        </div>
      </div>
    </div>

    <!-- 3-COPY BILTY PRINT MODAL -->
    <div *ngIf="show3CopyModal && printBilty" class="modal-overlay">
      <div class="modal-card" style="max-width: 960px; max-height: 90vh; overflow-y: auto;">
        <div class="modal-header">
          <div style="display: flex; align-items: center; gap: 10px;">
            <span class="material-icons" style="color: var(--primary); font-size: 28px;">receipt_long</span>
            <div>
              <h2 style="font-size: 18px; font-weight: 800; margin: 0;">Official Indian Bilty (3-Copy Print Engine)</h2>
              <p style="font-size: 12px; color: var(--text-secondary); margin: 0;">Bilty No: <strong>{{ printBilty.biltyNumber }}</strong> | LR: <strong>{{ printBilty.lrNumber }}</strong></p>
            </div>
          </div>
          <div style="display: flex; gap: 8px;">
            <button class="btn" style="padding: 6px 14px; font-size: 12px;" onclick="window.print()">
              <span class="material-icons" style="font-size: 16px;">print</span> Print Documents
            </button>
            <button class="close-btn" (click)="show3CopyModal = false"><span class="material-icons">close</span></button>
          </div>
        </div>

        <div class="modal-body" style="padding: 24px;">
          <!-- Navigation Tabs for 3 Copies -->
          <div style="display: flex; gap: 10px; margin-bottom: 20px; border-bottom: 2px solid var(--border-light); padding-bottom: 8px;">
            <button (click)="activeCopyTab = 'consignor'" class="tab-btn" [class.active]="activeCopyTab === 'consignor'" style="border-bottom-color: #EC4899;">
              📄 Consignor Copy (Pink / Supplier)
            </button>
            <button (click)="activeCopyTab = 'consignee'" class="tab-btn" [class.active]="activeCopyTab === 'consignee'" style="border-bottom-color: #F59E0B;">
              📄 Consignee Copy (Yellow / Receiver)
            </button>
            <button (click)="activeCopyTab = 'transporter'" class="tab-btn" [class.active]="activeCopyTab === 'transporter'" style="border-bottom-color: #3B82F6;">
              📄 Transporter / Driver Copy (Blue)
            </button>
          </div>

          <!-- Printable Document Container -->
          <div class="bilty-sheet" [ngClass]="'sheet-' + activeCopyTab">
            <!-- Header -->
            <div style="display: flex; justify-content: space-between; border-bottom: 2px solid #0F172A; padding-bottom: 12px; margin-bottom: 12px;">
              <div>
                <h1 style="font-size: 20px; font-weight: 900; color: #0F172A; text-transform: uppercase; margin: 0;">{{ printBilty.transporterName }}</h1>
                <div style="font-size: 11px; color: #334155; font-weight: 600;">Goods Transport Agency (GTA) • National Freight Carriers</div>
                <div style="font-size: 11px; color: #475569;">GSTIN: <strong>{{ printBilty.transporterGstin }}</strong> | Registered Carrier under Carriage by Road Act 2007</div>
              </div>
              <div style="text-align: right;">
                <div class="copy-badge" [ngClass]="'badge-' + activeCopyTab">
                  {{ activeCopyTab.toUpperCase() }} COPY
                </div>
                <div style="font-size: 14px; font-weight: 800; color: #0F172A; margin-top: 4px;">LR No: {{ printBilty.lrNumber }}</div>
                <div style="font-size: 11px; color: #475569;">Date: <strong>{{ printBilty.issueDate }}</strong></div>
              </div>
            </div>

            <!-- E-Way Bill & Permit Ribbon -->
            <div style="display: flex; justify-content: space-between; background: #F1F5F9; padding: 8px 12px; font-size: 12px; margin-bottom: 14px; border-radius: 4px;">
              <div>E-Way Bill No: <strong>{{ printBilty.ewayBillNo }}</strong></div>
              <div>Dispatch / Permit Ref: <strong>{{ printBilty.eravannaPassNo }}</strong></div>
              <div>Weighbridge Slip: <strong>{{ printBilty.weighbridgeSlipNo }}</strong></div>
            </div>

            <!-- 2-Column Consignor / Consignee Table -->
            <div style="display: grid; grid-template-columns: 1fr 1fr; border: 1px solid #CBD5E1; margin-bottom: 14px;">
              <div style="padding: 10px; border-right: 1px solid #CBD5E1;">
                <div style="font-size: 10px; font-weight: 800; color: #64748B; text-transform: uppercase;">Consignor (From / Shipper)</div>
                <div style="font-size: 13px; font-weight: 800; color: #0F172A;">{{ printBilty.consignorName }}</div>
                <div style="font-size: 11px; color: #334155;">{{ printBilty.originLocation }}</div>
                <div style="font-size: 11px; font-weight: 700; color: #0F172A; margin-top: 4px;">GSTIN: {{ printBilty.consignorGstin }}</div>
              </div>
              <div style="padding: 10px;">
                <div style="font-size: 10px; font-weight: 800; color: #64748B; text-transform: uppercase;">Consignee (To / Receiver)</div>
                <div style="font-size: 13px; font-weight: 800; color: #0F172A;">{{ printBilty.consigneeName }}</div>
                <div style="font-size: 11px; color: #334155;">{{ printBilty.destinationLocation }}</div>
                <div style="font-size: 11px; font-weight: 700; color: #0F172A; margin-top: 4px;">GSTIN: {{ printBilty.consigneeGstin }}</div>
              </div>
            </div>

            <!-- Goods Description Table -->
            <table style="width: 100%; border-collapse: collapse; border: 1px solid #CBD5E1; font-size: 12px; margin-bottom: 14px;">
              <thead>
                <tr style="background: #E2E8F0; text-align: left;">
                  <th style="padding: 8px; border: 1px solid #CBD5E1;">Packages / Commodity</th>
                  <th style="padding: 8px; border: 1px solid #CBD5E1;">HSN Code</th>
                  <th style="padding: 8px; border: 1px solid #CBD5E1;">Packaging Details</th>
                  <th style="padding: 8px; border: 1px solid #CBD5E1;">Gross Wt</th>
                  <th style="padding: 8px; border: 1px solid #CBD5E1;">Tare Wt</th>
                  <th style="padding: 8px; border: 1px solid #CBD5E1;">Net Charged Wt</th>
                </tr>
              </thead>
              <tbody>
                <tr>
                  <td style="padding: 8px; border: 1px solid #CBD5E1;"><strong>{{ printBilty.commodityType }}</strong></td>
                  <td style="padding: 8px; border: 1px solid #CBD5E1;">{{ printBilty.hsnCode }}</td>
                  <td style="padding: 8px; border: 1px solid #CBD5E1;">{{ printBilty.mineralGrade }}</td>
                  <td style="padding: 8px; border: 1px solid #CBD5E1;">{{ printBilty.grossWeightMt }} MT</td>
                  <td style="padding: 8px; border: 1px solid #CBD5E1;">{{ printBilty.tareWeightMt }} MT</td>
                  <td style="padding: 8px; border: 1px solid #CBD5E1; font-weight: 800; color: #0F172A;">{{ printBilty.netWeightMt }} MT</td>
                </tr>
              </tbody>
            </table>

            <!-- Vehicle & Freight Summary -->
            <div style="display: grid; grid-template-columns: 1.2fr 1fr; gap: 14px; margin-bottom: 14px;">
              <div style="border: 1px solid #CBD5E1; padding: 10px; font-size: 11px;">
                <div style="font-weight: 800; text-transform: uppercase; color: #64748B; margin-bottom: 6px;">Vehicle & Driver Details</div>
                <div>Vehicle No: <strong>{{ printBilty.vehicleNumber }}</strong> ({{ printBilty.vehicleType }})</div>
                <div>Driver: <strong>{{ printBilty.driverName }}</strong> (Phone: {{ printBilty.driverPhone }})</div>
                <div>Driver DL: <strong>{{ printBilty.driverDl }}</strong></div>
                <div style="margin-top: 6px; color: #059669; font-weight: 700;">FASTag GPS Satellite Tracking Enabled</div>
              </div>

              <div style="border: 1px solid #CBD5E1; padding: 10px; font-size: 11px;">
                <div style="display: flex; justify-content: space-between; margin-bottom: 4px;">
                  <span>Base Freight ({{ printBilty.netWeightMt }} MT @ ₹{{ printBilty.freightRatePerMt }}):</span>
                  <strong>₹ {{ printBilty.baseFreightAmount | number:'1.2-2' }}</strong>
                </div>
                <div style="display: flex; justify-content: space-between; margin-bottom: 4px;">
                  <span>Hamali / Loading:</span>
                  <span>₹ {{ printBilty.hamaliLoadingCharges | number:'1.2-2' }}</span>
                </div>
                <div style="display: flex; justify-content: space-between; margin-bottom: 4px;">
                  <span>Bilty / LR Charges:</span>
                  <span>₹ {{ printBilty.biltyCharges | number:'1.2-2' }}</span>
                </div>
                <div style="display: flex; justify-content: space-between; margin-bottom: 4px; border-bottom: 1px dashed #CBD5E1; padding-bottom: 4px;">
                  <span>Advance Deducted:</span>
                  <span style="color: #DC2626;">- ₹ {{ printBilty.advancePaid | number:'1.2-2' }}</span>
                </div>
                <div style="display: flex; justify-content: space-between; font-size: 13px; font-weight: 900; color: #0F172A; margin-top: 4px;">
                  <span>Balance To-Pay:</span>
                  <span>₹ {{ printBilty.balanceToPay | number:'1.2-2' }}</span>
                </div>
              </div>
            </div>

            <!-- Statutory Notice & Signatures -->
            <div style="font-size: 10px; color: #64748B; border-top: 1px solid #CBD5E1; padding-top: 8px; margin-bottom: 24px;">
              <strong>GTA GST Statutory Notice:</strong> GST on goods transport agency service is payable by the recipient under Section 9(3) of CGST Act 2017 (5% Reverse Charge Mechanism - RCM). Goods transported at owner's risk as per Carriage by Road Act 2007.
            </div>

            <div style="display: grid; grid-template-columns: repeat(3, 1fr); text-align: center; font-size: 11px; color: #334155;">
              <div>
                <div style="height: 30px;"></div>
                <div style="border-top: 1px solid #94A3B8; padding-top: 4px; font-weight: 700;">Consignor Signature / Stamp</div>
              </div>
              <div>
                <div style="height: 30px;"></div>
                <div style="border-top: 1px solid #94A3B8; padding-top: 4px; font-weight: 700;">Driver / Transporter Signature</div>
              </div>
              <div>
                <div style="height: 30px;"></div>
                <div style="border-top: 1px solid #94A3B8; padding-top: 4px; font-weight: 700;">Consignee Stamp on Delivery</div>
              </div>
            </div>
          </div>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .stepper-container {
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding: 10px 0;
      overflow-x: auto;
    }
    .step {
      display: flex;
      flex-direction: column;
      align-items: center;
      text-align: center;
      min-width: 95px;
    }
    .step .circle {
      width: 36px;
      height: 36px;
      border-radius: 50%;
      background: #E2E8F0;
      color: #64748B;
      display: flex;
      align-items: center;
      justify-content: center;
      font-size: 16px;
      transition: all 0.2s ease;
    }
    .step.completed .circle {
      background: #059669;
      color: white;
    }
    .step.active .circle {
      background: var(--primary);
      color: white;
      box-shadow: 0 0 0 4px #DDD6FE;
    }
    .step-label {
      font-size: 11px;
      font-weight: 700;
      color: var(--text-primary);
      margin-top: 6px;
    }
    .step-sub {
      font-size: 9px;
      color: var(--text-muted);
    }
    .step-line {
      flex: 1;
      height: 3px;
      background: #E2E8F0;
      margin: 0 4px;
      margin-bottom: 24px;
    }
    .step-line.completed {
      background: #059669;
    }

    /* Modal Styles */
    .modal-overlay {
      position: fixed;
      top: 0; left: 0; right: 0; bottom: 0;
      background: rgba(15, 23, 42, 0.6);
      backdrop-filter: blur(4px);
      display: flex;
      align-items: center;
      justify-content: center;
      z-index: 1000;
      padding: 20px;
    }
    .modal-card {
      background: white;
      border-radius: 16px;
      width: 100%;
      box-shadow: 0 25px 50px -12px rgba(0, 0, 0, 0.25);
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
    .action-btn {
      background: #F1F5F9;
      border: 1px solid var(--border-light);
      border-radius: 6px;
      padding: 6px;
      cursor: pointer;
      display: inline-flex;
      align-items: center;
      justify-content: center;
    }
    .action-btn:hover {
      background: #E2E8F0;
    }

    /* 3-Copy Styles */
    .tab-btn {
      padding: 8px 16px;
      font-size: 12.5px;
      font-weight: 700;
      border: none;
      background: transparent;
      cursor: pointer;
      color: var(--text-secondary);
      border-bottom: 3px solid transparent;
    }
    .tab-btn.active {
      color: var(--text-primary);
    }
    .bilty-sheet {
      border: 2px solid #CBD5E1;
      border-radius: 8px;
      padding: 24px;
      background: white;
    }
    .sheet-consignor { border-top: 6px solid #EC4899; }
    .sheet-consignee { border-top: 6px solid #F59E0B; }
    .sheet-transporter { border-top: 6px solid #3B82F6; }
    
    .copy-badge {
      display: inline-block;
      font-size: 11px;
      font-weight: 900;
      padding: 4px 10px;
      border-radius: 4px;
      letter-spacing: 0.5px;
    }
    .badge-consignor { background: #FCE7F3; color: #BE185D; }
    .badge-consignee { background: #FEF3C7; color: #B45309; }
    .badge-transporter { background: #DBEAFE; color: #1D4ED8; }
  `]
})
export class BiltyManagementComponent implements OnInit {
  bilties: IndianBilty[] = [];
  selectedBilty: IndianBilty | null = null;
  showCreateModal = false;
  show3CopyModal = false;
  printBilty: IndianBilty | null = null;
  activeCopyTab: 'consignor' | 'consignee' | 'transporter' = 'consignor';

  newBilty: Partial<IndianBilty> = {
    biltyNumber: 'BLT-2026-IND-9045',
    lrNumber: 'LR-KA-2026-9045',
    ewayBillNo: 'EWAY-2901-7712-4491',
    eravannaPassNo: 'DC-2026-88192',
    issueDate: '2026-09-07',
    consignorName: 'Tata Motors Component Supply Ltd',
    consignorGstin: '29ABCDE1234F1Z5',
    originLocation: 'Bengaluru Peenya Logistics Hub (Karnataka)',
    consigneeName: 'Sanand Assembly Depot Complex',
    consigneeGstin: '24TATA9912G1Z8',
    destinationLocation: 'Sanand Industrial Zone, Ahmedabad (Gujarat)',
    transporterName: 'Royal Express Transport Fleet (GTA)',
    transporterGstin: '29AABCR9012F1ZB',
    commodityType: 'Automotive Assemblies & Precision Castings',
    hsnCode: '870829',
    mineralGrade: '18 Heavy Pallets (Secured Strapped)',
    grossWeightMt: 28.50,
    tareWeightMt: 12.20,
    netWeightMt: 16.30,
    weighbridgeSlipNo: 'WB-BLR-4410',
    vehicleNumber: 'KA-01-EQ-4491',
    vehicleType: '10-Tyre Heavy Truck',
    driverName: 'Ramesh Kumar',
    driverPhone: '+91 98765 43210',
    driverDl: 'DL-KA-2019-88123',
    freightRatePerMt: 2200,
    baseFreightAmount: 35860.00,
    hamaliLoadingCharges: 1400.00,
    biltyCharges: 250.00,
    tollSurcharge: 1200.00,
    advancePaid: 15000.00,
    balanceToPay: 23710.00,
    paymentMode: 'To Pay (5% GST RCM)',
    gstRcmApplicable: true,
    status: 'DISPATCHED'
  };

  constructor(private tmsService: TmsService) {}

  ngOnInit(): void {
    this.tmsService.getBilties().subscribe(data => {
      this.bilties = data;
      if (data.length > 0 && !this.selectedBilty) {
        this.selectedBilty = data[0];
      }
    });
  }

  selectBilty(bilty: IndianBilty): void {
    this.selectedBilty = bilty;
  }

  getTotalInTransitWeight(): number {
    return Math.round(this.bilties.reduce((acc, curr) => acc + (curr.netWeightMt || 0), 0) * 10) / 10;
  }

  getTotalPendingFreight(): number {
    return this.bilties.reduce((acc, curr) => acc + (curr.balanceToPay || 0), 0);
  }

  getDeliveredCount(): number {
    return this.bilties.filter(b => b.status === 'UNLOADED_POD' || b.status === 'SETTLED').length;
  }

  recalcWeightsAndFreight(): void {
    const gross = this.newBilty.grossWeightMt || 0;
    const tare = this.newBilty.tareWeightMt || 0;
    const net = Math.max(0, Math.round((gross - tare) * 100) / 100);
    this.newBilty.netWeightMt = net;

    const rate = this.newBilty.freightRatePerMt || 0;
    const base = Math.round(net * rate * 100) / 100;
    this.newBilty.baseFreightAmount = base;

    const hamali = this.newBilty.hamaliLoadingCharges || 0;
    const biltyChg = this.newBilty.biltyCharges || 250;
    const toll = this.newBilty.tollSurcharge || 0;
    const advance = this.newBilty.advancePaid || 0;

    const total = base + hamali + biltyChg + toll;
    this.newBilty.balanceToPay = Math.max(0, total - advance);
  }

  openCreateModal(): void {
    this.recalcWeightsAndFreight();
    this.showCreateModal = true;
  }

  saveNewBilty(): void {
    const created: IndianBilty = {
      ...this.newBilty as IndianBilty,
      id: 'blt-' + Date.now(),
      createdAt: new Date().toISOString()
    };
    this.tmsService.addBilty(created);
    this.selectedBilty = created;
    this.showCreateModal = false;
  }

  open3CopyModal(bilty: IndianBilty): void {
    this.printBilty = bilty;
    this.show3CopyModal = true;
  }

  advanceStatus(bilty: IndianBilty): void {
    const stages: IndianBilty['status'][] = [
      'DRAFT', 'WEIGHED', 'DISPATCHED', 'GEOFENCE_EXIT', 'IN_TRANSIT', 'CHECKPOINT_CLEARED', 'ARRIVED_DESTINATION', 'UNLOADED_POD', 'SETTLED'
    ];
    const currentIndex = stages.indexOf(bilty.status);
    if (currentIndex < stages.length - 1) {
      const nextStage = stages[currentIndex + 1];
      this.tmsService.updateBiltyStatus(bilty.id, nextStage);
      bilty.status = nextStage;
    }
  }

  isStepCompleted(status: IndianBilty['status'], stepNumber: number): boolean {
    const stagesOrder: { [key in IndianBilty['status']]: number } = {
      'DRAFT': 1,
      'WEIGHED': 2,
      'DISPATCHED': 3,
      'GEOFENCE_EXIT': 4,
      'IN_TRANSIT': 5,
      'CHECKPOINT_CLEARED': 6,
      'ARRIVED_DESTINATION': 6,
      'UNLOADED_POD': 7,
      'SETTLED': 8
    };
    return (stagesOrder[status] || 1) >= stepNumber;
  }

  formatStatus(status: IndianBilty['status']): string {
    return status.replace(/_/g, ' ');
  }

  getStatusBadgeClass(status: IndianBilty['status']): string {
    switch (status) {
      case 'IN_TRANSIT': return 'badge-transit';
      case 'GEOFENCE_EXIT': return 'badge-geofence';
      case 'UNLOADED_POD':
      case 'SETTLED': return 'badge-delivered';
      default: return 'badge-default';
    }
  }
}
