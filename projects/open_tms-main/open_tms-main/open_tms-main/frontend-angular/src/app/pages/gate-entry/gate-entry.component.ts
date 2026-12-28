import { Component, OnInit } from '@angular/core';

export interface GateEntryLog {
  id: string;
  tokenNo: string;
  vehicleNo: string;
  transporterName: string;
  driverName: string;
  driverDl: string;
  driverPhone: string;
  grossWeightKg: number;
  tareWeightKg: number;
  netWeightKg: number;
  dockNumber: string;
  entryTime: string;
  exitTime?: string;
  purpose: 'INBOUND_UNLOAD' | 'OUTBOUND_LOAD' | 'MAINTENANCE';
  status: 'GATE_ENTERED' | 'WEIGHED_GROSS' | 'AT_DOCK' | 'WEIGHED_TARE' | 'EXIT_CLEARED';
}

@Component({
  selector: 'app-gate-entry',
  template: `
    <div class="page-header">
      <div>
        <div style="display: flex; align-items: center; gap: 8px;">
          <span class="badge" style="background: #EEF2FF; color: var(--primary); font-size: 11px;">SECURITY & WEIGHBRIDGE STATION</span>
          <span class="badge" style="background: #DCFCE7; color: #15803D; font-size: 11px;">RFID & AUTOMATED SCALES</span>
        </div>
        <h1 style="margin-top: 6px;">Live Security Gate Entry & Weighbridge Station</h1>
        <p class="page-subtitle">Security token issuance, automated gross/tare weighbridge logging, driver KYC verification & dock assignment</p>
      </div>
      <div style="display: flex; gap: 10px;">
        <button class="btn" style="background: var(--primary);" (click)="openCreateModal()">
          <span class="material-icons">door_sliding</span> + Issue Security Gate Token
        </button>
      </div>
    </div>

    <!-- Quick Stats Cards -->
    <div class="card-grid" style="grid-template-columns: repeat(4, 1fr); margin-bottom: 24px;">
      <div class="card" style="border-left: 4px solid var(--primary); padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Vehicles Inside Yard</div>
        <div style="font-size: 26px; font-weight: 900; color: var(--text-primary); margin-top: 4px;">{{ getActiveInsideCount() }} Trucks</div>
        <div style="font-size: 11px; color: #059669; font-weight: 700;">Live Security Tokens</div>
      </div>
      <div class="card" style="border-left: 4px solid #0891B2; padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Total Weighbridge Net Cargo</div>
        <div style="font-size: 26px; font-weight: 900; color: #0891B2; margin-top: 4px;">{{ getTotalNetCargoWeight() / 1000 | number:'1.1-1' }} MT</div>
        <div style="font-size: 11px; color: var(--text-muted); margin-top: 4px;">Audited Gross - Tare</div>
      </div>
      <div class="card" style="border-left: 4px solid #D97706; padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Active Unloading Docks</div>
        <div style="font-size: 26px; font-weight: 900; color: #D97706; margin-top: 4px;">4 Docks In-Use</div>
        <div style="font-size: 11px; color: #D97706; font-weight: 700;">Average TAT: 38 Mins</div>
      </div>
      <div class="card" style="border-left: 4px solid #059669; padding: 18px 20px;">
        <div style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Exit Gate Passes Cleared</div>
        <div style="font-size: 26px; font-weight: 900; color: #059669; margin-top: 4px;">{{ getExitClearedCount() }} Trucks</div>
        <div style="font-size: 11px; color: #059669; font-weight: 700;">100% Weighed Out</div>
      </div>
    </div>

    <!-- Live Gate Tokens Table -->
    <div class="card" style="padding: 0; overflow: hidden;">
      <div style="padding: 16px 24px; border-bottom: 1px solid var(--border-light); background: #FAF5FF; display: flex; justify-content: space-between; align-items: center;">
        <h3 style="font-size: 16px; font-weight: 800; color: var(--text-primary); margin: 0; display: flex; align-items: center; gap: 8px;">
          <span class="material-icons" style="color: var(--primary);">scale</span>
          Live Security Gate Tokens & Weighbridge Telemetry Logs
        </h3>
        <span style="font-size: 13px; color: var(--text-secondary);">Showing <strong>{{ entries.length }}</strong> gate logs</span>
      </div>

      <table class="data-table" style="margin-top: 0;">
        <thead>
          <tr>
            <th>Security Token No</th>
            <th>Vehicle No & Carrier</th>
            <th>Driver Name & DL</th>
            <th>Gross Weight (Kg)</th>
            <th>Tare Weight (Kg)</th>
            <th>Net Weight (Kg)</th>
            <th>Assigned Dock</th>
            <th>Current Stage</th>
            <th>Actions</th>
          </tr>
        </thead>
        <tbody>
          <tr *ngFor="let e of entries">
            <td>
              <strong style="color: var(--primary); font-size: 14px;">{{ e.tokenNo }}</strong>
              <div style="font-size: 11px; color: var(--text-muted); margin-top: 2px;">Entered: {{ e.entryTime }}</div>
              <span class="badge" style="background: #EEF2FF; color: var(--primary); font-size: 9px; margin-top: 4px;">{{ e.purpose }}</span>
            </td>
            <td>
              <strong style="color: var(--text-primary); font-size: 14px;">{{ e.vehicleNo }}</strong>
              <div style="font-size: 11px; color: var(--text-secondary);">{{ e.transporterName }}</div>
            </td>
            <td>
              <strong style="font-size: 13px;">{{ e.driverName }}</strong>
              <div style="font-size: 11px; color: var(--text-muted);">{{ e.driverDl }}</div>
              <div style="font-size: 10px; color: #0891B2;">{{ e.driverPhone }}</div>
            </td>
            <td><strong>{{ e.grossWeightKg | number }} Kg</strong></td>
            <td><span style="color: var(--text-secondary);">{{ e.tareWeightKg | number }} Kg</span></td>
            <td>
              <strong style="color: #059669; font-size: 14px;">{{ e.netWeightKg | number }} Kg</strong>
              <div style="font-size: 10px; color: #059669; font-weight: 700;">({{ e.netWeightKg / 1000 | number:'1.2-2' }} MT)</div>
            </td>
            <td>
              <span class="badge" style="background: #FEF3C7; color: #92400E; font-size: 11px; font-weight: 800;">
                {{ e.dockNumber }}
              </span>
            </td>
            <td>
              <span [style.background]="getStatusBadgeBg(e.status)" [style.color]="getStatusBadgeColor(e.status)" class="badge">
                {{ formatStatus(e.status) }}
              </span>
            </td>
            <td>
              <button class="btn" style="padding: 6px 12px; font-size: 12px; background: #059669;" (click)="advanceStage(e)">
                <span class="material-icons" style="font-size: 15px;">fast_forward</span> Next Flow
              </button>
            </td>
          </tr>
        </tbody>
      </table>
    </div>

    <!-- ISSUE SECURITY GATE TOKEN MODAL (Corporate White UI) -->
    <div *ngIf="showCreateModal" class="modal-overlay">
      <div class="modal-card">
        <div class="modal-header">
          <div style="display: flex; align-items: center; gap: 10px;">
            <div style="background: var(--primary-light); color: var(--primary); width: 38px; height: 38px; border-radius: 10px; display: flex; align-items: center; justify-content: center;">
              <span class="material-icons">door_sliding</span>
            </div>
            <div>
              <h2 style="font-size: 18px; font-weight: 800; color: var(--text-primary); margin: 0;">Issue Security Gate Entry Token</h2>
              <p style="font-size: 12px; color: var(--text-secondary); margin: 0;">Weighbridge scale recording, driver identity verification & dock assignment</p>
            </div>
          </div>
          <button class="close-btn" (click)="showCreateModal = false"><span class="material-icons">close</span></button>
        </div>

        <div class="modal-body" style="max-height: 70vh; overflow-y: auto; padding: 24px;">
          <!-- Section 1: Gate Token -->
          <div class="form-section-title">1. Token & Vehicle Identification</div>
          <div style="display: grid; grid-template-columns: repeat(3, 1fr); gap: 14px; margin-bottom: 18px;">
            <div>
              <label class="form-label">Gate Token Number *</label>
              <input type="text" [(ngModel)]="newEntry.tokenNo" class="form-control" />
            </div>
            <div>
              <label class="form-label">Vehicle Registration No *</label>
              <input type="text" [(ngModel)]="newEntry.vehicleNo" class="form-control" placeholder="KA-01-EQ-4491" />
            </div>
            <div>
              <label class="form-label">Gate Entry Purpose</label>
              <select [(ngModel)]="newEntry.purpose" class="form-control">
                <option value="INBOUND_UNLOAD">Inbound Goods Receiving (Unloading)</option>
                <option value="OUTBOUND_LOAD">Outbound Dispatch (Loading)</option>
                <option value="MAINTENANCE">Yard Maintenance</option>
              </select>
            </div>
          </div>

          <!-- Section 2: Driver & Carrier -->
          <div class="form-section-title">2. Driver & Transport Carrier</div>
          <div style="display: grid; grid-template-columns: repeat(3, 1fr); gap: 14px; margin-bottom: 18px;">
            <div>
              <label class="form-label">Transporter Agency (GTA) *</label>
              <input type="text" [(ngModel)]="newEntry.transporterName" class="form-control" placeholder="Royal India Transports (GTA)" />
            </div>
            <div>
              <label class="form-label">Driver Full Name *</label>
              <input type="text" [(ngModel)]="newEntry.driverName" class="form-control" placeholder="Ramesh Kumar" />
            </div>
            <div>
              <label class="form-label">Driver Commercial DL No *</label>
              <input type="text" [(ngModel)]="newEntry.driverDl" class="form-control" placeholder="DL-KA-2019-88123" />
            </div>
          </div>

          <!-- Section 3: Weighbridge Gross/Tare & Dock -->
          <div class="form-section-title">3. Weighbridge Scale Logging & Dock Assignment</div>
          <div style="display: grid; grid-template-columns: repeat(3, 1fr); gap: 14px; background: #EEF2FF; padding: 16px; border-radius: 10px; margin-bottom: 18px;">
            <div>
              <label class="form-label" style="color: var(--primary); font-weight: 800;">Gross Weight (Kg) *</label>
              <input type="number" [(ngModel)]="newEntry.grossWeightKg" (ngModelChange)="recalcNetWeight()" class="form-control" style="background: white;" />
            </div>
            <div>
              <label class="form-label" style="color: var(--primary); font-weight: 800;">Tare Weight (Kg) *</label>
              <input type="number" [(ngModel)]="newEntry.tareWeightKg" (ngModelChange)="recalcNetWeight()" class="form-control" style="background: white;" />
            </div>
            <div>
              <label class="form-label" style="color: #059669; font-weight: 800;">Net Cargo Weight (Kg)</label>
              <input type="number" [value]="newEntry.netWeightKg" disabled class="form-control" style="background: white; font-weight: 800; color: #059669;" />
            </div>
          </div>

          <div>
            <label class="form-label">Assign Warehouse Dock Number *</label>
            <select [(ngModel)]="newEntry.dockNumber" class="form-control">
              <option value="DOCK-A01">DOCK-A01 (FMCG High-Velocity Bay)</option>
              <option value="DOCK-A02">DOCK-A02 (Automotive Heavy Bay)</option>
              <option value="DOCK-B01">DOCK-B01 (Pharmaceutical Cold Chamber)</option>
              <option value="DOCK-B04">DOCK-B04 (Bulk Material Siding)</option>
            </select>
          </div>
        </div>

        <div class="modal-footer">
          <button class="btn" style="background: #F1F5F9; color: #475569;" (click)="showCreateModal = false">Cancel</button>
          <button class="btn" style="background: #059669;" (click)="saveGateEntry()">
            <span class="material-icons">check_circle</span> Print Gate Token & Issue Entry Pass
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
export class GateEntryComponent implements OnInit {
  showCreateModal = false;

  entries: GateEntryLog[] = [
    {
      id: 'ge-1',
      tokenNo: 'TOKEN-2026-BLR-001',
      vehicleNo: 'KA-01-EQ-4491',
      transporterName: 'Royal India Transports (GTA)',
      driverName: 'Ramesh Kumar',
      driverDl: 'DL-KA-2019-88123',
      driverPhone: '+91 98765 43210',
      grossWeightKg: 18500,
      tareWeightKg: 14000,
      netWeightKg: 4500,
      dockNumber: 'DOCK-A01',
      entryTime: '08:45 AM Today',
      purpose: 'INBOUND_UNLOAD',
      status: 'AT_DOCK'
    },
    {
      id: 'ge-2',
      tokenNo: 'TOKEN-2026-BLR-002',
      vehicleNo: 'MH-12-PQ-9876',
      transporterName: 'VRL Logistics Ltd',
      driverName: 'Suresh Patil',
      driverDl: 'DL-MH-2018-99412',
      driverPhone: '+91 91234 56789',
      grossWeightKg: 24900,
      tareWeightKg: 16000,
      netWeightKg: 8900,
      dockNumber: 'DOCK-B04',
      entryTime: '10:15 AM Today',
      purpose: 'OUTBOUND_LOAD',
      status: 'WEIGHED_GROSS'
    },
    {
      id: 'ge-3',
      tokenNo: 'TOKEN-2026-BLR-003',
      vehicleNo: 'OD-09-EQ-4491',
      transporterName: 'Mahanadi Express Logistics',
      driverName: 'Rajesh Mohanty',
      driverDl: 'DL-OD-2019-88123',
      driverPhone: '+91 98610 12345',
      grossWeightKg: 48500,
      tareWeightKg: 16200,
      netWeightKg: 32300,
      dockNumber: 'DOCK-A02',
      entryTime: 'Yesterday, 16:30 PM',
      exitTime: 'Yesterday, 18:15 PM',
      purpose: 'INBOUND_UNLOAD',
      status: 'EXIT_CLEARED'
    }
  ];

  newEntry: GateEntryLog = {
    id: 'ge-' + Date.now(),
    tokenNo: 'TOKEN-2026-BLR-004',
    vehicleNo: 'KA-04-TR-9901',
    transporterName: 'TCI Freight Logistics',
    driverName: 'Gurdeep Singh',
    driverDl: 'DL-KA-2020-44912',
    driverPhone: '+91 98441 55667',
    grossWeightKg: 22400,
    tareWeightKg: 16200,
    netWeightKg: 6200,
    dockNumber: 'DOCK-A01',
    entryTime: 'Just now',
    purpose: 'INBOUND_UNLOAD',
    status: 'GATE_ENTERED'
  };

  constructor() {}

  ngOnInit(): void {}

  getActiveInsideCount(): number {
    return this.entries.filter(e => e.status !== 'EXIT_CLEARED').length;
  }

  getTotalNetCargoWeight(): number {
    return this.entries.reduce((acc, curr) => acc + curr.netWeightKg, 0);
  }

  getExitClearedCount(): number {
    return this.entries.filter(e => e.status === 'EXIT_CLEARED').length;
  }

  recalcNetWeight(): void {
    const gross = this.newEntry.grossWeightKg || 0;
    const tare = this.newEntry.tareWeightKg || 0;
    this.newEntry.netWeightKg = Math.max(0, gross - tare);
  }

  openCreateModal(): void {
    this.newEntry.tokenNo = 'TOKEN-2026-BLR-' + Math.floor(100 + Math.random() * 900);
    this.recalcNetWeight();
    this.showCreateModal = true;
  }

  saveGateEntry(): void {
    this.entries.unshift({ ...this.newEntry, id: 'ge-' + Date.now() });
    this.showCreateModal = false;
  }

  advanceStage(e: GateEntryLog): void {
    const stages: GateEntryLog['status'][] = [
      'GATE_ENTERED', 'WEIGHED_GROSS', 'AT_DOCK', 'WEIGHED_TARE', 'EXIT_CLEARED'
    ];
    const currentIndex = stages.indexOf(e.status);
    if (currentIndex < stages.length - 1) {
      e.status = stages[currentIndex + 1];
    }
  }

  formatStatus(status: GateEntryLog['status']): string {
    return status.replace(/_/g, ' ');
  }

  getStatusBadgeBg(status: GateEntryLog['status']): string {
    switch (status) {
      case 'AT_DOCK': return '#FEF3C7';
      case 'WEIGHED_GROSS':
      case 'WEIGHED_TARE': return '#E0E7FF';
      case 'EXIT_CLEARED': return '#DCFCE7';
      default: return '#F1F5F9';
    }
  }

  getStatusBadgeColor(status: GateEntryLog['status']): string {
    switch (status) {
      case 'AT_DOCK': return '#92400E';
      case 'WEIGHED_GROSS':
      case 'WEIGHED_TARE': return '#3730A3';
      case 'EXIT_CLEARED': return '#15803D';
      default: return '#475569';
    }
  }
}
