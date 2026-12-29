import { Component, OnInit } from '@angular/core';
import { TmsService, LiveShipmentTracking } from '../../services/tms.service';

@Component({
  selector: 'app-workflow',
  template: `
    <div class="page-header">
      <div>
        <h1>End-to-End Indian Logistics Hub & Telematics</h1>
        <p class="page-subtitle">Real-world Indian Logistics Flow: Gate Weighbridge → Mandatory Pre-Shipment Bilty & E-Way Bill → Auto-Dispatch & FASTag Tracking</p>
      </div>
      <div style="display: flex; gap: 12px;">
        <button class="btn" style="background: var(--primary);" (click)="showGstCalcModal = true">
          <span class="material-icons">calculate</span> GST 5% RCM Calculator
        </button>
        <button class="btn" (click)="openPreShipmentBiltyModal()">
          <span class="material-icons">description</span>
          1. Issue Pre-Shipment Bilty & Dispatch Truck
        </button>
      </div>
    </div>

    <!-- Live FASTag & GPS Tracking Light Card Banner -->
    <div class="card" style="margin-bottom: 24px; border-left: 5px solid var(--accent-cyan);">
      <div style="display: flex; align-items: center; justify-content: space-between; margin-bottom: 16px;">
        <div style="display: flex; align-items: center; gap: 10px;">
          <span class="material-icons" style="color: var(--accent-cyan); font-size: 26px;">sensors</span>
          <div>
            <h3 style="font-size: 17px; font-weight: 800; color: var(--text-primary);">Live NHAI FASTag Highway Telematics Stream</h3>
            <p style="font-size: 12px; color: var(--text-secondary);">Real-time satellite GPS tracking across Indian National Highways</p>
          </div>
        </div>
        <span class="badge">3 TRUCKS ACTIVE ON HIGHWAYS</span>
      </div>

      <div style="display: grid; grid-template-columns: repeat(auto-fit, minmax(280px, 1fr)); gap: 16px;">
        <div *ngFor="let s of liveShipments" style="background: #F8FAFC; border: 1px solid var(--border-light); border-radius: 12px; padding: 14px;">
          <div style="display: flex; justify-content: space-between; font-size: 12.5px; margin-bottom: 6px;">
            <strong style="color: var(--primary);">{{ s.vehicleNo }} ({{ s.transporterName }})</strong>
            <span style="color: var(--accent-emerald); font-weight: 800;">{{ s.speedKmH }} km/h</span>
          </div>
          <div style="font-size: 13px; font-weight: 700; color: var(--text-primary); margin-bottom: 4px;">{{ s.origin }} → {{ s.destination }}</div>
          <div style="font-size: 12px; color: var(--text-secondary);">📍 {{ s.lastTollPlaza }} (ETA: {{ s.etaHours }} hrs)</div>
          <div style="background: #E2E8F0; height: 6px; border-radius: 3px; margin-top: 10px; overflow: hidden;">
            <div [style.width.%]="s.progressPercent" style="background: var(--primary); height: 100%;"></div>
          </div>
        </div>
      </div>
    </div>

    <!-- 5 Stage Pipeline White Cards -->
    <div class="card-grid" style="margin-bottom: 24px;">
      <div class="card" style="border-left: 4px solid var(--primary);">
        <div style="display: flex; justify-content: space-between; align-items: center; margin-bottom: 8px;">
          <span style="font-size: 11px; font-weight: 800; color: var(--primary); text-transform: uppercase;">Stage 1</span>
          <span class="material-icons" style="color: var(--primary);">receipt_long</span>
        </div>
        <h3 style="font-size: 16px; font-weight: 800; color: var(--text-primary);">Sales Order & HSN Coding</h3>
        <p style="color: var(--text-secondary); font-size: 13px; margin: 8px 0;">Customer sales booking with GSTIN validation & HSN 3002.90 mapping.</p>
        <div style="font-size: 12px; background: #EEF2FF; padding: 8px 12px; border-radius: 6px; font-weight: 700; color: var(--primary);">
          ORD-2026-BLR-8841 (ABC Pharma India)
        </div>
      </div>

      <div class="card" style="border-left: 4px solid var(--accent-amber);">
        <div style="display: flex; justify-content: space-between; align-items: center; margin-bottom: 8px;">
          <span style="font-size: 11px; font-weight: 800; color: var(--accent-amber); text-transform: uppercase;">Stage 2</span>
          <span class="material-icons" style="color: var(--accent-amber);">scale</span>
        </div>
        <h3 style="font-size: 16px; font-weight: 800; color: var(--text-primary);">Gate Security & Weighbridge</h3>
        <p style="color: var(--text-secondary); font-size: 13px; margin: 8px 0;">Gross weight vs Tare weight logging. Automated net cargo calculation.</p>
        <div style="font-size: 12px; background: #FEF3C7; padding: 8px 12px; border-radius: 6px; font-weight: 700; color: #92400E;">
          Gross: 18,500 Kg | Tare: 14,000 Kg → Net: 4,500 Kg
        </div>
      </div>

      <div class="card" style="border-left: 4px solid var(--accent-emerald);">
        <div style="display: flex; justify-content: space-between; align-items: center; margin-bottom: 8px;">
          <span style="font-size: 11px; font-weight: 800; color: var(--accent-emerald); text-transform: uppercase;">Stage 3</span>
          <span class="material-icons" style="color: var(--accent-emerald);">description</span>
        </div>
        <h3 style="font-size: 16px; font-weight: 800; color: var(--text-primary);">Legal GTA Bilty & E-Way Bill</h3>
        <p style="color: var(--text-secondary); font-size: 13px; margin: 8px 0;">GST Rule 138 3-copy legal consignment note with E-Way Bill Part-B update.</p>
        <div style="font-size: 12px; background: #DCFCE7; padding: 8px 12px; border-radius: 6px; font-weight: 700; color: #166534;">
          LR-BLR-2026-9041 (E-Way: 2901-8841-9012)
        </div>
      </div>

      <div class="card" style="border-left: 4px solid #8B5CF6;">
        <div style="display: flex; justify-content: space-between; align-items: center; margin-bottom: 8px;">
          <span style="font-size: 11px; font-weight: 800; color: #8B5CF6; text-transform: uppercase;">Stage 4</span>
          <span class="material-icons" style="color: #8B5CF6;">qr_code_scanner</span>
        </div>
        <h3 style="font-size: 16px; font-weight: 800; color: var(--text-primary);">WMS RF Scanner & Packing</h3>
        <p style="color: var(--text-secondary); font-size: 13px; margin: 8px 0;">Mobile handheld RF scanner FIFO stock picking & shipping carton labels.</p>
        <div style="font-size: 12px; background: #F3E8FF; padding: 8px 12px; border-radius: 6px; font-weight: 700; color: #6B21A8;">
          Bin: Z1-A03-R02-B11 (240 / 240 Packed)
        </div>
      </div>
    </div>

    <!-- Active Dispatched Shipments White Data Table -->
    <div class="card">
      <h3 style="font-size: 16px; font-weight: 800; color: var(--text-primary); margin-bottom: 16px;">Active Dispatched Shipments (Pre-Shipment Bilty Linked)</h3>
      <table class="data-table" style="margin-top: 0;">
        <thead>
          <tr>
            <th>Shipment Ref</th>
            <th>Pre-Shipment Bilty No</th>
            <th>Vehicle No</th>
            <th>Transporter</th>
            <th>Route</th>
            <th>FASTag Toll Plaza</th>
            <th>Status</th>
          </tr>
        </thead>
        <tbody>
          <tr *ngFor="let s of liveShipments">
            <td><strong>{{ s.shipmentNumber }}</strong></td>
            <td><strong style="color: var(--primary);">{{ s.lrNumber }}</strong></td>
            <td>{{ s.vehicleNo }}</td>
            <td>{{ s.transporterName }}</td>
            <td>{{ s.origin }} → {{ s.destination }}</td>
            <td>{{ s.lastTollPlaza }}</td>
            <td><span style="color: var(--accent-emerald); font-weight: 700;">{{ s.status }}</span></td>
          </tr>
        </tbody>
      </table>
    </div>

    <!-- Pre-Shipment Bilty Modal -->
    <div *ngIf="showPreShipmentBiltyModal" style="position: fixed; inset: 0; background: rgba(15,23,42,0.6); backdrop-filter: blur(4px); display: flex; align-items: center; justify-content: center; z-index: 1000; padding: 20px;">
      <div style="background: #FFFFFF; color: #0F172A; padding: 30px; border-radius: 16px; max-width: 700px; width: 100%; box-shadow: var(--shadow-lg); border: 1px solid var(--border-light);">
        <div style="border-bottom: 2px solid #E2E8F0; padding-bottom: 12px; margin-bottom: 16px; display: flex; justify-content: space-between; align-items: center;">
          <div>
            <h2 style="margin: 0; font-size: 20px; font-weight: 900; color: var(--primary);">PRE-SHIPMENT LEGAL LORRY RECEIPT (BILTY)</h2>
            <p style="margin: 2px 0 0; font-size: 12px; color: var(--text-secondary);">Mandatory Legal Consignment Document Required Before Truck Departure</p>
          </div>
          <button (click)="showPreShipmentBiltyModal = false" style="background: none; border: none; font-size: 24px; cursor: pointer; color: var(--text-secondary);">✕</button>
        </div>

        <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 14px; font-size: 12.5px; margin-bottom: 16px;">
          <div>
            <label style="font-weight: 700; color: var(--text-secondary); display: block; margin-bottom: 4px;">Bilty / LR Number:</label>
            <input type="text" [(ngModel)]="biltyForm.lrNumber" style="width: 100%; padding: 8px; border: 1px solid var(--border-light); border-radius: 8px;" />
          </div>
          <div>
            <label style="font-weight: 700; color: var(--text-secondary); display: block; margin-bottom: 4px;">Vehicle Registration No:</label>
            <input type="text" [(ngModel)]="biltyForm.vehicleNo" style="width: 100%; padding: 8px; border: 1px solid var(--border-light); border-radius: 8px;" />
          </div>
          <div>
            <label style="font-weight: 700; color: var(--text-secondary); display: block; margin-bottom: 4px;">Driver Name & DL:</label>
            <input type="text" [(ngModel)]="biltyForm.driverInfo" style="width: 100%; padding: 8px; border: 1px solid var(--border-light); border-radius: 8px;" />
          </div>
          <div>
            <label style="font-weight: 700; color: var(--text-secondary); display: block; margin-bottom: 4px;">E-Way Bill Number:</label>
            <input type="text" [(ngModel)]="biltyForm.ewayBillNo" style="width: 100%; padding: 8px; border: 1px solid var(--border-light); border-radius: 8px;" />
          </div>
        </div>

        <div style="display: flex; justify-content: flex-end; gap: 10px;">
          <button (click)="showPreShipmentBiltyModal = false" class="btn" style="background: #F1F5F9; color: #475569;">Cancel</button>
          <button (click)="issueBiltyAndLaunchShipment()" class="btn">✓ Confirm Bilty & Launch Shipment</button>
        </div>
      </div>
    </div>
  `
})
export class WorkflowComponent implements OnInit {
  liveShipments: LiveShipmentTracking[] = [];
  showPreShipmentBiltyModal = false;
  showGstCalcModal = false;

  biltyForm = {
    lrNumber: 'LR-BLR-2026-9041',
    vehicleNo: 'KA-01-EQ-4491',
    driverInfo: 'Ramesh Kumar (DL-KA-2019-88123)',
    ewayBillNo: '2901-8841-9012',
    origin: 'Bengaluru Peenya Hub',
    destination: 'Chennai Guindy Warehouse',
    transporterName: 'Royal India Transports (GTA)'
  };

  constructor(private tmsService: TmsService) {}

  ngOnInit(): void {
    this.tmsService.getLiveShipments().subscribe(list => {
      this.liveShipments = list;
    });
  }

  openPreShipmentBiltyModal(): void {
    this.biltyForm.lrNumber = 'LR-BLR-2026-' + Math.floor(1000 + Math.random() * 9000);
    this.biltyForm.vehicleNo = 'KA-01-EQ-' + Math.floor(1000 + Math.random() * 9000);
    this.biltyForm.ewayBillNo = '2901-' + Math.floor(1000 + Math.random() * 9000) + '-9012';
    this.showPreShipmentBiltyModal = true;
  }

  issueBiltyAndLaunchShipment(): void {
    const newShipment: LiveShipmentTracking = {
      id: 'shp-' + Math.random(),
      shipmentNumber: 'SHP-BLR-2026-' + Math.floor(1000 + Math.random() * 9000),
      lrNumber: this.biltyForm.lrNumber,
      vehicleNo: this.biltyForm.vehicleNo,
      driverName: this.biltyForm.driverInfo.split('(')[0].trim(),
      driverPhone: '+91 98765 43210',
      transporterName: this.biltyForm.transporterName,
      origin: this.biltyForm.origin,
      destination: this.biltyForm.destination,
      currentLocation: 'Bengaluru Peenya Security Gate Exit',
      lastTollPlaza: 'Peenya Gate FASTag Scanner (Cleared Exit Pass)',
      lastTollTime: 'Just Now',
      speedKmH: 45,
      etaHours: 5.0,
      progressPercent: 5,
      cargoWeightKg: 4500,
      status: 'IN_TRANSIT',
      lat: 13.0334,
      lng: 77.5141
    };

    this.liveShipments.unshift(newShipment);
    this.showPreShipmentBiltyModal = false;
    alert(`✅ SUCCESS! Pre-Shipment Bilty ${this.biltyForm.lrNumber} generated.\nTruck ${this.biltyForm.vehicleNo} auto-dispatched into FASTag GPS tracking!`);
  }
}
