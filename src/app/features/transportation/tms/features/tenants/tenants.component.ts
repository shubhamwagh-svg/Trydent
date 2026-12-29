import { Component, inject, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../../core/services/auth.service';
import { TenantService } from '../../core/services/api.services';
import { Tenant } from '../../core/models/models';

@Component({
  selector: 'app-tenants',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <div class="super-badge">
            <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><circle cx="12" cy="12" r="10"></circle><line x1="2" y1="12" x2="22" y2="12"></line><path d="M12 2a15.3 15.3 0 0 1 4 10 15.3 15.3 0 0 1-4 10 15.3 15.3 0 0 1-4-10 15.3 15.3 0 0 1 4-10z"></path></svg>
            <span>Super Admin Global Control</span>
          </div>
          <h2>Tenant Organizations Management</h2>
          <p>Create, manage, and monitor independent tenant organizations across the platform.</p>
        </div>

        <button (click)="openAddModal()" class="btn btn-primary">
          <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><line x1="12" y1="5" x2="12" y2="19"></line><line x1="5" y1="12" x2="19" y2="12"></line></svg>
          <span>Onboard New Tenant</span>
        </button>
      </div>

      <!-- Tenants Grid -->
      <div class="tenants-grid">
        <div *ngFor="let t of tenants()" class="tenant-card card">
          <div class="card-header">
            <div>
              <h3>{{ t.name }}</h3>
              <span class="tenant-code">{{ t.code }}</span>
            </div>
            <span class="badge" [ngClass]="t.isActive ? 'badge-success' : 'badge-danger'">
              {{ t.isActive ? 'Active' : 'Deactivated' }}
            </span>
          </div>

          <div class="card-body">
            <div class="tenant-info-row" *ngIf="t.adminEmail" style="color: #1e40af; font-weight: 600;">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2"></path><circle cx="12" cy="7" r="4"></circle></svg>
              <span>Login: {{ t.adminEmail }}</span>
            </div>
            <div class="tenant-info-row" *ngIf="t.contactEmail">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M4 4h16c1.1 0 2 .9 2 2v12c0 1.1-.9 2-2 2H4c-1.1 0-2-.9-2-2V6c0-1.1.9-2 2-2z"></path><polyline points="22,6 12,13 2,6"></polyline></svg>
              <span>Contact: {{ t.contactEmail }}</span>
            </div>
            <div class="tenant-info-row" *ngIf="t.contactPhone">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M22 16.92v3a2 2 0 0 1-2.18 2 19.79 19.79 0 0 1-8.63-3.07 19.5 19.5 0 0 1-6-6 19.79 19.79 0 0 1-3.07-8.67A2 2 0 0 1 4.11 2h3a2 2 0 0 1 2 1.72 12.84 12.84 0 0 0 .7 2.81 2 2 0 0 1-.45 2.11L8.09 9.91a16 16 0 0 0 6 6l1.27-1.27a2 2 0 0 1 2.11-.45 12.84 12.84 0 0 0 2.81.7A2 2 0 0 1 22 16.92z"></path></svg>
              <span>Phone: {{ t.contactPhone }}</span>
            </div>

            <div class="tenant-stats">
              <div class="t-stat">
                <span class="t-stat-num">{{ t.siteCount }}</span>
                <span class="t-stat-lbl">Operating Sites</span>
              </div>
              <div class="t-stat">
                <span class="t-stat-num">{{ t.userCount }}</span>
                <span class="t-stat-lbl">Users / Admins</span>
              </div>
            </div>
          </div>

          <div class="card-footer" style="padding: 0.75rem 1.25rem; border-top: 1px solid var(--border-color); display: flex; justify-content: space-between; align-items: center; background:#f8fafc;">
            <button (click)="switchToTenant(t)" class="btn btn-outline btn-sm" title="Focus Dashboard on this tenant">
              Switch Scope
            </button>
            <div style="display:flex; gap:0.35rem;">
              <button (click)="openEditModal(t)" class="btn btn-secondary btn-sm">Edit</button>
              <button (click)="deleteTenant(t)" class="btn btn-danger btn-sm">Delete</button>
            </div>
          </div>
        </div>
      </div>

      <!-- Add / Edit Modal -->
      <div *ngIf="showModal()" class="modal-backdrop">
        <div class="modal-dialog">
          <form (ngSubmit)="saveTenant()">
            <div class="modal-header">
              <h3>{{ isEditMode() ? 'Edit Tenant & Admin Account' : 'Onboard New Tenant' }}</h3>
              <button type="button" (click)="closeModal()" class="btn-close">×</button>
            </div>

            <div class="modal-body">
              <div class="form-group">
                <label>Company / Organization Name</label>
                <input type="text" class="form-control" [(ngModel)]="formData.name" name="name" placeholder="e.g. Sarveshwar Logistics" required />
              </div>

              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:1;">
                  <label>Tenant Code (Uppercase)</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.code" name="code" placeholder="SARVESHWAR" required />
                </div>
                <div class="form-group" style="flex:1;" *ngIf="isEditMode()">
                  <label>Status</label>
                  <select class="form-control" [(ngModel)]="formData.isActive" name="isActive">
                    <option [ngValue]="true">Active</option>
                    <option [ngValue]="false">Deactivated</option>
                  </select>
                </div>
              </div>

              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:1;">
                  <label>Company Contact Email</label>
                  <input type="email" class="form-control" [(ngModel)]="formData.contactEmail" name="contactEmail" placeholder="contact@company.com" />
                </div>
                <div class="form-group" style="flex:1;">
                  <label>Company Contact Phone</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.contactPhone" name="contactPhone" placeholder="+91 9876543210" />
                </div>
              </div>

              <!-- Create initial tenant admin credentials if onboarding new tenant -->
              <div *ngIf="!isEditMode()" class="new-admin-box">
                <div class="new-admin-title">TENANT ADMINISTRATOR (LOGIN CREDENTIALS)</div>
                <div class="form-group">
                  <label>Admin Full Name</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.adminFullName" name="adminFullName" placeholder="e.g. Rajendra Sharma" />
                </div>
                <div class="form-row" style="display:flex; gap:1rem;">
                  <div class="form-group" style="flex:1;">
                    <label>Admin Login Email *</label>
                    <input type="email" class="form-control" [(ngModel)]="formData.adminEmail" name="adminEmail" placeholder="admin@company.com" required />
                  </div>
                  <div class="form-group" style="flex:1;">
                    <label>Admin Login Password *</label>
                    <div style="position: relative;">
                      <input [type]="showPassword ? 'text' : 'password'" class="form-control" [(ngModel)]="formData.adminPassword" name="adminPassword" placeholder="Enter password (no default)" required style="padding-right: 2.5rem;" />
                      <button type="button" (click)="togglePasswordVisibility()" style="position: absolute; right: 0.5rem; top: 50%; transform: translateY(-50%); background: none; border: none; cursor: pointer; color: #64748b;">
                        {{ showPassword ? '🙈' : '👁️' }}
                      </button>
                    </div>
                  </div>
                </div>
                <div style="font-size: 0.75rem; color: #64748b; margin-top: 0.35rem;">
                  Note: You must enter the password you want for this admin. No hardcoded or default password will be assigned.
                </div>
              </div>

              <!-- Edit existing admin password/email if editing -->
              <div *ngIf="isEditMode()" class="new-admin-box">
                <div class="new-admin-title">TENANT ADMINISTRATOR CREDENTIALS</div>
                <div class="form-row" style="display:flex; gap:1rem;">
                  <div class="form-group" style="flex:1;">
                    <label>Admin Login Email</label>
                    <input type="email" class="form-control" [(ngModel)]="formData.adminEmail" name="adminEmail" placeholder="admin@company.com" />
                  </div>
                  <div class="form-group" style="flex:1;">
                    <label>Reset Admin Password (Optional)</label>
                    <div style="position: relative;">
                      <input [type]="showPassword ? 'text' : 'password'" class="form-control" [(ngModel)]="formData.adminPassword" name="adminPassword" placeholder="Leave blank to keep current" style="padding-right: 2.5rem;" />
                      <button type="button" (click)="togglePasswordVisibility()" style="position: absolute; right: 0.5rem; top: 50%; transform: translateY(-50%); background: none; border: none; cursor: pointer; color: #64748b;">
                        {{ showPassword ? '🙈' : '👁️' }}
                      </button>
                    </div>
                  </div>
                </div>
              </div>
            </div>

            <div class="modal-footer">
              <button type="button" (click)="closeModal()" class="btn btn-secondary">Cancel</button>
              <button type="submit" class="btn btn-primary" [disabled]="submitting()">
                {{ submitting() ? 'Saving...' : (isEditMode() ? 'Save Changes' : 'Onboard Tenant') }}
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
      display: flex; align-items: flex-start; justify-content: space-between;

      .super-badge {
        display: inline-flex;
        align-items: center;
        gap: 0.35rem;
        background: #fef3c7;
        color: #92400e;
        border: 1px solid #fde68a;
        font-size: 0.75rem;
        font-weight: 700;
        padding: 0.2rem 0.5rem;
        border-radius: var(--radius-sm);
        margin-bottom: 0.5rem;
      }

      h2 { font-size: 1.375rem; font-weight: 700; color: #0f172a; }
      p { font-size: 0.8125rem; color: #64748b; margin-top: 0.125rem; }
    }

    .tenants-grid {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(340px, 1fr));
      gap: 1.25rem;

      .tenant-card {
        display: flex;
        flex-direction: column;

        .tenant-code {
          font-size: 0.75rem;
          font-weight: 700;
          color: #d97706;
          letter-spacing: 0.05em;
        }

        .tenant-info-row {
          display: flex;
          align-items: center;
          gap: 0.5rem;
          font-size: 0.8125rem;
          color: #475569;
          margin-bottom: 0.35rem;
        }

        .tenant-stats {
          display: flex;
          gap: 0.75rem;
          margin-top: 1rem;
          padding-top: 0.75rem;
          border-top: 1px solid var(--border-color);

          .t-stat {
            flex: 1;
            background: #f8fafc;
            border: 1px solid var(--border-color);
            border-radius: var(--radius-sm);
            padding: 0.5rem;
            text-align: center;

            .t-stat-num {
              display: block;
              font-size: 1.25rem;
              font-weight: 700;
              color: #0f172a;
            }

            .t-stat-lbl {
              font-size: 0.6875rem;
              color: #64748b;
            }
          }
        }
      }
    }

    .new-admin-box {
      margin-top: 1rem;
      padding: 0.875rem;
      background: #f8fafc;
      border: 1px dashed #cbd5e1;
      border-radius: var(--radius-sm);

      .new-admin-title {
        font-size: 0.6875rem;
        font-weight: 700;
        color: #475569;
        letter-spacing: 0.05em;
        margin-bottom: 0.75rem;
      }
    }
  `]
})
export class TenantsComponent implements OnInit {
  authService = inject(AuthService);
  private tenantService = inject(TenantService);

  tenants = signal<Tenant[]>([]);
  loading = signal(false);
  showModal = signal(false);
  isEditMode = signal(false);
  submitting = signal(false);
  showPassword = false;

  currentTenantId: string | null = null;
  formData: any = {};

  ngOnInit(): void {
    this.loadTenants();
  }

  togglePasswordVisibility(): void {
    this.showPassword = !this.showPassword;
  }

  loadTenants(): void {
    this.loading.set(true);
    this.tenantService.getAll().subscribe({
      next: (data) => {
        this.tenants.set(data);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  openAddModal(): void {
    this.isEditMode.set(false);
    this.currentTenantId = null;
    this.showPassword = false;
    this.formData = {
      name: '',
      code: '',
      contactEmail: '',
      contactPhone: '',
      adminFullName: '',
      adminEmail: '',
      adminPassword: '' // NO DEFAULT PASSWORD - user enters their own!
    };
    this.showModal.set(true);
  }

  openEditModal(t: Tenant): void {
    this.isEditMode.set(true);
    this.currentTenantId = t.id;
    this.showPassword = false;
    this.formData = {
      name: t.name,
      code: t.code,
      contactEmail: t.contactEmail,
      contactPhone: t.contactPhone,
      isActive: t.isActive,
      adminEmail: t.adminEmail || '',
      adminPassword: ''
    };
    this.showModal.set(true);
  }

  closeModal(): void {
    this.showModal.set(false);
  }

  saveTenant(): void {
    if (!this.formData.name?.trim()) {
      alert('Please enter a company name.');
      return;
    }
    if (!this.formData.code?.trim()) {
      alert('Please enter a tenant code.');
      return;
    }

    if (!this.isEditMode()) {
      if (this.formData.adminEmail?.trim() && !this.formData.adminPassword?.trim()) {
        alert('Please enter an Admin Login Password. No default password will be assigned.');
        return;
      }
    }

    this.submitting.set(true);
    if (this.isEditMode() && this.currentTenantId) {
      this.tenantService.update(this.currentTenantId, this.formData).subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeModal();
          this.loadTenants();
        },
        error: (err) => {
          this.submitting.set(false);
          alert(err.error?.message || 'Failed to update tenant.');
        }
      });
    } else {
      this.tenantService.create(this.formData).subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeModal();
          this.loadTenants();
        },
        error: (err) => {
          this.submitting.set(false);
          alert(err.error?.message || 'Failed to create tenant.');
        }
      });
    }
  }

  switchToTenant(t: Tenant): void {
    this.authService.switchTenant(t.id).subscribe({
      next: () => {
        alert(`Switched active context to tenant: ${t.name}`);
      }
    });
  }

  deleteTenant(t: Tenant): void {
    if (!confirm(`Warning: Deleting tenant "${t.name}" will permanently erase all associated sites, vehicles, users, and data from the database. Are you sure?`)) return;
    this.tenantService.delete(t.id).subscribe({
      next: () => this.loadTenants(),
      error: (err) => alert(err.error?.message || 'Failed to delete tenant.')
    });
  }
}
