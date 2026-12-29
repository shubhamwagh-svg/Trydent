import { Component, inject, OnInit, OnDestroy, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Subscription } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { RoleService, PermissionService } from '../../core/services/api.services';
import { Role, Permission } from '../../core/models/models';
import { HasPermissionDirective } from '../../core/directives/has-permission.directive';

@Component({
  selector: 'app-roles',
  standalone: true,
  imports: [CommonModule, FormsModule, HasPermissionDirective],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>Roles & Dynamic Access Control (RBAC)</h2>
          <p>
            Configure Custom Roles and Module/Action Permissions for
            <strong>{{ authService.currentUser()?.tenantName || 'Global' }}</strong>
          </p>
        </div>

        <button
          *hasPermission="'Roles.Create'"
          (click)="openAddModal()"
          class="btn btn-primary">
          <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><line x1="12" y1="5" x2="12" y2="19"></line><line x1="5" y1="12" x2="19" y2="12"></line></svg>
          <span>Create Custom Role</span>
        </button>
      </div>

      <!-- Roles Table -->
      <div class="card">
        <div class="card-header">
          <h3>Configured Roles ({{ roles().length }})</h3>
          <button (click)="loadRoles()" class="btn btn-outline btn-sm">Refresh</button>
        </div>

        <div class="table-responsive">
          <table class="table">
            <thead>
              <tr>
                <th>Role Name</th>
                <th>Description</th>
                <th>Type</th>
                <th>Users Assigned</th>
                <th>Active Permissions</th>
                <th style="text-align: right;">Actions</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let r of roles()">
                <td>
                  <strong>{{ r.name }}</strong>
                </td>
                <td>{{ r.description }}</td>
                <td>
                  <span class="badge" [ngClass]="r.isSystemRole ? 'badge-warning' : 'badge-info'">
                    {{ r.isSystemRole ? 'System Built-In' : 'Custom Tenant Role' }}
                  </span>
                </td>
                <td>
                  <span class="badge badge-neutral">{{ r.userCount }} users</span>
                </td>
                <td>
                  <span class="badge badge-success">{{ r.permissions.length }} permissions</span>
                </td>
                <td style="text-align: right;">
                  <button
                    *ngIf="!r.isSystemRole"
                    (click)="openEditModal(r)"
                    class="btn btn-outline btn-sm"
                    style="margin-right: 0.35rem;">
                    Configure
                  </button>
                  <button
                    *ngIf="!r.isSystemRole"
                    (click)="deleteRole(r)"
                    class="btn btn-danger btn-sm"
                    [disabled]="r.userCount > 0">
                    Delete
                  </button>
                  <span *ngIf="r.isSystemRole" style="font-size:0.75rem; color:#94a3b8; font-style:italic;">
                    Protected
                  </span>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <!-- Add / Edit Role Modal with Permission Matrix (Requirement 3) -->
      <div *ngIf="showModal()" class="modal-backdrop">
        <div class="modal-dialog" style="max-width: 680px;">
          <div class="modal-header">
            <h3>{{ isEditMode() ? 'Edit Role & Permissions' : 'Create Custom Tenant Role' }}</h3>
            <button (click)="closeModal()" class="btn-close">×</button>
          </div>

          <form (ngSubmit)="saveRole()">
            <div class="modal-body">
              <div class="form-group">
                <label>Role Name</label>
                <input type="text" class="form-control" [(ngModel)]="formData.name" name="name" placeholder="e.g. Warehouse Supervisor" required />
              </div>

              <div class="form-group">
                <label>Description</label>
                <textarea class="form-control" rows="2" [(ngModel)]="formData.description" name="description" placeholder="Describe responsibilities and privileges..."></textarea>
              </div>

              <!-- Permission Matrix -->
              <div class="permission-matrix-section">
                <div class="matrix-header">
                  <h4>MODULE & ACTION PERMISSIONS MATRIX</h4>
                  <div class="matrix-actions">
                    <button type="button" (click)="selectAllPermissions()" class="btn btn-outline btn-sm">Select All</button>
                    <button type="button" (click)="clearAllPermissions()" class="btn btn-outline btn-sm">Clear All</button>
                  </div>
                </div>

                <div class="matrix-table-wrapper">
                  <table class="table matrix-table">
                    <thead>
                      <tr>
                        <th>Module</th>
                        <th *ngFor="let act of actionList" style="text-align: center;">{{ act }}</th>
                      </tr>
                    </thead>
                    <tbody>
                      <tr *ngFor="let mod of moduleList">
                        <td><strong>{{ mod }}</strong></td>
                        <td *ngFor="let act of actionList" style="text-align: center;">
                          <input
                            type="checkbox"
                            [checked]="hasMatrixPermission(mod, act)"
                            (change)="toggleMatrixPermission(mod, act)"
                            style="cursor: pointer; width: 16px; height: 16px;" />
                        </td>
                      </tr>
                    </tbody>
                  </table>
                </div>
              </div>
            </div>

            <div class="modal-footer">
              <button type="button" (click)="closeModal()" class="btn btn-secondary">Cancel</button>
              <button type="submit" class="btn btn-primary" [disabled]="submitting()">
                {{ submitting() ? 'Saving...' : (isEditMode() ? 'Update Role' : 'Create Role') }}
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

    .permission-matrix-section {
      margin-top: 1.25rem;
      border: 1px solid var(--border-color);
      border-radius: var(--radius-sm);
      overflow: hidden;

      .matrix-header {
        padding: 0.75rem 1rem;
        background: #f8fafc;
        border-bottom: 1px solid var(--border-color);
        display: flex;
        align-items: center;
        justify-content: space-between;

        h4 {
          font-size: 0.75rem;
          font-weight: 700;
          color: #475569;
          letter-spacing: 0.05em;
        }

        .matrix-actions {
          display: flex;
          gap: 0.5rem;
        }
      }

      .matrix-table-wrapper {
        max-height: 280px;
        overflow-y: auto;
      }

      .matrix-table {
        margin: 0;
        th, td {
          padding: 0.5rem 0.75rem;
          font-size: 0.8125rem;
        }
      }
    }
  `]
})
export class RolesComponent implements OnInit {
  authService = inject(AuthService);
  private roleService = inject(RoleService);
  private permissionService = inject(PermissionService);

  roles = signal<Role[]>([]);
  allPermissions = signal<Permission[]>([]);
  loading = signal(false);
  showModal = signal(false);
  isEditMode = signal(false);
  submitting = signal(false);

  currentRoleId: string | null = null;
  formData: { name: string; description: string; permissions: string[] } = {
    name: '',
    description: '',
    permissions: []
  };

  moduleList = ['Dashboard', 'Vehicles', 'Shipments', 'Drivers', 'Sites', 'Roles', 'Users', 'Reports'];
  actionList = ['View', 'Create', 'Edit', 'Delete', 'Export'];
  private subs = new Subscription();

  ngOnInit(): void {
    this.loadRoles();
    this.permissionService.getAll().subscribe(perms => this.allPermissions.set(perms));

    // Reload roles immediately when tenant scope changes
    this.subs.add(
      this.authService.tenantChanged$.subscribe(() => {
        this.loadRoles();
      })
    );
  }

  ngOnDestroy(): void {
    this.subs.unsubscribe();
  }

  loadRoles(): void {
    this.loading.set(true);
    this.roleService.getAll().subscribe({
      next: (data) => {
        this.roles.set(data);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  openAddModal(): void {
    this.isEditMode.set(false);
    this.currentRoleId = null;
    this.formData = {
      name: '',
      description: '',
      permissions: ['Dashboard.View', 'Vehicles.View', 'Shipments.View']
    };
    this.showModal.set(true);
  }

  openEditModal(r: Role): void {
    this.isEditMode.set(true);
    this.currentRoleId = r.id;
    this.formData = {
      name: r.name,
      description: r.description,
      permissions: [...r.permissions]
    };
    this.showModal.set(true);
  }

  closeModal(): void {
    this.showModal.set(false);
  }

  hasMatrixPermission(mod: string, act: string): boolean {
    const key = `${mod}.${act}`.toLowerCase();
    return this.formData.permissions.some(p => p.toLowerCase() === key);
  }

  toggleMatrixPermission(mod: string, act: string): void {
    const key = `${mod}.${act}`;
    const existsIndex = this.formData.permissions.findIndex(p => p.toLowerCase() === key.toLowerCase());
    if (existsIndex >= 0) {
      this.formData.permissions.splice(existsIndex, 1);
    } else {
      this.formData.permissions.push(key);
    }
  }

  selectAllPermissions(): void {
    const all: string[] = [];
    for (const mod of this.moduleList) {
      for (const act of this.actionList) {
        all.push(`${mod}.${act}`);
      }
    }
    this.formData.permissions = all;
  }

  clearAllPermissions(): void {
    this.formData.permissions = [];
  }

  saveRole(): void {
    this.submitting.set(true);
    if (this.isEditMode() && this.currentRoleId) {
      this.roleService.update(this.currentRoleId, this.formData).subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeModal();
          this.loadRoles();
          this.authService.refreshProfile().subscribe();
        },
        error: (err) => {
          this.submitting.set(false);
          alert(err.error?.message || 'Failed to update role.');
        }
      });
    } else {
      this.roleService.create(this.formData).subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeModal();
          this.loadRoles();
        },
        error: (err) => {
          this.submitting.set(false);
          alert(err.error?.message || 'Failed to create role.');
        }
      });
    }
  }

  deleteRole(r: Role): void {
    if (!confirm(`Are you sure you want to delete role ${r.name}?`)) return;
    this.roleService.delete(r.id).subscribe({
      next: () => this.loadRoles(),
      error: (err) => alert(err.error?.message || 'Failed to delete role.')
    });
  }
}
