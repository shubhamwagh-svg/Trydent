import { Component, inject, OnInit, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { HttpClient } from '@angular/common/http';
import { AuthService } from '../../core/services/auth.service';
import { SiteService, UserService, TransporterService } from '../../core/services/api.services';
import { Tenant, Site, User, Transporter } from '../../core/models/models';

@Component({
  selector: 'app-organization-profile',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="org-profile-container">
      <!-- Full-Width Page Header -->
      <div class="org-header-card">
        <div class="header-left">
          <div class="org-avatar">
            <svg width="32" height="32" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <path d="M3 21h18"></path>
              <path d="M5 21V7l8-4v18"></path>
              <path d="M19 21V11l-6-3"></path>
            </svg>
          </div>
          <div class="header-text">
            <div class="title-row">
              <h1 class="org-name">{{ tenant()?.name || authService.currentUser()?.tenantName || 'Tenant Organization' }}</h1>
              <span class="status-badge" [class.badge-active]="tenant()?.isActive !== false">
                <span class="status-dot"></span>
                {{ tenant()?.isActive !== false ? 'Active Organization' : 'Suspended' }}
              </span>
              <span class="code-pill">{{ tenant()?.code || 'TENANT' }}</span>
            </div>
            <p class="org-meta">
              <span>Tenant Admin Workspace</span> • 
              <span>ID: {{ tenant()?.id || authService.currentUser()?.tenantId }}</span> • 
              <span *ngIf="tenant()?.createdAt">Established {{ tenant()?.createdAt | date:'mediumDate' }}</span>
            </p>
          </div>
        </div>
        <div class="header-actions">
          <button class="btn-refresh" (click)="loadData()" [disabled]="loading()">
            <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" [class.spinning]="loading()">
              <path d="M23 4v6h-6"></path>
              <path d="M1 20v-6h6"></path>
              <path d="M3.51 9a9 9 0 0 1 14.85-3.36L23 10M1 14l4.64 4.36A9 9 0 0 0 20.49 15"></path>
            </svg>
            Refresh
          </button>
          <button class="btn-edit" (click)="openEditModal()">
            <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <path d="M11 4H4a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2v-7"></path>
              <path d="M18.5 2.5a2.121 2.121 0 0 1 3 3L12 15l-4 1 1-4 9.5-9.5z"></path>
            </svg>
            Edit Profile
          </button>
        </div>
      </div>

      <!-- Quick Operational Metrics Grid -->
      <div class="metrics-grid">
        <div class="metric-card">
          <div class="metric-icon sites-bg">
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <path d="M21 10c0 7-9 13-9 13s-9-6-9-13a9 9 0 0 1 18 0z"></path>
              <circle cx="12" cy="10" r="3"></circle>
            </svg>
          </div>
          <div class="metric-content">
            <span class="metric-value">{{ sites().length }}</span>
            <span class="metric-label">Assigned CFS Sites & Hubs</span>
          </div>
        </div>

        <div class="metric-card">
          <div class="metric-icon users-bg">
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <path d="M17 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2"></path>
              <circle cx="9" cy="7" r="4"></circle>
              <path d="M23 21v-2a4 4 0 0 0-3-3.87"></path>
              <path d="M16 3.13a4 4 0 0 1 0 7.75"></path>
            </svg>
          </div>
          <div class="metric-content">
            <span class="metric-value">{{ users().length }}</span>
            <span class="metric-label">Organization Users</span>
          </div>
        </div>

        <div class="metric-card">
          <div class="metric-icon trans-bg">
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <rect x="1" y="3" width="15" height="13"></rect>
              <polygon points="16 8 20 8 23 11 23 16 16 16 8"></polygon>
              <circle cx="5.5" cy="18.5" r="2.5"></circle>
              <circle cx="18.5" cy="18.5" r="2.5"></circle>
            </svg>
          </div>
          <div class="metric-content">
            <span class="metric-value">{{ transporters().length }}</span>
            <span class="metric-label">Partner Transporters</span>
          </div>
        </div>

        <div class="metric-card">
          <div class="metric-icon security-bg">
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"></path>
            </svg>
          </div>
          <div class="metric-content">
            <span class="metric-value">Active</span>
            <span class="metric-label">Data Isolation Status</span>
          </div>
        </div>
      </div>

      <!-- Main Profile & Details 2-Column Section -->
      <div class="profile-details-grid">
        <!-- 1. General Company & Contact Information -->
        <div class="content-card">
          <div class="card-header">
            <h3>Company Information</h3>
            <span class="card-subtitle">Official registration and communication details</span>
          </div>
          <div class="card-body">
            <div class="info-group">
              <label>Organization Name</label>
              <div class="info-val strong">{{ tenant()?.name || authService.currentUser()?.tenantName }}</div>
            </div>
            <div class="info-group">
              <label>Organization Code</label>
              <div class="info-val code-val">{{ tenant()?.code || 'SARVESHWAR' }}</div>
            </div>
            <div class="info-group">
              <label>Official Contact Email</label>
              <div class="info-val">{{ tenant()?.contactEmail || authService.currentUser()?.email || 'Not configured' }}</div>
            </div>
            <div class="info-group">
              <label>Contact Phone</label>
              <div class="info-val">{{ tenant()?.contactPhone || '+91 98200 12345' }}</div>
            </div>
            <div class="info-group">
              <label>Primary Tenant Admin</label>
              <div class="info-val">{{ tenant()?.adminFullName || authService.currentUser()?.fullName }} ({{ tenant()?.adminEmail || authService.currentUser()?.email }})</div>
            </div>
          </div>
        </div>

        <!-- 2. Branding & Customization -->
        <div class="content-card">
          <div class="card-header">
            <h3>Brand Identity & Customization</h3>
            <span class="card-subtitle">Portal branding, visual accents and company identity</span>
          </div>
          <div class="card-body">
            <div class="brand-preview-box">
              <div class="brand-badge-large" [style.background]="brandColor()">
                <svg width="36" height="36" viewBox="0 0 24 24" fill="none" stroke="#ffffff" stroke-width="2">
                  <path d="M3 21h18"></path>
                  <path d="M5 21V7l8-4v18"></path>
                  <path d="M19 21V11l-6-3"></path>
                </svg>
              </div>
              <div class="brand-details">
                <span class="brand-title">{{ tenant()?.name || authService.currentUser()?.tenantName }}</span>
                <span class="brand-tagline">{{ brandTagline() }}</span>
                <span class="brand-badge-pill">Enterprise Container Freight Station</span>
              </div>
            </div>

            <div class="branding-options">
              <div class="option-row">
                <span class="option-label">Brand Primary Color</span>
                <div class="color-picker-wrap">
                  <input type="color" [(ngModel)]="brandColor" class="color-input" />
                  <span class="color-hex">{{ brandColor() }}</span>
                </div>
              </div>
              <div class="option-row">
                <span class="option-label">Company Slogan</span>
                <input type="text" [(ngModel)]="brandTagline" class="text-input-sm" placeholder="Enter company tagline..." />
              </div>
            </div>
          </div>
        </div>
      </div>

      <!-- Authorized Sites & Hubs Table -->
      <div class="content-card full-width-card">
        <div class="card-header flex-header">
          <div>
            <h3>Assigned CFS Sites & Depots</h3>
            <span class="card-subtitle">Operational hubs running under this tenant</span>
          </div>
          <a routerLink="/sites" class="btn-link">Manage Sites &rarr;</a>
        </div>
        <div class="table-responsive">
          <table class="data-table">
            <thead>
              <tr>
                <th>Site Name</th>
                <th>Code</th>
                <th>Location</th>
                <th>City / State</th>
                <th>Status</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let s of sites()">
                <td class="fw-semibold">{{ s.name }}</td>
                <td><span class="code-pill">{{ s.code }}</span></td>
                <td>{{ s.address || 'Navi Mumbai Hub' }}</td>
                <td>{{ s.city }}, {{ s.state }}</td>
                <td>
                  <span class="status-pill active">Active Hub</span>
                </td>
              </tr>
              <tr *ngIf="sites().length === 0">
                <td colspan="5" class="empty-state">No sites loaded for this organization.</td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <!-- Edit Organization Modal -->
      <div class="modal-overlay" *ngIf="isEditModalOpen()">
        <div class="modal-card">
          <div class="modal-header">
            <h3>Edit Organization Profile</h3>
            <button class="btn-close" (click)="closeEditModal()">&times;</button>
          </div>
          <div class="modal-body">
            <div class="form-group">
              <label>Organization Name *</label>
              <input type="text" [(ngModel)]="editForm.name" class="form-control" />
            </div>
            <div class="form-group">
              <label>Organization Code</label>
              <input type="text" [value]="editForm.code" class="form-control disabled-input" disabled title="Code cannot be altered" />
            </div>
            <div class="form-group">
              <label>Contact Email</label>
              <input type="email" [(ngModel)]="editForm.contactEmail" class="form-control" />
            </div>
            <div class="form-group">
              <label>Contact Phone</label>
              <input type="tel" [(ngModel)]="editForm.contactPhone" class="form-control" />
            </div>
          </div>
          <div class="modal-footer">
            <button class="btn-secondary" (click)="closeEditModal()">Cancel</button>
            <button class="btn-primary" (click)="saveProfile()" [disabled]="saving()">
              {{ saving() ? 'Saving...' : 'Save Profile Changes' }}
            </button>
          </div>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .org-profile-container {
      padding: 1.5rem;
      max-width: 100%;
      display: flex;
      flex-direction: column;
      gap: 1.25rem;
      background: #f8fafc;
      min-height: calc(100vh - 56px);
      box-sizing: border-box;
    }

    .org-header-card {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 12px;
      padding: 1.5rem 1.75rem;
      display: flex;
      justify-content: space-between;
      align-items: center;
      box-shadow: 0 1px 3px rgba(0, 0, 0, 0.05);
      flex-wrap: wrap;
      gap: 1rem;

      .header-left {
        display: flex;
        align-items: center;
        gap: 1.25rem;

        .org-avatar {
          width: 58px;
          height: 58px;
          border-radius: 12px;
          background: linear-gradient(135deg, #0284c7 0%, #0369a1 100%);
          display: flex;
          align-items: center;
          justify-content: center;
          color: #ffffff;
          box-shadow: 0 4px 10px rgba(2, 132, 199, 0.25);
          flex-shrink: 0;
        }

        .header-text {
          .title-row {
            display: flex;
            align-items: center;
            gap: 0.75rem;
            flex-wrap: wrap;

            .org-name {
              font-size: 1.5rem;
              font-weight: 700;
              color: #0f172a;
              margin: 0;
              letter-spacing: -0.02em;
            }

            .status-badge {
              display: inline-flex;
              align-items: center;
              gap: 0.35rem;
              padding: 0.2rem 0.65rem;
              border-radius: 9999px;
              font-size: 0.75rem;
              font-weight: 600;
              background: #f1f5f9;
              color: #64748b;

              &.badge-active {
                background: #ecfdf5;
                color: #059669;

                .status-dot {
                  background: #10b981;
                }
              }

              .status-dot {
                width: 6px;
                height: 6px;
                border-radius: 50%;
                background: #94a3b8;
              }
            }

            .code-pill {
              font-size: 0.75rem;
              font-weight: 700;
              background: #f0fdf4;
              color: #166534;
              border: 1px solid #bbf7d0;
              padding: 0.15rem 0.5rem;
              border-radius: 6px;
              letter-spacing: 0.05em;
            }
          }

          .org-meta {
            margin: 0.35rem 0 0;
            font-size: 0.825rem;
            color: #64748b;
          }
        }
      }

      .header-actions {
        display: flex;
        gap: 0.75rem;

        .btn-refresh, .btn-edit {
          display: inline-flex;
          align-items: center;
          gap: 0.4rem;
          padding: 0.55rem 1rem;
          border-radius: 8px;
          font-size: 0.85rem;
          font-weight: 600;
          cursor: pointer;
          transition: all 0.2s ease;
        }

        .btn-refresh {
          background: #f8fafc;
          border: 1px solid #e2e8f0;
          color: #475569;

          &:hover {
            background: #f1f5f9;
            color: #0f172a;
          }
        }

        .btn-edit {
          background: #0284c7;
          border: 1px solid #0284c7;
          color: #ffffff;

          &:hover {
            background: #0369a1;
          }
        }
      }
    }

    .metrics-grid {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(220px, 1fr));
      gap: 1rem;

      .metric-card {
        background: #ffffff;
        border: 1px solid #e2e8f0;
        border-radius: 10px;
        padding: 1.15rem 1.25rem;
        display: flex;
        align-items: center;
        gap: 1rem;
        box-shadow: 0 1px 2px rgba(0, 0, 0, 0.04);

        .metric-icon {
          width: 44px;
          height: 44px;
          border-radius: 10px;
          display: flex;
          align-items: center;
          justify-content: center;
          flex-shrink: 0;

          &.sites-bg { background: #eff6ff; color: #2563eb; }
          &.users-bg { background: #f0fdf4; color: #16a34a; }
          &.trans-bg { background: #fef3c7; color: #d97706; }
          &.security-bg { background: #f5f3ff; color: #7c3aed; }
        }

        .metric-content {
          display: flex;
          flex-direction: column;

          .metric-value {
            font-size: 1.35rem;
            font-weight: 700;
            color: #0f172a;
            line-height: 1.2;
          }

          .metric-label {
            font-size: 0.8rem;
            color: #64748b;
            font-weight: 500;
          }
        }
      }
    }

    .profile-details-grid {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 1.25rem;

      @media (max-width: 900px) {
        grid-template-columns: 1fr;
      }
    }

    .content-card {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 10px;
      overflow: hidden;
      box-shadow: 0 1px 3px rgba(0, 0, 0, 0.04);

      &.full-width-card {
        grid-column: 1 / -1;
      }

      .card-header {
        padding: 1rem 1.25rem;
        border-bottom: 1px solid #e2e8f0;
        background: #fafafa;

        h3 {
          margin: 0;
          font-size: 1rem;
          font-weight: 700;
          color: #0f172a;
        }

        .card-subtitle {
          font-size: 0.775rem;
          color: #64748b;
        }

        &.flex-header {
          display: flex;
          justify-content: space-between;
          align-items: center;

          .btn-link {
            font-size: 0.825rem;
            font-weight: 600;
            color: #0284c7;
            text-decoration: none;

            &:hover { text-decoration: underline; }
          }
        }
      }

      .card-body {
        padding: 1.25rem;
        display: flex;
        flex-direction: column;
        gap: 1rem;

        .info-group {
          display: flex;
          flex-direction: column;
          gap: 0.25rem;

          label {
            font-size: 0.75rem;
            text-transform: uppercase;
            font-weight: 700;
            color: #64748b;
            letter-spacing: 0.04em;
          }

          .info-val {
            font-size: 0.925rem;
            color: #1e293b;

            &.strong { font-weight: 600; font-size: 1rem; }
            &.code-val { font-family: monospace; font-weight: 700; color: #0284c7; }
          }
        }

        .brand-preview-box {
          display: flex;
          align-items: center;
          gap: 1rem;
          padding: 1rem;
          background: #f8fafc;
          border: 1px dashed #cbd5e1;
          border-radius: 8px;

          .brand-badge-large {
            width: 52px;
            height: 52px;
            border-radius: 10px;
            display: flex;
            align-items: center;
            justify-content: center;
            flex-shrink: 0;
          }

          .brand-details {
            display: flex;
            flex-direction: column;

            .brand-title {
              font-size: 1.05rem;
              font-weight: 700;
              color: #0f172a;
            }

            .brand-tagline {
              font-size: 0.8rem;
              color: #64748b;
            }

            .brand-badge-pill {
              font-size: 0.7rem;
              color: #0284c7;
              font-weight: 600;
              margin-top: 0.2rem;
            }
          }
        }

        .branding-options {
          display: flex;
          flex-direction: column;
          gap: 0.85rem;
          margin-top: 0.5rem;

          .option-row {
            display: flex;
            justify-content: space-between;
            align-items: center;

            .option-label {
              font-size: 0.825rem;
              color: #475569;
              font-weight: 500;
            }

            .color-picker-wrap {
              display: flex;
              align-items: center;
              gap: 0.5rem;

              .color-input {
                width: 32px;
                height: 32px;
                border: none;
                border-radius: 6px;
                cursor: pointer;
              }

              .color-hex {
                font-size: 0.8rem;
                font-family: monospace;
                font-weight: 600;
                color: #0f172a;
              }
            }

            .text-input-sm {
              padding: 0.4rem 0.65rem;
              border: 1px solid #cbd5e1;
              border-radius: 6px;
              font-size: 0.825rem;
              width: 200px;
            }
          }
        }
      }
    }

    .table-responsive {
      overflow-x: auto;

      .data-table {
        width: 100%;
        border-collapse: collapse;
        font-size: 0.85rem;

        th {
          background: #f8fafc;
          padding: 0.75rem 1.25rem;
          text-align: left;
          font-size: 0.75rem;
          font-weight: 700;
          color: #475569;
          text-transform: uppercase;
          border-bottom: 1px solid #e2e8f0;
        }

        td {
          padding: 0.85rem 1.25rem;
          border-bottom: 1px solid #f1f5f9;
          color: #1e293b;

          &.fw-semibold { font-weight: 600; }
        }

        .status-pill {
          padding: 0.2rem 0.55rem;
          border-radius: 9999px;
          font-size: 0.7rem;
          font-weight: 600;

          &.active {
            background: #ecfdf5;
            color: #059669;
          }
        }
      }
    }

    /* Modal Styles */
    .modal-overlay {
      position: fixed;
      inset: 0;
      background: rgba(15, 23, 42, 0.6);
      backdrop-filter: blur(2px);
      display: flex;
      align-items: center;
      justify-content: center;
      z-index: 1000;
      padding: 1rem;

      .modal-card {
        background: #ffffff;
        border-radius: 12px;
        width: 100%;
        max-width: 460px;
        box-shadow: 0 20px 25px -5px rgba(0, 0, 0, 0.1);
        overflow: hidden;

        .modal-header {
          padding: 1.15rem 1.25rem;
          display: flex;
          justify-content: space-between;
          align-items: center;
          border-bottom: 1px solid #e2e8f0;

          h3 { margin: 0; font-size: 1.1rem; font-weight: 700; color: #0f172a; }
          .btn-close { background: none; border: none; font-size: 1.5rem; line-height: 1; cursor: pointer; color: #64748b; }
        }

        .modal-body {
          padding: 1.25rem;
          display: flex;
          flex-direction: column;
          gap: 1rem;

          .form-group {
            display: flex;
            flex-direction: column;
            gap: 0.35rem;

            label {
              font-size: 0.8rem;
              font-weight: 600;
              color: #475569;
            }

            .form-control {
              padding: 0.55rem 0.75rem;
              border: 1px solid #cbd5e1;
              border-radius: 6px;
              font-size: 0.875rem;

              &:focus {
                outline: none;
                border-color: #0284c7;
                box-shadow: 0 0 0 3px rgba(2, 132, 199, 0.15);
              }

              &.disabled-input {
                background: #f1f5f9;
                color: #64748b;
                cursor: not-allowed;
              }
            }
          }
        }

        .modal-footer {
          padding: 1rem 1.25rem;
          background: #f8fafc;
          border-top: 1px solid #e2e8f0;
          display: flex;
          justify-content: flex-end;
          gap: 0.75rem;

          .btn-secondary {
            padding: 0.5rem 1rem;
            background: #ffffff;
            border: 1px solid #cbd5e1;
            border-radius: 6px;
            font-size: 0.85rem;
            font-weight: 600;
            color: #475569;
            cursor: pointer;
          }

          .btn-primary {
            padding: 0.5rem 1.25rem;
            background: #0284c7;
            border: 1px solid #0284c7;
            border-radius: 6px;
            font-size: 0.85rem;
            font-weight: 600;
            color: #ffffff;
            cursor: pointer;

            &:disabled { opacity: 0.6; cursor: not-allowed; }
          }
        }
      }
    }

    .spinning {
      animation: spin 1s linear infinite;
    }

    @keyframes spin {
      from { transform: rotate(0deg); }
      to { transform: rotate(360deg); }
    }
  `]
})
export class OrganizationProfileComponent implements OnInit {
  authService = inject(AuthService);
  private http = inject(HttpClient);
  private siteService = inject(SiteService);
  private userService = inject(UserService);
  private transporterService = inject(TransporterService);

  tenant = signal<Tenant | null>(null);
  sites = signal<Site[]>([]);
  users = signal<User[]>([]);
  transporters = signal<Transporter[]>([]);
  loading = signal(false);
  saving = signal(false);

  brandColor = signal('#0284c7');
  brandTagline = signal('Reliable CFS Yard & Multi-Site Container Logistics');

  isEditModalOpen = signal(false);
  editForm = {
    name: '',
    code: '',
    contactEmail: '',
    contactPhone: ''
  };

  ngOnInit() {
    this.loadData();
  }

  loadData() {
    this.loading.set(true);

    // 1. Fetch current tenant profile
    this.http.get<Tenant>('/api/tenants/current').subscribe({
      next: (t) => {
        this.tenant.set(t);
        this.loading.set(false);
      },
      error: () => {
        // Fallback: If current endpoint fails, use tenant from auth
        const u = this.authService.currentUser();
        if (u && u.tenantId) {
          this.http.get<Tenant>(`/api/tenants/${u.tenantId}`).subscribe({
            next: (t) => {
              this.tenant.set(t);
              this.loading.set(false);
            },
            error: () => this.loading.set(false)
          });
        } else {
          this.loading.set(false);
        }
      }
    });

    // 2. Fetch Sites
    this.siteService.getAll().subscribe({
      next: (sites) => this.sites.set(sites || [])
    });

    // 3. Fetch Users
    this.userService.getAll().subscribe({
      next: (users) => this.users.set(users || [])
    });

    // 4. Fetch Transporters
    this.transporterService.getAll().subscribe({
      next: (transporters) => this.transporters.set(transporters || [])
    });
  }

  openEditModal() {
    const t = this.tenant();
    this.editForm = {
      name: t?.name || this.authService.currentUser()?.tenantName || '',
      code: t?.code || 'SARVESHWAR',
      contactEmail: t?.contactEmail || this.authService.currentUser()?.email || '',
      contactPhone: t?.contactPhone || ''
    };
    this.isEditModalOpen.set(true);
  }

  closeEditModal() {
    this.isEditModalOpen.set(false);
  }

  saveProfile() {
    if (!this.editForm.name.trim()) return;
    this.saving.set(true);

    this.http.put('/api/tenants/current', {
      name: this.editForm.name.trim(),
      code: this.editForm.code,
      contactEmail: this.editForm.contactEmail.trim(),
      contactPhone: this.editForm.contactPhone.trim(),
      isActive: true
    }).subscribe({
      next: () => {
        this.saving.set(false);
        this.isEditModalOpen.set(false);
        this.loadData();
      },
      error: (err) => {
        this.saving.set(false);
        alert(err.error?.message || 'Failed to update organization profile.');
      }
    });
  }
}
