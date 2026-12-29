import { Component, inject, OnInit, OnDestroy, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Subscription } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { UserService, RoleService, SiteService } from '../../core/services/api.services';
import { User, Role, Site } from '../../core/models/models';
import { HasPermissionDirective } from '../../core/directives/has-permission.directive';

@Component({
  selector: 'app-users',
  standalone: true,
  imports: [CommonModule, FormsModule, HasPermissionDirective],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>User Accounts & Site Assignments</h2>
          <p>
            Manage User Credentials, Assigned Roles, and Authorized Sites for
            <strong>{{ authService.currentUser()?.tenantName || 'Global' }}</strong>
          </p>
        </div>

        <button
          *hasPermission="'Users.Create'"
          (click)="openAddModal()"
          class="btn btn-primary">
          <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><line x1="12" y1="5" x2="12" y2="19"></line><line x1="5" y1="12" x2="19" y2="12"></line></svg>
          <span>Create New User</span>
        </button>
      </div>

      <!-- Users Table -->
      <div class="card">
        <div class="card-header" style="display:flex; justify-content:space-between; align-items:center; flex-wrap:wrap; gap:0.5rem;">
          <div style="display:flex; align-items:center; gap:0.75rem;">
            <h3>User Directory ({{ users().length }} Users)</h3>
            <span class="badge badge-info" *ngIf="filterBySite() && authService.activeSite() as s">
              📍 Site: {{ s.name }} ({{ s.code }})
            </span>
            <span class="badge badge-neutral" *ngIf="!filterBySite()">
              🌐 All Sites (Organization-Wide)
            </span>
          </div>

          <div style="display:flex; gap:0.5rem; align-items:center;">
            <button (click)="toggleSiteFilter()" class="btn btn-outline btn-sm">
              {{ filterBySite() ? 'Show All Sites' : 'Filter by Active Site' }}
            </button>
            <button (click)="loadUsers()" class="btn btn-outline btn-sm">Refresh</button>
          </div>
        </div>

        <div class="table-responsive">
          <table class="table">
            <thead>
              <tr>
                <th>User Details</th>
                <th>Role</th>
                <th>Tenant</th>
                <th>Authorized Sites (Single / Multi-Site)</th>
                <th>Status</th>
                <th style="text-align: right;">Actions</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let u of users()">
                <td>
                  <div style="font-weight: 600;">{{ u.fullName }}</div>
                  <div style="font-size: 0.75rem; color: #64748b;">{{ u.email }}</div>
                </td>
                <td>
                  <span class="badge badge-info">{{ u.roleName }}</span>
                </td>
                <td>{{ u.tenantName || 'Global' }}</td>
                <td>
                  <div style="display: flex; flex-wrap: wrap; gap: 0.25rem;">
                    <span *ngFor="let s of u.assignedSites" class="badge badge-neutral">
                      📍 {{ s.name }} ({{ s.code }})
                    </span>
                    <span *ngIf="!u.assignedSites.length" style="font-size: 0.75rem; color: #94a3b8; font-style: italic;">
                      {{ u.roleName === 'Super Admin' ? 'All Global Sites' : (u.roleName === 'Tenant Admin' ? 'All Tenant Sites' : 'No Sites Assigned') }}
                    </span>
                  </div>
                </td>
                <td>
                  <span class="badge" [ngClass]="u.isActive ? 'badge-success' : 'badge-danger'">
                    {{ u.isActive ? 'Active' : 'Inactive' }}
                  </span>
                </td>
                <td style="text-align: right;">
                  <button
                    *hasPermission="'Users.Edit'"
                    (click)="openEditModal(u)"
                    class="btn btn-outline btn-sm"
                    style="margin-right: 0.35rem;">
                    Edit
                  </button>
                  <button
                    *hasPermission="'Users.Delete'"
                    (click)="deleteUser(u)"
                    class="btn btn-danger btn-sm"
                    [disabled]="u.id === authService.currentUser()?.id">
                    Delete
                  </button>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <!-- Add / Edit Modal (Requirement 2 & 4: Assign one or multiple sites) -->
      <div *ngIf="showModal()" class="modal-backdrop">
        <div class="modal-dialog">
          <form (ngSubmit)="saveUser()">
            <div class="modal-header">
              <h3>{{ isEditMode() ? 'Edit User & Site Access' : 'Create User Account' }}</h3>
              <button type="button" (click)="closeModal()" class="btn-close">×</button>
            </div>

            <div class="modal-body">
              <div class="form-group">
                <label>Full Name</label>
                <input type="text" class="form-control" [(ngModel)]="formData.fullName" name="fullName" placeholder="e.g. John Doe" required />
              </div>

              <div class="form-group" *ngIf="!isEditMode()">
                <label>Email Address</label>
                <input type="email" class="form-control" [(ngModel)]="formData.email" name="email" placeholder="john.doe@company.com" required />
              </div>

              <div class="form-row" style="display: flex; gap: 1rem;">
                <div class="form-group" style="flex: 1;">
                  <label>Assigned Role</label>
                  <select class="form-control" [(ngModel)]="formData.roleId" name="roleId" required>
                    <option *ngFor="let r of availableRoles()" [value]="r.id">
                      {{ r.name }} {{ r.isSystemRole ? '(Built-in)' : '' }}
                    </option>
                  </select>
                </div>
                <div class="form-group" style="flex: 1;" *ngIf="isEditMode()">
                  <label>Account Status</label>
                  <select class="form-control" [(ngModel)]="formData.isActive" name="isActive">
                    <option [ngValue]="true">Active</option>
                    <option [ngValue]="false">Inactive</option>
                  </select>
                </div>
              </div>

              <div class="form-group">
                <label>{{ isEditMode() ? 'Reset Password (optional)' : 'Password (for login) *' }}</label>
                <div style="position: relative;">
                  <input
                    [type]="showPassword ? 'text' : 'password'"
                    class="form-control"
                    [(ngModel)]="formData.password"
                    name="password"
                    [placeholder]="isEditMode() ? 'Leave blank to keep existing' : 'Enter user login password'"
                    [required]="!isEditMode()"
                    style="padding-right: 2.5rem;" />
                  <button type="button" (click)="togglePasswordVisibility()" style="position: absolute; right: 0.5rem; top: 50%; transform: translateY(-50%); background: none; border: none; cursor: pointer; color: #64748b;">
                    {{ showPassword ? '🙈' : '👁️' }}
                  </button>
                </div>
              </div>

              <!-- Multi-Site Selection Checkboxes (Requirement 4) -->
              <div class="form-group">
                <label style="font-weight: 600; color: #1e293b; margin-bottom: 0.5rem;">
                  Authorized Sites (Single or Multi-Site Assignment):
                </label>
                <div class="sites-checkbox-list">
                  <label *ngFor="let s of availableSites()" class="site-checkbox-item">
                    <input
                      type="checkbox"
                      [checked]="isSiteSelected(s.id)"
                      (change)="toggleSite(s.id)" />
                    <span>📍 {{ s.name }} ({{ s.code }}) — {{ s.city }}</span>
                  </label>
                  <div *ngIf="!availableSites().length" style="font-size:0.75rem; color:#94a3b8;">
                    No sites available for this tenant yet.
                  </div>
                </div>
                <div class="form-hint">
                  Selecting 1 site creates a Single-Site User. Selecting 2+ sites allows the user to switch sites dynamically from the header.
                </div>
              </div>
            </div>

            <div class="modal-footer">
              <button type="button" (click)="closeModal()" class="btn btn-secondary">Cancel</button>
              <button type="submit" class="btn btn-primary" [disabled]="submitting()">
                {{ submitting() ? 'Saving...' : (isEditMode() ? 'Update User' : 'Create User') }}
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

    .sites-checkbox-list {
      background: #f8fafc;
      border: 1px solid var(--border-color);
      border-radius: var(--radius-sm);
      padding: 0.75rem;
      max-height: 160px;
      overflow-y: auto;
      display: flex;
      flex-direction: column;
      gap: 0.5rem;

      .site-checkbox-item {
        display: flex;
        align-items: center;
        gap: 0.625rem;
        font-size: 0.8125rem;
        cursor: pointer;
        padding: 0.25rem 0.5rem;
        border-radius: var(--radius-sm);

        &:hover {
          background-color: #f1f5f9;
        }

        input {
          cursor: pointer;
          width: 16px;
          height: 16px;
        }
      }
    }
  `]
})
export class UsersComponent implements OnInit, OnDestroy {
  authService = inject(AuthService);
  private userService = inject(UserService);
  private roleService = inject(RoleService);
  private siteService = inject(SiteService);

  users = signal<User[]>([]);
  availableRoles = signal<Role[]>([]);
  availableSites = signal<Site[]>([]);
  loading = signal(false);
  showModal = signal(false);
  isEditMode = signal(false);
  submitting = signal(false);
  showPassword = false;
  filterBySite = signal(true);

  currentUserId: string | null = null;
  formData: any = {};
  private subs = new Subscription();

  ngOnInit(): void {
    this.loadUsers();
    this.loadResources();

    // Re-filter when the user switches site or tenant in the top header
    this.subs.add(
      this.authService.siteChanged$.subscribe(() => {
        this.loadUsers();
        this.loadResources();
      })
    );
    this.subs.add(
      this.authService.tenantChanged$.subscribe(() => {
        this.loadUsers();
        this.loadResources();
      })
    );
  }

  ngOnDestroy(): void {
    this.subs.unsubscribe();
  }

  toggleSiteFilter(): void {
    this.filterBySite.update(v => !v);
    this.loadUsers();
  }

  togglePasswordVisibility(): void {
    this.showPassword = !this.showPassword;
  }

  loadUsers(): void {
    this.loading.set(true);
    const allSites = !this.filterBySite();
    this.userService.getAll(undefined, undefined, allSites).subscribe({
      next: (data) => {
        this.users.set(data);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  loadResources(): void {
    this.roleService.getAll().subscribe(r => this.availableRoles.set(r));
    this.siteService.getAll().subscribe(s => this.availableSites.set(s));
  }

  openAddModal(): void {
    this.loadResources();
    this.isEditMode.set(false);
    this.currentUserId = null;
    this.showPassword = false;
    this.formData = {
      fullName: '',
      email: '',
      password: '',
      phoneNumber: '',
      roleId: this.availableRoles()[0]?.id || '',
      siteIds: []
    };
    this.showModal.set(true);
  }

  openEditModal(u: User): void {
    this.loadResources();
    this.isEditMode.set(true);
    this.currentUserId = u.id;
    this.showPassword = false;
    this.formData = {
      fullName: u.fullName,
      email: u.email,
      password: '',
      phoneNumber: u.phoneNumber,
      roleId: u.roleId,
      isActive: u.isActive,
      siteIds: u.assignedSites ? u.assignedSites.map(s => s.id) : []
    };
    this.showModal.set(true);
  }

  closeModal(): void {
    this.showModal.set(false);
  }

  isSiteSelected(siteId: string): boolean {
    return this.formData.siteIds?.includes(siteId) ?? false;
  }

  toggleSite(siteId: string): void {
    if (!this.formData.siteIds) this.formData.siteIds = [];
    const index = this.formData.siteIds.indexOf(siteId);
    if (index >= 0) {
      this.formData.siteIds.splice(index, 1);
    } else {
      this.formData.siteIds.push(siteId);
    }
  }

  saveUser(): void {
    this.submitting.set(true);
    if (this.isEditMode() && this.currentUserId) {
      const payload: any = {
        fullName: this.formData.fullName,
        phoneNumber: this.formData.phoneNumber,
        roleId: this.formData.roleId,
        isActive: this.formData.isActive,
        siteIds: this.formData.siteIds
      };
      if (this.formData.password) {
        payload.newPassword = this.formData.password;
      }

      this.userService.update(this.currentUserId, payload).subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeModal();
          this.loadUsers();
        },
        error: (err) => {
          this.submitting.set(false);
          alert(err.error?.message || 'Failed to update user.');
        }
      });
    } else {
      this.userService.create(this.formData).subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeModal();
          this.loadUsers();
        },
        error: (err) => {
          this.submitting.set(false);
          alert(err.error?.message || 'Failed to create user.');
        }
      });
    }
  }

  deleteUser(u: User): void {
    if (!confirm(`Are you sure you want to delete user ${u.fullName} (${u.email})?`)) return;
    this.userService.delete(u.id).subscribe({
      next: () => this.loadUsers(),
      error: (err) => alert(err.error?.message || 'Failed to delete user.')
    });
  }
}
