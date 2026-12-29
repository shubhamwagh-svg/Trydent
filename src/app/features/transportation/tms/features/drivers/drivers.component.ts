import { Component, inject, OnInit, OnDestroy, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Subscription } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { DriverService, VehicleService } from '../../core/services/api.services';
import { Driver, Vehicle } from '../../core/models/models';
import { HasPermissionDirective } from '../../core/directives/has-permission.directive';

@Component({
  selector: 'app-drivers',
  standalone: true,
  imports: [CommonModule, FormsModule, HasPermissionDirective],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>Driver Workforce Management</h2>
          <p>
            Site Context:
            <strong>{{ authService.activeSite()?.name || 'All Authorized Sites' }}</strong>
          </p>
        </div>

        <button
          *hasPermission="'Drivers.Create'"
          (click)="openAddModal()"
          class="btn btn-primary">
          <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><line x1="12" y1="5" x2="12" y2="19"></line><line x1="5" y1="12" x2="19" y2="12"></line></svg>
          <span>Register New Driver</span>
        </button>
      </div>

      <!-- Drivers Table -->
      <div class="card">
        <div class="card-header">
          <h3>Registered Drivers ({{ drivers().length }})</h3>
          <button (click)="loadDrivers()" class="btn btn-outline btn-sm">Refresh</button>
        </div>

        <div class="table-responsive">
          <table class="table">
            <thead>
              <tr>
                <th>Driver Name</th>
                <th>License Number</th>
                <th>Assigned Vehicle</th>
                <th>Site</th>
                <th>Contact Phone</th>
                <th>Status</th>
                <th style="text-align: right;">Actions</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let d of drivers()">
                <td><strong>{{ d.fullName }}</strong></td>
                <td><code>{{ d.licenseNumber }}</code></td>
                <td>
                  <span class="badge badge-info" *ngIf="d.assignedVehiclePlate || d.assignedVehicle">
                    🚚 {{ d.assignedVehiclePlate || d.assignedVehicle }}
                  </span>
                  <span style="color:#94a3b8;" *ngIf="!d.assignedVehiclePlate && !d.assignedVehicle">Unassigned</span>
                </td>
                <td><span class="badge badge-neutral">{{ d.siteName }}</span></td>
                <td>{{ d.phone }}</td>
                <td>
                  <span class="badge" [ngClass]="getStatusClass(d.status)">{{ d.status }}</span>
                </td>
                <td style="text-align: right;">
                  <button
                    *hasPermission="'Drivers.Edit'"
                    (click)="openEditModal(d)"
                    class="btn btn-outline btn-sm"
                    style="margin-right:0.35rem;">
                    Edit
                  </button>
                  <button
                    *hasPermission="'Drivers.Delete'"
                    (click)="deleteDriver(d)"
                    class="btn btn-danger btn-sm">
                    Delete
                  </button>
                </td>
              </tr>
              <tr *ngIf="!drivers().length && !loading()">
                <td colspan="6" style="text-align: center; color: #94a3b8; padding: 3rem;">
                  No drivers assigned to this site context.
                </td>
              </tr>
              <tr *ngIf="loading()">
                <td colspan="6" style="text-align: center; color: #64748b; padding: 2rem;">
                  Loading drivers...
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
            <h3>{{ isEditMode() ? 'Edit Driver' : 'Register New Driver' }}</h3>
            <button (click)="closeModal()" class="btn-close">×</button>
          </div>

          <form (ngSubmit)="saveDriver()">
            <div class="modal-body">
              <div class="form-group" *ngIf="!isEditMode()">
                <label>Site Assigned</label>
                <select class="form-control" [(ngModel)]="formData.siteId" name="siteId" required>
                  <option *ngFor="let s of authService.authorizedSites()" [value]="s.id">
                    {{ s.name }} ({{ s.code }})
                  </option>
                </select>
              </div>

              <div class="form-group">
                <label>Full Name</label>
                <input type="text" class="form-control" [(ngModel)]="formData.fullName" name="fullName" placeholder="e.g. Marcus Brody" autocomplete="off" required />
              </div>

              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:1;">
                  <label>CDL License #</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.licenseNumber" name="licenseNumber" placeholder="CDL-NY-88219" autocomplete="off" required />
                </div>
                <div class="form-group" style="flex:1;">
                  <label>Status</label>
                  <select class="form-control" [(ngModel)]="formData.status" name="status">
                    <option value="Available">Available</option>
                    <option value="OnTrip">On Trip</option>
                    <option value="OffDuty">Off Duty</option>
                  </select>
                </div>
              </div>

              <div class="form-group">
                <label>Phone Number</label>
                <input type="text" class="form-control" [(ngModel)]="formData.phone" name="phone" placeholder="+1 (555) 000-0000" autocomplete="off" required />
              </div>

              <div class="form-group">
                <label>Assign Fleet Truck / Vehicle</label>
                <select class="form-control" [(ngModel)]="formData.assignedVehicleId" name="assignedVehicleId">
                  <option [ngValue]="null">-- None (Unassigned Truck) --</option>
                  <option *ngFor="let v of vehicles()" [value]="v.id">
                    🚚 {{ v.plateNumber }} ({{ v.make }} {{ v.model }})
                  </option>
                </select>
              </div>
            </div>

            <div class="modal-footer">
              <button type="button" (click)="closeModal()" class="btn btn-secondary">Cancel</button>
              <button type="submit" class="btn btn-primary" [disabled]="submitting()">
                {{ submitting() ? 'Saving...' : (isEditMode() ? 'Update Driver' : 'Save Driver') }}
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
export class DriversComponent implements OnInit, OnDestroy {
  authService = inject(AuthService);
  private driverService = inject(DriverService);
  private vehicleService = inject(VehicleService);

  drivers = signal<Driver[]>([]);
  vehicles = signal<Vehicle[]>([]);
  loading = signal(false);
  showModal = signal(false);
  isEditMode = signal(false);
  submitting = signal(false);

  currentDriverId: string | null = null;
  formData: any = {};

  private subs = new Subscription();

  ngOnInit(): void {
    this.loadDrivers();
    this.loadVehicles();
    this.subs.add(
      this.authService.siteChanged$.subscribe(() => {
        this.loadDrivers();
        this.loadVehicles();
      })
    );
    this.subs.add(
      this.authService.tenantChanged$.subscribe(() => {
        this.loadDrivers();
        this.loadVehicles();
      })
    );
  }

  ngOnDestroy(): void {
    this.subs.unsubscribe();
  }

  loadDrivers(): void {
    this.loading.set(true);
    this.driverService.getAll().subscribe({
      next: (data) => {
        this.drivers.set(data);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  loadVehicles(): void {
    this.vehicleService.getAll().subscribe({
      next: (data) => this.vehicles.set(data),
      error: () => {}
    });
  }

  openAddModal(): void {
    this.isEditMode.set(false);
    this.currentDriverId = null;
    this.formData = {
      siteId: this.authService.activeSiteId() || this.authService.authorizedSites()[0]?.id,
      fullName: '',
      licenseNumber: '',
      phone: '',
      status: 'Available',
      assignedVehicleId: null as string | null
    };
    this.showModal.set(true);
  }

  openEditModal(d: Driver): void {
    this.isEditMode.set(true);
    this.currentDriverId = d.id;
    this.formData = {
      siteId: d.siteId,
      fullName: d.fullName,
      licenseNumber: d.licenseNumber,
      phone: d.phone,
      status: d.status,
      assignedVehicleId: d.assignedVehicleId || null
    };
    this.showModal.set(true);
  }

  closeModal(): void {
    this.showModal.set(false);
  }

  saveDriver(): void {
    this.submitting.set(true);
    const chosen = this.vehicles().find(v => v.id === this.formData.assignedVehicleId);
    this.formData.assignedVehiclePlate = chosen ? chosen.plateNumber : null;

    if (this.isEditMode() && this.currentDriverId) {
      this.driverService.update(this.currentDriverId, this.formData).subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeModal();
          this.loadDrivers();
        },
        error: (err) => {
          this.submitting.set(false);
          alert(err.error?.message || 'Failed to update driver.');
        }
      });
    } else {
      this.driverService.create(this.formData).subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeModal();
          this.loadDrivers();
        },
        error: (err) => {
          this.submitting.set(false);
          alert(err.error?.message || 'Failed to create driver.');
        }
      });
    }
  }

  deleteDriver(d: Driver): void {
    if (!confirm(`Delete driver ${d.fullName}?`)) return;
    this.driverService.delete(d.id).subscribe({
      next: () => this.loadDrivers(),
      error: (err) => alert(err.error?.message || 'Failed to delete driver.')
    });
  }

  getStatusClass(status: string): string {
    switch (status?.toLowerCase()) {
      case 'available': return 'badge-success';
      case 'ontrip': return 'badge-info';
      case 'offduty': return 'badge-neutral';
      default: return 'badge-neutral';
    }
  }
}
