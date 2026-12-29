import { Component, inject, OnInit, OnDestroy, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Subscription } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { VehicleService } from '../../core/services/api.services';
import { Vehicle } from '../../core/models/models';
import { HasPermissionDirective } from '../../core/directives/has-permission.directive';

@Component({
  selector: 'app-vehicles',
  standalone: true,
  imports: [CommonModule, FormsModule, HasPermissionDirective],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>Fleet & Vehicle Management (VMS)</h2>
          <p>
            Site Context:
            <strong>{{ authService.activeSite()?.name || 'All Authorized Sites' }}</strong>
          </p>
        </div>

        <div class="header-actions">
          <button
            *hasPermission="'Vehicles.Export'"
            (click)="exportVehicles()"
            class="btn btn-outline"
            [disabled]="exporting()">
            <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"></path><polyline points="7 10 12 15 17 10"></polyline><line x1="12" y1="15" x2="12" y2="3"></line></svg>
            <span>{{ exporting() ? 'Exporting...' : 'Export CSV' }}</span>
          </button>

          <button
            *hasPermission="'Vehicles.Create'"
            (click)="openAddModal()"
            class="btn btn-primary">
            <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><line x1="12" y1="5" x2="12" y2="19"></line><line x1="5" y1="12" x2="19" y2="12"></line></svg>
            <span>Add Vehicle</span>
          </button>
        </div>
      </div>

      <!-- Vehicles Table Card -->
      <div class="card">
        <div class="card-header">
          <h3>Registered Fleet ({{ vehicles().length }} Vehicles)</h3>
          <button (click)="loadVehicles()" class="btn btn-outline btn-sm">Refresh</button>
        </div>

        <div class="table-responsive">
          <table class="table">
            <thead>
              <tr>
                <th>Plate Number</th>
                <th>Vehicle Details</th>
                <th>Site Assigned</th>
                <th>VIN</th>
                <th>Mileage</th>
                <th>Capacity (KG)</th>
                <th>Status</th>
                <th style="text-align: right;">Actions</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let v of vehicles()">
                <td><strong>{{ v.plateNumber }}</strong></td>
                <td>
                  <div style="font-weight: 600;">{{ v.make }} {{ v.model }}</div>
                  <div style="font-size: 0.75rem; color: #64748b;">Year: {{ v.year }}</div>
                </td>
                <td>
                  <span class="badge badge-neutral">{{ v.siteName }}</span>
                </td>
                <td><code style="font-size: 0.75rem;">{{ v.vin }}</code></td>
                <td>{{ v.mileage | number }} km</td>
                <td>{{ v.capacityKg | number }} kg</td>
                <td>
                  <span class="badge" [ngClass]="getStatusClass(v.status)">{{ v.status }}</span>
                </td>
                <td style="text-align: right;">
                  <button
                    *hasPermission="'Vehicles.Edit'"
                    (click)="openEditModal(v)"
                    class="btn btn-outline btn-sm"
                    style="margin-right: 0.35rem;">
                    Edit
                  </button>
                  <button
                    *hasPermission="'Vehicles.Delete'"
                    (click)="deleteVehicle(v)"
                    class="btn btn-danger btn-sm">
                    Delete
                  </button>
                </td>
              </tr>
              <tr *ngIf="!vehicles().length && !loading()">
                <td colspan="8" style="text-align: center; color: #94a3b8; padding: 3rem;">
                  No vehicles found for the current site.
                </td>
              </tr>
              <tr *ngIf="loading()">
                <td colspan="8" style="text-align: center; color: #64748b; padding: 2rem;">
                  Loading vehicle records...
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
            <h3>{{ isEditMode() ? 'Edit Vehicle' : 'Register New Vehicle' }}</h3>
            <button (click)="closeModal()" class="btn-close">×</button>
          </div>

          <form (ngSubmit)="saveVehicle()">
            <div class="modal-body">
              <div class="form-group">
                <label>Assigned Site</label>
                <select class="form-control" [(ngModel)]="formData.siteId" name="siteId" required>
                  <option *ngFor="let s of authService.authorizedSites()" [value]="s.id">
                    {{ s.name }} ({{ s.code }})
                  </option>
                </select>
              </div>

              <div class="form-row" style="display: flex; gap: 1rem;">
                <div class="form-group" style="flex: 1;">
                  <label>License Plate</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.plateNumber" name="plateNumber" placeholder="e.g. NY-VMS-101" required />
                </div>
                <div class="form-group" style="flex: 1;">
                  <label>VIN</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.vin" name="vin" placeholder="17-char VIN" required />
                </div>
              </div>

              <div class="form-row" style="display: flex; gap: 1rem;">
                <div class="form-group" style="flex: 1;">
                  <label>Make</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.make" name="make" placeholder="e.g. Freightliner" required />
                </div>
                <div class="form-group" style="flex: 1;">
                  <label>Model</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.model" name="model" placeholder="e.g. Cascadia" required />
                </div>
              </div>

              <div class="form-row" style="display: flex; gap: 1rem;">
                <div class="form-group" style="flex: 1;">
                  <label>Year</label>
                  <input type="number" class="form-control" [(ngModel)]="formData.year" name="year" required />
                </div>
                <div class="form-group" style="flex: 1;">
                  <label>Status</label>
                  <select class="form-control" [(ngModel)]="formData.status" name="status">
                    <option value="Active">Active</option>
                    <option value="InMaintenance">In Maintenance</option>
                    <option value="Dispatched">Dispatched</option>
                    <option value="Inactive">Inactive</option>
                  </select>
                </div>
              </div>

              <div class="form-row" style="display: flex; gap: 1rem;">
                <div class="form-group" style="flex: 1;">
                  <label>Mileage (km)</label>
                  <input type="number" class="form-control" [(ngModel)]="formData.mileage" name="mileage" />
                </div>
                <div class="form-group" style="flex: 1;">
                  <label>Payload Capacity (kg)</label>
                  <input type="number" class="form-control" [(ngModel)]="formData.capacityKg" name="capacityKg" />
                </div>
              </div>
            </div>

            <div class="modal-footer">
              <button type="button" (click)="closeModal()" class="btn btn-secondary">Cancel</button>
              <button type="submit" class="btn btn-primary" [disabled]="submitting()">
                {{ submitting() ? 'Saving...' : (isEditMode() ? 'Update Vehicle' : 'Register Vehicle') }}
              </button>
            </div>
          </form>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .page-container {
      display: flex;
      flex-direction: column;
      gap: 1.5rem;
    }

    .page-header {
      display: flex;
      align-items: center;
      justify-content: space-between;

      h2 {
        font-size: 1.375rem;
        font-weight: 700;
        color: #0f172a;
      }

      p {
        font-size: 0.8125rem;
        color: #64748b;
        margin-top: 0.125rem;
      }

      .header-actions {
        display: flex;
        gap: 0.75rem;
      }
    }
  `]
})
export class VehiclesComponent implements OnInit, OnDestroy {
  authService = inject(AuthService);
  private vehicleService = inject(VehicleService);

  vehicles = signal<Vehicle[]>([]);
  loading = signal(false);
  exporting = signal(false);
  showModal = signal(false);
  isEditMode = signal(false);
  submitting = signal(false);

  currentVehicleId: string | null = null;
  formData: any = {};

  private subs = new Subscription();

  ngOnInit(): void {
    this.loadVehicles();

    // Auto-refresh when site or tenant scope changes
    this.subs.add(
      this.authService.siteChanged$.subscribe(() => {
        this.loadVehicles();
      })
    );
    this.subs.add(
      this.authService.tenantChanged$.subscribe(() => {
        this.loadVehicles();
      })
    );
  }

  ngOnDestroy(): void {
    this.subs.unsubscribe();
  }

  loadVehicles(): void {
    this.loading.set(true);
    this.vehicleService.getAll().subscribe({
      next: (data) => {
        this.vehicles.set(data);
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Error loading vehicles:', err);
        this.loading.set(false);
      }
    });
  }

  openAddModal(): void {
    this.isEditMode.set(false);
    this.currentVehicleId = null;
    this.formData = {
      siteId: this.authService.activeSiteId() || this.authService.authorizedSites()[0]?.id,
      plateNumber: '',
      vin: '',
      make: '',
      model: '',
      year: new Date().getFullYear(),
      status: 'Active',
      mileage: 0,
      capacityKg: 10000
    };
    this.showModal.set(true);
  }

  openEditModal(v: Vehicle): void {
    this.isEditMode.set(true);
    this.currentVehicleId = v.id;
    this.formData = {
      siteId: v.siteId,
      plateNumber: v.plateNumber,
      vin: v.vin,
      make: v.make,
      model: v.model,
      year: v.year,
      status: v.status,
      mileage: v.mileage,
      capacityKg: v.capacityKg
    };
    this.showModal.set(true);
  }

  closeModal(): void {
    this.showModal.set(false);
  }

  saveVehicle(): void {
    this.submitting.set(true);

    if (this.isEditMode() && this.currentVehicleId) {
      this.vehicleService.update(this.currentVehicleId, this.formData).subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeModal();
          this.loadVehicles();
        },
        error: (err) => {
          this.submitting.set(false);
          alert(err.error?.message || 'Failed to update vehicle.');
        }
      });
    } else {
      this.vehicleService.create(this.formData).subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeModal();
          this.loadVehicles();
        },
        error: (err) => {
          this.submitting.set(false);
          alert(err.error?.message || 'Failed to create vehicle.');
        }
      });
    }
  }

  deleteVehicle(v: Vehicle): void {
    if (!confirm(`Are you sure you want to delete vehicle ${v.plateNumber}?`)) return;

    this.vehicleService.delete(v.id).subscribe({
      next: () => this.loadVehicles(),
      error: (err) => alert(err.error?.message || 'Failed to delete vehicle.')
    });
  }

  exportVehicles(): void {
    this.exporting.set(true);
    this.vehicleService.exportCsv().subscribe({
      next: (blob) => {
        const url = window.URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = `vehicles-${new Date().toISOString().slice(0, 10)}.csv`;
        a.click();
        window.URL.revokeObjectURL(url);
        this.exporting.set(false);
      },
      error: () => this.exporting.set(false)
    });
  }

  getStatusClass(status: string): string {
    switch (status?.toLowerCase()) {
      case 'active': return 'badge-success';
      case 'inmaintenance': return 'badge-warning';
      case 'dispatched': return 'badge-info';
      default: return 'badge-neutral';
    }
  }
}
