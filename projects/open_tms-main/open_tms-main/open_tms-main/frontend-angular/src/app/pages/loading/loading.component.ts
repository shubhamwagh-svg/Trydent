import { Component, OnInit } from '@angular/core';

export interface GateExitPass {
  id: string;
  exitPassNo: string; // e.g. GATE-EXIT-2026-9041
  issueTime: string;
  vehicleNumber: string;
  vehicleType: string;
  transporterName: string;
  driverName: string;
  driverDl: string;
  driverPhone: string;
  challanNumber: string;
  ewayBillNo: string;
  securitySealSerial: string;
  outboundTareWeightKg: number;
  grossWeightKg: number;
  netCargoWeightKg: number;
  stagingDock: string;
  securityGuardName: string;
  status: 'IN_STAGING' | 'SEAL_VERIFIED' | 'CLEARED_GATE';
}

@Component({
  selector: 'app-loading',
  template: `
    <div class="page-header">
      <div>
        <div style="display: flex; align-items: center; gap: 8px;">
          <span class="badge" style="background: #EEF2FF; color: var(--primary); font-size: 11px;">OUTBOUND DISPATCH & SECURITY</span>
          <span class="badge" style="background: #DCFCE7; color: #15803D; font-size: 11px;">CONTAINER SEAL VERIFICATION</span>
        </div>
        <h1 style="margin-top: 6px;">Outbound Staging, Loading & Security Gate Exit Pass</h1>
        <p class="page-subtitle">Dock staging verification, high-security container seal logging, exit tare weighbridge audit & official Gate Exit Pass issuance</p>
      </div>
      <div style="display: flex; gap: 10px;">
        <button class="btn" style="background: #059669;" (click)="openCreateModal()">
          <span class="material-icons">local_post_office</span> + Issue Gate Exit Pass
        </button>
      </div>
    </div>

    <!-- Quick Stats Cards -->
    <div class="card-grid" style="grid-template-columns: repeat(4, 1fr); margin-bottom: 24px;">
      <div class="card" style="border-left: 4px solid var(--primary); padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Total Gate Exit Passes</div>
        <div style="font-size: 26px; font-weight: 900; color: var(--text-primary); margin-top: 4px;">{{ exitPasses.length }} Passes</div>
        <div style="font-size: 11px; color: #059669; font-weight: 700;">100% Tamper Sealed</div>
      </div>
      <div class="card" style="border-left: 4px solid #059669; padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Vehicles Cleared Gate</div>
        <div style="font-size: 26px; font-weight: 900; color: #059669; margin-top: 4px;">{{ getClearedCount() }} Trucks</div>
        <div style="font-size: 11px; color: #059669; font-weight: 700;">On National Highway</div>
      </div>
      <div class="card" style="border-left: 4px solid #D97706; padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Currently in Staging</div>
        <div style="font-size: 26px; font-weight: 900; color: #D97706; margin-top: 4px;">{{ getInStagingCount() }} Trucks</div>
        <div style="font-size: 11px; color: #D97706; font-weight: 700;">Loading Underway</div>
      </div>
      <div class="card" style="border-left: 4px solid #0891B2; padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Total Dispatched Cargo</div>
        <div style="font-size: 26px; font-weight: 900; color: #0891B2; margin-top: 4px;">{{ getTotalCargoWeight() / 1000 | number:'1.1-1' }} MT</div>
        <div style="font-size: 11px; color: var(--text-muted); margin-top: 4px;">Exit Tare Validated</div>
      </div>
    </div>

    <!-- Exit Passes Table -->
    <div class="card" style="padding: 0; overflow: hidden;">
      <div style="padding: 16px 24px; border-bottom: 1px solid var(--border-light); background: #FAF5FF; display: flex; justify-content: space-between; align-items: center;">
        <h3 style="font-size: 16px; font-weight: 800; color: var(--text-primary); margin: 0; display: flex; align-items: center; gap: 8px;">
          <span class="material-icons" style="color: var(--primary);">verified</span>
          Official Security Gate Exit Passes & Vehicle Seal Manifests
        </h3>
        <span style="font-size: 13px; color: var(--text-secondary);">Showing <strong>{{ exitPasses.length }}</strong> exit passes</span>
      </div>

      <table class="data-table" style="margin-top: 0;">
        <thead>
          <tr>
            <th>Exit Pass ID & Time</th>
            <th>Vehicle No & Carrier</th>
            <th>Driver & DL</th>
            <th>Challan / E-Way Bill</th>
            <th>Security Seal Serial</th>
            <th>Exit Weighbridge Net</th>
            <th>Status</th>
            <th>Actions</th>
          </tr>
        </thead>
        <tbody>
          <tr *ngFor="let p of exitPasses">
            <td>
              <strong style="color: var(--primary); font-size: 14px;">{{ p.exitPassNo }}</strong>
              <div style="font-size: 11px; color: var(--text-muted); margin-top: 2px;">{{ p.issueTime }}</div>
              <span class="badge" style="background: #FEF3C7; color: #92400E; font-size: 9px; margin-top: 3px;">{{ p.stagingDock }}</span>
            </td>
            <td>
              <strong style="color: var(--text-primary); font-size: 14px;">{{ p.vehicleNumber }}</strong>
              <div style="font-size: 11px; color: var(--text-secondary);">{{ p.transporterName }}</div>
              <div style="font-size: 10px; color: var(--text-muted);">{{ p.vehicleType }}</div>
            </td>
            <td>
              <strong style="font-size: 13px;">{{ p.driverName }}</strong>
              <div style="font-size: 11px; color: var(--text-muted);">{{ p.driverDl }}</div>
              <div style="font-size: 10px; color: #0891B2;">{{ p.driverPhone }}</div>
            </td>
            <td>
              <strong style="font-size: 13px;">{{ p.challanNumber }}</strong>
              <div style="font-size: 10px; color: #059669; font-weight: 700;">EWB: {{ p.ewayBillNo }}</div>
            </td>
            <td>
              <div style="font-family: monospace; font-size: 12px; font-weight: 800; color: #B45309; background: #FEF3C7; padding: 4px 8px; border-radius: 4px; width: fit-content;">
                🔒 {{ p.securitySealSerial }}
              </div>
            </td>
            <td>
              <strong style="color: #059669; font-size: 14px;">{{ p.netCargoWeightKg | number }} Kg</strong>
              <div style="font-size: 10px; color: var(--text-muted);">Gross: {{ p.grossWeightKg | number }} Kg</div>
            </td>
            <td>
              <span [style.background]="p.status === 'CLEARED_GATE' ? '#DCFCE7' : '#FEF3C7'" [style.color]="p.status === 'CLEARED_GATE' ? '#15803D' : '#92400E'" class="badge">
                {{ formatStatus(p.status) }}
              </span>
            </td>
            <td>
              <button class="btn" style="padding: 6px 12px; font-size: 12px; background: #4F46E5;" (click)="openPrintModal(p)">
                <span class="material-icons" style="font-size: 15px;">print</span> Print Pass
              </button>
            </td>
          </tr>
        </tbody>
      </table>
    </div>

    <!-- CREATE GATE EXIT PASS MODAL (Corporate White UI) -->
    <div *ngIf="showCreateModal" class="modal-overlay">
      <div class="modal-card" style="max-width: 820px;">
        <div class="modal-header">
          <div style="display: flex; align-items: center; gap: 10px;">
            <div style="background: var(--primary-light); color: var(--primary); width: 38px; height: 38px; border-radius: 10px; display: flex; align-items: center; justify-content: center;">
              <span class="material-icons">local_post_office</span>
            </div>
            <div>
              <h2 style="font-size: 18px; font-weight: 800; color: var(--text-primary); margin: 0;">Issue Security Gate Exit Pass</h2>
              <p style="font-size: 12px; color: var(--text-secondary); margin: 0;">Verify security seal serial, record exit weighbridge scale & clear gate departure</p>
            </div>
          </div>
          <button class="close-btn" (click)="showCreateModal = false"><span class="material-icons">close</span></button>
        </div>

        <div class="modal-body" style="max-height: 70vh; overflow-y: auto; padding: 24px;">
          <!-- Section 1: Exit Pass Meta -->
          <div class="form-section-title">1. Exit Pass & Linked Dispatch Documents</div>
          <div style="display: grid; grid-template-columns: repeat(3, 1fr); gap: 14px; margin-bottom: 18px;">
            <div>
              <label class="form-label">Exit Pass ID *</label>
              <input type="text" [(ngModel)]="newPass.exitPassNo" class="form-control" />
            </div>
            <div>
              <label class="form-label">Delivery Challan No *</label>
              <input type="text" [(ngModel)]="newPass.challanNumber" class="form-control" />
            </div>
            <div>
              <label class="form-label">E-Way Bill Number *</label>
              <input type="text" [(ngModel)]="newPass.ewayBillNo" class="form-control" />
            </div>
          </div>

          <!-- Section 2: Vehicle & Security Seal -->
          <div class="form-section-title">2. Vehicle, Carrier & Security Container Seal</div>
          <div style="display: grid; grid-template-columns: repeat(3, 1fr); gap: 14px; margin-bottom: 18px;">
            <div>
              <label class="form-label">Vehicle Registration No *</label>
              <input type="text" [(ngModel)]="newPass.vehicleNumber" class="form-control" />
            </div>
            <div>
              <label class="form-label">Transporter Agency (GTA)</label>
              <input type="text" [(ngModel)]="newPass.transporterName" class="form-control" />
            </div>
            <div>
              <label class="form-label" style="color: #B45309; font-weight: 800;">Security Seal Serial No *</label>
              <input type="text" [(ngModel)]="newPass.securitySealSerial" class="form-control" placeholder="SEAL-IND-884912" />
            </div>
          </div>

          <!-- Section 3: Driver & Weighbridge Weight -->
          <div class="form-section-title">3. Driver & Exit Weighbridge Verification</div>
          <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 14px; margin-bottom: 18px;">
            <div>
              <label class="form-label">Driver Full Name *</label>
              <input type="text" [(ngModel)]="newPass.driverName" class="form-control" />
            </div>
            <div>
              <label class="form-label">Driver Commercial DL No *</label>
              <input type="text" [(ngModel)]="newPass.driverDl" class="form-control" />
            </div>
          </div>

          <div style="display: grid; grid-template-columns: repeat(3, 1fr); gap: 14px; background: #EEF2FF; padding: 16px; border-radius: 10px; margin-bottom: 18px;">
            <div>
              <label class="form-label">Gross Exit Weight (Kg) *</label>
              <input type="number" [(ngModel)]="newPass.grossWeightKg" (ngModelChange)="recalcExitNet()" class="form-control" style="background: white;" />
            </div>
            <div>
              <label class="form-label">Tare Weight (Kg) *</label>
              <input type="number" [(ngModel)]="newPass.outboundTareWeightKg" (ngModelChange)="recalcExitNet()" class="form-control" style="background: white;" />
            </div>
            <div>
              <label class="form-label" style="color: #059669; font-weight: 800;">Net Dispatched Cargo (Kg)</label>
              <input type="number" [value]="newPass.netCargoWeightKg" disabled class="form-control" style="background: white; font-weight: 800; color: #059669;" />
            </div>
          </div>

          <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 14px;">
            <div>
              <label class="form-label">Staging Dock Bay</label>
              <input type="text" [(ngModel)]="newPass.stagingDock" class="form-control" />
            </div>
            <div>
              <label class="form-label">Security Guard On-Duty *</label>
              <input type="text" [(ngModel)]="newPass.securityGuardName" class="form-control" />
            </div>
          </div>
        </div>

        <div class="modal-footer">
          <button class="btn" style="background: #F1F5F9; color: #475569;" (click)="showCreateModal = false">Cancel</button>
          <button class="btn" style="background: #059669;" (click)="saveExitPass()">
            <span class="material-icons">check_circle</span> Approve & Issue Security Exit Pass
          </button>
        </div>
      </div>
    </div>

    <!-- PRINT GATE EXIT PASS MODAL -->
    <div *ngIf="showPrintModal && printPass" class="modal-overlay">
      <div class="modal-card" style="max-width: 860px; max-height: 90vh; overflow-y: auto;">
        <div class="modal-header">
          <div style="display: flex; align-items: center; gap: 10px;">
            <span class="material-icons" style="color: var(--primary); font-size: 28px;">local_post_office</span>
            <div>
              <h2 style="font-size: 18px; font-weight: 800; margin: 0;">Official Security Gate Exit Pass</h2>
              <p style="font-size: 12px; color: var(--text-secondary); margin: 0;">Pass No: <strong>{{ printPass.exitPassNo }}</strong> | Vehicle: <strong>{{ printPass.vehicleNumber }}</strong></p>
            </div>
          </div>
          <div style="display: flex; gap: 8px;">
            <button class="btn" style="padding: 6px 14px; font-size: 12px; background: var(--primary);" onclick="window.print()">
              <span class="material-icons" style="font-size: 16px;">print</span> Print Pass
            </button>
            <button class="close-btn" (click)="showPrintModal = false"><span class="material-icons">close</span></button>
          </div>
        </div>

        <div class="modal-body" style="padding: 24px;">
          <div style="border: 2px solid #0F172A; padding: 24px; background: white; border-radius: 8px;">
            <div style="text-align: center; border-bottom: 2px solid #0F172A; padding-bottom: 12px; margin-bottom: 16px;">
              <h1 style="font-size: 20px; font-weight: 900; text-transform: uppercase; margin: 0;">SECURITY GATE EXIT PASS</h1>
              <div style="font-size: 12px; font-weight: 700; color: #475569; margin-top: 2px;">Warehouse Outbound Dispatch & Highway Clearance</div>
            </div>

            <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 16px; margin-bottom: 16px; font-size: 12px; border-bottom: 1px solid #CBD5E1; padding-bottom: 12px;">
              <div>
                <div>Exit Pass ID: <strong style="font-size: 14px; color: #0F172A;">{{ printPass.exitPassNo }}</strong></div>
                <div>Issued Time: <strong>{{ printPass.issueTime }}</strong></div>
                <div>Vehicle Number: <strong style="font-size: 14px;">{{ printPass.vehicleNumber }}</strong></div>
                <div>Carrier: <strong>{{ printPass.transporterName }}</strong></div>
              </div>
              <div style="text-align: right;">
                <div>Delivery Challan No: <strong>{{ printPass.challanNumber }}</strong></div>
                <div>E-Way Bill: <strong>{{ printPass.ewayBillNo }}</strong></div>
                <div>Security Seal: <strong style="color: #B45309;">{{ printPass.securitySealSerial }}</strong></div>
                <div>Driver: <strong>{{ printPass.driverName }}</strong> (DL: {{ printPass.driverDl }})</div>
              </div>
            </div>

            <!-- Weight Breakdown -->
            <div style="background: #F8FAFC; border: 1px solid #CBD5E1; padding: 14px; border-radius: 6px; margin-bottom: 20px; font-size: 12px; display: flex; justify-content: space-between;">
              <div>Gross Scale Wt: <strong>{{ printPass.grossWeightKg | number }} Kg</strong></div>
              <div>Tare Wt: <strong>{{ printPass.outboundTareWeightKg | number }} Kg</strong></div>
              <div>Net Verified Cargo: <strong style="color: #059669; font-size: 14px;">{{ printPass.netCargoWeightKg | number }} Kg</strong></div>
            </div>

            <div style="font-size: 11px; color: #475569; margin-bottom: 24px;">
              Security Clearance: Verified that container doors are locked and sealed with intact serial <strong>{{ printPass.securitySealSerial }}</strong>. Driver DL verified.
            </div>

            <div style="display: grid; grid-template-columns: repeat(3, 1fr); text-align: center; font-size: 11px; color: #334155; margin-top: 30px;">
              <div>
                <div style="height: 35px;"></div>
                <div style="border-top: 1px solid #94A3B8; padding-top: 4px; font-weight: 700;">Dock Loading Supervisor</div>
              </div>
              <div>
                <div style="height: 35px;"></div>
                <div style="border-top: 1px solid #94A3B8; padding-top: 4px; font-weight: 700;">Driver Receipt Signature</div>
              </div>
              <div>
                <div style="height: 35px;"></div>
                <div style="border-top: 1px solid #94A3B8; padding-top: 4px; font-weight: 700;">Gate Security Guard ({{ printPass.securityGuardName }})</div>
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
export class LoadingComponent implements OnInit {
  showCreateModal = false;
  showPrintModal = false;
  printPass: GateExitPass | null = null;

  exitPasses: GateExitPass[] = [
    {
      id: 'ep-1',
      exitPassNo: 'GATE-EXIT-2026-9041',
      issueTime: 'Today, 10:15 AM',
      vehicleNumber: 'KA-01-EQ-4491',
      vehicleType: '10-Tyre Heavy Truck',
      transporterName: 'Royal India Transports (GTA)',
      driverName: 'Ramesh Kumar',
      driverDl: 'DL-KA-2019-88123',
      driverPhone: '+91 98765 43210',
      challanNumber: 'DC-BLR-2026-9041',
      ewayBillNo: 'EWAY-2901-8841-9012',
      securitySealSerial: 'SEAL-IND-884912',
      grossWeightKg: 18500,
      outboundTareWeightKg: 14000,
      netCargoWeightKg: 4500,
      stagingDock: 'DOCK-A01',
      securityGuardName: 'Ramu Shankar',
      status: 'CLEARED_GATE'
    },
    {
      id: 'ep-2',
      exitPassNo: 'GATE-EXIT-2026-8812',
      issueTime: 'Today, 11:30 AM',
      vehicleNumber: 'MH-12-PQ-9876',
      vehicleType: 'Multi-Axle Trailer',
      transporterName: 'VRL Logistics Ltd',
      driverName: 'Suresh Patil',
      driverDl: 'DL-MH-2018-99412',
      driverPhone: '+91 91234 56789',
      challanNumber: 'DC-PUN-2026-8812',
      ewayBillNo: 'EWAY-2702-9912-4410',
      securitySealSerial: 'SEAL-IND-771204',
      grossWeightKg: 24900,
      outboundTareWeightKg: 16000,
      netCargoWeightKg: 8900,
      stagingDock: 'DOCK-B04',
      securityGuardName: 'Prakash Rao',
      status: 'IN_STAGING'
    }
  ];

  newPass: GateExitPass = {
    id: 'ep-' + Date.now(),
    exitPassNo: 'GATE-EXIT-2026-9045',
    issueTime: 'Today, 12:45 PM',
    vehicleNumber: 'KA-04-TR-9901',
    vehicleType: '10-Tyre Heavy Truck',
    transporterName: 'TCI Freight Logistics',
    driverName: 'Gurdeep Singh',
    driverDl: 'DL-KA-2020-44912',
    driverPhone: '+91 98441 55667',
    challanNumber: 'DC-2026-IND-9045',
    ewayBillNo: 'EWAY-2901-7712-4491',
    securitySealSerial: 'SEAL-IND-991244',
    grossWeightKg: 22400,
    outboundTareWeightKg: 16200,
    netCargoWeightKg: 6200,
    stagingDock: 'DOCK-A01',
    securityGuardName: 'Suresh Gowda',
    status: 'CLEARED_GATE'
  };

  constructor() {}

  ngOnInit(): void {}

  getClearedCount(): number {
    return this.exitPasses.filter(p => p.status === 'CLEARED_GATE').length;
  }

  getInStagingCount(): number {
    return this.exitPasses.filter(p => p.status === 'IN_STAGING' || p.status === 'SEAL_VERIFIED').length;
  }

  getTotalCargoWeight(): number {
    return this.exitPasses.reduce((acc, curr) => acc + curr.netCargoWeightKg, 0);
  }

  recalcExitNet(): void {
    const gross = this.newPass.grossWeightKg || 0;
    const tare = this.newPass.outboundTareWeightKg || 0;
    this.newPass.netCargoWeightKg = Math.max(0, gross - tare);
  }

  openCreateModal(): void {
    this.newPass.exitPassNo = 'GATE-EXIT-2026-' + Math.floor(1000 + Math.random() * 9000);
    this.newPass.securitySealSerial = 'SEAL-IND-' + Math.floor(100000 + Math.random() * 900000);
    this.recalcExitNet();
    this.showCreateModal = true;
  }

  saveExitPass(): void {
    this.exitPasses.unshift({ ...this.newPass, id: 'ep-' + Date.now() });
    this.showCreateModal = false;
  }

  openPrintModal(p: GateExitPass): void {
    this.printPass = p;
    this.showPrintModal = true;
  }

  formatStatus(status: GateExitPass['status']): string {
    return status.replace(/_/g, ' ');
  }
}
