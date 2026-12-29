import { Component, inject, OnInit, OnDestroy, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Subscription } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { SiteService } from '../../core/services/api.services';
import { Site } from '../../core/models/models';
import { HasPermissionDirective } from '../../core/directives/has-permission.directive';

@Component({
  selector: 'app-sites',
  standalone: true,
  imports: [CommonModule, FormsModule, HasPermissionDirective],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>Sites & Logistics Hubs</h2>
          <p>
            Operating Locations for
            <strong>{{ authService.currentUser()?.tenantName || 'All Tenants' }}</strong>
          </p>
        </div>

        <button
          *hasPermission="'Sites.Create'"
          (click)="openAddModal()"
          class="btn btn-primary">
          <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><line x1="12" y1="5" x2="12" y2="19"></line><line x1="5" y1="12" x2="19" y2="12"></line></svg>
          <span>Create New Site</span>
        </button>
      </div>

      <!-- Sites Grid -->
      <div *ngIf="sites().length > 0" class="sites-grid">
        <div *ngFor="let s of sites()" class="site-card card">
          <div class="card-header">
            <div>
              <h3>{{ s.name }}</h3>
              <span class="site-code">{{ s.code }}</span>
            </div>
            <span class="badge" [ngClass]="s.isActive ? 'badge-success' : 'badge-danger'">
              {{ s.isActive ? 'Active' : 'Inactive' }}
            </span>
          </div>

          <div class="card-body">
            <div class="site-info-row">
              <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M21 10c0 7-9 13-9 13s-9-6-9-13a9 9 0 0 1 18 0z"></path><circle cx="12" cy="10" r="3"></circle></svg>
              <span>{{ s.address }}, {{ s.city }}, {{ s.state }}</span>
            </div>

            <div *ngIf="s.tenantName" class="site-info-row" style="color:#64748b;">
              <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><rect x="4" y="2" width="16" height="20" rx="2" ry="2"></rect><line x1="9" y1="22" x2="9" y2="22"></line><line x1="15" y1="22" x2="15" y2="22"></line></svg>
              <span>Tenant: {{ s.tenantName }}</span>
            </div>

            <div class="site-stats-pills">
              <div class="stat-pill">
                <span class="pill-num">{{ s.vehicleCount }}</span>
                <span class="pill-lbl">Vehicles</span>
              </div>
              <div class="stat-pill">
                <span class="pill-num">{{ s.driverCount }}</span>
                <span class="pill-lbl">Drivers</span>
              </div>
              <div class="stat-pill">
                <span class="pill-num">{{ s.activeShipmentsCount }}</span>
                <span class="pill-lbl">Shipments</span>
              </div>
            </div>
          </div>

          <div class="card-footer" style="padding: 0.75rem 1.25rem; border-top: 1px solid var(--border-color); display: flex; justify-content: flex-end; gap: 0.5rem; background:#f8fafc;">
            <button
              *hasPermission="'Sites.Edit'"
              (click)="openEditModal(s)"
              class="btn btn-outline btn-sm">
              Edit
            </button>
            <button
              *hasPermission="'Sites.Delete'"
              (click)="deleteSite(s)"
              class="btn btn-danger btn-sm">
              Delete
            </button>
          </div>
        </div>
      </div>

      <!-- Empty State when Tenant has 0 Sites -->
      <div *ngIf="!loading() && sites().length === 0" class="empty-state card" style="padding: 3rem 2rem; text-align: center; background: #ffffff; border: 1px dashed var(--border-color); border-radius: var(--radius-md);">
        <div style="font-size: 2.75rem; margin-bottom: 0.75rem;">🏢</div>
        <h3 style="font-size: 1.125rem; font-weight: 700; color: #0f172a; margin-bottom: 0.35rem;">No Operating Sites Registered</h3>
        <p style="font-size: 0.875rem; color: #64748b; max-width: 480px; margin: 0 auto 1.5rem auto;">
          There are no operating sites registered under the selected tenant organization yet. Register a new operating site to start assigning users, fleet vehicles, and shipments.
        </p>
        <button
          *hasPermission="'Sites.Create'"
          (click)="openAddModal()"
          class="btn btn-primary"
          style="display: inline-flex; align-items: center; gap: 0.5rem; margin: 0 auto;">
          <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><line x1="12" y1="5" x2="12" y2="19"></line><line x1="5" y1="12" x2="19" y2="12"></line></svg>
          <span>Register Operating Site</span>
        </button>
      </div>

      <!-- Add / Edit Modal -->
      <div *ngIf="showModal()" class="modal-backdrop">
        <div class="modal-dialog">
          <form (ngSubmit)="saveSite()">
            <div class="modal-header">
              <h3>{{ isEditMode() ? 'Edit Site' : 'Register New Operating Site' }}</h3>
              <button type="button" (click)="closeModal()" class="btn-close">×</button>
            </div>

            <div class="modal-body">
              <div class="form-group">
                <label>Site Name</label>
                <input type="text" class="form-control" [(ngModel)]="formData.name" name="name" placeholder="e.g. Apex Boston Depot" required />
              </div>

              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:1;">
                  <label>Site Code</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.code" name="code" placeholder="e.g. BOS-03" required />
                </div>
                <div class="form-group" style="flex:1;">
                  <label>Status</label>
                  <select class="form-control" [(ngModel)]="formData.isActive" name="isActive">
                    <option [ngValue]="true">Active</option>
                    <option [ngValue]="false">Inactive</option>
                  </select>
                </div>
              </div>

              <div class="form-group">
                <label>Street Address</label>
                <input type="text" class="form-control" [(ngModel)]="formData.address" name="address" placeholder="100 Logistics Way" required />
              </div>

              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:2;">
                  <label>City</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.city" name="city" placeholder="Boston" required />
                </div>
                <div class="form-group" style="flex:1;">
                  <label>State</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.state" name="state" placeholder="MA" required />
                </div>
              </div>
            </div>

            <div class="modal-footer">
              <button type="button" (click)="closeModal()" class="btn btn-secondary">Cancel</button>
              <button type="submit" class="btn btn-primary" [disabled]="submitting()">
                {{ submitting() ? 'Saving...' : (isEditMode() ? 'Update Site' : 'Create Site') }}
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

    .sites-grid {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(320px, 1fr));
      gap: 1.25rem;

      .site-card {
        display: flex;
        flex-direction: column;

        .site-code {
          font-size: 0.75rem;
          font-weight: 700;
          color: var(--primary);
          letter-spacing: 0.05em;
        }

        .site-info-row {
          display: flex;
          align-items: center;
          gap: 0.5rem;
          font-size: 0.8125rem;
          color: #334155;
          margin-bottom: 0.5rem;
        }

        .site-stats-pills {
          display: flex;
          gap: 0.75rem;
          margin-top: 1rem;
          padding-top: 0.75rem;
          border-top: 1px solid var(--border-color);

          .stat-pill {
            flex: 1;
            background: #f8fafc;
            border: 1px solid var(--border-color);
            border-radius: var(--radius-sm);
            padding: 0.5rem;
            text-align: center;

            .pill-num {
              display: block;
              font-size: 1.125rem;
              font-weight: 700;
              color: #0f172a;
            }

            .pill-lbl {
              font-size: 0.6875rem;
              color: #64748b;
            }
          }
        }
      }
    }
  `]
})
export class SitesComponent implements OnInit, OnDestroy {
  authService = inject(AuthService);
  private siteService = inject(SiteService);

  sites = signal<Site[]>([]);
  loading = signal(false);
  showModal = signal(false);
  isEditMode = signal(false);
  submitting = signal(false);

  currentSiteId: string | null = null;
  formData: any = {};
  private subs = new Subscription();

  ngOnInit(): void {
    this.loadSites();

    // Re-fetch instantly when tenant scope or active site changes
    this.subs.add(
      this.authService.tenantChanged$.subscribe(() => {
        this.loadSites();
      })
    );
    this.subs.add(
      this.authService.siteChanged$.subscribe(() => {
        this.loadSites();
      })
    );
  }

  ngOnDestroy(): void {
    this.subs.unsubscribe();
  }

  loadSites(): void {
    this.loading.set(true);
    this.siteService.getAll().subscribe({
      next: (data) => {
        this.sites.set(data);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  openAddModal(): void {
    this.isEditMode.set(false);
    this.currentSiteId = null;
    this.formData = {
      name: '',
      code: '',
      address: '',
      city: '',
      state: '',
      isActive: true
    };
    this.showModal.set(true);
  }

  openEditModal(s: Site): void {
    this.isEditMode.set(true);
    this.currentSiteId = s.id;
    this.formData = {
      name: s.name,
      code: s.code,
      address: s.address,
      city: s.city,
      state: s.state,
      isActive: s.isActive
    };
    this.showModal.set(true);
  }

  closeModal(): void {
    this.showModal.set(false);
  }

  saveSite(): void {
    this.submitting.set(true);
    if (this.isEditMode() && this.currentSiteId) {
      this.siteService.update(this.currentSiteId, this.formData).subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeModal();
          this.loadSites();
          this.authService.refreshProfile().subscribe();
        },
        error: (err) => {
          this.submitting.set(false);
          alert(err.error?.message || 'Failed to update site.');
        }
      });
    } else {
      this.siteService.create(this.formData).subscribe({
        next: () => {
          this.submitting.set(false);
          this.closeModal();
          this.loadSites();
          this.authService.refreshProfile().subscribe();
        },
        error: (err) => {
          this.submitting.set(false);
          alert(err.error?.message || 'Failed to create site.');
        }
      });
    }
  }

  deleteSite(s: Site): void {
    if (!confirm(`Are you sure you want to delete site ${s.name}? All associated vehicles and records will be affected.`)) return;
    this.siteService.delete(s.id).subscribe({
      next: () => {
        this.loadSites();
        this.authService.refreshProfile().subscribe();
      },
      error: (err) => alert(err.error?.message || 'Failed to delete site.')
    });
  }
}
