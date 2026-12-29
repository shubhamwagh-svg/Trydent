import { Component, inject, OnInit, OnDestroy, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Subscription } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { ShipmentService, VehicleService, DriverService } from '../../core/services/api.services';
import { Shipment, Vehicle, Driver } from '../../core/models/models';
import { HasPermissionDirective } from '../../core/directives/has-permission.directive';

@Component({
  selector: 'app-shipments',
  standalone: true,
  imports: [CommonModule, FormsModule, HasPermissionDirective],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>Shipments & Trip Dispatch (TMS)</h2>
          <p>
            Site Context:
            <strong>{{ authService.activeSite()?.name || 'All Authorized Sites' }}</strong>
          </p>
        </div>

        <button
          *hasPermission="'Shipments.Create'"
          (click)="openAddModal()"
          class="btn btn-primary">
          <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><line x1="12" y1="5" x2="12" y2="19"></line><line x1="5" y1="12" x2="19" y2="12"></line></svg>
          <span>Dispatch New Shipment</span>
        </button>
      </div>

      <!-- Shipments Table -->
      <div class="card">
        <div class="card-header">
          <h3>Active Shipments ({{ shipments().length }})</h3>
          <button (click)="loadShipments()" class="btn btn-outline btn-sm">Refresh</button>
        </div>

        <div class="table-responsive">
          <table class="table">
            <thead>
              <tr>
                <th>Tracking #</th>
                <th>Route (Origin ➔ Destination)</th>
                <th>Site</th>
                <th>Status</th>
                <th>Assigned Vehicle</th>
                <th>Assigned Driver</th>
                <th>ETA</th>
                <th style="text-align: right;">Actions</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let s of shipments()">
                <td><strong>{{ s.trackingNumber }}</strong></td>
                <td>
                  <div style="font-weight:600;">{{ s.origin }}</div>
                  <div style="font-size:0.75rem; color:#64748b;">➔ {{ s.destination }}</div>
                </td>
                <td><span class="badge badge-neutral">{{ s.siteName }}</span></td>
                <td>
                  <span class="badge" [ngClass]="getStatusClass(s.status)">{{ s.status }}</span>
                </td>
                <td>{{ s.vehiclePlate || 'None' }}</td>
                <td>{{ s.driverName || 'None' }}</td>
                <td>{{ s.estimatedArrival | date:'short' }}</td>
                <td style="text-align: right;">
                  <button
                    *hasPermission="'Shipments.Edit'"
                    (click)="openEditModal(s)"
                    class="btn btn-outline btn-sm"
                    style="margin-right: 0.35rem;">
                    Update
                  </button>
                  <button
                    *hasPermission="'Shipments.Delete'"
                    (click)="deleteShipment(s)"
                    class="btn btn-danger btn-sm">
                    Delete
                  </button>
                </td>
              </tr>
              <tr *ngIf="!shipments().length && !loading()">
                <td colspan="8" style="text-align: center; color: #94a3b8; padding: 3rem;">
                  No shipments found for the selected site context.
                </td>
              </tr>
              <tr *ngIf="loading()">
                <td colspan="8" style="text-align: center; color: #64748b; padding: 2rem;">
                  Loading shipments...
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <!-- Add / Edit Modal -->
      <div *ngIf="showModal()" class="modal-backdrop">
        <div class="modal-dialog">
          <div class="modal-header">
            <h3>{{ isEditMode() ? 'Update Shipment' : 'Dispatch New Shipment' }}</h3>
            <button (click)="closeModal()" class="btn-close">×</button>
          </div>

          <form (ngSubmit)="saveShipment()">
            <div class="modal-body">
              <div class="form-group" *ngIf="!isEditMode()">
                <label>Site</label>
                <select class="form-control" [(ngModel)]="formData.siteId" name="siteId" required (change)="onSiteSelectedInModal()">
                  <option *ngFor="let s of authService.authorizedSites()" [value]="s.id">
                    {{ s.name }} ({{ s.code }})
                  </option>
                </select>
              </div>

              <div class="form-group">
                <label>Origin</label>
                <input type="text" class="form-control" [(ngModel)]="formData.origin" name="origin" placeholder="e.g. New York Hub, NY" required />
              </div>

              <div class="form-group">
                <label>Destination</label>
                <input type="text" class="form-control" [(ngModel)]="formData.destination" name="destination" placeholder="e.g. Boston Distribution Center, MA" required />
              </div>

              <div class="form-row" style="display: flex; gap: 1rem;">
                <div class="form-group" style="flex: 1;">
                  <label>Status</label>
                  <select class="form-control" [(ngModel)]="formData.status" name="status">
                    <option value="Pending">Pending</option>
                    <option value="InTransit">In Transit</option>
                    <option value="Delivered">Delivered</option>
                    <option value="Delayed">Delayed</option>
                  </select>
                </div>
                <div class="form-group" style="flex: 1;">
                  <label>Vehicle</label>
                  <select class="form-control" [(ngModel)]="formData.vehicleId" name="vehicleId">
                    <option [ngValue]="null">-- None --</option>
                    <option *ngFor="let v of availableVehicles()" [value]="v.id">
                      {{ v.plateNumber }} ({{ v.make }} {{ v.model }})
                    </option>
                  </select>
                </div>
              </div>

              <div class="form-group">
                <label>Driver</label>
                <select class="form-control" [(ngModel)]="formData.driverId" name="driverId">
                  <option [ngValue]="null">-- None --</option>
                  <option *ngFor="let d of availableDrivers()" [value]="d.id">
                    {{ d.fullName }} ({{ d.status }})
                  </option>
                </select>
              </div>
            </div>

            <div class="modal-footer">
              <button type="button" (click)="closeModal()" class="btn btn-secondary">Cancel</button>
              <button type="submit" class="btn btn-primary" [disabled]="submitting()">
                {{ submitting() ? 'Saving...' : (isEditMode() ? 'Update Status' : 'Dispatch Shipment') }}
              </button>
            </div>
          </form>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .page-container { display: flex; flex-direction: column; gap: 1.5rem; }
    .page-header {
      display: flex; align-items: center; justify-content: space-between;
      h2 { font-size: 1.375rem; font-weight: 700; color: #0f172a; }
      p { font-size: 0.8125rem; color: #64748b; margin-top: 0.125rem; }
    }
  `]
})
export class ShipmentsComponent implements OnInit, OnDestroy {
  authService = inject(AuthService);
  private shipmentService = inject(ShipmentService);
  private vehicleService = inject(VehicleService);
  private driverService = inject(DriverService);

  shipments = signal<Shipment[]>([]);
  availableVehicles = signal<Vehicle[]>([]);
  availableDrivers = signal<Driver[]>([]);
  loading = signal(false);
  showModal = signal(false);
  isEditMode = signal(false);
  submitting = signal(false);

  currentShipmentId: string | null = null;
  formData: any = {};

  private subs = new Subscription();

  ngOnInit(): void {
    this.loadShipments();
    this.subs.add(
      this.authService.siteChanged$.subscribe(() => {
        this.loadShipments();
      })
    );
    this.subs.add(
      this.authService.tenantChanged$.subscribe(() => {
        this.loadShipments();
      })
    );
  }

  ngOnDestroy(): void {
    this.subs.unsubscribe();
  }

  loadShipments(): void {
    this.loading.set(true);
    this.shipmentService.getAll().subscribe({
      next: (data) => {
        this.shipments.set(data);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  openAddModal(): void {
    this.isEditMode.set(false);
    this.currentShipmentId = null;
    const defaultSite = this.authService.activeSiteId() || this.authService.authorizedSites()[0]?.id;
    this.formData = {
      siteId: defaultSite,
      origin: '',
      destination: '',
      status: 'Pending',
      vehicleId: null,
      driverId: null
    };
    this.loadSiteResources(defaultSite);
    this.showModal.set(true);
  }

  openEditModal(s: Shipment): void {
    this.isEditMode.set(true);
    this.currentShipmentId = s.id;
    this.formData = {
      siteId: s.siteId,
      origin: s.origin,
      destination: s.destination,
      status: s.status,
      vehicleId: s.vehicleId,
      driverId: s.driverId
    };
    this.loadSiteResources(s.siteId);
    this.showModal.set(true);
  }

  onSiteSelectedInModal(): void {
    this.loadSiteResources(this.formData.siteId);
  }

  private loadSiteResources(siteId?: string): void {
    if (!siteId) return;
    this.vehicleService.getAll(siteId).subscribe(v => this.availableVehicles.set(v));
    this.driverService.getAll(siteId).subscribe(d => this.availableDrivers.set(d));
  }

  closeModal(): void {
    this.showModal.set(false);
  }

  saveShipment(): void {
    this.submitting.set(true);
    if (this.isEditMode() && this.currentShipmentId) {
      this.shipmentService.update(this.currentShipmentId, this.formData).subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeModal();
          this.loadShipments();
        },
        error: (err) => {
          this.submitting.set(false);
          alert(err.error?.message || 'Failed to update shipment.');
        }
      });
    } else {
      this.shipmentService.create(this.formData).subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeModal();
          this.loadShipments();
        },
        error: (err) => {
          this.submitting.set(false);
          alert(err.error?.message || 'Failed to dispatch shipment.');
        }
      });
    }
  }

  deleteShipment(s: Shipment): void {
    if (!confirm(`Delete shipment ${s.trackingNumber}?`)) return;
    this.shipmentService.delete(s.id).subscribe({
      next: () => this.loadShipments(),
      error: (err) => alert(err.error?.message || 'Failed to delete shipment.')
    });
  }

  getStatusClass(status: string): string {
    switch (status?.toLowerCase()) {
      case 'intransit': return 'badge-info';
      case 'delivered': return 'badge-success';
      case 'pending': return 'badge-warning';
      case 'delayed': return 'badge-danger';
      default: return 'badge-neutral';
    }
  }
}
