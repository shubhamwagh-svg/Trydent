import { Component, inject, OnInit, OnDestroy, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { Subscription } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { ReportService, VehicleService } from '../../core/services/api.services';
import { TransporterReportSummary } from '../../core/models/models';

@Component({
  selector: 'app-reports',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="reports-page-container">
      
      <!-- Top Title & Controls Header -->
      <div class="top-nav-bar">
        <div class="page-main-heading">
          <h1>Reports & Analytics</h1>
        </div>

        <div class="top-nav-right">
          <div class="search-box-wrapper">
            <svg class="search-icon" width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <circle cx="11" cy="11" r="8"></circle>
              <line x1="21" y1="21" x2="16.65" y2="16.65"></line>
            </svg>
            <input 
              type="text" 
              [(ngModel)]="searchQuery" 
              (input)="onSearchChange()"
              placeholder="Search reports..." 
              class="search-input" />
          </div>

          <div class="admin-badge-pill">
            <span>{{ userRole() }}</span>
            <svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <path d="M6 9l6 6 6-6"/>
            </svg>
          </div>
        </div>
      </div>

      <!-- Transporter Performance Overview Header Bar -->
      <div class="overview-header-bar">
        <div class="overview-text">
          <h2>Transporter Performance Overview</h2>
          <p>Commercial billing, fleet utilization, driver performance and trip visibility in one place.</p>
        </div>

        <div class="overview-actions">
          <div class="date-select-wrapper">
            <select [(ngModel)]="selectedDateRange" (change)="onDateRangeChange()" class="date-range-select">
              <option value="7d">Last 7 Days</option>
              <option value="30d">Last 30 Days</option>
              <option value="90d">Last 90 Days</option>
              <option value="all">All Time</option>
            </select>
          </div>

          <button (click)="exportRegister()" class="btn-primary-export" [disabled]="exporting()">
            <span>{{ exporting() ? 'Exporting...' : 'Export' }}</span>
            <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5">
              <path d="M12 5v14M19 12l-7 7-7-7"/>
            </svg>
          </button>
        </div>
      </div>

      <!-- 4 Top KPI Metric Cards -->
      <div class="kpi-cards-grid">
        <!-- Card 1: Total Freight Billed -->
        <div class="kpi-card">
          <div class="kpi-top">
            <div class="kpi-icon-circle blue-icon">
              <span>₹</span>
            </div>
            <span class="kpi-label">Total Freight Billed</span>
          </div>
          <div class="kpi-value-row">
            <span class="kpi-number">₹ {{ (summary()?.totalFreightBilled || 0) | number:'1.0-0' }}</span>
          </div>
          <div class="kpi-trend green-text">
            <span>↑ 12.4% vs last month</span>
          </div>
        </div>

        <!-- Card 2: Outstanding Payments -->
        <div class="kpi-card">
          <div class="kpi-top">
            <div class="kpi-icon-circle amber-icon">
              <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5">
                <line x1="7" y1="17" x2="17" y2="7"></line>
                <polyline points="7 7 17 7 17 17"></polyline>
              </svg>
            </div>
            <span class="kpi-label">Outstanding Payments</span>
          </div>
          <div class="kpi-value-row">
            <span class="kpi-number">₹ {{ (summary()?.outstandingPayments || 0) | number:'1.0-0' }}</span>
          </div>
          <div class="kpi-trend amber-text">
            <span>{{ summary()?.unpaidCount || 0 }} unpaid invoices</span>
          </div>
        </div>

        <!-- Card 3: Trips Completed -->
        <div class="kpi-card">
          <div class="kpi-top">
            <div class="kpi-icon-circle green-icon">
              <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                <rect x="3" y="4" width="18" height="18" rx="2" ry="2"></rect>
                <line x1="16" y1="2" x2="16" y2="6"></line>
                <line x1="8" y1="2" x2="8" y2="6"></line>
                <line x1="3" y1="10" x2="21" y2="10"></line>
              </svg>
            </div>
            <span class="kpi-label">Trips Completed</span>
          </div>
          <div class="kpi-value-row">
            <span class="kpi-number">{{ (summary()?.tripsCompleted || 0) | number }}</span>
          </div>
          <div class="kpi-trend green-text">
            <span>{{ summary()?.completedTrend || '↑ 8.2% this month' }}</span>
          </div>
        </div>

        <!-- Card 4: Fleet Utilization -->
        <div class="kpi-card">
          <div class="kpi-top">
            <div class="kpi-icon-circle purple-icon">
              <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                <path d="M1 3h15v13H1z"/>
                <path d="M16 8h4l3 3v5h-7V8z"/>
                <circle cx="5.5" cy="18.5" r="2.5"/>
                <circle cx="18.5" cy="18.5" r="2.5"/>
              </svg>
            </div>
            <span class="kpi-label">Fleet Utilization</span>
          </div>
          <div class="kpi-value-row">
            <span class="kpi-number">{{ (summary()?.fleetUtilization || 0) }}%</span>
          </div>
          <div class="kpi-trend slate-text">
            <span>{{ summary()?.activeVehicles || 0 }} of {{ summary()?.totalVehicles || 0 }} vehicles active</span>
          </div>
        </div>
      </div>

      <!-- Report Categories Grid -->
      <div class="categories-section">
        <div class="section-title-row">
          <h3>Report Categories</h3>
          <a (click)="viewAuditLogs()" class="view-all-link">View all reports &rarr;</a>
        </div>

        <div class="category-cards-grid">
          <!-- 1. Commercial & Freight Billing -->
          <div class="category-card" (click)="navigateTo('/billing')">
            <div class="cat-icon blue-bg">
              <span>₹</span>
            </div>
            <div class="cat-content">
              <h4>Commercial & Freight Billing</h4>
              <p>Per-KM freight &bull; GST register &bull; Receivables</p>
              <a class="cat-link blue-link">Open report &rarr;</a>
            </div>
          </div>

          <!-- 2. Fleet & Vehicle Utilization -->
          <div class="category-card" (click)="navigateTo('/vehicles')">
            <div class="cat-icon green-bg">
              <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                <rect x="2" y="3" width="20" height="14" rx="2" ry="2"/>
                <line x1="8" y1="21" x2="16" y2="21"/>
                <line x1="12" y1="17" x2="12" y2="21"/>
              </svg>
            </div>
            <div class="cat-content">
              <h4>Fleet & Vehicle Utilization</h4>
              <p>Vehicle master &bull; Status &bull; Mileage</p>
              <a class="cat-link green-link">Open report &rarr;</a>
            </div>
          </div>

          <!-- 3. Driver Duty & Performance -->
          <div class="category-card" (click)="navigateTo('/drivers')">
            <div class="cat-icon purple-bg">
              <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                <path d="M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2"/>
                <circle cx="12" cy="7" r="4"/>
              </svg>
            </div>
            <div class="cat-content">
              <h4>Driver Duty & Performance</h4>
              <p>Deployment &bull; Duty hours &bull; On-time delivery</p>
              <a class="cat-link purple-link">Open report &rarr;</a>
            </div>
          </div>

          <!-- 4. Trip Movement & Routes -->
          <div class="category-card" (click)="navigateTo('/trips')">
            <div class="cat-icon amber-bg">
              <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                <line x1="7" y1="17" x2="17" y2="7"></line>
                <polyline points="7 7 17 7 17 17"></polyline>
              </svg>
            </div>
            <div class="cat-content">
              <h4>Trip Movement & Routes</h4>
              <p>Dispatch &bull; TAT &bull; Stoppage analysis</p>
              <a class="cat-link amber-link">Open report &rarr;</a>
            </div>
          </div>

          <!-- 5. Container & Cargo Custody -->
          <div class="category-card" (click)="navigateTo('/containers')">
            <div class="cat-icon cyan-bg">
              <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                <path d="M21 16V8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16z"/>
                <polyline points="3.27 6.96 12 12.01 20.73 6.96"/>
                <line x1="12" y1="22.08" x2="12" y2="12"/>
              </svg>
            </div>
            <div class="cat-content">
              <h4>Container & Cargo Custody</h4>
              <p>Containers &bull; Shipping lines &bull; Seal checks</p>
              <a class="cat-link cyan-link">Open report &rarr;</a>
            </div>
          </div>

          <!-- 6. Electronic Proof of Delivery -->
          <div class="category-card" (click)="navigateTo('/documents')">
            <div class="cat-icon emerald-bg">
              <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                <path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"/>
                <polyline points="14 2 14 8 20 8"/>
                <line x1="16" y1="13" x2="8" y2="13"/>
                <line x1="16" y1="17" x2="8" y2="17"/>
                <polyline points="10 9 9 9 8 9"/>
              </svg>
            </div>
            <div class="cat-content">
              <h4>Electronic Proof of Delivery</h4>
              <p>Geo-tagged ePOD &bull; Photos &bull; Signatures</p>
              <a class="cat-link emerald-link">Open report &rarr;</a>
            </div>
          </div>
        </div>
      </div>

      <!-- Bottom Split Section (Register Table on Left, Revenue + Quick Exports on Right) -->
      <div class="bottom-split-grid">
        
        <!-- Left: Freight Billing & Invoice Register -->
        <div class="register-card">
          <div class="register-header">
            <div>
              <h3>Freight Billing & Invoice Register</h3>
              <p>Trip-wise billing and payment status</p>
            </div>
            <button (click)="exportRegister()" class="btn-download-register" [disabled]="exporting()">
              <span>Download Register</span>
              <svg width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5">
                <path d="M12 5v14M19 12l-7 7-7-7"/>
              </svg>
            </button>
          </div>

          <div class="table-container">
            <table class="report-table">
              <thead>
                <tr>
                  <th>Trip ID</th>
                  <th>Route / Container</th>
                  <th>Distance</th>
                  <th>Base Freight</th>
                  <th>Payment</th>
                </tr>
              </thead>
              <tbody>
                <tr *ngIf="loading()">
                  <td colspan="5" class="loading-cell">Loading live report data from database...</td>
                </tr>

                <tr *ngIf="!loading() && (!summary()?.recentRegister || summary()!.recentRegister.length === 0)">
                  <td colspan="5" class="empty-cell">No completed trip billing records found for the selected period.</td>
                </tr>

                <tr *ngFor="let item of summary()?.recentRegister">
                  <td class="trip-id-cell">
                    <div class="trip-code">{{ item.tripId }}</div>
                    <div *ngIf="item.invoiceNumber" class="invoice-badge-sub" title="Invoice Generated">
                      📄 {{ item.invoiceNumber }}
                    </div>
                  </td>
                  <td class="route-cell">
                    <span>{{ item.route }}</span>
                    <span *ngIf="item.containerSize" class="container-dot">&bull; {{ item.containerSize }}</span>
                  </td>
                  <td class="distance-cell">{{ item.distanceKm }} km</td>
                  <td class="amount-cell">₹ {{ item.baseFreight | number:'1.0-0' }}</td>
                  <td>
                    <span class="status-pill" [ngClass]="getPaymentStatusClass(item.paymentStatus)">
                      {{ item.paymentStatus }}
                    </span>
                  </td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>

        <!-- Right: Revenue by Movement Type & Quick Exports -->
        <div class="right-column-stack">
          
          <!-- Card 1: Revenue by Movement Type -->
          <div class="revenue-dist-card">
            <div class="dist-header">
              <h3>Revenue by Movement Type</h3>
              <p>Base freight distribution</p>
            </div>

            <!-- Segmented Horizontal Bar -->
            <div class="segmented-bar">
              <div 
                class="bar-segment cfs-segment" 
                [style.width.%]="summary()?.movementDistribution?.cfsPortPct || 54"
                title="CFS → Port"></div>
              <div 
                class="bar-segment port-segment" 
                [style.width.%]="summary()?.movementDistribution?.portCfsPct || 34"
                title="Port → CFS"></div>
              <div 
                class="bar-segment others-segment" 
                [style.width.%]="summary()?.movementDistribution?.othersPct || 12"
                title="Others"></div>
            </div>

            <!-- Legend with Percentages -->
            <div class="dist-legend-list">
              <div class="legend-row">
                <div class="legend-left">
                  <span class="legend-dot dot-blue"></span>
                  <span class="legend-label">CFS &rarr; Port</span>
                </div>
                <span class="legend-pct">{{ summary()?.movementDistribution?.cfsPortPct || 54 }}%</span>
              </div>

              <div class="legend-row">
                <div class="legend-left">
                  <span class="legend-dot dot-green"></span>
                  <span class="legend-label">Port &rarr; CFS</span>
                </div>
                <span class="legend-pct">{{ summary()?.movementDistribution?.portCfsPct || 34 }}%</span>
              </div>

              <div class="legend-row">
                <div class="legend-left">
                  <span class="legend-dot dot-amber"></span>
                  <span class="legend-label">Others</span>
                </div>
                <span class="legend-pct">{{ summary()?.movementDistribution?.othersPct || 12 }}%</span>
              </div>
            </div>
          </div>

          <!-- Card 2: Quick Exports -->
          <div class="quick-exports-card">
            <h3>Quick Exports</h3>
            <div class="quick-export-buttons">
              <button (click)="exportVehicleMaster()" class="btn-quick-export">
                <span>Vehicle Master</span>
                <svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5">
                  <path d="M12 5v14M19 12l-7 7-7-7"/>
                </svg>
              </button>

              <button (click)="exportEpodRegister()" class="btn-quick-export">
                <span>ePOD Register</span>
                <svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5">
                  <path d="M12 5v14M19 12l-7 7-7-7"/>
                </svg>
              </button>
            </div>
          </div>

        </div>

      </div>

    </div>
  `,
  styles: [`
    .reports-page-container {
      display: flex;
      flex-direction: column;
      gap: 1.25rem;
      padding: 0.25rem 0.5rem 2rem 0.5rem;
      color: #0f172a;
      font-family: inherit;
    }

    /* Top Navigation Bar */
    .top-nav-bar {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 1rem;
    }

    .page-main-heading h1 {
      font-size: 1.35rem;
      font-weight: 800;
      color: #0f172a;
      margin: 0;
      letter-spacing: -0.01em;
    }

    .top-nav-right {
      display: flex;
      align-items: center;
      gap: 0.75rem;
    }

    .search-box-wrapper {
      position: relative;
      display: flex;
      align-items: center;
    }

    .search-icon {
      position: absolute;
      left: 10px;
      color: #94a3b8;
      pointer-events: none;
    }

    .search-input {
      padding: 6px 12px 6px 32px;
      border: 1px solid #e2e8f0;
      border-radius: 8px;
      font-size: 12px;
      background: #ffffff;
      color: #1e293b;
      width: 220px;
      transition: border-color 0.15s, box-shadow 0.15s;

      &:focus {
        outline: none;
        border-color: #3b82f6;
        box-shadow: 0 0 0 2px rgba(59, 130, 246, 0.15);
      }
    }

    .admin-badge-pill {
      display: flex;
      align-items: center;
      gap: 6px;
      background: #e0f2fe;
      color: #0369a1;
      padding: 5px 12px;
      border-radius: 9999px;
      font-size: 11.5px;
      font-weight: 700;
      cursor: default;
    }

    /* Overview Sub-header */
    .overview-header-bar {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 1rem;
      margin-top: 0.25rem;
    }

    .overview-text h2 {
      font-size: 1.25rem;
      font-weight: 800;
      color: #0f172a;
      margin: 0;
    }

    .overview-text p {
      margin: 3px 0 0 0;
      font-size: 12px;
      color: #64748b;
    }

    .overview-actions {
      display: flex;
      align-items: center;
      gap: 0.65rem;
    }

    .date-range-select {
      padding: 6px 12px;
      font-size: 12px;
      font-weight: 600;
      color: #334155;
      background: #ffffff;
      border: 1px solid #cbd5e1;
      border-radius: 8px;
      cursor: pointer;
      outline: none;

      &:focus {
        border-color: #2563eb;
      }
    }

    .btn-primary-export {
      display: flex;
      align-items: center;
      gap: 6px;
      padding: 6px 14px;
      background: #2563eb;
      color: #ffffff;
      font-size: 12px;
      font-weight: 700;
      border: none;
      border-radius: 8px;
      cursor: pointer;
      transition: background-color 0.15s;

      &:hover:not(:disabled) {
        background: #1d4ed8;
      }

      &:disabled {
        opacity: 0.65;
        cursor: not-allowed;
      }
    }

    /* 4 Top KPI Cards */
    .kpi-cards-grid {
      display: grid;
      grid-template-columns: repeat(4, 1fr);
      gap: 1rem;
    }

    .kpi-card {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 12px;
      padding: 1rem 1.15rem;
      box-shadow: 0 1px 3px rgba(0, 0, 0, 0.04);
      display: flex;
      flex-direction: column;
      gap: 0.45rem;
    }

    .kpi-top {
      display: flex;
      align-items: center;
      gap: 8px;
    }

    .kpi-icon-circle {
      width: 24px;
      height: 24px;
      border-radius: 6px;
      display: flex;
      align-items: center;
      justify-content: center;
      font-size: 12px;
      font-weight: 800;

      &.blue-icon { background: #eff6ff; color: #2563eb; }
      &.amber-icon { background: #fef3c7; color: #d97706; }
      &.green-icon { background: #ecfdf5; color: #059669; }
      &.purple-icon { background: #f3e8ff; color: #7c3aed; }
    }

    .kpi-label {
      font-size: 11.5px;
      font-weight: 600;
      color: #64748b;
    }

    .kpi-value-row {
      margin-top: 2px;
    }

    .kpi-number {
      font-size: 1.45rem;
      font-weight: 800;
      color: #0f172a;
      letter-spacing: -0.02em;
    }

    .kpi-trend {
      font-size: 11px;
      font-weight: 600;

      &.green-text { color: #059669; }
      &.amber-text { color: #d97706; }
      &.slate-text { color: #64748b; }
    }

    /* Categories Section */
    .categories-section {
      display: flex;
      flex-direction: column;
      gap: 0.65rem;
    }

    .section-title-row {
      display: flex;
      align-items: center;
      justify-content: space-between;

      h3 {
        font-size: 13.5px;
        font-weight: 700;
        color: #0f172a;
        margin: 0;
      }
    }

    .view-all-link {
      font-size: 11.5px;
      font-weight: 700;
      color: #2563eb;
      text-decoration: none;
      cursor: pointer;

      &:hover {
        text-decoration: underline;
      }
    }

    .category-cards-grid {
      display: grid;
      grid-template-columns: repeat(3, 1fr);
      gap: 0.85rem;
    }

    .category-card {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 12px;
      padding: 0.85rem 1rem;
      display: flex;
      align-items: flex-start;
      gap: 12px;
      box-shadow: 0 1px 3px rgba(0, 0, 0, 0.03);
      cursor: pointer;
      transition: transform 0.15s, box-shadow 0.15s, border-color 0.15s;

      &:hover {
        transform: translateY(-2px);
        box-shadow: 0 6px 12px -2px rgba(0, 0, 0, 0.08);
        border-color: #cbd5e1;
      }
    }

    .cat-icon {
      width: 32px;
      height: 32px;
      border-radius: 8px;
      display: flex;
      align-items: center;
      justify-content: center;
      font-size: 14px;
      font-weight: 800;
      flex-shrink: 0;

      &.blue-bg { background: #eff6ff; color: #2563eb; }
      &.green-bg { background: #ecfdf5; color: #059669; }
      &.purple-bg { background: #f3e8ff; color: #7c3aed; }
      &.amber-bg { background: #fef3c7; color: #d97706; }
      &.cyan-bg { background: #ecfeff; color: #0891b2; }
      &.emerald-bg { background: #f0fdf4; color: #16a34a; }
    }

    .cat-content {
      display: flex;
      flex-direction: column;
      gap: 2px;
      min-width: 0;

      h4 {
        margin: 0;
        font-size: 12.5px;
        font-weight: 700;
        color: #0f172a;
      }

      p {
        margin: 0;
        font-size: 10.5px;
        color: #64748b;
        white-space: nowrap;
        overflow: hidden;
        text-overflow: ellipsis;
      }
    }

    .cat-link {
      margin-top: 4px;
      font-size: 11px;
      font-weight: 700;
      text-decoration: none;

      &.blue-link { color: #2563eb; }
      &.green-link { color: #059669; }
      &.purple-link { color: #7c3aed; }
      &.amber-link { color: #d97706; }
      &.cyan-link { color: #0891b2; }
      &.emerald-link { color: #16a34a; }

      &:hover {
        text-decoration: underline;
      }
    }

    /* Bottom Split Grid */
    .bottom-split-grid {
      display: grid;
      grid-template-columns: 2.1fr 1fr;
      gap: 1.15rem;
      align-items: start;
    }

    /* Register Table Card */
    .register-card {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 12px;
      box-shadow: 0 1px 3px rgba(0, 0, 0, 0.04);
      overflow: hidden;
    }

    .register-header {
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding: 1rem 1.25rem 0.75rem 1.25rem;

      h3 {
        margin: 0;
        font-size: 13.5px;
        font-weight: 800;
        color: #0f172a;
      }

      p {
        margin: 2px 0 0 0;
        font-size: 11px;
        color: #64748b;
      }
    }

    .btn-download-register {
      display: flex;
      align-items: center;
      gap: 5px;
      padding: 5px 11px;
      background: #eff6ff;
      color: #2563eb;
      border: 1px solid #bfdbfe;
      border-radius: 8px;
      font-size: 11px;
      font-weight: 700;
      cursor: pointer;
      transition: background-color 0.15s;

      &:hover:not(:disabled) {
        background: #dbeafe;
      }

      &:disabled {
        opacity: 0.6;
        cursor: not-allowed;
      }
    }

    .table-container {
      width: 100%;
      overflow-x: auto;
    }

    .report-table {
      width: 100%;
      border-collapse: collapse;
      text-align: left;
      font-size: 11.5px;

      thead tr {
        border-top: 1px solid #f1f5f9;
        border-bottom: 1px solid #e2e8f0;

        th {
          padding: 8px 14px;
          font-size: 10.5px;
          font-weight: 700;
          color: #64748b;
          background: #ffffff;
          white-space: nowrap;
        }
      }

      tbody tr {
        border-bottom: 1px solid #f8fafc;
        transition: background-color 0.15s;

        &:hover {
          background-color: #f8fafc;
        }

        &:last-child {
          border-bottom: none;
        }

        td {
          padding: 9px 14px;
          color: #334155;
          vertical-align: middle;
        }
      }
    }

    .trip-id-cell {
      font-weight: 700;
      color: #2563eb;
      white-space: nowrap;

      .trip-code {
        line-height: 1.2;
      }

      .invoice-badge-sub {
        font-size: 10px;
        font-weight: 600;
        color: #0369a1;
        background: #e0f2fe;
        border: 1px solid #bae6fd;
        padding: 1px 6px;
        border-radius: 4px;
        display: inline-block;
        margin-top: 3px;
        letter-spacing: 0.02em;
        font-family: inherit;
      }
    }

    .route-cell {
      color: #1e293b;
      font-weight: 500;
    }

    .container-dot {
      color: #64748b;
      margin-left: 4px;
      font-size: 10.5px;
    }

    .distance-cell {
      color: #475569;
      white-space: nowrap;
    }

    .amount-cell {
      font-weight: 700;
      color: #0f172a;
      white-space: nowrap;
    }

    .status-pill {
      display: inline-block;
      padding: 3px 10px;
      border-radius: 9999px;
      font-size: 10.5px;
      font-weight: 700;

      &.status-paid {
        background: #ecfdf5;
        color: #059669;
      }

      &.status-pending {
        background: #fef3c7;
        color: #d97706;
      }

      &.status-partial {
        background: #ede9fe;
        color: #7c3aed;
      }

      &.status-unbilled {
        background: #f1f5f9;
        color: #64748b;
      }
    }

    .loading-cell, .empty-cell {
      text-align: center;
      padding: 2.5rem 1rem;
      color: #94a3b8;
      font-style: italic;
    }

    /* Right Stack */
    .right-column-stack {
      display: flex;
      flex-direction: column;
      gap: 1rem;
    }

    .revenue-dist-card, .quick-exports-card {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 12px;
      padding: 1rem 1.15rem;
      box-shadow: 0 1px 3px rgba(0, 0, 0, 0.04);
    }

    .dist-header {
      margin-bottom: 0.85rem;

      h3 {
        margin: 0;
        font-size: 13.5px;
        font-weight: 800;
        color: #0f172a;
      }

      p {
        margin: 2px 0 0 0;
        font-size: 11px;
        color: #64748b;
      }
    }

    .segmented-bar {
      display: flex;
      height: 9px;
      border-radius: 9999px;
      overflow: hidden;
      margin-bottom: 1rem;
      background: #f1f5f9;
    }

    .bar-segment {
      height: 100%;
      transition: width 0.3s ease;

      &.cfs-segment { background: #2563eb; }
      &.port-segment { background: #0d9488; }
      &.others-segment { background: #f59e0b; }
    }

    .dist-legend-list {
      display: flex;
      flex-direction: column;
      gap: 0.65rem;
    }

    .legend-row {
      display: flex;
      align-items: center;
      justify-content: space-between;
      font-size: 11.5px;
    }

    .legend-left {
      display: flex;
      align-items: center;
      gap: 8px;
    }

    .legend-dot {
      width: 8px;
      height: 8px;
      border-radius: 50%;

      &.dot-blue { background: #2563eb; }
      &.dot-green { background: #0d9488; }
      &.dot-amber { background: #f59e0b; }
    }

    .legend-label {
      color: #334155;
      font-weight: 500;
    }

    .legend-pct {
      font-weight: 700;
      color: #0f172a;
    }

    /* Quick Exports Card */
    .quick-exports-card h3 {
      margin: 0 0 0.75rem 0;
      font-size: 13px;
      font-weight: 800;
      color: #0f172a;
    }

    .quick-export-buttons {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 0.65rem;
    }

    .btn-quick-export {
      display: flex;
      align-items: center;
      justify-content: center;
      gap: 5px;
      padding: 7px 10px;
      background: #eff6ff;
      color: #2563eb;
      border: 1px solid #dbeafe;
      border-radius: 8px;
      font-size: 11px;
      font-weight: 700;
      cursor: pointer;
      transition: background-color 0.15s, border-color 0.15s;

      &:hover {
        background: #dbeafe;
        border-color: #bfdbfe;
      }
    }

    /* Responsive */
    @media (max-width: 1024px) {
      .kpi-cards-grid {
        grid-template-columns: repeat(2, 1fr);
      }
      .category-cards-grid {
        grid-template-columns: repeat(2, 1fr);
      }
      .bottom-split-grid {
        grid-template-columns: 1fr;
      }
    }

    @media (max-width: 640px) {
      .kpi-cards-grid {
        grid-template-columns: 1fr;
      }
      .category-cards-grid {
        grid-template-columns: 1fr;
      }
      .overview-header-bar {
        flex-direction: column;
        align-items: flex-start;
      }
    }
  `]
})
export class ReportsComponent implements OnInit, OnDestroy {
  private reportService = inject(ReportService);
  private vehicleService = inject(VehicleService);
  private authService = inject(AuthService);
  private router = inject(Router);

  summary = signal<TransporterReportSummary | null>(null);
  loading = signal(false);
  exporting = signal(false);
  selectedDateRange = '30d';
  searchQuery = '';
  userRole = signal('Admin');

  private subs = new Subscription();
  private searchDebounceTimer: any;

  ngOnInit(): void {
    const profile = this.authService.currentUser();
    if (profile) {
      this.userRole.set(profile.roleName || (this.authService.isSuperAdmin() ? 'Admin' : 'Transporter'));
    }

    this.loadSummary();

    // Auto refresh when active site changes
    this.subs.add(
      this.authService.siteChanged$.subscribe(() => {
        this.loadSummary();
      })
    );
  }

  ngOnDestroy(): void {
    this.subs.unsubscribe();
    if (this.searchDebounceTimer) clearTimeout(this.searchDebounceTimer);
  }

  loadSummary(): void {
    this.loading.set(true);
    const siteId = this.authService.activeSiteId();
    this.reportService.getTransporterSummary(this.selectedDateRange, this.searchQuery, siteId || undefined).subscribe({
      next: (data) => {
        this.summary.set(data);
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Failed to load transporter report summary:', err);
        this.loading.set(false);
      }
    });
  }

  onDateRangeChange(): void {
    this.loadSummary();
  }

  onSearchChange(): void {
    if (this.searchDebounceTimer) clearTimeout(this.searchDebounceTimer);
    this.searchDebounceTimer = setTimeout(() => {
      this.loadSummary();
    }, 300);
  }

  navigateTo(path: string): void {
    this.router.navigate([path.startsWith('/') ? `/transportation${path}` : `/transportation/${path}`]);
  }

  viewAuditLogs(): void {
    this.router.navigate(['/transportation/audit']);
  }

  getPaymentStatusClass(status: string): string {
    switch (status?.toLowerCase()) {
      case 'paid': return 'status-paid';
      case 'partial': return 'status-partial';
      case 'unbilled': return 'status-unbilled';
      default: return 'status-pending';
    }
  }

  exportRegister(): void {
    this.exporting.set(true);
    const siteId = this.authService.activeSiteId();
    this.reportService.exportRegister(this.selectedDateRange, siteId || undefined).subscribe({
      next: (blob) => {
        this.downloadFile(blob, `freight-billing-register-${Date.now()}.csv`);
        this.exporting.set(false);
      },
      error: () => this.exporting.set(false)
    });
  }

  exportVehicleMaster(): void {
    const siteId = this.authService.activeSiteId();
    this.vehicleService.exportCsv(siteId || undefined).subscribe({
      next: (blob) => {
        this.downloadFile(blob, `vehicle-master-${Date.now()}.csv`);
      }
    });
  }

  exportEpodRegister(): void {
    const siteId = this.authService.activeSiteId();
    this.reportService.exportEpod(siteId || undefined).subscribe({
      next: (blob) => {
        this.downloadFile(blob, `epod-register-${Date.now()}.csv`);
      }
    });
  }

  private downloadFile(blob: Blob, fileName: string): void {
    const url = window.URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = fileName;
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
    window.URL.revokeObjectURL(url);
  }
}
