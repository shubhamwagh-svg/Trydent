import { Component, inject, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthService } from '../../core/services/auth.service';
import {
  TripRequestService, TripService, ContainerService, VehicleService,
  TrailerService, BillingService, SiteService
} from '../../core/services/api.services';
import { Trip, TripRequest, Container, Vehicle, Site, Trailer, TripLiveLocation } from '../../core/models/models';

const SHARED_TMS_STYLES = `
  .tms-page { display: flex; flex-direction: column; gap: 1.25rem; padding: 1rem 1.25rem; }
  .tms-header { display: flex; justify-content: space-between; align-items: center; flex-wrap: wrap; gap: 1rem; }
  .tms-header h2 { margin: 0 0 0.2rem 0; font-size: 1.35rem; font-weight: 700; color: #0f172a; }
  .tms-header p { margin: 0; font-size: 0.85rem; color: #64748b; }
  .tms-actions { display: flex; gap: 0.6rem; align-items: center; flex-wrap: wrap; }
  .tms-card { background: #fff; border: 1px solid #e2e8f0; border-radius: 12px; padding: 1.15rem; box-shadow: 0 1px 3px rgba(0,0,0,0.04); }
  .tms-kpi-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(190px, 1fr)); gap: 0.9rem; }
  .tms-kpi { background: #fff; border: 1px solid #e2e8f0; border-radius: 10px; padding: 0.9rem 1rem; }
  .tms-kpi-label { font-size: 0.75rem; font-weight: 600; color: #64748b; text-transform: uppercase; }
  .tms-kpi-val { font-size: 1.45rem; font-weight: 800; color: #0f172a; margin-top: 0.2rem; }
  .tms-table { width: 100%; border-collapse: collapse; font-size: 0.84rem; }
  .tms-table th { text-align: left; padding: 0.65rem 0.75rem; border-bottom: 2px solid #e2e8f0; color: #475569; font-weight: 700; font-size: 0.76rem; text-transform: uppercase; }
  .tms-table td { padding: 0.7rem 0.75rem; border-bottom: 1px solid #f1f5f9; color: #1e293b; vertical-align: middle; }
  .badge { padding: 0.2rem 0.55rem; border-radius: 999px; font-size: 0.73rem; font-weight: 700; display: inline-block; }
  .badge-blue { background: #dbeafe; color: #1d4ed8; }
  .badge-green { background: #dcfce7; color: #15803d; }
  .badge-amber { background: #fef3c7; color: #b45309; }
  .badge-red { background: #fee2e2; color: #b91c1c; }
  .btn { padding: 0.45rem 0.9rem; border-radius: 8px; font-size: 0.82rem; font-weight: 600; cursor: pointer; border: 1px solid transparent; }
  .btn-primary { background: #2563eb; color: #fff; }
  .btn-outline { background: #fff; border-color: #cbd5e1; color: #334155; }
  .btn-success { background: #16a34a; color: #fff; }
  .btn-danger { background: #dc2626; color: #fff; }
  .form-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(200px, 1fr)); gap: 0.85rem; }
  .form-field label { display: block; font-size: 0.75rem; font-weight: 700; color: #475569; margin-bottom: 0.3rem; }
  .form-field input, .form-field select { width: 100%; padding: 0.48rem 0.65rem; border: 1px solid #cbd5e1; border-radius: 7px; font-size: 0.84rem; }
`;

/* 1. TRANSPORT REQUESTS (Trident Agro & Cold-Chain Requests) */
@Component({
  selector: 'app-tms-transport-requests',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="tms-page">
      <div class="tms-header">
        <div>
          <h2>Transport Requests</h2>
          <p>Packhouse, cold-storage, and export dispatch requests for <strong>{{ authService.currentUser()?.tenantName || 'Trident Fruits' }}</strong></p>
        </div>
        <div class="tms-actions">
          <button class="btn btn-outline" (click)="load()">🔄 Refresh</button>
          <button class="btn btn-primary" (click)="showForm.set(!showForm())">{{ showForm() ? 'Close' : '+ New Transport Request' }}</button>
        </div>
      </div>

      <div class="tms-card" *ngIf="showForm()">
        <h3 style="margin-top:0; font-size:1rem;">Create Agro / Cold-Chain Transport Request</h3>
        <div class="form-grid">
          <div class="form-field"><label>Origin (Packhouse / Yard) *</label><input [(ngModel)]="form.origin" placeholder="e.g. Trident Packhouse, Nashik" /></div>
          <div class="form-field"><label>Destination (Port / Market) *</label><input [(ngModel)]="form.destination" placeholder="e.g. JNPT Port Export Terminal" /></div>
          <div class="form-field"><label>Commodity / Fruit Type</label><input [(ngModel)]="form.cargoType" placeholder="e.g. Fresh Grapes / Pomegranates (4°C)" /></div>
          <div class="form-field"><label>Container #</label><input [(ngModel)]="form.containerNumber" placeholder="e.g. TRDU4091827" /></div>
          <div class="form-field"><label>Offered Freight (₹)</label><input type="number" [(ngModel)]="form.offeredRate" /></div>
        </div>
        <div style="margin-top:0.9rem; display:flex; justify-content:flex-end; gap:0.5rem;">
          <button class="btn btn-primary" (click)="createRequest()">Submit Request</button>
        </div>
      </div>

      <div class="tms-card" style="overflow-x:auto;">
        <table class="tms-table">
          <thead>
            <tr>
              <th>Request #</th>
              <th>Origin &rarr; Destination</th>
              <th>Commodity / Cargo</th>
              <th>Container</th>
              <th>Offered Rate</th>
              <th>Status</th>
              <th>Actions</th>
            </tr>
          </thead>
          <tbody>
            <tr *ngFor="let r of requests()">
              <td><strong>{{ r.requestNumber }}</strong></td>
              <td>{{ r.origin }} &rarr; {{ r.destination }}</td>
              <td>{{ r.cargoType || 'Cold-Chain Produce' }}</td>
              <td>{{ r.containerNumber || 'TBD' }}</td>
              <td>₹{{ r.offeredRate || 0 | number }}</td>
              <td>
                <span class="badge" [ngClass]="r.status === 'Accepted' ? 'badge-green' : r.status === 'Declined' ? 'badge-red' : 'badge-amber'">
                  {{ r.status }}
                </span>
              </td>
              <td>
                <div style="display:flex; gap:0.4rem;" *ngIf="r.status === 'Pending'">
                  <button class="btn btn-success" (click)="accept(r.id)">Accept</button>
                  <button class="btn btn-danger" (click)="decline(r.id)">Decline</button>
                </div>
                <span *ngIf="r.status !== 'Pending'" style="color:#64748b; font-size:0.78rem;">Processed</span>
              </td>
            </tr>
            <tr *ngIf="requests().length === 0">
              <td colspan="7" style="text-align:center; color:#94a3b8; padding:2rem;">No transport requests found.</td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>
  `,
  styles: [SHARED_TMS_STYLES]
})
export class TmsTransportRequestsComponent implements OnInit {
  authService = inject(AuthService);
  private reqService = inject(TripRequestService);
  requests = signal<TripRequest[]>([]);
  showForm = signal(false);
  form = { origin: 'Trident Packhouse, Nashik', destination: 'JNPT Port Export Terminal', cargoType: 'Fresh Pomegranates (4°C)', containerNumber: '', offeredRate: 9500 };

  ngOnInit(): void { this.load(); }

  load(): void {
    this.reqService.getAll(this.authService.activeSiteId() || undefined).subscribe({
      next: (data) => this.requests.set(data || []),
      error: () => {}
    });
  }

  createRequest(): void {
    if (!this.form.origin.trim() || !this.form.destination.trim()) return;
    this.reqService.create({
      ...this.form,
      siteId: this.authService.activeSiteId() || this.authService.authorizedSites()[0]?.id
    }).subscribe({
      next: () => { this.showForm.set(false); this.load(); },
      error: (err) => alert(err.error?.message || 'Failed to create transport request.')
    });
  }

  accept(id: string): void {
    this.reqService.accept(id).subscribe({ next: () => this.load(), error: (e) => alert(e.error?.message || 'Failed') });
  }

  decline(id: string): void {
    this.reqService.decline(id).subscribe({ next: () => this.load(), error: (e) => alert(e.error?.message || 'Failed') });
  }
}

/* 2. LOAD PLANNING (Reefer Containers + Fleet Capacity + Corridor Matching) */
@Component({
  selector: 'app-tms-load-planning',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="tms-page">
      <div class="tms-header">
        <div>
          <h2>Load Planning</h2>
          <p>Match ready reefer/dry containers with available trucks and configured corridors before trip assignment</p>
        </div>
        <button class="btn btn-primary" (click)="goToDispatch()">+ Assign Trip from Plan</button>
      </div>

      <div class="tms-kpi-grid">
        <div class="tms-kpi"><div class="tms-kpi-label">Containers Ready</div><div class="tms-kpi-val">{{ containers().length }}</div></div>
        <div class="tms-kpi"><div class="tms-kpi-label">Available Trucks</div><div class="tms-kpi-val">{{ availableVehicles() }}</div></div>
        <div class="tms-kpi"><div class="tms-kpi-label">Configured Corridors</div><div class="tms-kpi-val">{{ rates().length }}</div></div>
      </div>

      <div class="tms-card" style="overflow-x:auto;">
        <h3 style="margin-top:0; font-size:0.95rem;">Container &amp; Load Readiness</h3>
        <table class="tms-table">
          <thead>
            <tr><th>Container #</th><th>Type / Size</th><th>Yard / Packhouse Slot</th><th>Seal #</th><th>Shipping Line</th><th>Status</th></tr>
          </thead>
          <tbody>
            <tr *ngFor="let c of containers()">
              <td><strong>{{ c.containerNumber }}</strong></td>
              <td>{{ c.typeSize }}</td>
              <td>{{ c.yardSlot || 'Staging' }}</td>
              <td>{{ c.sealNumber || '-' }}</td>
              <td>{{ c.shippingLine || '-' }}</td>
              <td><span class="badge" [ngClass]="c.status === 'In Yard' ? 'badge-green' : 'badge-blue'">{{ c.status }}</span></td>
            </tr>
            <tr *ngIf="containers().length === 0">
              <td colspan="6" style="text-align:center; color:#94a3b8; padding:2rem;">No containers staged for load planning.</td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>
  `,
  styles: [SHARED_TMS_STYLES]
})
export class TmsLoadPlanningComponent implements OnInit {
  private containerService = inject(ContainerService);
  private vehicleService = inject(VehicleService);
  private billingService = inject(BillingService);
  private router = inject(Router);
  containers = signal<Container[]>([]);
  vehicles = signal<Vehicle[]>([]);
  rates = signal<any[]>([]);

  ngOnInit(): void {
    this.containerService.getAll().subscribe({ next: d => this.containers.set(d || []), error: () => {} });
    this.vehicleService.getAll().subscribe({ next: d => this.vehicles.set(d || []), error: () => {} });
    this.billingService.getRates().subscribe({ next: d => this.rates.set(d || []), error: () => {} });
  }

  availableVehicles(): number {
    return this.vehicles().filter(v => ['active', 'available'].includes((v.status || '').toLowerCase())).length;
  }

  goToDispatch(): void {
    this.router.navigate(['/transportation/trips']);
  }
}

/* 3. TRIP DETAILS (Detailed Trip Timeline, Container, Seal, Halts & Map Jump) */
@Component({
  selector: 'app-tms-trip-details',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="tms-page">
      <div class="tms-header">
        <div>
          <h2>Trip Details</h2>
          <p>Inspect container, dual-seal, stoppage history, and route progress for any trip</p>
        </div>
        <div class="tms-actions">
          <select [(ngModel)]="selectedTripNum" (change)="loadTripDetails()" style="padding:0.45rem 0.75rem; border:1px solid #cbd5e1; border-radius:8px; font-weight:600;">
            <option *ngFor="let t of trips()" [value]="t.tripNumber">{{ t.tripNumber }} — {{ t.status }}</option>
          </select>
          <button class="btn btn-primary" *ngIf="selectedTripNum" (click)="openMap()">🛰️ View on Live Map</button>
        </div>
      </div>

      <div class="tms-kpi-grid" *ngIf="live() as loc">
        <div class="tms-kpi"><div class="tms-kpi-label">Status</div><div class="tms-kpi-val" style="font-size:1.1rem;">{{ loc.status }}</div></div>
        <div class="tms-kpi"><div class="tms-kpi-label">Vehicle, Trailer &amp; Driver</div><div class="tms-kpi-val" style="font-size:0.98rem;">{{ loc.vehiclePlate }} <span *ngIf="loc.trailerNumber">({{ loc.trailerNumber }})</span> • {{ loc.driverName }}</div></div>
        <div class="tms-kpi"><div class="tms-kpi-label">Container &amp; Seal</div><div class="tms-kpi-val" style="font-size:0.98rem;">{{ loc.containerNumber || 'N/A' }} / {{ loc.sealNumber || 'N/A' }}</div></div>
        <div class="tms-kpi"><div class="tms-kpi-label">Cold-Chain / Commodity</div><div class="tms-kpi-val" style="font-size:0.98rem;">{{ loc.commodityType || 'General Cargo' }} <span *ngIf="loc.targetTempC != null">• ❄️ {{ loc.liveTempC ?? loc.targetTempC }}°C</span></div></div>
        <div class="tms-kpi"><div class="tms-kpi-label">Halts Recorded</div><div class="tms-kpi-val">{{ loc.stoppages?.length || 0 }} ({{ loc.totalHaltDurationMinutes || 0 }}m)</div></div>
      </div>

      <div class="tms-card" *ngIf="live() as loc">
        <h3 style="margin-top:0; font-size:1rem;">Route &amp; Telemetry Summary</h3>
        <p style="margin:0.35rem 0;"><strong>Origin:</strong> {{ loc.origin }}</p>
        <p style="margin:0.35rem 0;"><strong>Destination:</strong> {{ loc.destination }}</p>
        <p style="margin:0.35rem 0;"><strong>Current Location:</strong> {{ loc.currentLocationName || 'At Staging' }} ({{ loc.speed || 0 }} km/h)</p>
        <p style="margin:0.35rem 0;"><strong>Distance:</strong> {{ loc.distanceCoveredKm || 0 }} km covered • {{ loc.remainingDistanceKm || 0 }} km remaining</p>
      </div>

      <div class="tms-card" *ngIf="live()?.stoppages?.length">
        <h3 style="margin-top:0; font-size:1rem;">Stoppage / Halt Log</h3>
        <table class="tms-table">
          <thead><tr><th>Halt #</th><th>Location</th><th>Duration</th><th>Coordinates</th></tr></thead>
          <tbody>
            <tr *ngFor="let s of live()?.stoppages">
              <td><strong>#{{ s.haltNumber }}</strong></td>
              <td>{{ s.locationName }}</td>
              <td><span class="badge" [ngClass]="s.durationMinutes > 20 ? 'badge-red' : 'badge-amber'">{{ s.durationFormatted }}</span></td>
              <td>{{ s.latitude | number:'1.4-4' }}, {{ s.longitude | number:'1.4-4' }}</td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>
  `,
  styles: [SHARED_TMS_STYLES]
})
export class TmsTripDetailsComponent implements OnInit {
  private tripService = inject(TripService);
  private router = inject(Router);
  trips = signal<Trip[]>([]);
  live = signal<TripLiveLocation | null>(null);
  selectedTripNum = '';

  ngOnInit(): void {
    this.tripService.getAll().subscribe({
      next: (list) => {
        this.trips.set(list || []);
        if (list?.length) {
          this.selectedTripNum = list[0].tripNumber;
          this.loadTripDetails();
        }
      },
      error: () => {}
    });
  }

  loadTripDetails(): void {
    if (!this.selectedTripNum) return;
    this.tripService.getLiveLocation(this.selectedTripNum).subscribe({
      next: (loc) => this.live.set(loc),
      error: () => {}
    });
  }

  openMap(): void {
    this.router.navigate(['/transportation/live-tracking'], { queryParams: { trip: this.selectedTripNum } });
  }
}

/* 4. TRAILERS MASTER (Dedicated /api/trailers) */
@Component({
  selector: 'app-tms-trailers',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="tms-page">
      <div class="tms-header">
        <div>
          <h2>Trailers &amp; Reefer Chassis</h2>
          <p>Manage flatbed, skeletal, and reefer trailers attached to your fleet</p>
        </div>
        <button class="btn btn-primary" (click)="showForm.set(!showForm())">{{ showForm() ? 'Close' : '+ Add Trailer' }}</button>
      </div>

      <div class="tms-card" *ngIf="showForm()">
        <div class="form-grid">
          <div class="form-field"><label>Trailer Number *</label><input [(ngModel)]="form.trailerNumber" placeholder="e.g. TRD-CH-405" /></div>
          <div class="form-field">
            <label>Trailer Type</label>
            <select [(ngModel)]="form.trailerType">
              <option>40ft Reefer Chassis</option>
              <option>20ft Skeletal</option>
              <option>40ft Flatbed</option>
            </select>
          </div>
          <div class="form-field"><label>Axle Config</label><input [(ngModel)]="form.axleConfig" placeholder="Tri-Axle" /></div>
          <div class="form-field"><label>Capacity (Kg)</label><input type="number" [(ngModel)]="form.capacityKg" /></div>
          <div class="form-field">
            <label>Attach Truck</label>
            <select [(ngModel)]="form.attachedVehicleId">
              <option [ngValue]="null">-- Unattached --</option>
              <option *ngFor="let v of vehicles()" [value]="v.id">{{ v.plateNumber }} ({{ v.make }})</option>
            </select>
          </div>
        </div>
        <div style="margin-top:0.9rem; display:flex; justify-content:flex-end;">
          <button class="btn btn-primary" (click)="save()">Save Trailer</button>
        </div>
      </div>

      <div class="tms-card" style="overflow-x:auto;">
        <table class="tms-table">
          <thead><tr><th>Trailer #</th><th>Type</th><th>Axle</th><th>Capacity</th><th>Attached Truck</th><th>Status</th><th>Action</th></tr></thead>
          <tbody>
            <tr *ngFor="let tr of trailers()">
              <td><strong>{{ tr.trailerNumber }}</strong></td>
              <td>{{ tr.trailerType }}</td>
              <td>{{ tr.axleConfig }}</td>
              <td>{{ (tr.capacityKg / 1000) }} Tons</td>
              <td>{{ tr.attachedVehiclePlate || 'Unattached' }}</td>
              <td><span class="badge badge-green">{{ tr.status }}</span></td>
              <td><button class="btn btn-outline" (click)="remove(tr.id)">Delete</button></td>
            </tr>
            <tr *ngIf="trailers().length === 0">
              <td colspan="7" style="text-align:center; color:#94a3b8; padding:2rem;">No trailers registered yet.</td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>
  `,
  styles: [SHARED_TMS_STYLES]
})
export class TmsTrailersComponent implements OnInit {
  private trailerService = inject(TrailerService);
  private vehicleService = inject(VehicleService);
  trailers = signal<Trailer[]>([]);
  vehicles = signal<Vehicle[]>([]);
  showForm = signal(false);
  form = { trailerNumber: '', trailerType: '40ft Reefer Chassis', axleConfig: 'Tri-Axle', capacityKg: 35000, attachedVehicleId: null as string | null };

  ngOnInit(): void {
    this.load();
    this.vehicleService.getAll().subscribe({ next: v => this.vehicles.set(v || []), error: () => {} });
  }

  load(): void {
    this.trailerService.getAll().subscribe({ next: t => this.trailers.set(t || []), error: () => {} });
  }

  save(): void {
    if (!this.form.trailerNumber.trim()) return;
    this.trailerService.create(this.form).subscribe({
      next: () => { this.showForm.set(false); this.form.trailerNumber = ''; this.load(); },
      error: (e) => alert(e.error?.message || 'Failed to save trailer')
    });
  }

  remove(id: string): void {
    this.trailerService.delete(id).subscribe({ next: () => this.load() });
  }
}

/* 5. ROUTES & GEOFENCES (Corridors + Site Geofence Zones) */
@Component({
  selector: 'app-tms-routes-geofences',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="tms-page">
      <div class="tms-header">
        <div>
          <h2>Routes &amp; Geofences</h2>
          <p>Configured transport corridors, distance rules, and 100m arrival / 500m route-deviation geofences</p>
        </div>
      </div>

      <div class="tms-card" style="overflow-x:auto;">
        <h3 style="margin-top:0; font-size:0.95rem;">Operating Sites &amp; Arrival Geofences (100m Radius)</h3>
        <table class="tms-table">
          <thead><tr><th>Site Name</th><th>Code</th><th>City / State</th><th>Address</th><th>Arrival Geofence</th></tr></thead>
          <tbody>
            <tr *ngFor="let s of sites()">
              <td><strong>{{ s.name }}</strong></td>
              <td><span class="badge badge-blue">{{ s.code }}</span></td>
              <td>{{ s.city }}, {{ s.state }}</td>
              <td>{{ s.address }}</td>
              <td><span class="badge badge-green">100m Strict</span></td>
            </tr>
          </tbody>
        </table>
      </div>

      <div class="tms-card" style="overflow-x:auto;">
        <h3 style="margin-top:0; font-size:0.95rem;">Configured Route Corridors (500m Deviation Corridor)</h3>
        <table class="tms-table">
          <thead><tr><th>Origin &rarr; Destination</th><th>Vehicle / Size</th><th>Distance</th><th>Rate / Km</th><th>Min Fare</th><th>Status</th></tr></thead>
          <tbody>
            <tr *ngFor="let r of rates()">
              <td><strong>{{ r.origin }}</strong> &rarr; <strong>{{ r.destination }}</strong></td>
              <td>{{ r.vehicleType }} ({{ r.containerSize }})</td>
              <td>{{ r.distanceKm }} km</td>
              <td>₹{{ r.ratePerKm }}/km</td>
              <td>₹{{ r.minBaseFare }}</td>
              <td><span class="badge badge-green">{{ r.status }}</span></td>
            </tr>
            <tr *ngIf="rates().length === 0">
              <td colspan="6" style="text-align:center; color:#94a3b8; padding:2rem;">No corridors configured yet.</td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>
  `,
  styles: [SHARED_TMS_STYLES]
})
export class TmsRoutesGeofencesComponent implements OnInit {
  private siteService = inject(SiteService);
  private billingService = inject(BillingService);
  sites = signal<Site[]>([]);
  rates = signal<any[]>([]);

  ngOnInit(): void {
    this.siteService.getAll().subscribe({ next: s => this.sites.set(s || []), error: () => {} });
    this.billingService.getRates().subscribe({ next: r => this.rates.set(r || []), error: () => {} });
  }
}
