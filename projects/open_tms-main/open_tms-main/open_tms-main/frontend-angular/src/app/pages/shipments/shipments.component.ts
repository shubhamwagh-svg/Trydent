import { Component, OnInit } from '@angular/core';
import { TmsService, LiveShipmentTracking } from '../../services/tms.service';

@Component({
  selector: 'app-shipments',
  template: `
    <div class="page-header">
      <div>
        <div style="display: flex; align-items: center; gap: 8px;">
          <span class="badge" style="background: #EEF2FF; color: var(--primary); font-size: 11px;">FASTAG TELEMATICS & GPS</span>
          <span class="badge" style="background: #DCFCE7; color: #15803D; font-size: 11px;">NATIONAL HIGHWAY CORRIDOR</span>
        </div>
        <h1 style="margin-top: 6px;">Live Highway Shipments & FASTag Route Tracking</h1>
        <p class="page-subtitle">Real-time GPS vehicle tracking, automated toll plaza logs, driver communication & route arrival/departure status</p>
      </div>
      <div style="display: flex; gap: 12px;">
        <button class="btn" (click)="openCreateModal()" style="background: #059669;">
          <span class="material-icons">local_shipping</span> + Dispatch New Shipment
        </button>
      </div>
    </div>

    <!-- Active Telematics Live Grid -->
    <div style="display: grid; grid-template-columns: repeat(auto-fit, minmax(340px, 1fr)); gap: 24px; margin-bottom: 28px;">
      <div *ngFor="let s of shipments" class="card" style="border-top: 4px solid var(--primary); padding: 22px; cursor: pointer;" (click)="selectedShipment = s" [style.background]="selectedShipment?.id === s.id ? '#FAF5FF' : 'white'">
        <div style="display: flex; justify-content: space-between; align-items: flex-start; margin-bottom: 12px;">
          <div>
            <span class="badge" style="background: #EEF2FF; color: var(--primary); font-size: 10px; margin-bottom: 4px;">{{ s.shipmentNumber }}</span>
            <h3 style="font-size: 17px; font-weight: 800; color: var(--text-primary); margin: 0;">{{ s.vehicleNo }}</h3>
            <p style="font-size: 12px; color: var(--text-secondary); margin-top: 2px;">{{ s.transporterName }}</p>
          </div>
          <span class="badge" [style.background]="s.status === 'DELIVERED' ? '#DCFCE7' : '#FEF3C7'" [style.color]="s.status === 'DELIVERED' ? '#15803D' : '#92400E'">
            {{ s.status }}
          </span>
        </div>

        <!-- Route & Driver Box -->
        <div style="background: #F8FAFC; border: 1px solid var(--border-light); padding: 14px; border-radius: 10px; font-size: 13px; margin-bottom: 14px;">
          <div style="display: flex; justify-content: space-between; margin-bottom: 6px;">
            <span style="color: var(--text-secondary);">Route:</span>
            <strong style="color: var(--text-primary); font-size: 12px;">{{ s.origin }} → {{ s.destination }}</strong>
          </div>
          <div style="display: flex; justify-content: space-between; margin-bottom: 6px;">
            <span style="color: var(--text-secondary);">Live Speed:</span>
            <strong style="color: #059669;">{{ s.speedKmH }} km/h</strong>
          </div>
          <div style="display: flex; justify-content: space-between; margin-bottom: 6px;">
            <span style="color: var(--text-secondary);">Driver:</span>
            <strong style="color: var(--text-primary);">{{ s.driverName }}</strong>
          </div>
          <div style="display: flex; justify-content: space-between;">
            <span style="color: var(--text-secondary);">Weight:</span>
            <strong style="color: var(--primary);">{{ s.cargoWeightKg | number }} Kg</strong>
          </div>
        </div>

        <!-- Route Progress Bar -->
        <div style="margin-bottom: 14px;">
          <div style="display: flex; justify-content: space-between; font-size: 11px; font-weight: 700; margin-bottom: 4px;">
            <span>Route Progress: {{ s.progressPercent }}%</span>
            <span style="color: var(--primary);">ETA: {{ s.etaHours }} Hrs</span>
          </div>
          <div style="width: 100%; height: 8px; background: #E2E8F0; border-radius: 4px; overflow: hidden;">
            <div [style.width.%]="s.progressPercent" style="height: 100%; background: linear-gradient(90deg, #4F46E5, #06B6D4); border-radius: 4px;"></div>
          </div>
        </div>

        <div style="font-size: 12px; color: var(--text-secondary); display: flex; align-items: center; gap: 6px; margin-bottom: 14px;">
          <span class="material-icons" style="font-size: 18px; color: #D97706;">toll</span>
          FASTag: <strong>{{ s.lastTollPlaza }}</strong> ({{ s.lastTollTime }})
        </div>

        <div style="display: flex; gap: 8px;">
          <a [href]="'tel:' + s.driverPhone" class="btn" style="flex: 1; text-align: center; justify-content: center; font-size: 12px; padding: 8px 12px;">
            <span class="material-icons" style="font-size: 16px;">call</span> Call Driver
          </a>
          <button class="btn" style="background: #F1F5F9; color: #475569; font-size: 12px; padding: 8px 12px; box-shadow: none;" (click)="updateArrivalDeparture(s); $event.stopPropagation();">
            <span class="material-icons" style="font-size: 16px;">update</span> Toggle Arrival
          </button>
        </div>
      </div>
    </div>

    <!-- Dispatched Fleet Telematics Log Table -->
    <div class="card" style="padding: 0; overflow: hidden;">
      <div style="padding: 16px 24px; border-bottom: 1px solid var(--border-light); background: #FAF5FF; display: flex; justify-content: space-between; align-items: center;">
        <h3 style="font-size: 16px; font-weight: 800; color: var(--text-primary); margin: 0;">
          National Toll & Telematics Corridor Register
        </h3>
        <span style="font-size: 13px; color: var(--text-secondary);">Showing <strong>{{ shipments.length }}</strong> active GPS transponders</span>
      </div>

      <table class="data-table" style="margin-top: 0;">
        <thead>
          <tr>
            <th>Shipment Number</th>
            <th>LR Bilty Number</th>
            <th>Vehicle Reg No</th>
            <th>Driver & Contact</th>
            <th>Route Corridor</th>
            <th>FASTag Last Toll Event</th>
            <th>Cargo Weight</th>
            <th>Status</th>
          </tr>
        </thead>
        <tbody>
          <tr *ngFor="let s of shipments" (click)="selectedShipment = s" [style.background]="selectedShipment?.id === s.id ? '#F5F3FF' : 'transparent'" style="cursor: pointer;">
            <td><strong style="color: var(--primary);">{{ s.shipmentNumber }}</strong></td>
            <td><strong>{{ s.lrNumber }}</strong></td>
            <td><strong style="color: var(--text-primary);">{{ s.vehicleNo }}</strong></td>
            <td>
              <div>{{ s.driverName }}</div>
              <div style="font-size: 11px; color: var(--text-muted);">{{ s.driverPhone }}</div>
            </td>
            <td>{{ s.origin }} → {{ s.destination }}</td>
            <td>
              <div>{{ s.lastTollPlaza }}</div>
              <div style="font-size: 10px; color: #0891B2;">{{ s.lastTollTime }}</div>
            </td>
            <td><strong>{{ s.cargoWeightKg | number }} Kg</strong></td>
            <td>
              <span [style.background]="s.status === 'DELIVERED' ? '#DCFCE7' : '#E0E7FF'" [style.color]="s.status === 'DELIVERED' ? '#15803D' : '#3730A3'" class="badge">
                {{ s.status }}
              </span>
            </td>
          </tr>
        </tbody>
      </table>
    </div>

    <!-- Create Shipment Modal (Corporate White UI) -->
    <div *ngIf="showCreateModal" class="modal-overlay">
      <div class="modal-card">
        <div class="modal-header">
          <div style="display: flex; align-items: center; gap: 10px;">
            <div style="background: var(--primary-light); color: var(--primary); width: 38px; height: 38px; border-radius: 10px; display: flex; align-items: center; justify-content: center;">
              <span class="material-icons">local_shipping</span>
            </div>
            <div>
              <h2 style="font-size: 18px; font-weight: 800; color: var(--text-primary); margin: 0;">Dispatch Highway Shipment</h2>
              <p style="font-size: 12px; color: var(--text-secondary); margin: 0;">Assign vehicle, driver, FASTag transponder & trigger live GPS stream</p>
            </div>
          </div>
          <button class="close-btn" (click)="showCreateModal = false"><span class="material-icons">close</span></button>
        </div>

        <div class="modal-body" style="max-height: 70vh; overflow-y: auto; padding: 24px;">
          <!-- Section 1: Shipment & LR Identification -->
          <div class="form-section-title">1. Trip Identification & LR Details</div>
          <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 14px; margin-bottom: 18px;">
            <div>
              <label class="form-label">Shipment Number *</label>
              <input type="text" [(ngModel)]="newShipment.shipmentNumber" class="form-control" />
            </div>
            <div>
              <label class="form-label">LR Bilty Number *</label>
              <input type="text" [(ngModel)]="newShipment.lrNumber" class="form-control" />
            </div>
          </div>

          <!-- Section 2: Vehicle & Driver -->
          <div class="form-section-title">2. Vehicle, Transporter & Driver Details</div>
          <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 14px; margin-bottom: 18px;">
            <div>
              <label class="form-label">Vehicle Registration No *</label>
              <input type="text" [(ngModel)]="newShipment.vehicleNo" class="form-control" placeholder="KA-01-EQ-4491" />
            </div>
            <div>
              <label class="form-label">Transporter Agency (GTA) *</label>
              <input type="text" [(ngModel)]="newShipment.transporterName" class="form-control" placeholder="Royal India Transports (GTA)" />
            </div>
            <div>
              <label class="form-label">Driver Full Name *</label>
              <input type="text" [(ngModel)]="newShipment.driverName" class="form-control" placeholder="Ramesh Kumar" />
            </div>
            <div>
              <label class="form-label">Driver Contact Phone *</label>
              <input type="text" [(ngModel)]="newShipment.driverPhone" class="form-control" placeholder="+91 98765 43210" />
            </div>
          </div>

          <!-- Section 3: Route & Cargo -->
          <div class="form-section-title">3. Route Corridor & Cargo Weight</div>
          <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 14px; margin-bottom: 18px;">
            <div>
              <label class="form-label">Origin Facility *</label>
              <input type="text" [(ngModel)]="newShipment.origin" class="form-control" placeholder="Bengaluru Peenya Hub" />
            </div>
            <div>
              <label class="form-label">Destination Facility *</label>
              <input type="text" [(ngModel)]="newShipment.destination" class="form-control" placeholder="Chennai Guindy Warehouse" />
            </div>
            <div>
              <label class="form-label">Cargo Weight (Kg) *</label>
              <input type="number" [(ngModel)]="newShipment.cargoWeightKg" class="form-control" />
            </div>
            <div>
              <label class="form-label">Estimated Transit Time (Hours)</label>
              <input type="number" step="0.5" [(ngModel)]="newShipment.etaHours" class="form-control" />
            </div>
          </div>
        </div>

        <div class="modal-footer">
          <button class="btn" style="background: #F1F5F9; color: #475569;" (click)="showCreateModal = false">Cancel</button>
          <button class="btn" style="background: #059669;" (click)="saveShipment()">
            <span class="material-icons">rocket_launch</span> Confirm & Dispatch Trip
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
      max-width: 760px;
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
export class ShipmentsComponent implements OnInit {
  shipments: LiveShipmentTracking[] = [];
  selectedShipment: LiveShipmentTracking | null = null;
  showCreateModal = false;

  newShipment: LiveShipmentTracking = {
    id: 'shp-' + Date.now(),
    shipmentNumber: 'SHP-IND-2026-9045',
    lrNumber: 'LR-KA-2026-9045',
    vehicleNo: 'KA-01-EQ-4491',
    driverName: 'Ramesh Kumar',
    driverPhone: '+91 98765 43210',
    transporterName: 'Royal India Transports (GTA)',
    origin: 'Bengaluru Peenya Central Hub',
    destination: 'Chennai Guindy Logistics Warehouse',
    currentLocation: 'Krishnagiri NH-44 Plaza',
    lastTollPlaza: 'Krishnagiri Toll Plaza (Lane 04 - FASTag Auto-Debit)',
    lastTollTime: 'Just now',
    speedKmH: 62,
    etaHours: 3.5,
    progressPercent: 68,
    cargoWeightKg: 4500,
    status: 'IN_TRANSIT',
    lat: 12.5266,
    lng: 78.2146
  };

  constructor(private tmsService: TmsService) {}

  ngOnInit(): void {
    this.tmsService.getLiveShipments().subscribe(list => {
      this.shipments = [...list];
      if (list.length > 0 && !this.selectedShipment) {
        this.selectedShipment = list[0];
      }
    });
  }

  openCreateModal(): void {
    this.newShipment.shipmentNumber = 'SHP-IND-2026-' + Math.floor(1000 + Math.random() * 9000);
    this.newShipment.lrNumber = 'LR-IND-2026-' + Math.floor(1000 + Math.random() * 9000);
    this.showCreateModal = true;
  }

  saveShipment(): void {
    const created = { ...this.newShipment, id: 'shp-' + Date.now() };
    this.shipments.unshift(created);
    this.selectedShipment = created;
    this.showCreateModal = false;
  }

  updateArrivalDeparture(s: LiveShipmentTracking): void {
    const nextStatus = s.status === 'IN_TRANSIT' ? 'ARRIVED_GATE' : s.status === 'ARRIVED_GATE' ? 'DELIVERED' : 'IN_TRANSIT';
    s.status = nextStatus as any;
  }
}
