import { Component, inject, OnInit, OnDestroy, AfterViewInit, signal } from '@angular/core';
import * as L from 'leaflet';
import { CommonModule } from '@angular/common';
import { RouterModule } from '@angular/router';
import { FormsModule } from '@angular/forms';
import { Subscription, Subject, timer, EMPTY, of } from 'rxjs';
import { exhaustMap, catchError, debounceTime, switchMap } from 'rxjs/operators';
import { AuthService } from '../../core/services/auth.service';
import {
  DashboardService,
  TripService,
  VehicleService,
  DriverService,
  InvoiceService,
  AuditService,
  TenantService,
  SiteService,
  UserService,
  BillingService,
  TrailerService
} from '../../core/services/api.services';
import {
  DashboardStats,
  SuperAdminDashboard,
  Trip,
  Vehicle,
  Trailer,
  Driver,
  FreightInvoice,
  AuditLog,
  TripLiveLocation,
  PlaceSuggestion,
  Tenant,
  Site,
  User,
  ConfiguredTripRate
} from '../../core/models/models';
import { HasPermissionDirective } from '../../core/directives/has-permission.directive';
import {
  animateMarkerSmoothly,
  attachMapInteractionGuard,
  buildLiveVehicleIcon,
  calculateMapBearing,
  updateLiveVehicleMarkerInPlace,
  MarkerAnimationState
} from '../../core/utils/map-animation.util';

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [CommonModule, RouterModule, FormsModule, HasPermissionDirective],
  template: `
    <!-- ================================================================= -->
    <!-- SUPER ADMIN DASHBOARD (EXACT LAYOUT FROM USER'S DESIGN IMAGE)     -->
    <!-- ================================================================= -->
    <div class="sa-dashboard-container" *ngIf="authService.isSuperAdmin() && !viewSiteOperationalMode()">
      
      <!-- Scope Bar & Fast Switcher (Clean, Minimalist Sub-Header) -->
      <div class="sa-scope-header">
        <div class="sa-scope-left">
          <span class="sa-scope-badge">
            <span class="pulse-dot"></span>
            Super Admin Portal
          </span>
          <span class="sa-scope-title">Global Platform Overview</span>
          <span class="sa-scope-context">
            &bull; Scope: <strong>{{ authService.activeTenantId() ? (authService.currentUser()?.tenantName || 'Filtered Tenant') : 'All Tenants (Global Platform)' }}</strong>
          </span>
        </div>
        <div class="sa-scope-right">
          <select 
            class="sa-tenant-dropdown" 
            [ngModel]="authService.activeTenantId()" 
            (ngModelChange)="onSuperAdminTenantChange($event)">
            <option [ngValue]="null">🌐 All Tenants (Global Platform)</option>
            <option *ngFor="let t of tenants()" [ngValue]="t.id">{{ t.name }} ({{ t.code }})</option>
          </select>
          <button type="button" class="btn-terminal-view" (click)="toggleViewSiteOperationalMode()" title="Switch to CFS Terminal Operations View">
            <span>👁️ Terminal View</span>
          </button>
          <button type="button" class="btn-refresh-pill" (click)="loadAllData()" [disabled]="loading()">
            <svg width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" [class.spin]="loading()">
              <path d="M23 4v6h-6"></path><path d="M1 20v-6h6"></path>
              <path d="M3.51 9a9 9 0 0 1 14.85-3.36L23 10M1 14l4.64 4.36A9 9 0 0 0 20.49 15"></path>
            </svg>
            <span>{{ loading() ? 'Updating...' : 'Sync Data' }}</span>
          </button>
        </div>
      </div>

      <!-- ROW 1: 6 TOP KPI CARDS (Matches Image Exactly) -->
      <div class="sa-kpi-row">
        <!-- 1. Total Tenants -->
        <div class="sa-kpi-card">
          <div class="sa-kpi-icon-box box-blue">
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="#0284c7" stroke-width="2">
              <path d="M3 21h18"></path><path d="M5 21V7l8-4v18"></path><path d="M19 21V11l-6-3"></path>
            </svg>
          </div>
          <div class="sa-kpi-content">
            <div class="sa-kpi-label">Total Tenants</div>
            <div class="sa-kpi-val">{{ saData()?.totalTenants ?? 1 }}</div>
            <div class="sa-kpi-trend">
              <span class="trend-pill pill-green">&uarr; {{ saData()?.tenantsGrowth || '+20%' }}</span>
            </div>
          </div>
        </div>

        <!-- 2. Active Sites & Hubs -->
        <div class="sa-kpi-card">
          <div class="sa-kpi-icon-box box-purple">
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="#9333ea" stroke-width="2">
              <path d="M21 10c0 7-9 13-9 13s-9-6-9-13a9 9 0 0 1 18 0z"></path><circle cx="12" cy="10" r="3"></circle>
            </svg>
          </div>
          <div class="sa-kpi-content">
            <div class="sa-kpi-label">Active Sites & Hubs</div>
            <div class="sa-kpi-val">{{ saData()?.activeSitesAndHubs ?? 5 }}</div>
            <div class="sa-kpi-trend">
              <span class="trend-pill pill-green">&uarr; {{ saData()?.sitesGrowth || '+12%' }}</span>
            </div>
          </div>
        </div>

        <!-- 3. Total Users -->
        <div class="sa-kpi-card">
          <div class="sa-kpi-icon-box box-blue-soft">
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
              <path d="M17 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2"></path><circle cx="9" cy="7" r="4"></circle>
              <path d="M23 21v-2a4 4 0 0 0-3-3.87"></path><path d="M16 3.13a4 4 0 0 1 0 7.75"></path>
            </svg>
          </div>
          <div class="sa-kpi-content">
            <div class="sa-kpi-label">Total Users</div>
            <div class="sa-kpi-val">{{ (saData()?.totalUsers ?? 8) | number }}</div>
            <div class="sa-kpi-trend">
              <span class="trend-pill pill-green">&uarr; {{ saData()?.usersGrowth || '+18%' }}</span>
            </div>
          </div>
        </div>

        <!-- 4. Transporters -->
        <div class="sa-kpi-card">
          <div class="sa-kpi-icon-box box-orange">
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="#ea580c" stroke-width="2">
              <rect x="1" y="3" width="15" height="13"></rect><polygon points="16 8 20 8 23 11 23 16 16 8"></polygon>
              <circle cx="5.5" cy="18.5" r="2.5"></circle><circle cx="18.5" cy="18.5" r="2.5"></circle>
            </svg>
          </div>
          <div class="sa-kpi-content">
            <div class="sa-kpi-label">Transporters</div>
            <div class="sa-kpi-val">{{ saData()?.transportersCount ?? 8 }}</div>
            <div class="sa-kpi-trend">
              <span class="trend-pill pill-green">&uarr; {{ saData()?.transportersGrowth || '+16%' }}</span>
            </div>
          </div>
        </div>

        <!-- 5. Active Trips Today -->
        <div class="sa-kpi-card">
          <div class="sa-kpi-icon-box box-green">
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="#16a34a" stroke-width="2">
              <path d="M16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2"></path>
              <rect x="8" y="2" width="8" height="4" rx="1" ry="1"></rect>
              <path d="M9 14l2 2 4-4"></path>
            </svg>
          </div>
          <div class="sa-kpi-content">
            <div class="sa-kpi-label">Active Trips Today</div>
            <div class="sa-kpi-val">{{ (saData()?.activeTripsToday ?? 0) | number }}</div>
            <div class="sa-kpi-trend">
              <span class="trend-pill pill-green">&uarr; {{ saData()?.tripsGrowth || '+11%' }}</span>
            </div>
          </div>
        </div>

        <!-- 6. Platform Health -->
        <div class="sa-kpi-card card-health">
          <div class="sa-kpi-icon-box box-teal">
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="#0d9488" stroke-width="2.2">
              <polyline points="22 12 18 12 15 21 9 3 6 12 2 12"></polyline>
            </svg>
          </div>
          <div class="sa-kpi-content">
            <div class="sa-kpi-label">Platform Health</div>
            <div class="sa-health-badge-wrap">
              <span class="health-pill">{{ saData()?.platformHealth || 'Healthy' }}</span>
            </div>
          </div>
        </div>
      </div>

      <!-- ROW 2: 3 MAJOR ANALYTICS CARDS (Matches Image Exactly) -->
      <div class="sa-middle-grid">
        
        <!-- CARD 1: Tenant Growth Trend (Left) -->
        <div class="sa-panel-card sa-trend-card">
          <div class="sa-panel-header">
            <div class="sa-panel-title-box">
              <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#0284c7" stroke-width="2">
                <line x1="18" y1="20" x2="18" y2="10"></line>
                <line x1="12" y1="20" x2="12" y2="4"></line>
                <line x1="6" y1="20" x2="6" y2="14"></line>
              </svg>
              <h3 class="sa-panel-title">Tenant Growth Trend</h3>
            </div>
            <div class="sa-toggle-group">
              <button 
                type="button" 
                class="sa-toggle-btn" 
                [class.active]="growthMode() === 'tenants'"
                (click)="growthMode.set('tenants')">Tenants</button>
              <button 
                type="button" 
                class="sa-toggle-btn" 
                [class.active]="growthMode() === 'growth'"
                (click)="growthMode.set('growth')">Growth %</button>
            </div>
          </div>

          <!-- SVG Growth Area Chart -->
          <div class="sa-chart-canvas-wrap">
            <svg class="sa-growth-svg" viewBox="0 0 460 210" preserveAspectRatio="none">
              <defs>
                <linearGradient id="tenantGrowthGrad" x1="0" y1="0" x2="0" y2="1">
                  <stop offset="0%" stop-color="#38bdf8" stop-opacity="0.45"/>
                  <stop offset="100%" stop-color="#38bdf8" stop-opacity="0.02"/>
                </linearGradient>
              </defs>

              <!-- Horizontal Grid Lines & Y-Axis Labels -->
              <g class="chart-grid">
                <line x1="35" y1="20" x2="445" y2="20" stroke="#f1f5f9" stroke-width="1"/>
                <text x="25" y="24" class="y-axis-label">30</text>
                
                <line x1="35" y1="46" x2="445" y2="46" stroke="#f1f5f9" stroke-width="1"/>
                <text x="25" y="50" class="y-axis-label">26</text>

                <line x1="35" y1="72" x2="445" y2="72" stroke="#f1f5f9" stroke-width="1"/>
                <text x="25" y="76" class="y-axis-label">22</text>

                <line x1="35" y1="98" x2="445" y2="98" stroke="#f1f5f9" stroke-width="1"/>
                <text x="25" y="102" class="y-axis-label">18</text>

                <line x1="35" y1="124" x2="445" y2="124" stroke="#f1f5f9" stroke-width="1"/>
                <text x="25" y="128" class="y-axis-label">14</text>

                <line x1="35" y1="150" x2="445" y2="150" stroke="#f1f5f9" stroke-width="1"/>
                <text x="25" y="154" class="y-axis-label">10</text>
              </g>

              <!-- Area Fill -->
              <polygon points="50,124 105,111 160,105 215,98 270,85 325,79 380,72 435,59 435,170 50,170" fill="url(#tenantGrowthGrad)"/>

              <!-- Line Path -->
              <polyline points="50,124 105,111 160,105 215,98 270,85 325,79 380,72 435,59" fill="none" stroke="#0284c7" stroke-width="2.8" stroke-linecap="round" stroke-linejoin="round"/>

              <!-- Data Points & Labels (14, 16, 17, 18, 20, 21, 22, 24) -->
              <!-- Point 1: Apr '24 (14) -->
              <rect x="42" y="103" width="16" height="14" rx="3" fill="#ffffff" stroke="#e2e8f0" stroke-width="1"/>
              <text x="50" y="113" class="data-tag">14</text>
              <circle cx="50" cy="124" r="3.5" fill="#ffffff" stroke="#0284c7" stroke-width="2"/>
              <text x="50" y="185" class="x-axis-label">Apr '24</text>

              <!-- Point 2: May '24 (16) -->
              <rect x="97" y="90" width="16" height="14" rx="3" fill="#ffffff" stroke="#e2e8f0" stroke-width="1"/>
              <text x="105" y="100" class="data-tag">16</text>
              <circle cx="105" cy="111" r="3.5" fill="#ffffff" stroke="#0284c7" stroke-width="2"/>
              <text x="105" y="185" class="x-axis-label">May '24</text>

              <!-- Point 3: Jun '24 (17) -->
              <rect x="152" y="84" width="16" height="14" rx="3" fill="#ffffff" stroke="#e2e8f0" stroke-width="1"/>
              <text x="160" y="94" class="data-tag">17</text>
              <circle cx="160" cy="105" r="3.5" fill="#ffffff" stroke="#0284c7" stroke-width="2"/>
              <text x="160" y="185" class="x-axis-label">Jun '24</text>

              <!-- Point 4: Jul '24 (18) -->
              <rect x="207" y="77" width="16" height="14" rx="3" fill="#ffffff" stroke="#e2e8f0" stroke-width="1"/>
              <text x="215" y="87" class="data-tag">18</text>
              <circle cx="215" cy="98" r="3.5" fill="#ffffff" stroke="#0284c7" stroke-width="2"/>
              <text x="215" y="185" class="x-axis-label">Jul '24</text>

              <!-- Point 5: Aug '24 (20) -->
              <rect x="262" y="64" width="16" height="14" rx="3" fill="#ffffff" stroke="#e2e8f0" stroke-width="1"/>
              <text x="270" y="74" class="data-tag">20</text>
              <circle cx="270" cy="85" r="3.5" fill="#ffffff" stroke="#0284c7" stroke-width="2"/>
              <text x="270" y="185" class="x-axis-label">Aug '24</text>

              <!-- Point 6: Sep '24 (21) -->
              <rect x="317" y="58" width="16" height="14" rx="3" fill="#ffffff" stroke="#e2e8f0" stroke-width="1"/>
              <text x="325" y="68" class="data-tag">21</text>
              <circle cx="325" cy="79" r="3.5" fill="#ffffff" stroke="#0284c7" stroke-width="2"/>
              <text x="325" y="185" class="x-axis-label">Sep '24</text>

              <!-- Point 7: Oct '24 (22) -->
              <rect x="372" y="51" width="16" height="14" rx="3" fill="#ffffff" stroke="#e2e8f0" stroke-width="1"/>
              <text x="380" y="61" class="data-tag">22</text>
              <circle cx="380" cy="72" r="3.5" fill="#ffffff" stroke="#0284c7" stroke-width="2"/>
              <text x="380" y="185" class="x-axis-label">Oct '24</text>

              <!-- Point 8: Nov '24 (Active Solid Badge) -->
              <rect x="424" y="36" width="22" height="16" rx="4" fill="#0284c7"/>
              <text x="435" y="48" class="data-tag-latest">{{ saData()?.totalTenants ?? 1 }}</text>
              <circle cx="435" cy="59" r="4.5" fill="#0284c7" stroke="#ffffff" stroke-width="2"/>
              <text x="435" y="185" class="x-axis-label font-bold">Nov '24</text>
            </svg>
          </div>
        </div>

        <!-- CARD 2: Operational Summary (Center Donut) -->
        <div class="sa-panel-card sa-donut-card">
          <div class="sa-panel-header">
            <div class="sa-panel-title-box">
              <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#0284c7" stroke-width="2">
                <polygon points="12 2 2 7 12 12 22 7 12 2"></polygon>
                <polyline points="2 17 12 22 22 17"></polyline>
                <polyline points="2 12 12 17 22 12"></polyline>
              </svg>
              <h3 class="sa-panel-title">Operational Summary</h3>
            </div>
            <div class="sa-info-icon" title="Entity distribution across platform">
              <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="#94a3b8" stroke-width="2">
                <circle cx="12" cy="12" r="10"></circle><line x1="12" y1="16" x2="12" y2="12"></line><line x1="12" y1="8" x2="12.01" y2="8"></line>
              </svg>
            </div>
          </div>

          <div class="sa-donut-content-row">
            <!-- Donut Graphic -->
            <div class="sa-donut-wrap">
              <svg class="sa-donut-svg" viewBox="0 0 160 160">
                <!-- Outer Segments via conic rings or strokes -->
                <!-- Background track -->
                <circle cx="80" cy="80" r="54" fill="none" stroke="#f1f5f9" stroke-width="24"/>
                
                <!-- Blue Segment: CFS (stroke-dasharray) -->
                <circle cx="80" cy="80" r="54" fill="none" stroke="#0284c7" stroke-width="24"
                        stroke-dasharray="135.7 339.3" stroke-dashoffset="0" transform="rotate(-90 80 80)"/>
                
                <!-- Purple Segment: CHA (stroke-dasharray) -->
                <circle cx="80" cy="80" r="54" fill="none" stroke="#8b5cf6" stroke-width="24"
                        stroke-dasharray="81.4 339.3" stroke-dashoffset="-135.7" transform="rotate(-90 80 80)"/>

                <!-- Green Segment: Transporters (stroke-dasharray) -->
                <circle cx="80" cy="80" r="54" fill="none" stroke="#10b981" stroke-width="24"
                        stroke-dasharray="57.7 339.3" stroke-dashoffset="-217.1" transform="rotate(-90 80 80)"/>

                <!-- Orange Segment: Sites (stroke-dasharray) -->
                <circle cx="80" cy="80" r="54" fill="none" stroke="#f97316" stroke-width="24"
                        stroke-dasharray="64.5 339.3" stroke-dashoffset="-274.8" transform="rotate(-90 80 80)"/>

                <!-- Text Labels in Segment Badges -->
                <text x="118" y="65" class="segment-pct" fill="#ffffff">{{ saData()?.cfsPercentage || 26 }}%</text>
                <text x="80" y="128" class="segment-pct" fill="#ffffff">{{ saData()?.chaPercentage || 5 }}%</text>
                <text x="40" y="98" class="segment-pct" fill="#ffffff">{{ saData()?.transportersEntityPercentage || 42 }}%</text>
                <text x="48" y="55" class="segment-pct" fill="#ffffff">{{ saData()?.sitesEntityPercentage || 26 }}%</text>
              </svg>

              <!-- Center Text inside Donut Hole -->
              <div class="sa-donut-hole">
                <span class="donut-big-num">{{ saData()?.totalEntities ?? 19 }}</span>
                <span class="donut-sub-lbl">Total Entities</span>
              </div>
            </div>

            <!-- Legend on Right -->
            <div class="sa-donut-legend">
              <div class="legend-item">
                <span class="legend-bullet bullet-blue"></span>
                <span class="legend-text">CFS: <strong>{{ saData()?.cfsCount ?? 5 }} ({{ saData()?.cfsPercentage ?? 26 }}%)</strong></span>
              </div>
              <div class="legend-item">
                <span class="legend-bullet bullet-purple"></span>
                <span class="legend-text">CHA: <strong>{{ saData()?.chaCount ?? 1 }} ({{ saData()?.chaPercentage ?? 5 }}%)</strong></span>
              </div>
              <div class="legend-item">
                <span class="legend-bullet bullet-green"></span>
                <span class="legend-text">Transporters: <strong>{{ saData()?.transportersEntityCount ?? 8 }} ({{ saData()?.transportersEntityPercentage ?? 42 }}%)</strong></span>
              </div>
              <div class="legend-item">
                <span class="legend-bullet bullet-orange"></span>
                <span class="legend-text">Sites: <strong>{{ saData()?.sitesEntityCount ?? 5 }} ({{ saData()?.sitesEntityPercentage ?? 26 }}%)</strong></span>
              </div>
            </div>
          </div>
        </div>

        <!-- CARD 3: Top Tenants by Activity (Right) -->
        <div class="sa-panel-card sa-top-tenants-card">
          <div class="sa-panel-header">
            <div class="sa-panel-title-box">
              <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#0284c7" stroke-width="2">
                <path d="M6 9H4.5a2.5 2.5 0 0 1 0-5H6"></path>
                <path d="M18 9h1.5a2.5 2.5 0 0 0 0-5H18"></path>
                <path d="M4 22h16"></path>
                <path d="M10 14.66V17c0 .55-.45 1-1 1H7c-.55 0-1-.45-1-1v-2.34"></path>
                <path d="M18 14.66V17c0 .55-.45 1-1 1h-2c-.55 0-1-.45-1-1v-2.34"></path>
                <path d="M18 2H6v7a6 6 0 0 0 12 0V2z"></path>
              </svg>
              <h3 class="sa-panel-title">Top Tenants by Activity</h3>
            </div>
            <div class="sa-dropdown-pill">
              <span>By Activity</span>
              <svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                <polyline points="6 9 12 15 18 9"></polyline>
              </svg>
            </div>
          </div>

          <!-- Activity Bars List -->
          <div class="sa-activity-list">
            <div class="activity-row" *ngFor="let t of (saData()?.topTenants || [])">
              <div class="activity-name">{{ t.name }}</div>
              <div class="activity-bar-wrap">
                <div class="activity-bar-fill" [style.width.%]="t.percentage"></div>
              </div>
              <div class="activity-count">{{ t.activityCount | number }}</div>
            </div>
          </div>
        </div>

      </div>

      <!-- ROW 3: 4 OPERATIONAL & GOVERNANCE PANELS (Matches Image Exactly) -->
      <div class="sa-bottom-grid">
        
        <!-- PANEL 1: Recent Platform Activity (Audit Log) -->
        <div class="sa-panel-card sa-activity-panel">
          <div class="sa-panel-header">
            <div class="sa-panel-title-box">
              <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#0284c7" stroke-width="2">
                <circle cx="12" cy="12" r="10"></circle><polyline points="12 6 12 12 16 14"></polyline>
              </svg>
              <h3 class="sa-panel-title">Recent Platform Activity (Audit Log)</h3>
            </div>
            <a routerLink="/reports" class="sa-view-all-link">View All &rarr;</a>
          </div>

          <div class="sa-audit-flow">
            <div class="audit-flow-item" *ngFor="let act of (saData()?.recentActivity || [])">
              <div class="audit-icon-box" [ngClass]="'icon-' + act.iconType">
                <!-- User icon -->
                <svg *ngIf="act.iconType === 'user'" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <path d="M16 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2"></path><circle cx="8.5" cy="7" r="4"></circle>
                  <line x1="20" y1="8" x2="20" y2="14"></line><line x1="23" y1="11" x2="17" y2="11"></line>
                </svg>
                <!-- Role icon -->
                <svg *ngIf="act.iconType === 'role'" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"></path>
                </svg>
                <!-- Sync icon -->
                <svg *ngIf="act.iconType === 'sync'" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <path d="M21.5 2v6h-6M21.34 15.57a10 10 0 1 1-.57-8.38l5.67-5.67"></path>
                </svg>
                <!-- Tenant icon -->
                <svg *ngIf="act.iconType === 'tenant'" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <path d="M3 21h18"></path><path d="M5 21V7l8-4v18"></path><path d="M19 21V11l-6-3"></path>
                </svg>
              </div>
              <div class="audit-flow-details">
                <div class="audit-flow-title">{{ act.title }}</div>
                <div class="audit-flow-desc">{{ act.description }}</div>
              </div>
              <div class="audit-flow-time">{{ act.timestampFormatted }}</div>
            </div>
          </div>
        </div>

        <!-- PANEL 2: Pending Approvals / Pending Actions -->
        <div class="sa-panel-card sa-pending-panel">
          <div class="sa-panel-header">
            <div class="sa-panel-title-box">
              <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#0284c7" stroke-width="2">
                <path d="M16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2"></path>
                <rect x="8" y="2" width="8" height="4" rx="1" ry="1"></rect>
              </svg>
              <h3 class="sa-panel-title">Pending Approvals / Pending Actions</h3>
            </div>
          </div>

          <div class="sa-action-list">
            <!-- 1. New Tenant Requests -->
            <a routerLink="/tenants" class="action-card-item">
              <div class="action-icon-box box-amber">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#d97706" stroke-width="2">
                  <path d="M3 21h18"></path><path d="M5 21V7l8-4v18"></path><path d="M19 21V11l-6-3"></path>
                </svg>
              </div>
              <div class="action-text-box">
                <div class="action-title">New Tenant Requests</div>
                <div class="action-sub">Tenants pending activation</div>
              </div>
              <div class="action-badge-box">
                <span class="action-count count-amber">{{ saData()?.pendingTenantRequests || 3 }}</span>
                <span class="action-chevron">&rsaquo;</span>
              </div>
            </a>

            <!-- 2. User Access Requests -->
            <a routerLink="/users" class="action-card-item">
              <div class="action-icon-box box-purple">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#6d28d9" stroke-width="2">
                  <path d="M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2"></path><circle cx="12" cy="7" r="4"></circle>
                </svg>
              </div>
              <div class="action-text-box">
                <div class="action-title">User Access Requests</div>
                <div class="action-sub">New user access / role approvals</div>
              </div>
              <div class="action-badge-box">
                <span class="action-count count-purple">{{ saData()?.pendingUserAccessRequests || 12 }}</span>
                <span class="action-chevron">&rsaquo;</span>
              </div>
            </a>

            <!-- 3. Integration Approvals -->
            <div class="action-card-item">
              <div class="action-icon-box box-indigo">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#4338ca" stroke-width="2">
                  <path d="M20.5 10H17V6.5a2.5 2.5 0 0 0-5 0V10H8.5a2.5 2.5 0 0 0 0 5H12v3.5a2.5 2.5 0 0 0 5 0V15h3.5a2.5 2.5 0 0 0 0-5z"></path>
                </svg>
              </div>
              <div class="action-text-box">
                <div class="action-title">Integration Approvals</div>
                <div class="action-sub">New integration setup requests</div>
              </div>
              <div class="action-badge-box">
                <span class="action-count count-indigo">{{ saData()?.pendingIntegrationApprovals || 5 }}</span>
                <span class="action-chevron">&rsaquo;</span>
              </div>
            </div>
          </div>
        </div>

        <!-- PANEL 3: Platform Health -->
        <div class="sa-panel-card sa-health-panel">
          <div class="sa-panel-header">
            <div class="sa-panel-title-box">
              <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#10b981" stroke-width="2.2">
                <polyline points="22 12 18 12 15 21 9 3 6 12 2 12"></polyline>
              </svg>
              <h3 class="sa-panel-title">Platform Health</h3>
            </div>
          </div>

          <div class="sa-metric-list">
            <!-- API Uptime -->
            <div class="metric-list-item">
              <div class="metric-left">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#64748b" stroke-width="2">
                  <path d="M18 10h-1.26A8 8 0 1 0 9 20h9a5 5 0 0 0 0-10z"></path>
                </svg>
                <span>API Uptime</span>
              </div>
              <span class="metric-pill pill-light-green">{{ saData()?.apiUptime || '99.95%' }}</span>
            </div>

            <!-- Sync Status -->
            <div class="metric-list-item">
              <div class="metric-left">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#64748b" stroke-width="2">
                  <path d="M21.5 2v6h-6M21.34 15.57a10 10 0 1 1-.57-8.38l5.67-5.67"></path>
                </svg>
                <span>Sync Status</span>
              </div>
              <span class="metric-pill pill-light-green">{{ saData()?.syncStatus || 'In Sync' }}</span>
            </div>

            <!-- Active Integrations -->
            <div class="metric-list-item">
              <div class="metric-left">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#64748b" stroke-width="2">
                  <polygon points="12 2 2 7 12 12 22 7 12 2"></polygon>
                  <polyline points="2 17 12 22 22 17"></polyline>
                  <polyline points="2 12 12 17 22 12"></polyline>
                </svg>
                <span>Active Integrations</span>
              </div>
              <span class="metric-pill pill-light-blue">{{ saData()?.activeIntegrations || 8 }}</span>
            </div>

            <!-- Alerts -->
            <div class="metric-list-item">
              <div class="metric-left">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#ef4444" stroke-width="2">
                  <path d="M10.29 3.86L1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0z"></path>
                  <line x1="12" y1="9" x2="12" y2="13"></line><line x1="12" y1="17" x2="12.01" y2="17"></line>
                </svg>
                <span>Alerts</span>
              </div>
              <span class="metric-pill pill-light-red">{{ saData()?.alertsCount || 2 }}</span>
            </div>
          </div>
        </div>

        <!-- PANEL 4: User & Access Summary -->
        <div class="sa-panel-card sa-users-panel">
          <div class="sa-panel-header">
            <div class="sa-panel-title-box">
              <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#0284c7" stroke-width="2">
                <path d="M17 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2"></path><circle cx="9" cy="7" r="4"></circle>
                <path d="M23 21v-2a4 4 0 0 0-3-3.87"></path><path d="M16 3.13a4 4 0 0 1 0 7.75"></path>
              </svg>
              <h3 class="sa-panel-title">User & Access Summary</h3>
            </div>
          </div>

          <div class="sa-metric-list">
            <!-- Active Users -->
            <div class="metric-list-item">
              <div class="metric-left">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#64748b" stroke-width="2">
                  <path d="M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2"></path><circle cx="12" cy="7" r="4"></circle>
                </svg>
                <span>Active Users</span>
              </div>
              <span class="metric-pill pill-light-blue">{{ (saData()?.totalUsers ?? saData()?.activeUsers ?? 8) | number }}</span>
            </div>

            <!-- Pending Invites -->
            <div class="metric-list-item">
              <div class="metric-left">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#64748b" stroke-width="2">
                  <path d="M4 4h16c1.1 0 2 .9 2 2v12c0 1.1-.9 2-2 2H4c-1.1 0-2-.9-2-2V6c0-1.1.9-2 2-2z"></path>
                  <polyline points="22,6 12,13 2,6"></polyline>
                </svg>
                <span>Pending Invites</span>
              </div>
              <span class="metric-pill pill-light-amber">{{ saData()?.pendingInvites || 28 }}</span>
            </div>

            <!-- Role Assignments -->
            <div class="metric-list-item">
              <div class="metric-left">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#64748b" stroke-width="2">
                  <path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"></path>
                </svg>
                <span>Role Assignments</span>
              </div>
              <span class="metric-pill pill-light-purple">{{ saData()?.roleAssignments || 16 }}</span>
            </div>
          </div>
        </div>

      </div>

    </div>

    <!-- ============================================================ -->
    <!-- 2. CFS / TRANSPORTER OPERATIONAL VIEW                        -->
    <!-- ============================================================ -->
    <div class="transporter-portal-page" *ngIf="!authService.isSuperAdmin() || viewSiteOperationalMode()">
      <!-- Super Admin CFS Terminal Override Notice Bar -->
      <div class="sa-operational-override-bar" *ngIf="authService.isSuperAdmin()">
        <div class="override-info">
          <span class="override-badge">👁️ CFS Terminal Operational Mode</span>
          <span>Inspecting terminal-level operations for: <strong>{{ authService.activeSite()?.name || 'All Sites' }}</strong></span>
        </div>
        <button type="button" class="btn-return-sa" (click)="toggleViewSiteOperationalMode()">
          <span>🌐 Return to Super Admin Platform Dashboard</span>
        </button>
      </div>
      <!-- Site Operations Header Bar (CFS Admin Context) -->
      <div class="cfs-site-header" *ngIf="!authService.isTransporter()">
        <div class="cfs-header-left">
          <div class="cfs-header-badge">
            <span class="cfs-live-indicator"></span>
            CFS Operations Center
          </div>
          <h2 class="cfs-header-title">{{ authService.activeSite()?.name || (authService.isSuperAdmin() ? (authService.activeTenantId() ? 'Tenant Operational Overview' : 'Platform Executive Overview') : 'All Operating Sites in Scope') }}</h2>
          <span class="cfs-header-sub">Tenant Scope: {{ authService.currentUser()?.tenantName || (authService.activeTenantId() ? 'Filtered Tenant Scope' : 'All Tenants (Global View)') }} &bull; Active Container & Haulage Operations</span>
        </div>
        <div class="cfs-header-right">
          <button (click)="loadAllData()" class="btn-cfs-refresh" [disabled]="loading()">
            <svg width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <path d="M23 4v6h-6"></path>
              <path d="M1 20v-6h6"></path>
              <path d="M3.51 9a9 9 0 0 1 14.85-3.36L23 10M1 14l4.64 4.36A9 9 0 0 0 20.49 15"></path>
            </svg>
            <span>{{ loading() ? 'Updating...' : 'Sync Live Data' }}</span>
          </button>
        </div>
      </div>

      <!-- 1. TOP KPI ROW (6 CARDS IN SINGLE ROW - BOUND TO REAL DATABASE COUNTS) -->
      <div class="tp-kpi-row">
        <!-- 1. Total Trucks -->
        <div class="tp-kpi-card card-trucks">
          <div class="tp-kpi-icon icon-blue">
            <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <rect x="1" y="3" width="15" height="13"></rect>
              <polygon points="16 8 20 8 23 11 23 16 16 8"></polygon>
              <circle cx="5.5" cy="18.5" r="2.5"></circle>
              <circle cx="18.5" cy="18.5" r="2.5"></circle>
            </svg>
          </div>
          <div class="tp-kpi-details">
            <div class="tp-kpi-label">Total Trucks</div>
            <div class="tp-kpi-main">
              <span class="tp-kpi-val">{{ getTotalTrucksCount() }}</span>
              <span class="tp-kpi-trend trend-neutral">&bull; {{ getActiveVehiclesCount() }} Active</span>
            </div>
          </div>
        </div>

        <!-- 2. Total Drivers -->
        <div class="tp-kpi-card card-drivers">
          <div class="tp-kpi-icon icon-cyan">
            <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <path d="M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2"></path>
              <circle cx="12" cy="7" r="4"></circle>
            </svg>
          </div>
          <div class="tp-kpi-details">
            <div class="tp-kpi-label">Total Drivers</div>
            <div class="tp-kpi-main">
              <span class="tp-kpi-val">{{ getTotalDriversCount() }}</span>
              <span class="tp-kpi-trend trend-neutral">&bull; {{ getAvailableDriversCount() }} Available</span>
            </div>
          </div>
        </div>

        <!-- 3. Active Trips -->
        <div class="tp-kpi-card card-active-trips">
          <div class="tp-kpi-icon icon-purple">
            <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <circle cx="18" cy="5" r="3"></circle>
              <circle cx="6" cy="12" r="3"></circle>
              <circle cx="18" cy="19" r="3"></circle>
              <line x1="8.59" y1="13.51" x2="15.42" y2="17.49"></line>
              <line x1="15.41" y1="6.51" x2="8.59" y2="10.49"></line>
            </svg>
          </div>
          <div class="tp-kpi-details">
            <div class="tp-kpi-label">Active Trips</div>
            <div class="tp-kpi-main">
              <span class="tp-kpi-val">{{ getActiveTripsCount() }}</span>
              <span class="tp-kpi-trend trend-neutral">&bull; Live On Route</span>
            </div>
          </div>
        </div>

        <!-- 4. Trips Completed -->
        <div class="tp-kpi-card card-completed">
          <div class="tp-kpi-icon icon-teal">
            <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <path d="M22 11.08V12a10 10 0 1 1-5.93-9.14"></path>
              <polyline points="22 4 12 14.01 9 11.01"></polyline>
            </svg>
          </div>
          <div class="tp-kpi-details">
            <div class="tp-kpi-label">Trips Completed</div>
            <div class="tp-kpi-main">
              <span class="tp-kpi-val">{{ getCompletedTripsCount() }}</span>
              <span class="tp-kpi-trend trend-up">&bull; Delivered</span>
            </div>
          </div>
        </div>

        <!-- 5. Delayed Trips -->
        <div class="tp-kpi-card card-delayed">
          <div class="tp-kpi-icon icon-red">
            <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <circle cx="12" cy="12" r="10"></circle>
              <polyline points="12 6 12 12 16 14"></polyline>
            </svg>
          </div>
          <div class="tp-kpi-details">
            <div class="tp-kpi-label">Delayed Trips</div>
            <div class="tp-kpi-main">
              <span class="tp-kpi-val">{{ getDelayedTripsCount() }}</span>
              <span class="tp-kpi-trend trend-down">&bull; Delays flagged</span>
            </div>
          </div>
        </div>

        <!-- 6. Freight Earnings -->
        <div class="tp-kpi-card card-earnings">
          <div class="tp-kpi-icon icon-green">
            <span class="rupee-icon">&#8377;</span>
          </div>
          <div class="tp-kpi-details">
            <div class="tp-kpi-label">Freight Earnings</div>
            <div class="tp-kpi-main">
              <span class="tp-kpi-val">&#8377; {{ getTotalEarnings() | number:'1.0-0' }}</span>
              <span class="tp-kpi-trend trend-neutral">&bull; Invoiced payout</span>
            </div>
          </div>
        </div>
      </div>

      <!-- 2. MIDDLE ROW: TWO PANELS (Live Tracking on Left, Active Trips on Right) -->
      <div class="tp-middle-grid">
        
        <!-- LEFT: Live Tracking Card -->
        <div class="tp-panel-card tp-live-tracking-panel">
          <div class="tp-panel-header">
            <div class="tp-header-title-box">
              <div class="tp-title-icon-box icon-pin">
                <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2.2">
                  <path d="M21 10c0 7-9 13-9 13s-9-6-9-13a9 9 0 0 1 18 0z"></path>
                  <circle cx="12" cy="10" r="3"></circle>
                </svg>
              </div>
              <div>
                <h3 class="tp-panel-title">Live Tracking</h3>
                <div class="tp-panel-subtitle">Real-time fleet movement for current site context</div>
              </div>
            </div>

            <div class="tp-map-header-actions">
              <span class="live-view-pill">
                <span class="pulse-green-dot"></span>
                <span>Live View</span>
              </span>
              <button class="tp-layer-toggle-btn" (click)="toggleDashboardMapLayer()" [title]="isSatelliteMap() ? 'Switch to Street Map' : 'Switch to Satellite Map'">
                <span>{{ isSatelliteMap() ? '🛰️ Satellite' : '🗺️ Street' }}</span>
              </button>
              <button class="tp-icon-btn" (click)="recenterDashboardMap()" title="Center Focus">
                <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <circle cx="12" cy="12" r="10"></circle>
                  <line x1="22" y1="12" x2="18" y2="12"></line>
                  <line x1="6" y1="12" x2="2" y2="12"></line>
                  <line x1="12" y1="6" x2="12" y2="2"></line>
                  <line x1="12" y1="22" x2="12" y2="18"></line>
                </svg>
              </button>
              <a routerLink="/live-tracking" class="tp-icon-btn" title="Expand Fullscreen">
                <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <path d="M8 3H5a2 2 0 0 0-2 2v3m18 0V5a2 2 0 0 0-2-2h-3m0 18h3a2 2 0 0 0 2-2v-3M3 16v3a2 2 0 0 0 2 2h3"></path>
                </svg>
              </a>
            </div>
          </div>

          <!-- Interactive Live Leaflet Map Container -->
          <div class="tp-satellite-map-box">
            <!-- Actual Interactive Leaflet Map Canvas -->
            <div id="dashboard-live-map" class="tp-leaflet-map-canvas"></div>

            <!-- Real-time Mini Telematics HUD Overlay -->
            <div class="map-mini-hud" *ngIf="liveLocation() as loc">
              <div class="mini-hud-top">
                <span class="hud-pulse-dot" [style.background]="loc.isCurrentlyStopped ? '#ef4444' : '#10b981'"></span>
                <span class="hud-trip-tag">{{ loc.tripNumber }}</span>
                <span class="hud-speed-tag" [style.background]="loc.isCurrentlyStopped ? '#dc2626' : ''">
                  {{ loc.isCurrentlyStopped ? ('🛑 Stopped (' + (loc.currentStopDurationFormatted || 'Idle') + ')') : (loc.speed + ' km/h') }}
                </span>
                <span *ngIf="loc.isLongHalt20Min" style="background:#dc2626; color:#fff; font-size:11px; font-weight:800; padding:2px 8px; border-radius:4px; box-shadow:0 1px 4px rgba(220,38,38,0.4);">
                  ⚠️ Halt &gt; 20m
                </span>
                <span *ngIf="loc.isRouteDeviated" style="background:#7f1d1d; color:#fef2f2; font-size:11px; font-weight:800; padding:2px 8px; border-radius:4px; border:1px solid #ef4444; box-shadow:0 1px 4px rgba(127,29,29,0.4);">
                  🚨 Off Route ({{ loc.deviationDistanceMeters || 0 }}m)
                </span>
                <span *ngIf="loc.stoppages && loc.stoppages.length > 0" style="background:#b45309; color:#fff; font-size:11px; font-weight:700; padding:2px 8px; border-radius:4px; box-shadow:0 1px 4px rgba(0,0,0,0.3); border:1px solid #d97706;">
                  🛑 {{ loc.stoppages.length }} {{ loc.stoppages.length === 1 ? 'Halt' : 'Halts' }} (Total {{ loc.totalHaltDurationMinutes || 0 }}m)
                </span>
              </div>
              <div class="mini-hud-sub">
                <span class="hud-veh">{{ loc.vehiclePlate }}</span>
                <span *ngIf="loc.trailerNumber"> &bull; 🔗 {{ loc.trailerNumber }}</span>
                <span *ngIf="loc.targetTempC != null"> &bull; ❄️ {{ loc.liveTempC ?? loc.targetTempC }}°C</span>
                &bull; <span class="hud-drv">{{ loc.driverName }}</span>
              </div>
              <div class="mini-hud-route">
                <span>{{ loc.origin }}</span> &rarr; <span>{{ loc.destination }}</span> (ETA {{ loc.eta }})
              </div>
            </div>

            <!-- Floating Map Status Bar -->
            <div class="map-floating-legend">
              <span class="legend-chip">
                <span class="route-line-icon"></span>
                <span>Active Route</span>
              </span>
              <span class="legend-chip" *ngIf="liveLocation() as loc" [title]="'Total Vehicle Halts on Route'">
                <span style="font-size: 11px;">🛑</span>
                <span>{{ loc.stoppages?.length || 0 }} {{ (loc.stoppages?.length === 1) ? 'Halt' : 'Halts' }}</span>
              </span>
              <span class="legend-chip">
                <span class="chip-dot dot-green"></span>
                <span>En Route ({{ getActiveVehiclesCount() || 1 }})</span>
              </span>
              <span class="legend-chip">
                <span class="chip-dot dot-orange"></span>
                <span>Standby ({{ getIdleVehiclesCount() }})</span>
              </span>
            </div>
          </div>
        </div>

        <!-- RIGHT: Active Trips (Live Operations) Card -->
        <div class="tp-panel-card tp-active-trips-panel">
          <div class="tp-panel-header">
            <div class="tp-header-title-box">
              <div class="tp-title-icon-box">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                  <rect x="1" y="3" width="15" height="13"></rect>
                  <polygon points="16 8 20 8 23 11 23 16 16 8"></polygon>
                  <circle cx="5.5" cy="18.5" r="2.5"></circle>
                  <circle cx="18.5" cy="18.5" r="2.5"></circle>
                </svg>
              </div>
              <div>
                <h3 class="tp-panel-title">Active Trips (Live Operations)</h3>
                <div class="tp-panel-subtitle">Currently running haulage movements with real-time status from database</div>
              </div>
            </div>

            <!-- Header Search & Create Button -->
            <div class="tp-header-actions">
              <div class="tp-search-box">
                <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="#94a3b8" stroke-width="2">
                  <circle cx="11" cy="11" r="8"></circle>
                  <line x1="21" y1="21" x2="16.65" y2="16.65"></line>
                </svg>
                <input
                  type="text"
                  [(ngModel)]="searchTripQuery"
                  placeholder="Search by Trip #, Route, Driver..."
                  class="tp-search-input" />
              </div>
              <button (click)="openCreateTripModal()" class="tp-btn-primary">
                <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5">
                  <line x1="12" y1="5" x2="12" y2="19"></line>
                  <line x1="5" y1="12" x2="19" y2="12"></line>
                </svg>
                <span>Create Trip</span>
              </button>
            </div>
          </div>

          <!-- Table -->
          <div class="tp-table-wrap">
            <table class="tp-table">
              <thead>
                <tr>
                  <th>#</th>
                  <th>Trip ID</th>
                  <th>Origin & Route</th>
                  <th>Destination</th>
                  <th>Vehicle No.</th>
                  <th>Driver</th>
                  <th>Milestone</th>
                  <th>ETA</th>
                  <th>Status</th>
                  <th class="text-right"></th>
                </tr>
              </thead>
              <tbody *ngIf="pagedTrips.length > 0">
                <tr *ngFor="let trip of pagedTrips; let i = index"
                    (click)="onViewTrip(trip)"
                    [class.tp-trip-row-selected]="(selectedTripNumber() ?? liveLocation()?.tripNumber) === trip.tripNumber"
                    style="cursor: pointer;">
                  <td class="text-muted">{{ (currentPage - 1) * rowsPerPage + i + 1 }}</td>
                  <td>
                    <a (click)="onViewTrip(trip); $event.stopPropagation()" class="trip-id-link">
                      {{ trip.tripNumber }}
                      <span *ngIf="(selectedTripNumber() ?? liveLocation()?.tripNumber) === trip.tripNumber" class="live-track-dot" title="Live tracking active on map">🛰️</span>
                    </a>
                  </td>
                  <td class="font-medium">{{ trip.origin }}</td>
                  <td>
                    <span class="route-badge">{{ trip.destination }}</span>
                  </td>
                  <td class="font-medium">{{ trip.vehiclePlate || 'Unassigned' }}</td>
                  <td>{{ trip.driverName || 'Unassigned' }}</td>
                  <td class="text-muted milestone-cell" [title]="trip.milestone || 'In Transit'">{{ trip.milestone || 'In Transit' }}</td>
                  <td>{{ trip.estimatedArrival | date:'shortTime' }}</td>
                  <td>
                    <span class="tp-status-badge" [ngClass]="getStatusBadgeClass(trip.status)">
                      {{ trip.status }}
                    </span>
                  </td>
                  <td class="text-right">
                    <button (click)="openTripMenu(trip); $event.stopPropagation()" class="tp-btn-kebab" title="Actions">
                      &vellip;
                    </button>
                  </td>
                </tr>
              </tbody>
            </table>

            <!-- Clean Empty State (When no trips in database) -->
            <div class="tp-empty-state-card" *ngIf="filteredTrips.length === 0">
              <div class="empty-icon-circle">
                <svg width="28" height="28" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="1.8">
                  <rect x="1" y="3" width="15" height="13"></rect>
                  <polygon points="16 8 20 8 23 11 23 16 16 8"></polygon>
                  <circle cx="5.5" cy="18.5" r="2.5"></circle>
                  <circle cx="18.5" cy="18.5" r="2.5"></circle>
                </svg>
              </div>
              <h4 class="empty-state-title">No active trips found in live operations</h4>
              <p class="empty-state-text">
                There are currently no active haulage trips running in the database for this transporter context.
              </p>
              <button (click)="openCreateTripModal()" class="tp-btn-primary">
                <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5">
                  <line x1="12" y1="5" x2="12" y2="19"></line>
                  <line x1="5" y1="12" x2="19" y2="12"></line>
                </svg>
                <span>+ Create New Trip</span>
              </button>
            </div>
          </div>

          <!-- Pagination Bar -->
          <div class="tp-pagination-bar">
            <div class="tp-pag-left">
              Showing {{ filteredTrips.length ? (currentPage - 1) * rowsPerPage + 1 : 0 }} to {{ getEndIndex() }} of {{ filteredTrips.length }} trips
            </div>

            <div class="tp-pag-center">
              <button class="tp-pag-nav" [disabled]="currentPage === 1" (click)="changePage(currentPage - 1)">&lsaquo;</button>
              <button
                *ngFor="let p of getPageNumbers()"
                class="tp-pag-num"
                [class.active]="currentPage === p"
                (click)="changePage(p)">
                {{ p }}
              </button>
              <button class="tp-pag-nav" [disabled]="currentPage >= getTotalPages()" (click)="changePage(currentPage + 1)">&rsaquo;</button>
            </div>

            <div class="tp-pag-right">
              <span>Rows per page:</span>
              <select [(ngModel)]="rowsPerPage" class="tp-rows-select">
                <option [ngValue]="5">5</option>
                <option [ngValue]="10">10</option>
                <option [ngValue]="20">20</option>
              </select>
            </div>
          </div>
        </div>
      </div>

      <!-- 3. BOTTOM ROW: FOUR PANELS (Trip Flow, Fleet Utilization, Alerts, Quick Actions) -->
      <div class="tp-bottom-grid">
        <!-- 1. Trip Flow (Last 7 Days) -->
        <div class="tp-panel-card tp-chart-card">
          <div class="tp-card-title-simple">
            <div class="chart-title-icon">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                <polygon points="12 2 2 7 12 12 22 7 12 2"></polygon>
                <polyline points="2 17 12 22 22 17"></polyline>
                <polyline points="2 12 12 17 22 12"></polyline>
              </svg>
            </div>
            <h4>Trip Flow (Last 7 Days)</h4>
          </div>

          <div class="tp-chart-container">
            <svg viewBox="0 0 320 140" class="flow-svg-chart">
              <defs>
                <linearGradient id="blueAreaGrad" x1="0" y1="0" x2="0" y2="1">
                  <stop offset="0%" stop-color="#3b82f6" stop-opacity="0.25"/>
                  <stop offset="100%" stop-color="#3b82f6" stop-opacity="0.0"/>
                </linearGradient>
              </defs>

              <!-- Grid Lines -->
              <g stroke="#f1f5f9" stroke-width="1">
                <line x1="28" y1="15" x2="310" y2="15"/>
                <line x1="28" y1="40" x2="310" y2="40"/>
                <line x1="28" y1="65" x2="310" y2="65"/>
                <line x1="28" y1="90" x2="310" y2="90"/>
                <line x1="28" y1="115" x2="310" y2="115"/>
              </g>

              <!-- Y-Axis Labels -->
              <g font-size="8.5" fill="#94a3b8" text-anchor="end" font-weight="600">
                <text x="24" y="18">100</text>
                <text x="24" y="43">75</text>
                <text x="24" y="68">50</text>
                <text x="24" y="93">25</text>
                <text x="24" y="118">0</text>
              </g>

              <!-- X-Axis Labels -->
              <g font-size="8.5" fill="#64748b" text-anchor="middle" font-weight="500">
                <text *ngFor="let d of last7DaysLabels; let idx = index" [attr.x]="36 + idx * 45" y="132">
                  {{ d }}
                </text>
              </g>

              <!-- Dynamic Area & Line plotted from real database trips -->
              <path [attr.d]="getTripFlowAreaPath()" fill="url(#blueAreaGrad)"/>
              <path [attr.d]="getTripFlowPath()" fill="none" stroke="#2563eb" stroke-width="2" stroke-linecap="round"/>

              <!-- Data Dots -->
              <g fill="#ffffff" stroke="#2563eb" stroke-width="1.8">
                <circle *ngFor="let d of last7DaysLabels; let idx = index" [attr.cx]="36 + idx * 45" [attr.cy]="getTripFlowY(idx)" r="3"/>
              </g>
            </svg>

            <!-- Chart Legend -->
            <div class="tp-chart-legend">
              <div class="legend-item">
                <span class="legend-bullet bg-blue"></span>
                <span>Outward Trips ({{ getOutwardTripsCount() }})</span>
              </div>
              <div class="legend-item">
                <span class="legend-bullet bg-green"></span>
                <span>Inward Trips ({{ getInwardTripsCount() }})</span>
              </div>
            </div>
          </div>
        </div>

        <!-- 2. Fleet Utilization -->
        <div class="tp-panel-card tp-chart-card">
          <div class="tp-card-title-simple">
            <div class="chart-title-icon">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                <line x1="18" y1="20" x2="18" y2="10"></line>
                <line x1="12" y1="20" x2="12" y2="4"></line>
                <line x1="6" y1="20" x2="6" y2="14"></line>
              </svg>
            </div>
            <h4>Fleet Utilization</h4>
          </div>

          <div class="utilization-content">
            <div class="donut-box">
              <svg viewBox="0 0 120 120" class="donut-svg">
                <circle cx="60" cy="60" r="45" fill="none" stroke="#f1f5f9" stroke-width="14"/>
                <circle
                  cx="60"
                  cy="60"
                  r="45"
                  fill="none"
                  stroke="#0284c7"
                  stroke-width="14"
                  [attr.stroke-dasharray]="getDonutDashArray()"
                  [attr.stroke-dashoffset]="getDonutOffset()"
                  stroke-linecap="round"/>
              </svg>
              <div class="donut-center-text">
                <div class="donut-percentage">{{ getUtilizationPercent() }}%</div>
                <div class="donut-sub">Utilized</div>
              </div>
            </div>

            <div class="utilization-breakdown">
              <div class="util-item">
                <div class="util-icon">
                  <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="#0f172a" stroke-width="2">
                    <rect x="1" y="3" width="15" height="13"></rect>
                    <polygon points="16 8 20 8 23 11 23 16 16 8"></polygon>
                    <circle cx="5.5" cy="18.5" r="2.5"></circle>
                    <circle cx="18.5" cy="18.5" r="2.5"></circle>
                  </svg>
                </div>
                <div>
                  <div class="util-num">{{ getActiveVehiclesCount() }}</div>
                  <div class="util-label">In Operation</div>
                </div>
              </div>

              <div class="util-item">
                <div class="util-icon">
                  <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="#0f172a" stroke-width="2">
                    <path d="M14.7 6.3a1 1 0 0 0 0 1.4l1.6 1.6a1 1 0 0 0 1.4 0l3.77-3.77a6 6 0 0 1-7.94 7.94l-6.91 6.91a2.12 2.12 0 0 1-3-3l6.91-6.91a6 6 0 0 1 7.94-7.94l-3.76 3.76z"></path>
                  </svg>
                </div>
                <div>
                  <div class="util-num">{{ getMaintenanceVehiclesCount() }}</div>
                  <div class="util-label">Maintenance</div>
                </div>
              </div>

              <div class="util-item">
                <div class="util-icon">
                  <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="#0f172a" stroke-width="2">
                    <circle cx="12" cy="12" r="10"></circle>
                    <polyline points="12 6 12 12 16 14"></polyline>
                  </svg>
                </div>
                <div>
                  <div class="util-num">{{ getIdleVehiclesCount() }}</div>
                  <div class="util-label">Idle / Standby</div>
                </div>
              </div>
            </div>
          </div>
        </div>

        <!-- 3. Alerts & Notifications -->
        <div class="tp-panel-card tp-alerts-card">
          <div class="tp-card-title-simple">
            <div class="chart-title-icon">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                <path d="M18 8A6 6 0 0 0 6 8c0 7-3 9-3 9h18s-3-2-3-9"></path>
                <path d="M13.73 21a2 2 0 0 1-3.46 0"></path>
              </svg>
            </div>
            <h4>Alerts & Notifications</h4>
          </div>

          <div class="tp-alerts-list" *ngIf="recentAlerts.length > 0">
            <div class="tp-alert-row" *ngFor="let alert of recentAlerts">
              <div class="tp-alert-icon-box" [ngClass]="getAlertIconBg(alert.action)">
                <span>{{ getAlertIcon(alert.action) }}</span>
              </div>
              <div class="tp-alert-body">
                <div class="tp-alert-msg">{{ alert.details || alert.action }}</div>
              </div>
            </div>
          </div>

          <div class="tp-empty-alerts" *ngIf="recentAlerts.length === 0">
            <span style="opacity: 0.6; font-size: 1.2rem;">🔔</span>
            <span>No active system alerts recorded.</span>
          </div>
        </div>

        <!-- 4. Quick Actions -->
        <div class="tp-panel-card tp-actions-card">
          <div class="tp-card-title-simple">
            <div class="chart-title-icon">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                <polygon points="13 2 3 14 12 14 11 22 21 10 12 10 13 2"></polygon>
              </svg>
            </div>
            <h4>Quick Actions</h4>
          </div>

          <div class="tp-quick-actions-2x2">
            <a routerLink="/vehicles" class="tp-qa-card">
              <div class="tp-qa-icon icon-blue">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                  <rect x="1" y="3" width="15" height="13"></rect>
                  <polygon points="16 8 20 8 23 11 23 16 16 8"></polygon>
                  <circle cx="5.5" cy="18.5" r="2.5"></circle>
                  <circle cx="18.5" cy="18.5" r="2.5"></circle>
                </svg>
              </div>
              <span class="tp-qa-text">Add Truck</span>
            </a>

            <a routerLink="/drivers" class="tp-qa-card">
              <div class="tp-qa-icon icon-cyan">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#0284c7" stroke-width="2">
                  <path d="M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2"></path>
                  <circle cx="12" cy="7" r="4"></circle>
                </svg>
              </div>
              <span class="tp-qa-text">Add Driver</span>
            </a>

            <a (click)="openCreateTripModal()" class="tp-qa-card" style="cursor: pointer;">
              <div class="tp-qa-icon icon-blue">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                  <path d="M21 10c0 7-9 13-9 13s-9-6-9-13a9 9 0 0 1 18 0z"></path>
                  <circle cx="12" cy="10" r="3"></circle>
                </svg>
              </div>
              <span class="tp-qa-text">Assign Trip</span>
            </a>

            <a routerLink="/documents" class="tp-qa-card">
              <div class="tp-qa-icon icon-blue">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                  <polygon points="12 2 2 7 12 12 22 7 12 2"></polygon>
                  <polyline points="2 17 12 22 22 17"></polyline>
                  <polyline points="2 12 12 17 22 12"></polyline>
                </svg>
              </div>
              <span class="tp-qa-text">Generate ePOD</span>
            </a>
          </div>
        </div>
      </div>
    </div>

    <!-- CASE B: (Archived Legacy Layout) -->
    <div class="dashboard-page" *ngIf="false">
      <!-- 1. Hero Site Context Banner -->
      <div class="hero-card">
        <div class="hero-left">
          <div class="hero-icon-box">
            <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="#0284c7" stroke-width="2.2">
              <path d="M21 10c0 7-9 13-9 13s-9-6-9-13a9 9 0 0 1 18 0z"></path>
              <circle cx="12" cy="10" r="3"></circle>
            </svg>
          </div>
          <div>
            <div class="hero-tag">Current Site Context</div>
            <div class="hero-title">
              {{ stats()?.scopeDescription || (authService.isSuperAdmin() ? 'Global View • All Tenants & Sites' : 'All Sites in Scope') }}
            </div>
            <div class="hero-subtext">
              Logged in as <strong>{{ authService.userFullName() }}</strong> ({{ authService.userRoleName() }})
            </div>
          </div>
        </div>

        <div class="hero-right">
          <div class="hero-art">
            <svg viewBox="0 0 320 80" fill="none" class="terminal-svg" preserveAspectRatio="xMidYMid meet">
              <defs>
                <linearGradient id="skyGrad" x1="0%" y1="0%" x2="0%" y2="100%">
                  <stop offset="0%" stop-color="#f0f9ff" stop-opacity="0.8"/>
                  <stop offset="100%" stop-color="#e0f2fe" stop-opacity="0"/>
                </linearGradient>
                <linearGradient id="craneGrad" x1="0%" y1="0%" x2="100%" y2="100%">
                  <stop offset="0%" stop-color="#f59e0b"/>
                  <stop offset="100%" stop-color="#d97706"/>
                </linearGradient>
              </defs>

              <rect x="0" y="0" width="320" height="80" fill="url(#skyGrad)"/>

              <g stroke="url(#craneGrad)" stroke-width="1.5" stroke-linecap="round" opacity="0.85">
                <line x1="30" y1="68" x2="48" y2="16"/>
                <line x1="66" y1="68" x2="48" y2="16"/>
                <line x1="36" y1="42" x2="60" y2="42"/>
                <line x1="48" y1="16" x2="100" y2="10"/>
                <line x1="75" y1="13" x2="75" y2="35"/>
                <line x1="48" y1="16" x2="18" y2="28"/>
              </g>

              <g opacity="0.6">
                <rect x="90" y="30" width="60" height="38" rx="2" fill="#cbd5e1"/>
                <polygon points="90,30 120,20 150,30" fill="#94a3b8"/>
                <rect x="98" y="44" width="12" height="24" fill="#64748b"/>
                <rect x="116" y="44" width="12" height="24" fill="#64748b"/>
                <rect x="134" y="44" width="12" height="24" fill="#64748b"/>
              </g>

              <g opacity="0.9">
                <rect x="12" y="52" width="26" height="15" rx="1.5" fill="#f97316"/>
                <line x1="18" y1="52" x2="18" y2="67" stroke="#ea580c" stroke-width="0.8"/>
                <line x1="26" y1="52" x2="26" y2="67" stroke="#ea580c" stroke-width="0.8"/>
                <line x1="32" y1="52" x2="32" y2="67" stroke="#ea580c" stroke-width="0.8"/>

                <rect x="15" y="37" width="24" height="15" rx="1.5" fill="#0284c7"/>
                <line x1="22" y1="37" x2="22" y2="52" stroke="#0369a1" stroke-width="0.8"/>
                <line x1="30" y1="37" x2="30" y2="52" stroke="#0369a1" stroke-width="0.8"/>

                <rect x="42" y="52" width="26" height="15" rx="1.5" fill="#3b82f6"/>
                <rect x="44" y="37" width="22" height="15" rx="1.5" fill="#eab308"/>
              </g>

              <g transform="translate(162, 14)">
                <rect x="0" y="6" width="92" height="46" rx="3" fill="#ffffff" stroke="#94a3b8" stroke-width="1.2"/>
                <line x1="18" y1="6" x2="18" y2="52" stroke="#f1f5f9" stroke-width="1"/>
                <line x1="36" y1="6" x2="36" y2="52" stroke="#f1f5f9" stroke-width="1"/>
                <line x1="54" y1="6" x2="54" y2="52" stroke="#f1f5f9" stroke-width="1"/>
                <line x1="72" y1="6" x2="72" y2="52" stroke="#f1f5f9" stroke-width="1"/>

                <g transform="translate(10, 16)">
                  <circle cx="10" cy="12" r="7" fill="#f59e0b"/>
                  <circle cx="10" cy="12" r="4.5" fill="#0b1727"/>
                  <text x="21" y="11" font-family="Arial, sans-serif" font-size="7.5" font-weight="bold" fill="#0b1727">Prosper</text>
                  <text x="21" y="18" font-family="Arial, sans-serif" font-size="6.5" font-weight="bold" fill="#0284c7">TrackPro™</text>
                </g>

                <path d="M92 20 L108 20 L120 34 L120 52 L92 52 Z" fill="#ffffff" stroke="#64748b" stroke-width="1.2"/>
                <path d="M100 23 L110 23 L117 33 L100 33 Z" fill="#38bdf8" opacity="0.65"/>
                <rect x="114" y="38" width="6" height="11" fill="#334155" rx="1"/>
                <line x1="114" y1="41" x2="120" y2="41" stroke="#94a3b8" stroke-width="0.8"/>
                <line x1="114" y1="44" x2="120" y2="44" stroke="#94a3b8" stroke-width="0.8"/>
                <line x1="114" y1="47" x2="120" y2="47" stroke="#94a3b8" stroke-width="0.8"/>
                <polygon points="119,40 121,41 121,43 119,43" fill="#f59e0b"/>

                <circle cx="18" cy="54" r="7" fill="#0f172a"/>
                <circle cx="18" cy="54" r="3.5" fill="#94a3b8"/>
                <circle cx="34" cy="54" r="7" fill="#0f172a"/>
                <circle cx="34" cy="54" r="3.5" fill="#94a3b8"/>

                <circle cx="80" cy="54" r="7" fill="#0f172a"/>
                <circle cx="80" cy="54" r="3.5" fill="#94a3b8"/>
                <circle cx="108" cy="54" r="7" fill="#0f172a"/>
                <circle cx="108" cy="54" r="3.5" fill="#94a3b8"/>
              </g>
            </svg>
          </div>

          <button (click)="loadAllData()" class="btn-refresh" [disabled]="loading()">
            <svg width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <path d="M23 4v6h-6"></path>
              <path d="M1 20v-6h6"></path>
              <path d="M3.51 9a9 9 0 0 1 14.85-3.36L23 10M1 14l4.64 4.36A9 9 0 0 0 20.49 15"></path>
            </svg>
            <span>{{ loading() ? 'Updating...' : 'Refresh Data' }}</span>
          </button>
        </div>
      </div>

      <!-- 2. KPI Metrics Cards -->
      <div class="kpi-grid">
        <!-- 1. Total Fleet -->
        <div class="kpi-card wave-blue">
          <div class="kpi-content">
            <div class="kpi-top">
              <div class="kpi-badge badge-blue">
                <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <rect x="1" y="3" width="15" height="13"></rect>
                  <polygon points="16 8 20 8 23 11 23 16 16 8"></polygon>
                  <circle cx="5.5" cy="18.5" r="2.5"></circle>
                  <circle cx="18.5" cy="18.5" r="2.5"></circle>
                </svg>
              </div>
              <span class="kpi-title">TOTAL FLEET</span>
            </div>
            <div class="kpi-number">{{ stats()?.totalVehicles ?? 0 }}</div>
            <div class="kpi-trend trend-green">&harr; Real-time status</div>
            <div class="kpi-pills">
              <span class="tag-pill tag-green">&bull; {{ stats()?.activeVehicles ?? 0 }} Active</span>
              <span class="tag-pill tag-orange">&bull; {{ stats()?.vehiclesInMaintenance ?? 0 }} Maintenance</span>
            </div>
          </div>
          <div class="card-side-art">
            <svg viewBox="0 0 100 85" fill="none" class="side-svg">
              <ellipse cx="60" cy="55" rx="45" ry="30" fill="#bae6fd" opacity="0.35"/>
              <g transform="translate(18, 12)">
                <path d="M12 28 L42 20 L58 32 L58 56 L12 56 Z" fill="#ffffff" stroke="#94a3b8" stroke-width="1.2"/>
                <path d="M18 31 L38 25 L50 34 L18 35 Z" fill="#38bdf8" opacity="0.55"/>
                <path d="M48 37 L57 36 L57 52 L48 53 Z" fill="#334155"/>
                <circle cx="22" cy="56" r="7" fill="#0f172a"/>
                <circle cx="22" cy="56" r="3.5" fill="#94a3b8"/>
                <circle cx="48" cy="56" r="7" fill="#0f172a"/>
                <circle cx="48" cy="56" r="3.5" fill="#94a3b8"/>
              </g>
            </svg>
          </div>
        </div>

        <!-- 2. Shipments & Trips -->
        <div class="kpi-card wave-purple">
          <div class="kpi-content">
            <div class="kpi-top">
              <div class="kpi-badge badge-purple">
                <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <path d="M21 16V8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16z"></path>
                  <polyline points="3.27 6.96 12 12.01 20.73 6.96"></polyline>
                </svg>
              </div>
              <span class="kpi-title">SHIPMENTS & TRIPS</span>
            </div>
            <div class="kpi-number">{{ stats()?.totalShipments ?? 0 }}</div>
            <div class="kpi-trend trend-gray">&mdash; Active operations</div>
            <div class="kpi-pills">
              <span class="tag-pill tag-blue">&bull; {{ stats()?.activeShipments ?? 0 }} In Transit</span>
              <span class="tag-pill tag-green">&bull; {{ stats()?.deliveredShipments ?? 0 }} Delivered</span>
            </div>
          </div>
          <div class="card-side-art">
            <svg viewBox="0 0 100 85" fill="none" class="side-svg">
              <ellipse cx="60" cy="55" rx="45" ry="30" fill="#ddd6fe" opacity="0.35"/>
            </svg>
          </div>
        </div>

        <!-- 3. Driver Workforce -->
        <div class="kpi-card wave-green">
          <div class="kpi-content">
            <div class="kpi-top">
              <div class="kpi-badge badge-green">
                <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <path d="M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2"></path>
                  <circle cx="12" cy="7" r="4"></circle>
                </svg>
              </div>
              <span class="kpi-title">DRIVER WORKFORCE</span>
            </div>
            <div class="kpi-number">{{ stats()?.totalDrivers ?? 0 }}</div>
            <div class="kpi-trend trend-gray">&mdash; Registered workforce</div>
            <div class="kpi-pills">
              <span class="tag-pill tag-green">&bull; {{ stats()?.availableDrivers ?? 0 }} Available</span>
              <span class="tag-pill tag-blue">&bull; {{ stats()?.onTripDrivers ?? 0 }} On Trip</span>
            </div>
          </div>
          <div class="card-side-art">
            <svg viewBox="0 0 100 85" fill="none" class="side-svg">
              <ellipse cx="60" cy="55" rx="45" ry="30" fill="#bbf7d0" opacity="0.4"/>
            </svg>
          </div>
        </div>

        <!-- 4. Authorized Sites -->
        <div class="kpi-card wave-magenta">
          <div class="kpi-content">
            <div class="kpi-top">
              <div class="kpi-badge badge-magenta">
                <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <path d="M21 10c0 7-9 13-9 13s-9-6-9-13a9 9 0 0 1 18 0z"></path>
                  <circle cx="12" cy="10" r="3"></circle>
                </svg>
              </div>
              <span class="kpi-title">AUTHORIZED SITES</span>
            </div>
            <div class="kpi-number">{{ stats()?.totalSites ?? 0 }}</div>
            <div class="kpi-trend trend-purple">&bull; Global Scope</div>
            <div class="kpi-pills">
              <span class="tag-pill tag-indigo">&bull; Operational Hubs</span>
            </div>
          </div>
          <div class="card-side-art">
            <svg viewBox="0 0 100 85" fill="none" class="side-svg">
              <ellipse cx="60" cy="55" rx="45" ry="30" fill="#fbcfe8" opacity="0.35"/>
            </svg>
          </div>
        </div>
      </div>

      <!-- 3. Quick Actions Toolbar -->
      <div class="quick-actions-bar">
        <div class="qa-title">
          <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
            <polygon points="13 2 3 14 12 14 11 22 21 10 12 10 13 2"></polygon>
          </svg>
          <span>Quick Actions:</span>
        </div>

        <div class="qa-buttons">
          <a *hasPermission="'Vehicles.Create'" routerLink="/vehicles" class="btn-qa btn-qa-primary">
            <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <line x1="12" y1="5" x2="12" y2="19"></line>
              <line x1="5" y1="12" x2="19" y2="12"></line>
            </svg>
            <span>Add Vehicle</span>
          </a>

          <a *hasPermission="'Shipments.Create'" routerLink="/trips" class="btn-qa btn-qa-outline">
            <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <line x1="22" y1="2" x2="11" y2="13"></line>
              <polygon points="22 2 15 22 11 13 2 9 22 2"></polygon>
            </svg>
            <span>Dispatch Shipment</span>
          </a>

          <a *hasPermission="'Drivers.Create'" routerLink="/drivers" class="btn-qa btn-qa-outline">
            <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <path d="M16 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2"></path>
              <circle cx="8.5" cy="7" r="4"></circle>
              <line x1="20" y1="8" x2="20" y2="14"></line>
              <line x1="23" y1="11" x2="17" y2="11"></line>
            </svg>
            <span>Add Driver</span>
          </a>

          <button class="btn-qa btn-qa-outline" (click)="exportSiteData()">
            <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"></path>
              <polyline points="7 10 12 15 17 10"></polyline>
              <line x1="12" y1="15" x2="12" y2="3"></line>
            </svg>
            <span>Export Site Data</span>
          </button>
        </div>
      </div>

      <!-- 4. Tables Grid (Recent Shipments & Fleet Status) -->
      <div class="tables-grid">
        <!-- Card Left: Recent Shipments -->
        <div class="panel-card">
          <div class="panel-header">
            <div class="panel-title">
              <span class="panel-emoji">&#128230;</span>
              Recent Shipments (Site Scoped)
            </div>
            <a *hasPermission="'Shipments.View'" routerLink="/shipments" class="btn-panel-action">
              View All &rsaquo;
            </a>
          </div>

          <div class="table-container">
            <table class="panel-table" *ngIf="stats()?.recentShipments?.length">
              <thead>
                <tr>
                  <th>TRACKING #</th>
                  <th>ORIGIN / DEST</th>
                  <th>STATUS</th>
                  <th>VEHICLE</th>
                  <th>DRIVER</th>
                </tr>
              </thead>
              <tbody>
                <tr *ngFor="let s of stats()?.recentShipments">
                  <td><strong>{{ s.trackingNumber }}</strong></td>
                  <td>{{ s.origin }} &rarr; {{ s.destination }}</td>
                  <td>
                    <span class="status-pill" [ngClass]="getShipmentStatusClass(s.status)">
                      {{ s.status }}
                    </span>
                  </td>
                  <td>{{ s.vehiclePlate || '—' }}</td>
                  <td>{{ s.driverName || '—' }}</td>
                </tr>
              </tbody>
            </table>

            <div class="empty-state-box" *ngIf="!stats()?.recentShipments?.length">
              <div class="empty-illustration">
                <svg viewBox="0 0 140 100" fill="none" class="empty-svg">
                  <rect x="25" y="10" width="80" height="85" rx="6" fill="#ffffff" stroke="#93c5fd" stroke-width="2"/>
                  <rect x="45" y="5" width="40" height="12" rx="3" fill="#3b82f6"/>
                  <line x1="40" y1="30" x2="85" y2="30" stroke="#bfdbfe" stroke-width="2.5" stroke-linecap="round"/>
                  <line x1="40" y1="42" x2="70" y2="42" stroke="#bfdbfe" stroke-width="2.5" stroke-linecap="round"/>
                  <line x1="40" y1="54" x2="80" y2="54" stroke="#bfdbfe" stroke-width="2.5" stroke-linecap="round"/>
                </svg>
              </div>

              <div class="empty-title">No shipments found for current site context.</div>
              <div class="empty-subtitle">
                There are no shipments or trips recorded for {{ getSiteContextName() }} in the database.
              </div>

              <a routerLink="/trips" class="btn-dispatch-shipment">
                <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <rect x="1" y="3" width="15" height="13"></rect>
                  <polygon points="16 8 20 8 23 11 23 16 16 8"></polygon>
                  <circle cx="5.5" cy="18.5" r="2.5"></circle>
                  <circle cx="18.5" cy="18.5" r="2.5"></circle>
                </svg>
                Dispatch a Shipment
              </a>
            </div>
          </div>
        </div>

        <!-- Card Right: Fleet Status -->
        <div class="panel-card">
          <div class="panel-header">
            <div class="panel-title">
              <span class="panel-emoji">&#128666;</span>
              Fleet Status
            </div>
            <a *hasPermission="'Vehicles.View'" routerLink="/vehicles" class="btn-panel-action">
              View Fleet &rsaquo;
            </a>
          </div>
          <div class="table-container">
            <table class="panel-table">
              <thead>
                <tr>
                  <th>PLATE #</th>
                  <th>VEHICLE</th>
                  <th>SITE</th>
                  <th>STATUS</th>
                  <th>MILEAGE</th>
                </tr>
              </thead>
              <tbody>
                <tr *ngFor="let v of stats()?.fleetOverview">
                  <td><strong>{{ v.plateNumber }}</strong></td>
                  <td>{{ v.make }} {{ v.model }} ({{ v.year }})</td>
                  <td><span class="site-badge-pill">{{ v.siteName }}</span></td>
                  <td>
                    <span class="status-pill status-delivered">
                      🟢 {{ v.status }}
                    </span>
                  </td>
                  <td><strong>{{ v.mileage | number }} km</strong></td>
                </tr>
                <tr *ngIf="!stats()?.fleetOverview?.length">
                  <td colspan="5" class="empty-state-cell">
                    No vehicles registered under this site context.
                  </td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>
      </div>
    </div>

    <!-- MODAL: Create Trip Modal (Matches UI Mockup Exact Layout) -->
    <div class="modal-backdrop" *ngIf="showCreateTripModal">
      <div class="modal-window modal-window-custom">
        <div class="modal-header">
          <div class="modal-header-left">
            <div class="modal-header-icon">
              <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                <path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"></path>
                <polyline points="14 2 14 8 20 8"></polyline>
                <line x1="16" y1="13" x2="8" y2="13"></line>
                <line x1="16" y1="17" x2="8" y2="17"></line>
                <polyline points="10 9 9 9 8 9"></polyline>
              </svg>
            </div>
            <div>
              <h3>Dispatch / Create Fleet Trip</h3>
              <div class="modal-header-sub">Configure route, vehicle telematics & driver assignment</div>
            </div>
          </div>
          <button (click)="showCreateTripModal = false" class="modal-close-btn">&times;</button>
        </div>

        <form (ngSubmit)="submitCreateTrip()">
          <div class="modal-body custom-trip-body">

            <!-- Section 1: Trip Overview -->
            <div class="tf-section">
              <div class="tf-section-header">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                  <path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"></path>
                  <polyline points="14 2 14 8 20 8"></polyline>
                  <line x1="12" y1="18" x2="12" y2="12"></line>
                  <line x1="9" y1="15" x2="15" y2="15"></line>
                </svg>
                <span>Trip Overview</span>
              </div>

              <!-- Row: Trip Type Toggle Cards -->
              <div class="tf-row tf-row-top">
                <label class="tf-label">Trip Type <span class="tf-required">*</span></label>
                <div class="tf-type-grid">
                  <!-- Card 1: CFS -> Port -->
                  <div class="tf-type-card"
                       [class.tf-type-card-active]="tripFormData.tripType === 'CFS_PORT'"
                       (click)="selectTripType('CFS_PORT')">
                    <div class="tf-type-icon-box">
                      <!-- Warehouse / Depot SVG -->
                      <svg width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                        <path d="M3 21h18"></path>
                        <path d="M5 21V7l7-4 7 4v14"></path>
                        <path d="M9 10h6"></path>
                        <path d="M9 14h6"></path>
                        <path d="M9 18h6"></path>
                      </svg>
                    </div>
                    <div class="tf-type-info">
                      <div class="tf-type-title">Packhouse / Cold Storage → Port</div>
                      <div class="tf-type-desc">(Export / Outbound)</div>
                    </div>
                    <div class="tf-type-check" *ngIf="tripFormData.tripType === 'CFS_PORT'">
                      <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="#ffffff" stroke-width="3">
                        <polyline points="20 6 9 17 4 12"></polyline>
                      </svg>
                    </div>
                  </div>

                  <!-- Card 2: Port -> CFS -->
                  <div class="tf-type-card"
                       [class.tf-type-card-active]="tripFormData.tripType === 'PORT_CFS'"
                       (click)="selectTripType('PORT_CFS')">
                    <div class="tf-type-icon-box">
                      <!-- Ship / Port SVG -->
                      <svg width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                        <path d="M2 20a6 6 0 0 0 12 0 6 6 0 0 0 8 0"></path>
                        <path d="M4 17l2-9h12l2 9"></path>
                        <path d="M12 4v4"></path>
                        <path d="M9 8h6"></path>
                      </svg>
                    </div>
                    <div class="tf-type-info">
                      <div class="tf-type-title">Farm / Packhouse → Cold Storage / Yard</div>
                      <div class="tf-type-desc">(Domestic / Inbound)</div>
                    </div>
                    <div class="tf-type-check" *ngIf="tripFormData.tripType === 'PORT_CFS'">
                      <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="#ffffff" stroke-width="3">
                        <polyline points="20 6 9 17 4 12"></polyline>
                      </svg>
                    </div>
                  </div>
                </div>
              </div>

              <!-- Row: Trip Number & Trip Date -->
              <div class="tf-grid-2col">
                <div class="tf-field">
                  <label class="tf-label">Trip Number <span class="tf-required">*</span></label>
                  <div class="tf-input-with-action">
                    <input type="text"
                           [(ngModel)]="tripFormData.tripNumber"
                           name="tripNumber"
                           required
                           class="tf-input" />
                    <button type="button" (click)="generateTripNumber()" class="tf-input-btn" title="Generate New Number">
                      <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="#64748b" stroke-width="2">
                        <path d="M21.5 2v6h-6"></path>
                        <path d="M21.34 15.57a10 10 0 1 1-.57-8.38l5.67-5.67"></path>
                      </svg>
                    </button>
                  </div>
                </div>

                <div class="tf-field">
                  <label class="tf-label">Trip Date <span class="tf-required">*</span></label>
                  <div class="tf-datetime-group">
                    <div class="tf-input-icon-box">
                      <svg class="tf-field-icon" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="#64748b" stroke-width="2">
                        <rect x="3" y="4" width="18" height="18" rx="2" ry="2"></rect>
                        <line x1="16" y1="2" x2="16" y2="6"></line>
                        <line x1="8" y1="2" x2="8" y2="6"></line>
                        <line x1="3" y1="10" x2="21" y2="10"></line>
                      </svg>
                      <input type="date"
                             [(ngModel)]="tripFormData.tripDate"
                             name="tripDate"
                             required
                             class="tf-input tf-input-with-icon" />
                    </div>
                    <div class="tf-input-icon-box">
                      <svg class="tf-field-icon" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="#64748b" stroke-width="2">
                        <circle cx="12" cy="12" r="10"></circle>
                        <polyline points="12 6 12 12 16 14"></polyline>
                      </svg>
                      <input type="time"
                             [(ngModel)]="tripFormData.tripTime"
                             name="tripTime"
                             required
                             class="tf-input tf-input-with-icon" />
                    </div>
                  </div>
                </div>
              </div>
            </div>

            <!-- Section 2: Route Details -->
            <div class="tf-section">
              <div class="tf-section-header">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                  <circle cx="6" cy="19" r="3"></circle>
                  <path d="M9 19h8.5a4.5 4.5 0 0 0 0-9H7a3 3 0 0 1 0-6h11"></path>
                  <circle cx="18" cy="5" r="3"></circle>
                </svg>
                <span>Route Details</span>
              </div>

              <div class="tf-route-row">
                <!-- From -->
                <div class="tf-field tf-field-route relative">
                  <div class="flex items-center justify-between mb-1">
                    <label class="tf-label mb-0">From <span class="tf-required">*</span></label>
                    <div class="flex items-center gap-1.5">
                      <button type="button" 
                              (click)="openMapPicker('origin')"
                              class="text-[11px] font-semibold text-blue-600 bg-blue-50 hover:bg-blue-100 border border-blue-200 px-2 py-0.5 rounded flex items-center gap-1 transition-colors cursor-pointer shadow-sm">
                        <span>📍 Pick on Map</span>
                      </button>
                      <span *ngIf="tripFormData.originLatitude" class="text-[10px] font-semibold text-emerald-700 bg-emerald-50 px-1.5 py-0.5 rounded border border-emerald-300">
                        ✓ GPS ({{ tripFormData.originLatitude | number:'1.4-4' }}, {{ tripFormData.originLongitude | number:'1.4-4' }})
                      </span>
                    </div>
                  </div>
                  <div class="tf-select-wrap relative">
                    <svg class="tf-select-icon" width="18" height="18" viewBox="0 0 24 24" fill="#2563eb" stroke="#2563eb" stroke-width="1.5">
                      <path d="M12 2C8.13 2 5 5.13 5 9c0 5.25 7 13 7 13s7-7.75 7-13c0-3.87-3.13-7-7-7z"></path>
                      <circle cx="12" cy="9" r="2.5" fill="#ffffff"></circle>
                    </svg>
                    <input 
                      type="text"
                      [ngModel]="tripFormData.origin" 
                      (input)="onOriginInput($any($event.target).value)" 
                      (focus)="onOriginFocus()"
                      (blur)="clearSuggestions()"
                      name="origin" 
                      required 
                      autocomplete="off"
                      placeholder="Search location or paste coordinates (e.g. 18.5975, 73.8030)..." 
                      class="tf-select cursor-text pr-8" />
                    <div *ngIf="isSearchingOrigin" class="absolute right-3 top-2.5">
                      <div class="animate-spin w-4 h-4 border-2 border-blue-600 border-t-transparent rounded-full"></div>
                    </div>
                  </div>

                  <!-- Autocomplete Dropdown Menu -->
                  <div *ngIf="originSuggestions.length > 0" 
                       class="absolute z-50 left-0 right-0 top-full mt-1 bg-white border border-slate-200 rounded-lg shadow-xl overflow-hidden max-h-80 overflow-y-auto">
                    <div class="px-2.5 py-1.5 bg-slate-50 border-b border-slate-100 text-[10px] font-bold text-slate-500 uppercase tracking-wider flex items-center justify-between">
                      <span>Suggested Pickup Points</span>
                      <span class="text-blue-600 font-medium">Click to select GPS</span>
                    </div>
                    <div *ngFor="let p of originSuggestions" 
                         (mousedown)="selectOriginPlace(p)"
                         class="p-2.5 hover:bg-blue-50/70 border-b border-slate-100 last:border-b-0 cursor-pointer transition-colors flex items-start gap-2.5">
                      <div class="w-6 h-6 rounded-full bg-blue-100 flex items-center justify-center shrink-0 mt-0.5 text-blue-600 text-xs">
                        📍
                      </div>
                      <div class="flex-1 min-w-0 text-left">
                        <div class="text-xs font-semibold text-slate-800">{{ p.name }}</div>
                        <div class="text-[11px] text-slate-500 leading-snug break-words">{{ p.description }}</div>
                      </div>
                      <span class="text-[10px] text-slate-400 font-mono shrink-0 self-center">
                        {{ p.latitude | number:'1.2-2' }}, {{ p.longitude | number:'1.2-2' }}
                      </span>
                    </div>
                  </div>
                </div>

                <!-- Swap Button -->
                <button type="button" (click)="swapRoute()" class="tf-swap-btn" title="Swap Origin & Destination">
                  <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2.5">
                    <line x1="5" y1="12" x2="19" y2="12"></line>
                    <polyline points="12 5 19 12 12 19"></polyline>
                  </svg>
                </button>

                <!-- To -->
                <div class="tf-field tf-field-route relative">
                  <div class="flex items-center justify-between mb-1">
                    <label class="tf-label mb-0">To <span class="tf-required">*</span></label>
                    <div class="flex items-center gap-1.5">
                      <button type="button" 
                              (click)="openMapPicker('destination')"
                              class="text-[11px] font-semibold text-blue-600 bg-blue-50 hover:bg-blue-100 border border-blue-200 px-2 py-0.5 rounded flex items-center gap-1 transition-colors cursor-pointer shadow-sm">
                        <span>📍 Pick on Map</span>
                      </button>
                      <span *ngIf="tripFormData.destinationLatitude" class="text-[10px] font-semibold text-emerald-700 bg-emerald-50 px-1.5 py-0.5 rounded border border-emerald-300">
                        ✓ GPS ({{ tripFormData.destinationLatitude | number:'1.4-4' }}, {{ tripFormData.destinationLongitude | number:'1.4-4' }})
                      </span>
                    </div>
                  </div>
                  <div class="tf-select-wrap relative">
                    <svg class="tf-select-icon" width="18" height="18" viewBox="0 0 24 24" fill="#2563eb" stroke="#2563eb" stroke-width="1.5">
                      <path d="M2 20a6 6 0 0 0 12 0 6 6 0 0 0 8 0"></path>
                      <path d="M4 17l2-9h12l2 9"></path>
                      <path d="M12 4v4"></path>
                    </svg>
                    <input 
                      type="text"
                      [ngModel]="tripFormData.destination" 
                      (input)="onDestinationInput($any($event.target).value)" 
                      (focus)="onDestinationFocus()"
                      (blur)="clearSuggestions()"
                      name="destination" 
                      required 
                      autocomplete="off"
                      placeholder="Search destination or paste coordinates (e.g. 18.5975, 73.8030)..." 
                      class="tf-select cursor-text pr-8" />
                    <div *ngIf="isSearchingDestination" class="absolute right-3 top-2.5">
                      <div class="animate-spin w-4 h-4 border-2 border-blue-600 border-t-transparent rounded-full"></div>
                    </div>
                  </div>

                  <!-- Autocomplete Dropdown Menu -->
                  <div *ngIf="destinationSuggestions.length > 0" 
                       class="absolute z-50 left-0 right-0 top-full mt-1 bg-white border border-slate-200 rounded-lg shadow-xl overflow-hidden max-h-80 overflow-y-auto">
                    <div class="px-2.5 py-1.5 bg-slate-50 border-b border-slate-100 text-[10px] font-bold text-slate-500 uppercase tracking-wider flex items-center justify-between">
                      <span>Suggested Destination Points</span>
                      <span class="text-blue-600 font-medium">Click to select GPS</span>
                    </div>
                    <div *ngFor="let p of destinationSuggestions" 
                         (mousedown)="selectDestinationPlace(p)"
                         class="p-2.5 hover:bg-blue-50/70 border-b border-slate-100 last:border-b-0 cursor-pointer transition-colors flex items-start gap-2.5">
                      <div class="w-6 h-6 rounded-full bg-blue-100 flex items-center justify-center shrink-0 mt-0.5 text-blue-600 text-xs">
                        📍
                      </div>
                      <div class="flex-1 min-w-0 text-left">
                        <div class="text-xs font-semibold text-slate-800">{{ p.name }}</div>
                        <div class="text-[11px] text-slate-500 leading-snug break-words">{{ p.description }}</div>
                      </div>
                      <span class="text-[10px] text-slate-400 font-mono shrink-0 self-center">
                        {{ p.latitude | number:'1.2-2' }}, {{ p.longitude | number:'1.2-2' }}
                      </span>
                    </div>
                  </div>
                </div>
              </div>
            </div>

            <!-- Section 3: Assignment -->
            <div class="tf-section">
              <div class="tf-section-header">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                  <path d="M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2"></path>
                  <circle cx="12" cy="7" r="4"></circle>
                </svg>
                <span>Assignment</span>
              </div>

              <div class="tf-grid-2col">
                <!-- Assign Vehicle -->
                <div class="tf-field">
                  <label class="tf-label">Assign Vehicle <span class="tf-required">*</span></label>
                  <div class="tf-select-wrap">
                    <svg class="tf-select-icon" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                      <rect x="1" y="3" width="15" height="13"></rect>
                      <polygon points="16 8 20 8 23 11 23 16 16 8"></polygon>
                      <circle cx="5.5" cy="18.5" r="2.5"></circle>
                      <circle cx="18.5" cy="18.5" r="2.5"></circle>
                    </svg>
                    <select [(ngModel)]="tripFormData.vehicleId" name="vehicleId" class="tf-select">
                      <option [ngValue]="null">-- Select Truck / Reefer (Required) --</option>
                      <option *ngFor="let v of vehicles()" [value]="v.id" [disabled]="!!getBusyVehicleTrip(v.id)">
                        {{ v.plateNumber }} ({{ v.make }} {{ v.model }})<ng-container *ngIf="getBusyVehicleTrip(v.id) as bt"> — Busy ({{ bt.tripNumber }})</ng-container>
                      </option>
                    </select>
                  </div>
                </div>

                <!-- Assign Trailer -->
                <div class="tf-field">
                  <label class="tf-label">Assign Trailer / Reefer Chassis</label>
                  <div class="tf-select-wrap">
                    <select [(ngModel)]="tripFormData.trailerId" name="trailerId" class="tf-select">
                      <option [ngValue]="null">-- Select Trailer (Optional) --</option>
                      <option *ngFor="let tr of trailers()" [value]="tr.id">
                        {{ tr.trailerNumber }} ({{ tr.trailerType }})
                      </option>
                    </select>
                  </div>
                </div>

                <!-- Assign Driver -->
                <div class="tf-field">
                  <div class="tf-label-row">
                    <label class="tf-label">Assign Driver <span class="tf-required">*</span></label>
                    <span *ngIf="getRecommendedDriverName()" class="tf-origin-badge">
                      Origin Matched 🎯
                    </span>
                  </div>
                  <div class="tf-select-wrap">
                    <svg class="tf-select-icon" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                      <path d="M20 21v-2a4 4 0 0 0-4-4H8a4 4 0 0 0-4 4v2"></path>
                      <circle cx="12" cy="7" r="4"></circle>
                    </svg>
                    <select [(ngModel)]="tripFormData.driverId" name="driverId" class="tf-select">
                      <option [ngValue]="null">-- Select Driver (Required) --</option>
                      <option *ngFor="let d of getSortedDriversForRoute()" [value]="d.id" [disabled]="!!getBusyDriverTrip(d.id)">
                        {{ getDriverDisplayLabel(d) }}<ng-container *ngIf="getBusyDriverTrip(d.id) as bt"> — Busy ({{ bt.tripNumber }})</ng-container>
                      </option>
                    </select>
                  </div>
                  <div *ngIf="getRecommendedDriverName()" class="tf-recommended-pill">
                    <span class="pill-dot">⚡</span> Auto-recommended at Origin: <strong>{{ getRecommendedDriverName() }}</strong>
                  </div>
                </div>
              </div>
            </div>

            <!-- Section 4: Container & Cargo Details -->
            <div class="tf-section">
              <div class="tf-section-header">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                  <path d="M21 16V8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16z"></path>
                  <polyline points="3.27 6.96 12 12.01 20.73 6.96"></polyline>
                  <line x1="12" y1="22.08" x2="12" y2="12"></line>
                </svg>
                <span>Container & Cargo Details</span>
              </div>

              <div class="tf-grid-2col">
                <!-- Container Number -->
                <div class="tf-field">
                  <label class="tf-label">Container Number <span class="tf-required">*</span></label>
                  <input type="text"
                         [(ngModel)]="tripFormData.containerNumber"
                         name="containerNumber"
                         placeholder="e.g. MSCU 729182-4"
                         class="tf-input" />
                </div>

                <!-- Container Size -->
                <div class="tf-field">
                  <label class="tf-label">Container Size <span class="tf-required">*</span></label>
                  <div class="tf-select-wrap">
                    <select [(ngModel)]="tripFormData.containerSize" (change)="updateCalculatedRate()" name="containerSize" class="tf-select">
                      <option value="40ft Reefer">40ft Reefer</option>
                      <option value="20ft Reefer">20ft Reefer</option>
                      <option value="20 ft">20 ft Standard</option>
                      <option value="40 ft">40 ft Standard</option>
                      <option value="40 ft HC">40 ft High Cube</option>
                    </select>
                  </div>
                </div>
              </div>

              <div class="tf-grid-2col">
                <!-- Commodity / Fruit Type -->
                <div class="tf-field">
                  <label class="tf-label">Commodity / Fruit Type</label>
                  <input type="text"
                         [(ngModel)]="tripFormData.commodityType"
                         name="commodityType"
                         placeholder="e.g. Fresh Grapes, Pomegranates, Bananas"
                         class="tf-input" />
                </div>

                <!-- Target Reefer Temp -->
                <div class="tf-field">
                  <label class="tf-label">Target Reefer Temp (°C)</label>
                  <input type="number"
                         step="0.5"
                         [(ngModel)]="tripFormData.targetTempC"
                         name="targetTempC"
                         placeholder="e.g. 2.0"
                         class="tf-input" />
                </div>
              </div>

              <div class="tf-grid-2col">
                <!-- Seal Number -->
                <div class="tf-field">
                  <label class="tf-label">Customs / Port Seal No.</label>
                  <input type="text"
                         [(ngModel)]="tripFormData.sealNumber"
                         name="sealNumber"
                         placeholder="e.g. SL-982144"
                         class="tf-input" />
                </div>

                <!-- Agreed / Configured Base Rate -->
                <div class="tf-field">
                  <div class="tf-label-row">
                    <label class="tf-label">Configured Base Rate (₹)</label>
                    <span *ngIf="tripFormData.isRateFetched" class="tf-origin-badge" style="background:#ecfdf5; color:#15803d; border-color:#bbf7d0;">
                      ✓ Auto-Matched
                    </span>
                  </div>
                  <div class="tf-input-with-action">
                    <input type="number"
                           [(ngModel)]="tripFormData.basePrice"
                           name="basePrice"
                           placeholder="0.00"
                           class="tf-input" />
                    <button type="button" (click)="updateCalculatedRate()" class="tf-input-btn" title="Refresh Configured Tariff">
                      <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                        <path d="M21.5 2v6h-6"></path>
                        <path d="M21.34 15.57a10 10 0 1 1-.57-8.38l5.67-5.67"></path>
                      </svg>
                    </button>
                  </div>
                  <div *ngIf="tripFormData.rateNote" style="font-size: 11px; color: #64748b; margin-top: 3px;">
                    ℹ️ {{ tripFormData.rateNote }}
                  </div>
                </div>
              </div>
            </div>

          </div>

          <div class="modal-footer">
            <button type="button" (click)="showCreateTripModal = false" class="btn-cancel">Cancel</button>
            <button type="submit" [disabled]="submittingTrip" class="tp-btn-primary">
              <svg *ngIf="!submittingTrip" width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5">
                <polyline points="20 6 9 17 4 12"></polyline>
              </svg>
              <span>{{ submittingTrip ? 'Dispatching...' : 'Create & Dispatch Trip' }}</span>
            </button>
          </div>
        </form>
      </div>
    </div>

    <!-- Interactive Pin Dropper Modal for Dashboard -->
    <div *ngIf="showMapPicker" class="modal-backdrop" style="z-index: 10050; background: rgba(15, 23, 42, 0.8); backdrop-filter: blur(4px);">
      <div class="modal-window" style="max-width: 920px; width: 95vw; height: 88vh; display: flex; flex-direction: column; padding: 0; overflow: hidden; border-radius: 14px; box-shadow: 0 25px 50px -12px rgba(0, 0, 0, 0.35);">
        <!-- Modal Header -->
        <div style="padding: 1rem 1.25rem; background: #ffffff; border-bottom: 1px solid #e2e8f0; display: flex; align-items: center; justify-content: space-between;">
          <div style="display: flex; align-items: center; gap: 0.75rem;">
            <div style="width: 36px; height: 36px; border-radius: 8px; display: flex; align-items: center; justify-content: center; font-size: 1.25rem;"
                 [style.background]="mapPickerTarget === 'origin' ? '#ecfdf5' : '#fef2f2'">
              {{ mapPickerTarget === 'origin' ? '🟢' : '🔴' }}
            </div>
            <div>
              <h3 style="margin: 0; font-size: 1.1rem; font-weight: 700; color: #0f172a;">
                Drop Pin on Map — Set {{ mapPickerTarget === 'origin' ? 'Origin (Start Point)' : 'Destination (End Point)' }}
              </h3>
              <div style="font-size: 0.75rem; color: #64748b;">
                Click anywhere on the satellite view or drag the needle pin directly onto your building / gate
              </div>
            </div>
          </div>
          <button type="button" (click)="closeMapPicker()" class="modal-close-btn" style="font-size: 1.5rem; line-height: 1;">&times;</button>
        </div>

        <!-- Controls Toolbar -->
        <div style="padding: 0.6rem 1.25rem; background: #f8fafc; border-bottom: 1px solid #e2e8f0; display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 0.5rem;">
          <!-- Quick Shortcuts -->
          <div style="display: flex; align-items: center; gap: 0.4rem; flex-wrap: wrap;">
            <span style="font-size: 0.75rem; font-weight: 600; color: #64748b;">Quick Locations:</span>
            <button type="button" (click)="jumpPickerTo(18.596688, 73.804736, 'Prosper Infotech LLC, Ganesham Commercial, Pimple Saudagar')" class="btn btn-outline btn-sm" style="font-size: 0.75rem; padding: 2px 8px; background: #ffffff; border: 1px solid #cbd5e1; border-radius: 6px;">
              🏢 Prosper Infotech LLC (Ganesham)
            </button>
            <button type="button" (click)="jumpPickerTo(18.9496, 72.9525, 'JNPT Port Terminal 4, Navi Mumbai')" class="btn btn-outline btn-sm" style="font-size: 0.75rem; padding: 2px 8px; background: #ffffff; border: 1px solid #cbd5e1; border-radius: 6px;">
              🚢 JNPT Port
            </button>
            <button type="button" (click)="jumpPickerTo(18.9502, 72.9514, 'Sarveshwar Main Depot (CFS)')" class="btn btn-outline btn-sm" style="font-size: 0.75rem; padding: 2px 8px; background: #ffffff; border: 1px solid #cbd5e1; border-radius: 6px;">
              📦 Sarveshwar CFS
            </button>
            <button type="button" (click)="jumpPickerTo(18.5204, 73.8567, 'Pune City Center')" class="btn btn-outline btn-sm" style="font-size: 0.75rem; padding: 2px 8px; background: #ffffff; border: 1px solid #cbd5e1; border-radius: 6px;">
              🏙️ Pune Central
            </button>
          </div>

          <!-- Coordinate / Address Search -->
          <div style="position: relative; display: flex; align-items: center; gap: 0.5rem; flex: 1; max-width: 380px; min-width: 240px;">
            <input type="text"
                   [(ngModel)]="pickerSearchQuery"
                   (ngModelChange)="onPickerSearchInput($event)"
                   (keydown.enter)="searchAndFlyPicker()"
                   placeholder="Search address or paste lat, lng..."
                   class="form-control"
                   style="font-size: 0.8rem; padding: 4px 8px; border: 1px solid #cbd5e1; border-radius: 6px; width: 100%;" />
            <button type="button" (click)="searchAndFlyPicker()" class="tp-btn-primary btn-sm" style="font-size: 0.75rem; padding: 4px 10px;">
              Fly
            </button>
            <div *ngIf="pickerSuggestions.length > 0"
                 style="position: absolute; top: 100%; left: 0; right: 0; margin-top: 4px; background: #ffffff; border: 1px solid #cbd5e1; border-radius: 8px; box-shadow: 0 12px 24px rgba(0,0,0,0.18); max-height: 260px; overflow-y: auto; z-index: 2000;">
              <div *ngFor="let p of pickerSuggestions"
                   (mousedown)="selectPickerPlace(p)"
                   style="padding: 8px 10px; border-bottom: 1px solid #f1f5f9; cursor: pointer; font-size: 12px;">
                <div style="font-weight: 600; color: #0f172a;">📍 {{ p.name }}</div>
                <div style="font-size: 11px; color: #64748b; line-height: 1.3;">{{ p.description }}</div>
              </div>
            </div>
          </div>
        </div>

        <!-- Map View Area -->
        <div style="flex: 1; position: relative; width: 100%; min-height: 460px;">
          <div id="dashboard-location-picker-map" style="width: 100%; height: 100%; min-height: 460px;"></div>

          <!-- Floating Coordinates Badge -->
          <div style="position: absolute; bottom: 16px; left: 16px; background: rgba(15, 23, 42, 0.9); backdrop-filter: blur(8px); color: #ffffff; padding: 8px 14px; border-radius: 8px; font-size: 0.8rem; z-index: 1000; box-shadow: 0 4px 12px rgba(0,0,0,0.3); border: 1px solid rgba(255,255,255,0.15); display: flex; align-items: center; gap: 8px;">
            <span style="display: inline-block; width: 8px; height: 8px; border-radius: 50%; background: #4ade80;"></span>
            <span><strong>Lat:</strong> {{ pickerLat | number:'1.6-6' }}</span>
            <span style="opacity: 0.4;">|</span>
            <span><strong>Lng:</strong> {{ pickerLng | number:'1.6-6' }}</span>
            <span *ngIf="pickerAddress" style="opacity: 0.4;">|</span>
            <span *ngIf="pickerAddress" style="color: #67e8f9; max-width: 280px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap;">
              {{ pickerAddress }}
            </span>
          </div>
        </div>

        <!-- Modal Footer -->
        <div style="padding: 0.85rem 1.25rem; background: #ffffff; border-top: 1px solid #e2e8f0; display: flex; align-items: center; justify-content: space-between;">
          <div style="font-size: 0.8rem; color: #64748b;">
            💡 <em>Click anywhere on the satellite view or drag the pin to set exact coordinates.</em>
          </div>
          <div style="display: flex; gap: 0.75rem;">
            <button type="button" (click)="closeMapPicker()" class="btn-cancel">Cancel</button>
            <button type="button" (click)="confirmMapPicker()" class="tp-btn-primary" style="font-weight: 700; display: flex; align-items: center; gap: 6px; background: #16a34a; border-color: #16a34a;">
              <span>✓ Set This Exact Location</span>
            </button>
          </div>
        </div>
      </div>
    </div>
  `,
  styles: [`
    /* ==================================================== */
    /* SUPER ADMIN EXACT PLATFORM DASHBOARD STYLING        */
    /* ==================================================== */
    .sa-dashboard-container {
      display: flex;
      flex-direction: column;
      gap: 1.15rem;
      font-family: inherit;
      padding-bottom: 2rem;
    }

    /* Minimal Scope Subheader */
    .sa-scope-header {
      display: flex;
      align-items: center;
      justify-content: space-between;
      flex-wrap: wrap;
      gap: 0.75rem;
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 12px;
      padding: 0.65rem 1.15rem;
      box-shadow: 0 1px 3px rgba(0, 0, 0, 0.02);

      .sa-scope-left {
        display: flex;
        align-items: center;
        gap: 0.75rem;
        flex-wrap: wrap;

        .sa-scope-badge {
          display: inline-flex;
          align-items: center;
          gap: 6px;
          background: #eff6ff;
          border: 1px solid #bfdbfe;
          color: #1d4ed8;
          font-size: 0.72rem;
          font-weight: 700;
          text-transform: uppercase;
          letter-spacing: 0.4px;
          padding: 0.22rem 0.6rem;
          border-radius: 9999px;

          .pulse-dot {
            width: 7px;
            height: 7px;
            border-radius: 50%;
            background: #22c55e;
            box-shadow: 0 0 8px #22c55e;
            animation: pulse-dot 1.5s infinite;
          }
        }

        .sa-scope-title {
          font-size: 0.95rem;
          font-weight: 800;
          color: #0f172a;
        }

        .sa-scope-context {
          font-size: 0.8rem;
          color: #64748b;

          strong {
            color: #0284c7;
          }
        }
      }

      .sa-scope-right {
        display: flex;
        align-items: center;
        gap: 0.65rem;
        flex-wrap: wrap;

        .sa-tenant-dropdown {
          border: 1px solid #cbd5e1;
          border-radius: 8px;
          padding: 0.38rem 0.75rem;
          font-size: 0.8rem;
          font-weight: 600;
          color: #0f172a;
          outline: none;
          background: #f8fafc;
          cursor: pointer;
          &:focus { border-color: #0284c7; }
        }

        .btn-terminal-view {
          display: inline-flex;
          align-items: center;
          gap: 5px;
          background: #f1f5f9;
          border: 1px solid #cbd5e1;
          border-radius: 8px;
          padding: 0.38rem 0.75rem;
          font-size: 0.78rem;
          font-weight: 600;
          color: #334155;
          cursor: pointer;
          transition: all 0.2s;
          &:hover { background: #e2e8f0; }
        }

        .btn-refresh-pill {
          display: inline-flex;
          align-items: center;
          gap: 6px;
          background: #0284c7;
          border: none;
          border-radius: 8px;
          padding: 0.38rem 0.85rem;
          font-size: 0.78rem;
          font-weight: 700;
          color: #ffffff;
          cursor: pointer;
          transition: all 0.2s;
          &:hover:not(:disabled) { background: #0369a1; }
          .spin { animation: spin 1s linear infinite; }
        }
      }
    }

    .sa-operational-override-bar {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 1rem;
      background: #fffbeb;
      border: 1px solid #fde68a;
      border-radius: 10px;
      padding: 0.65rem 1.15rem;
      color: #92400e;
      font-size: 0.82rem;
      margin-bottom: 0.75rem;

      .override-badge {
        font-weight: 700;
        margin-right: 0.5rem;
      }

      .btn-return-sa {
        background: #0284c7;
        color: #ffffff;
        border: none;
        border-radius: 6px;
        padding: 0.35rem 0.75rem;
        font-size: 0.78rem;
        font-weight: 700;
        cursor: pointer;
        &:hover { background: #0369a1; }
      }
    }

    /* ROW 1: 6 TOP KPI CARDS */
    .sa-kpi-row {
      display: grid;
      grid-template-columns: repeat(6, 1fr);
      gap: 0.85rem;

      @media (max-width: 1400px) {
        grid-template-columns: repeat(3, 1fr);
      }
      @media (max-width: 768px) {
        grid-template-columns: repeat(2, 1fr);
      }
      @media (max-width: 480px) {
        grid-template-columns: 1fr;
      }

      .sa-kpi-card {
        background: #ffffff;
        border: 1px solid #e2e8f0;
        border-radius: 14px;
        padding: 1rem 1.15rem;
        display: flex;
        align-items: center;
        gap: 0.95rem;
        box-shadow: 0 1px 3px rgba(0, 0, 0, 0.02);
        transition: transform 0.2s, box-shadow 0.2s, border-color 0.2s;

        &:hover {
          transform: translateY(-2px);
          box-shadow: 0 6px 16px rgba(0, 0, 0, 0.05);
          border-color: #cbd5e1;
        }

        .sa-kpi-icon-box {
          width: 46px;
          height: 46px;
          border-radius: 12px;
          display: flex;
          align-items: center;
          justify-content: center;
          flex-shrink: 0;

          &.box-blue { background: #e0f2fe; }
          &.box-purple { background: #ede9fe; }
          &.box-blue-soft { background: #dbeafe; }
          &.box-orange { background: #ffedd5; }
          &.box-green { background: #dcfce7; }
          &.box-teal { background: #ccfbf1; }
        }

        .sa-kpi-content {
          display: flex;
          flex-direction: column;
          gap: 2px;
          min-width: 0;

          .sa-kpi-label {
            font-size: 0.74rem;
            font-weight: 600;
            color: #64748b;
            white-space: nowrap;
          }

          .sa-kpi-val {
            font-size: 1.55rem;
            font-weight: 800;
            color: #0f172a;
            line-height: 1.1;
          }

          .sa-kpi-trend {
            display: flex;
            align-items: center;
            gap: 4px;

            .trend-pill.pill-green {
              color: #16a34a;
              font-size: 0.75rem;
              font-weight: 700;
            }
          }

          .sa-health-badge-wrap {
            margin-top: 2px;

            .health-pill {
              background: #dcfce7;
              color: #15803d;
              padding: 0.18rem 0.65rem;
              border-radius: 9999px;
              font-size: 0.78rem;
              font-weight: 700;
              border: 1px solid #bbf7d0;
            }
          }
        }
      }
    }

    /* ROW 2: 3 MAJOR ANALYTICS CARDS */
    .sa-middle-grid {
      display: grid;
      grid-template-columns: 1.4fr 1.05fr 1fr;
      gap: 0.85rem;

      @media (max-width: 1200px) {
        grid-template-columns: 1fr;
      }
    }

    .sa-panel-card {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 14px;
      padding: 1.15rem 1.25rem;
      display: flex;
      flex-direction: column;
      gap: 0.85rem;
      box-shadow: 0 1px 3px rgba(0, 0, 0, 0.02);

      .sa-panel-header {
        display: flex;
        align-items: center;
        justify-content: space-between;
        gap: 0.5rem;

        .sa-panel-title-box {
          display: flex;
          align-items: center;
          gap: 0.55rem;

          .sa-panel-title {
            font-size: 0.95rem;
            font-weight: 700;
            color: #0f172a;
            margin: 0;
          }
        }

        .sa-info-icon {
          color: #94a3b8;
          cursor: pointer;
        }

        .sa-toggle-group {
          display: inline-flex;
          background: #f1f5f9;
          padding: 2px;
          border-radius: 8px;

          .sa-toggle-btn {
            border: none;
            background: transparent;
            font-size: 0.74rem;
            font-weight: 600;
            color: #64748b;
            padding: 0.25rem 0.65rem;
            border-radius: 6px;
            cursor: pointer;
            transition: all 0.15s;

            &.active {
              background: #0284c7;
              color: #ffffff;
              box-shadow: 0 1px 3px rgba(2, 132, 199, 0.3);
            }
          }
        }

        .sa-dropdown-pill {
          display: inline-flex;
          align-items: center;
          gap: 4px;
          background: #f8fafc;
          border: 1px solid #e2e8f0;
          padding: 0.25rem 0.6rem;
          border-radius: 6px;
          font-size: 0.72rem;
          font-weight: 600;
          color: #64748b;
          cursor: pointer;
        }

        .sa-view-all-link {
          font-size: 0.75rem;
          font-weight: 600;
          color: #0284c7;
          text-decoration: none;
          &:hover { text-decoration: underline; }
        }
      }
    }

    /* Tenant Growth Chart */
    .sa-trend-card {
      .sa-chart-canvas-wrap {
        width: 100%;
        height: 190px;
        display: flex;
        align-items: center;
        justify-content: center;

        .sa-growth-svg {
          width: 100%;
          height: 100%;
          overflow: visible;

          .y-axis-label {
            font-size: 10px;
            fill: #94a3b8;
            text-anchor: end;
            font-family: inherit;
          }

          .x-axis-label {
            font-size: 10px;
            fill: #64748b;
            text-anchor: middle;
            font-family: inherit;
            &.font-bold {
              font-weight: 700;
              fill: #0284c7;
            }
          }

          .data-tag {
            font-size: 9px;
            font-weight: 700;
            fill: #0f172a;
            text-anchor: middle;
            font-family: inherit;
          }

          .data-tag-latest {
            font-size: 10px;
            font-weight: 800;
            fill: #ffffff;
            text-anchor: middle;
            font-family: inherit;
          }
        }
      }
    }

    /* Operational Summary Donut Card */
    .sa-donut-card {
      .sa-donut-content-row {
        display: flex;
        align-items: center;
        justify-content: space-around;
        gap: 1rem;
        flex: 1;

        .sa-donut-wrap {
          position: relative;
          width: 146px;
          height: 146px;
          display: flex;
          align-items: center;
          justify-content: center;
          flex-shrink: 0;

          .sa-donut-svg {
            width: 100%;
            height: 100%;

            .segment-pct {
              font-size: 10px;
              font-weight: 800;
              text-anchor: middle;
              dominant-baseline: central;
              font-family: inherit;
            }
          }

          .sa-donut-hole {
            position: absolute;
            display: flex;
            flex-direction: column;
            align-items: center;
            justify-content: center;
            pointer-events: none;

            .donut-big-num {
              font-size: 1.55rem;
              font-weight: 800;
              color: #0f172a;
              line-height: 1.05;
            }

            .donut-sub-lbl {
              font-size: 0.68rem;
              color: #64748b;
              font-weight: 600;
              text-transform: capitalize;
            }
          }
        }

        .sa-donut-legend {
          display: flex;
          flex-direction: column;
          gap: 0.65rem;

          .legend-item {
            display: flex;
            align-items: center;
            gap: 0.55rem;
            font-size: 0.8rem;
            color: #334155;

            .legend-bullet {
              width: 9px;
              height: 9px;
              border-radius: 50%;
              flex-shrink: 0;

              &.bullet-blue { background: #0284c7; }
              &.bullet-purple { background: #8b5cf6; }
              &.bullet-green { background: #10b981; }
              &.bullet-orange { background: #f97316; }
            }

            strong {
              color: #0f172a;
            }
          }
        }
      }
    }

    /* Top Tenants by Activity Card */
    .sa-top-tenants-card {
      .sa-activity-list {
        display: flex;
        flex-direction: column;
        gap: 0.75rem;
        justify-content: space-around;
        flex: 1;

        .activity-row {
          display: grid;
          grid-template-columns: 110px 1fr 50px;
          align-items: center;
          gap: 0.75rem;

          .activity-name {
            font-size: 0.8rem;
            font-weight: 600;
            color: #1e293b;
            white-space: nowrap;
            overflow: hidden;
            text-overflow: ellipsis;
          }

          .activity-bar-wrap {
            background: #f1f5f9;
            height: 10px;
            border-radius: 9999px;
            overflow: hidden;
            position: relative;

            .activity-bar-fill {
              background: linear-gradient(90deg, #38bdf8 0%, #0284c7 100%);
              height: 100%;
              border-radius: 9999px;
              transition: width 0.6s ease-in-out;
            }
          }

          .activity-count {
            font-size: 0.8rem;
            font-weight: 700;
            color: #0f172a;
            text-align: right;
          }
        }
      }
    }

    /* ROW 3: 4 OPERATIONAL & GOVERNANCE PANELS */
    .sa-bottom-grid {
      display: grid;
      grid-template-columns: 1.25fr 1fr 0.9fr 0.9fr;
      gap: 0.85rem;

      @media (max-width: 1300px) {
        grid-template-columns: repeat(2, 1fr);
      }
      @media (max-width: 680px) {
        grid-template-columns: 1fr;
      }
    }

    /* PANEL 1: Audit Log */
    .sa-activity-panel {
      .sa-audit-flow {
        display: flex;
        flex-direction: column;
        gap: 0.65rem;

        .audit-flow-item {
          display: flex;
          align-items: flex-start;
          gap: 0.7rem;
          padding-bottom: 0.55rem;
          border-bottom: 1px solid #f8fafc;

          &:last-child {
            border-bottom: none;
            padding-bottom: 0;
          }

          .audit-icon-box {
            width: 32px;
            height: 32px;
            border-radius: 8px;
            display: flex;
            align-items: center;
            justify-content: center;
            flex-shrink: 0;

            &.icon-user { background: #dcfce7; color: #16a34a; }
            &.icon-role { background: #ede9fe; color: #7c3aed; }
            &.icon-sync { background: #e0f2fe; color: #0284c7; }
            &.icon-tenant { background: #e0e7ff; color: #4338ca; }
          }

          .audit-flow-details {
            flex: 1;
            display: flex;
            flex-direction: column;
            gap: 1px;
            min-width: 0;

            .audit-flow-title {
              font-size: 0.8rem;
              font-weight: 700;
              color: #0f172a;
            }

            .audit-flow-desc {
              font-size: 0.72rem;
              color: #64748b;
              overflow: hidden;
              text-overflow: ellipsis;
              white-space: nowrap;
            }
          }

          .audit-flow-time {
            font-size: 0.68rem;
            color: #94a3b8;
            text-align: right;
            white-space: nowrap;
            flex-shrink: 0;
          }
        }
      }
    }

    /* PANEL 2: Pending Approvals */
    .sa-pending-panel {
      .sa-action-list {
        display: flex;
        flex-direction: column;
        gap: 0.6rem;

        .action-card-item {
          display: flex;
          align-items: center;
          gap: 0.75rem;
          padding: 0.55rem 0.75rem;
          border: 1px solid #f1f5f9;
          border-radius: 8px;
          text-decoration: none;
          transition: background 0.15s;

          &:hover {
            background: #f8fafc;
          }

          .action-icon-box {
            width: 34px;
            height: 34px;
            border-radius: 8px;
            display: flex;
            align-items: center;
            justify-content: center;
            flex-shrink: 0;

            &.box-amber { background: #fef3c7; }
            &.box-purple { background: #ede9fe; }
            &.box-indigo { background: #e0e7ff; }
          }

          .action-text-box {
            flex: 1;
            display: flex;
            flex-direction: column;
            gap: 1px;
            min-width: 0;

            .action-title {
              font-size: 0.8rem;
              font-weight: 700;
              color: #0f172a;
            }

            .action-sub {
              font-size: 0.7rem;
              color: #64748b;
            }
          }

          .action-badge-box {
            display: flex;
            align-items: center;
            gap: 0.4rem;

            .action-count {
              min-width: 22px;
              height: 22px;
              padding: 0 6px;
              border-radius: 6px;
              display: inline-flex;
              align-items: center;
              justify-content: center;
              font-size: 0.74rem;
              font-weight: 700;

              &.count-amber { background: #fef3c7; color: #b45309; }
              &.count-purple { background: #ede9fe; color: #6d28d9; }
              &.count-indigo { background: #e0e7ff; color: #4338ca; }
            }

            .action-chevron {
              color: #94a3b8;
              font-size: 1.1rem;
              line-height: 1;
            }
          }
        }
      }
    }

    /* PANEL 3 & 4: Platform Health & User Access Summary */
    .sa-health-panel, .sa-users-panel {
      .sa-metric-list {
        display: flex;
        flex-direction: column;
        gap: 0.65rem;

        .metric-list-item {
          display: flex;
          align-items: center;
          justify-content: space-between;
          padding: 0.45rem 0;
          border-bottom: 1px solid #f8fafc;

          &:last-child {
            border-bottom: none;
            padding-bottom: 0;
          }

          .metric-left {
            display: flex;
            align-items: center;
            gap: 0.65rem;
            font-size: 0.8rem;
            font-weight: 600;
            color: #334155;
          }

          .metric-pill {
            padding: 0.22rem 0.65rem;
            border-radius: 6px;
            font-size: 0.74rem;
            font-weight: 700;

            &.pill-light-green { background: #dcfce7; color: #15803d; }
            &.pill-light-blue { background: #e0f2fe; color: #0369a1; }
            &.pill-light-amber { background: #fef3c7; color: #b45309; }
            &.pill-light-purple { background: #ede9fe; color: #6d28d9; }
            &.pill-light-red { background: #fee2e2; color: #b91c1c; }
          }
        }
      }
    }

    /* TRANSPORTER PORTAL EXACT STYLING */
    .transporter-portal-page {
      display: flex;
      flex-direction: column;
      gap: 0.85rem;
      font-family: inherit;
    }

    /* CFS SITE OPERATIONS HEADER */
    .cfs-site-header {
      display: flex;
      align-items: center;
      justify-content: space-between;
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 10px;
      padding: 0.65rem 1.15rem;
      box-shadow: 0 1px 3px rgba(0,0,0,0.03);

      .cfs-header-left {
        display: flex;
        flex-direction: column;
        gap: 0.15rem;

        .cfs-header-badge {
          display: inline-flex;
          align-items: center;
          gap: 6px;
          background: #eff6ff;
          color: #1d4ed8;
          font-size: 0.68rem;
          font-weight: 700;
          text-transform: uppercase;
          letter-spacing: 0.05em;
          padding: 0.1rem 0.5rem;
          border-radius: 9999px;
          border: 1px solid #bfdbfe;
          width: fit-content;

          .cfs-live-indicator {
            width: 6px;
            height: 6px;
            border-radius: 50%;
            background: #10b981;
          }
        }

        .cfs-header-title {
          font-size: 1.05rem;
          font-weight: 700;
          color: #0f172a;
          margin: 0;
        }

        .cfs-header-sub {
          font-size: 0.75rem;
          color: #64748b;
        }
      }

      .btn-cfs-refresh {
        display: inline-flex;
        align-items: center;
        gap: 6px;
        background: #f8fafc;
        border: 1px solid #cbd5e1;
        border-radius: 6px;
        padding: 0.35rem 0.75rem;
        font-size: 0.75rem;
        font-weight: 600;
        color: #334155;
        cursor: pointer;
        transition: all 0.2s;

        &:hover {
          background: #e2e8f0;
          color: #0f172a;
        }
      }
    }

    /* 1. TOP 6 KPI CARDS */
    .tp-kpi-row {
      display: grid;
      grid-template-columns: repeat(6, 1fr);
      gap: 0.75rem;
    }

    .tp-kpi-card {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 12px;
      padding: 0.75rem 0.85rem;
      display: flex;
      align-items: center;
      gap: 0.75rem;
      box-shadow: 0 1px 3px rgba(0, 0, 0, 0.02);
      position: relative;
      overflow: hidden;
      transition: all 0.22s cubic-bezier(0.4, 0, 0.2, 1);

      &:hover {
        transform: translateY(-2px);
        box-shadow: 0 10px 15px -3px rgba(0, 0, 0, 0.07), 0 4px 6px -2px rgba(0, 0, 0, 0.04);
        border-color: #cbd5e1;
      }

      &::after {
        content: '';
        position: absolute;
        bottom: 0;
        right: 0;
        width: 80px;
        height: 60px;
        pointer-events: none;
        border-radius: 0 0 12px 0;
      }

      &.card-trucks::after {
        background: radial-gradient(circle at bottom right, rgba(59, 130, 246, 0.15) 0%, transparent 70%);
      }
      &.card-drivers::after {
        background: radial-gradient(circle at bottom right, rgba(6, 182, 212, 0.15) 0%, transparent 70%);
      }
      &.card-active-trips::after {
        background: radial-gradient(circle at bottom right, rgba(147, 51, 234, 0.15) 0%, transparent 70%);
      }
      &.card-completed::after {
        background: radial-gradient(circle at bottom right, rgba(34, 197, 94, 0.15) 0%, transparent 70%);
      }
      &.card-delayed::after {
        background: radial-gradient(circle at bottom right, rgba(239, 68, 68, 0.15) 0%, transparent 70%);
      }
      &.card-earnings::after {
        background: radial-gradient(circle at bottom right, rgba(16, 185, 129, 0.15) 0%, transparent 70%);
      }

      .tp-kpi-icon {
        width: 36px;
        height: 36px;
        border-radius: 50%;
        display: flex;
        align-items: center;
        justify-content: center;
        flex-shrink: 0;
        z-index: 1;

        &.icon-blue { background: #eff6ff; color: #2563eb; }
        &.icon-cyan { background: #ecfeff; color: #0284c7; }
        &.icon-purple { background: #f5f3ff; color: #7c3aed; }
        &.icon-teal { background: #ecfdf5; color: #059669; }
        &.icon-red { background: #fef2f2; color: #dc2626; }
        &.icon-green { background: #f0fdf4; color: #16a34a; }

        .rupee-icon {
          font-weight: 800;
          font-size: 1.15rem;
        }
      }

      .tp-kpi-details {
        display: flex;
        flex-direction: column;
        min-width: 0;
        z-index: 1;

        .tp-kpi-label {
          font-size: 0.6875rem;
          font-weight: 600;
          color: #64748b;
          white-space: nowrap;
          overflow: hidden;
          text-overflow: ellipsis;
        }

        .tp-kpi-main {
          display: flex;
          align-items: baseline;
          gap: 0.45rem;
          margin-top: 0.15rem;

          .tp-kpi-val {
            font-size: 1.35rem;
            font-weight: 800;
            color: #0f172a;
            letter-spacing: -0.02em;
            line-height: 1;
          }

          .tp-kpi-trend {
            font-size: 0.65rem;
            font-weight: 600;
            white-space: nowrap;

            &.trend-neutral { color: #64748b; }
            &.trend-up { color: #16a34a; }
            &.trend-down { color: #dc2626; }
          }
        }
      }
    }

    /* 2. MIDDLE ROW (LIVE TRACKING + ACTIVE TRIPS) */
    .tp-middle-grid {
      display: grid;
      grid-template-columns: minmax(460px, 44%) minmax(0, 56%);
      gap: 1.15rem;
      align-items: stretch;
      margin-bottom: 1.15rem;
    }

    .tp-live-tracking-panel {
      min-width: 440px;
      height: 100%;
      min-height: 410px;
      display: flex;
      flex-direction: column;

      .tp-panel-header {
        flex-wrap: nowrap;
        min-height: 42px;
      }
    }

    .tp-active-trips-panel {
      min-width: 0;
      height: 100%;
      min-height: 410px;
      display: flex;
      flex-direction: column;

      .tp-panel-header {
        flex-wrap: nowrap;
        min-height: 42px;
      }
    }

    .tp-satellite-map-box {
      position: relative;
      width: 100%;
      flex: 1;
      min-height: 335px;
      border-radius: 10px;
      overflow: hidden;
      background: #0f172a;
      box-shadow: inset 0 0 10px rgba(0, 0, 0, 0.3);
      display: flex;

      .tp-leaflet-map-canvas {
        width: 100%;
        height: 100%;
        min-height: 335px;
        z-index: 1;
        background: #0f172a;
      }

      .tp-layer-toggle-btn {
        display: inline-flex;
        align-items: center;
        gap: 4px;
        background: #f1f5f9;
        border: 1px solid #cbd5e1;
        border-radius: 6px;
        padding: 3px 8px;
        font-size: 11px;
        font-weight: 600;
        color: #334155;
        cursor: pointer;
        transition: all 0.2s;
        &:hover {
          background: #e2e8f0;
          color: #0f172a;
        }
      }

      .map-mini-hud {
        position: absolute;
        top: 10px;
        left: 10px;
        background: rgba(15, 23, 42, 0.88);
        backdrop-filter: blur(8px);
        border: 1px solid rgba(255, 255, 255, 0.15);
        border-radius: 8px;
        padding: 6px 10px;
        color: #fff;
        font-size: 11px;
        z-index: 10;
        pointer-events: none;
        box-shadow: 0 4px 12px rgba(0, 0, 0, 0.4);

        .mini-hud-top {
          display: flex;
          align-items: center;
          gap: 6px;
          margin-bottom: 3px;

          .hud-pulse-dot {
            width: 7px;
            height: 7px;
            border-radius: 50%;
            background: #22c55e;
            box-shadow: 0 0 6px #22c55e;
            animation: pulseDot 1.5s infinite;
          }

          .hud-trip-tag {
            font-weight: 700;
            color: #60a5fa;
            letter-spacing: 0.3px;
          }

          .hud-speed-tag {
            background: rgba(34, 197, 94, 0.2);
            color: #4ade80;
            padding: 1px 6px;
            border-radius: 4px;
            font-size: 10px;
            font-weight: 600;
          }
        }

        .mini-hud-sub {
          color: #cbd5e1;
          font-size: 10px;
          margin-bottom: 2px;
          font-weight: 500;
        }

        .mini-hud-route {
          color: #94a3b8;
          font-size: 9.5px;
        }
      }

      @keyframes pulseDot {
        0%, 100% { opacity: 1; transform: scale(1); }
        50% { opacity: 0.4; transform: scale(0.85); }
      }

      .live-truck-ping {
        position: absolute;
        top: 54.5%;
        left: 50.8%;
        transform: translate(-50%, -50%);
        width: 32px;
        height: 32px;
        border-radius: 50%;
        pointer-events: none;
        display: flex;
        align-items: center;
        justify-content: center;

        .ping-wave {
          position: absolute;
          inset: 0;
          border-radius: 50%;
          border: 2px solid #22c55e;
          animation: liveTruckPulse 2s cubic-bezier(0, 0.2, 0.8, 1) infinite;
        }
      }

      @keyframes liveTruckPulse {
        0% {
          transform: scale(0.85);
          opacity: 0.95;
          box-shadow: 0 0 0 0 rgba(34, 197, 94, 0.85);
        }
        70% {
          transform: scale(1.65);
          opacity: 0;
          box-shadow: 0 0 0 10px rgba(34, 197, 94, 0);
        }
        100% {
          transform: scale(1.85);
          opacity: 0;
        }
      }
    }

    /* Leaflet Custom Marker & Route Styles */
    :host ::ng-deep {
      .leaflet-container {
        font-family: inherit;
        background: #0f172a;
      }
      .leaflet-control-zoom {
        border: none !important;
        box-shadow: 0 4px 12px rgba(0,0,0,0.3) !important;
        border-radius: 8px !important;
        overflow: hidden;
        a {
          background-color: rgba(15, 23, 42, 0.85) !important;
          color: #f8fafc !important;
          border-bottom: 1px solid rgba(255,255,255,0.1) !important;
          width: 28px !important;
          height: 28px !important;
          line-height: 28px !important;
          font-size: 14px !important;
          &:hover {
            background-color: #2563eb !important;
            color: #fff !important;
          }
        }
      }
      .dash-truck-marker {
        position: relative;
        .dash-truck-wrap {
          display: flex;
          flex-direction: column;
          align-items: center;
          position: absolute;
          transform: translate(-50%, -50%);
          .truck-radar-wave {
            position: absolute;
            width: 44px;
            height: 44px;
            border-radius: 50%;
            border: 2px solid #22c55e;
            animation: dashRadarPulse 2s cubic-bezier(0, 0.2, 0.8, 1) infinite;
            pointer-events: none;
          }
          .truck-badge-icon {
            width: 30px;
            height: 30px;
            border-radius: 50%;
            background: #16a34a;
            border: 2.5px solid #ffffff;
            box-shadow: 0 3px 10px rgba(0,0,0,0.45);
            display: flex;
            align-items: center;
            justify-content: center;
            font-size: 14px;
            z-index: 2;
          }
          .truck-plate-pill {
            margin-top: 2px;
            background: rgba(15, 23, 42, 0.92);
            color: #fff;
            padding: 1px 6px;
            border-radius: 4px;
            font-size: 9px;
            font-weight: 700;
            white-space: nowrap;
            border: 1px solid rgba(255,255,255,0.25);
            box-shadow: 0 2px 6px rgba(0,0,0,0.35);
          }
        }
      }
      .dash-node-pin {
        position: relative;
        .dash-pin-wrap {
          display: flex;
          flex-direction: column;
          align-items: center;
          position: absolute;
          transform: translate(-50%, -100%);
          .pin-tag {
            padding: 2px 6px;
            border-radius: 4px;
            font-size: 9px;
            font-weight: 700;
            color: #fff;
            white-space: nowrap;
            box-shadow: 0 2px 6px rgba(0,0,0,0.4);
          }
          &.origin .pin-tag { background: #2563eb; }
          &.dest .pin-tag { background: #dc2626; }
          .pin-circle {
            width: 10px;
            height: 10px;
            border-radius: 50%;
            border: 2px solid #fff;
            box-shadow: 0 2px 4px rgba(0,0,0,0.3);
            margin-top: 1px;
          }
          &.origin .pin-circle { background: #2563eb; }
          &.dest .pin-circle { background: #dc2626; }
        }
      }
      @keyframes dashRadarPulse {
        0% { transform: scale(0.8); opacity: 1; box-shadow: 0 0 0 0 rgba(34, 197, 94, 0.8); }
        70% { transform: scale(1.8); opacity: 0; box-shadow: 0 0 0 10px rgba(34, 197, 94, 0); }
        100% { transform: scale(2); opacity: 0; }
      }
    }

    .map-floating-legend {
      position: absolute;
      bottom: 10px;
      left: 10px;
      background: rgba(15, 23, 42, 0.88);
      backdrop-filter: blur(8px);
      padding: 5px 12px;
      border-radius: 20px;
      display: flex;
      align-items: center;
      gap: 12px;
      color: #ffffff;
      font-size: 0.6875rem;
      font-weight: 600;
      border: 1px solid rgba(255, 255, 255, 0.18);
      box-shadow: 0 4px 12px rgba(0, 0, 0, 0.3);

      .legend-chip {
        display: flex;
        align-items: center;
        gap: 5px;
      }

      .route-line-icon {
        display: inline-block;
        width: 14px;
        height: 3px;
        background: #38bdf8;
        border-radius: 2px;
      }

      .chip-dot {
        width: 7px;
        height: 7px;
        border-radius: 50%;
        display: inline-block;

        &.dot-green { background: #22c55e; }
        &.dot-gray { background: #94a3b8; }
        &.dot-orange { background: #f59e0b; }
      }
    }

    .map-floating-controls {
      position: absolute;
      bottom: 10px;
      right: 10px;
      display: flex;
      flex-direction: column;
      gap: 6px;
      z-index: 5;

      .zoom-btn-group {
        background: #ffffff;
        border-radius: 6px;
        box-shadow: 0 2px 8px rgba(0, 0, 0, 0.2);
        display: flex;
        flex-direction: column;
        overflow: hidden;
      }

      .map-ctrl-btn {
        width: 26px;
        height: 26px;
        border: none;
        background: #ffffff;
        color: #1e293b;
        font-weight: 700;
        font-size: 0.875rem;
        display: flex;
        align-items: center;
        justify-content: center;
        cursor: pointer;
        transition: background 0.15s;

        &:not(:last-child) {
          border-bottom: 1px solid #f1f5f9;
        }

        &:hover {
          background: #f1f5f9;
        }

        &.layer-btn {
          border-radius: 6px;
          box-shadow: 0 2px 8px rgba(0, 0, 0, 0.2);
        }
      }
    }

    .tp-map-header-actions {
      display: flex;
      align-items: center;
      gap: 0.5rem;

      .live-view-pill {
        background: #f0fdf4;
        border: 1px solid #bbf7d0;
        color: #16a34a;
        font-size: 0.72rem;
        font-weight: 700;
        padding: 0.2rem 0.6rem;
        border-radius: 20px;
        display: inline-flex;
        align-items: center;
        gap: 5px;

        .pulse-green-dot {
          width: 6px;
          height: 6px;
          border-radius: 50%;
          background: #22c55e;
          box-shadow: 0 0 0 2px rgba(34, 197, 94, 0.3);
          animation: pulseGreen 2s infinite;
        }
      }

      .tp-icon-btn {
        width: 28px;
        height: 28px;
        border-radius: 6px;
        border: 1px solid #e2e8f0;
        background: #ffffff;
        color: #64748b;
        display: flex;
        align-items: center;
        justify-content: center;
        cursor: pointer;
        text-decoration: none;
        transition: all 0.15s;

        &:hover {
          background: #f8fafc;
          color: #2563eb;
          border-color: #cbd5e1;
        }
      }
    }

    @keyframes pulseGreen {
      0% { box-shadow: 0 0 0 0 rgba(34, 197, 94, 0.6); }
      70% { box-shadow: 0 0 0 6px rgba(34, 197, 94, 0); }
      100% { box-shadow: 0 0 0 0 rgba(34, 197, 94, 0); }
    }

    .tp-panel-card {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 12px;
      padding: 0.85rem 1.15rem;
      box-shadow: 0 1px 3px rgba(0, 0, 0, 0.02);
      display: flex;
      flex-direction: column;
    }

    .tp-panel-header {
      display: flex;
      align-items: center;
      justify-content: space-between;
      margin-bottom: 0.75rem;
      gap: 1rem;
      flex-wrap: wrap;

      .tp-header-title-box {
        display: flex;
        align-items: center;
        gap: 0.65rem;

        .tp-title-icon-box {
          width: 32px;
          height: 32px;
          border-radius: 8px;
          background: #eff6ff;
          display: flex;
          align-items: center;
          justify-content: center;

          &.icon-pin {
            background: #eff6ff;
            color: #2563eb;
          }
        }

        .tp-panel-title {
          font-size: 0.95rem;
          font-weight: 800;
          color: #0f172a;
          margin: 0;
          line-height: 1.2;
        }

        .tp-panel-subtitle {
          font-size: 0.72rem;
          color: #64748b;
          margin-top: 0.1rem;
        }
      }

      .tp-header-actions {
        display: flex;
        align-items: center;
        gap: 0.6rem;
      }
    }

    .tp-card-title-simple {
      display: flex;
      align-items: center;
      gap: 0.5rem;
      margin-bottom: 0.65rem;

      .chart-title-icon {
        width: 24px;
        height: 24px;
        border-radius: 6px;
        background: #eff6ff;
        display: flex;
        align-items: center;
        justify-content: center;
      }

      h4 {
        margin: 0;
        font-size: 0.875rem;
        font-weight: 800;
        color: #0f172a;
      }
    }

    .tp-search-box {
      position: relative;
      display: flex;
      align-items: center;

      svg {
        position: absolute;
        left: 0.65rem;
        pointer-events: none;
      }

      .tp-search-input {
        background: #ffffff;
        border: 1px solid #e2e8f0;
        border-radius: 8px;
        padding: 0.38rem 0.65rem 0.38rem 2rem;
        font-size: 0.78rem;
        color: #0f172a;
        width: 220px;
        outline: none;
        transition: border 0.2s;

        &::placeholder {
          color: #94a3b8;
        }

        &:focus {
          border-color: #2563eb;
          box-shadow: 0 0 0 2px rgba(37, 99, 235, 0.1);
        }
      }
    }

    .tp-btn-primary {
      background: #2563eb;
      color: #ffffff;
      border: none;
      border-radius: 8px;
      padding: 0.42rem 0.85rem;
      font-size: 0.78rem;
      font-weight: 700;
      display: flex;
      align-items: center;
      gap: 0.35rem;
      cursor: pointer;
      transition: background 0.15s;

      &:hover:not([disabled]) {
        background: #1d4ed8;
      }

      &[disabled] {
        opacity: 0.6;
        cursor: not-allowed;
      }
    }

    .tp-table-wrap {
      width: 100%;
      min-width: 0;
      flex: 1;
      overflow-x: auto;
      display: flex;
      flex-direction: column;
    }

    .tp-table {
      width: 100%;
      border-collapse: collapse;
      font-size: 0.8125rem;

      thead {
        background: #f8fafc;
        border-bottom: 1px solid #e2e8f0;

        th {
          padding: 0.55rem 0.65rem;
          font-size: 0.6875rem;
          font-weight: 700;
          color: #64748b;
          text-align: left;
          letter-spacing: 0.02em;
          white-space: nowrap;
        }
      }

      tbody {
        tr {
          border-bottom: 1px solid #f1f5f9;
          transition: background 0.15s;

          &:hover {
            background: #f8fafc;
          }

          &.tp-trip-row-selected {
            background: #eff6ff !important;
            border-left: 3px solid #2563eb !important;
          }

          td {
            padding: 0.62rem 0.75rem;
            color: #1e293b;
            vertical-align: middle;
            white-space: nowrap;
          }

          .milestone-cell {
            max-width: 170px;
            overflow: hidden;
            text-overflow: ellipsis;
            white-space: nowrap;
          }
        }
      }

      .text-muted { color: #94a3b8; }
      .text-right { text-align: right; }
      .font-medium { font-weight: 600; color: #0f172a; }

      .trip-id-link {
        color: #2563eb;
        font-weight: 700;
        text-decoration: none;
        cursor: pointer;

        &:hover {
          text-decoration: underline;
        }

        .live-track-dot {
          display: inline-block;
          margin-left: 5px;
          font-size: 11px;
        }
      }

      .route-badge {
        font-weight: 600;
        color: #334155;
      }

      .tp-btn-kebab {
        background: transparent;
        border: none;
        color: #94a3b8;
        font-size: 1.15rem;
        cursor: pointer;
        padding: 0 0.4rem;
        border-radius: 4px;
        line-height: 1;

        &:hover {
          background: #f1f5f9;
          color: #0f172a;
        }
      }
    }

    /* Empty state card for table */
    .tp-empty-state-card {
      display: flex;
      flex-direction: column;
      align-items: center;
      justify-content: center;
      padding: 2.5rem 1rem;
      text-align: center;

      .empty-icon-circle {
        width: 52px;
        height: 52px;
        border-radius: 50%;
        background: #eff6ff;
        display: flex;
        align-items: center;
        justify-content: center;
        margin-bottom: 0.75rem;
      }

      .empty-state-title {
        font-size: 0.95rem;
        font-weight: 700;
        color: #0f172a;
        margin: 0 0 0.25rem;
      }

      .empty-state-text {
        font-size: 0.78rem;
        color: #64748b;
        max-width: 440px;
        margin: 0 0 1rem;
      }
    }

    .tp-status-badge {
      display: inline-block;
      padding: 0.2rem 0.6rem;
      border-radius: 6px;
      font-size: 0.72rem;
      font-weight: 700;
      white-space: nowrap;

      &.badge-in-transit {
        background: #e0f2fe;
        color: #0284c7;
      }
      &.badge-gate-in {
        background: #dcfce7;
        color: #16a34a;
      }
      &.badge-delayed {
        background: #fee2e2;
        color: #dc2626;
      }
      &.badge-completed {
        background: #dcfce7;
        color: #16a34a;
      }
    }

    .tp-pagination-bar {
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding: 0.75rem 0.25rem 0.25rem;
      font-size: 0.75rem;
      color: #64748b;
      margin-top: auto;
      border-top: 1px solid #f1f5f9;
      flex-shrink: 0;

      .tp-pag-left {
        font-weight: 500;
      }

      .tp-pag-center {
        display: flex;
        align-items: center;
        gap: 0.25rem;

        .tp-pag-nav, .tp-pag-num {
          background: transparent;
          border: 1px solid transparent;
          border-radius: 6px;
          min-width: 28px;
          height: 28px;
          padding: 0 0.4rem;
          display: flex;
          align-items: center;
          justify-content: center;
          font-size: 0.75rem;
          font-weight: 600;
          color: #475569;
          cursor: pointer;
          transition: all 0.15s;

          &:hover:not([disabled]) {
            background: #f1f5f9;
            color: #0f172a;
          }

          &.active {
            background: #2563eb;
            color: #ffffff;
            border-color: #2563eb;
          }

          &[disabled] {
            opacity: 0.4;
            cursor: not-allowed;
          }
        }
      }

      .tp-pag-right {
        display: flex;
        align-items: center;
        gap: 0.4rem;

        .tp-rows-select {
          background: #ffffff;
          border: 1px solid #e2e8f0;
          border-radius: 6px;
          padding: 0.15rem 0.45rem;
          font-size: 0.75rem;
          color: #0f172a;
          outline: none;
        }
      }
    }

    /* 3. BOTTOM ROW: FOUR PANELS (Trip Flow, Fleet Utilization, Alerts, Quick Actions) */
    .tp-bottom-grid {
      display: grid;
      grid-template-columns: repeat(4, 1fr);
      gap: 0.85rem;
      align-items: stretch;
    }

    .tp-chart-card, .tp-alerts-card, .tp-actions-card {
      padding: 0.85rem 1rem;
      height: 100%;
      display: flex;
      flex-direction: column;
    }

    .tp-chart-container {
      margin-top: 0.25rem;
      display: flex;
      flex-direction: column;
      align-items: center;
      flex: 1;

      .flow-svg-chart {
        width: 100%;
        height: 130px;
      }

      .tp-chart-legend {
        display: flex;
        align-items: center;
        gap: 1.25rem;
        margin-top: 0.4rem;

        .legend-item {
          display: flex;
          align-items: center;
          gap: 0.35rem;
          font-size: 0.7rem;
          font-weight: 600;
          color: #475569;

          .legend-bullet {
            width: 7px;
            height: 7px;
            border-radius: 50%;

            &.bg-blue { background: #2563eb; }
            &.bg-green { background: #16a34a; }
          }
        }
      }
    }

    .utilization-content {
      display: flex;
      align-items: center;
      justify-content: space-around;
      margin-top: 0.5rem;
      gap: 0.75rem;
      flex: 1;

      .donut-box {
        position: relative;
        width: 110px;
        height: 110px;
        display: flex;
        align-items: center;
        justify-content: center;

        .donut-svg {
          width: 100%;
          height: 100%;
          transform: rotate(-90deg);
        }

        .donut-center-text {
          position: absolute;
          text-align: center;

          .donut-percentage {
            font-size: 1.35rem;
            font-weight: 800;
            color: #0f172a;
            line-height: 1;
          }

          .donut-sub {
            font-size: 0.6875rem;
            font-weight: 600;
            color: #64748b;
            margin-top: 0.1rem;
          }
        }
      }

      .utilization-breakdown {
        display: flex;
        flex-direction: column;
        gap: 0.6rem;

        .util-item {
          display: flex;
          align-items: center;
          gap: 0.55rem;

          .util-icon {
            width: 26px;
            height: 26px;
            border-radius: 6px;
            background: #f1f5f9;
            display: flex;
            align-items: center;
            justify-content: center;
          }

          .util-num {
            font-size: 0.95rem;
            font-weight: 800;
            color: #0f172a;
            line-height: 1.1;
          }

          .util-label {
            font-size: 0.6875rem;
            color: #64748b;
            font-weight: 500;
          }
        }
      }
    }

    .tp-alerts-list {
      display: flex;
      flex-direction: column;
      gap: 0.45rem;
      margin-top: 0.2rem;
      flex: 1;

      .tp-alert-row {
        display: flex;
        align-items: center;
        gap: 0.5rem;
        padding: 0.35rem 0.5rem;
        border-radius: 6px;
        background: #f8fafc;
        border: 1px solid #f1f5f9;

        .tp-alert-icon-box {
          width: 18px;
          height: 18px;
          border-radius: 4px;
          display: flex;
          align-items: center;
          justify-content: center;
          flex-shrink: 0;
          font-size: 0.7rem;

          &.alert-bg-red { background: #fee2e2; color: #dc2626; }
          &.alert-bg-amber { background: #fef3c7; color: #d97706; }
          &.alert-bg-blue { background: #e0f2fe; color: #0284c7; }
          &.alert-bg-green { background: #dcfce7; color: #16a34a; }
        }

        .tp-alert-body {
          flex: 1;
          min-width: 0;

          .tp-alert-msg {
            font-size: 0.72rem;
            color: #1e293b;
            font-weight: 600;
            line-height: 1.3;
            overflow: hidden;
            display: -webkit-box;
            -webkit-line-clamp: 2;
            -webkit-box-orient: vertical;
          }
        }
      }
    }

    .tp-empty-alerts {
      display: flex;
      align-items: center;
      justify-content: center;
      gap: 0.5rem;
      padding: 1.5rem 0;
      font-size: 0.78rem;
      color: #94a3b8;
    }

    .tp-quick-actions-2x2 {
      display: grid;
      grid-template-columns: 1fr 1fr;
      gap: 0.65rem;
      flex: 1;
      margin-top: 0.2rem;

      .tp-qa-card {
        background: #ffffff;
        border: 1px solid #e2e8f0;
        border-radius: 10px;
        padding: 0.85rem 0.5rem;
        display: flex;
        flex-direction: column;
        align-items: center;
        justify-content: center;
        gap: 0.45rem;
        text-decoration: none;
        cursor: pointer;
        transition: all 0.2s;

        &:hover {
          background: #f8fafc;
          border-color: #2563eb;
          box-shadow: 0 2px 6px rgba(37, 99, 235, 0.08);
          transform: translateY(-1px);
        }

        .tp-qa-icon {
          width: 32px;
          height: 32px;
          border-radius: 8px;
          display: flex;
          align-items: center;
          justify-content: center;

          &.icon-blue { background: #eff6ff; color: #2563eb; }
          &.icon-cyan { background: #ecfeff; color: #0284c7; }
        }

        .tp-qa-text {
          font-size: 0.775rem;
          font-weight: 700;
          color: #1e293b;
          text-align: center;
        }
      }
    }

    /* Modal Styling */
    .modal-backdrop {
      position: fixed;
      top: 0;
      left: 0;
      width: 100vw;
      height: 100vh;
      background: rgba(15, 23, 42, 0.55);
      backdrop-filter: blur(3px);
      display: flex;
      align-items: center;
      justify-content: center;
      z-index: 9999;
    }

    .modal-window {
      background: #ffffff;
      border-radius: 12px;
      width: 520px;
      max-width: 95vw;
      box-shadow: 0 10px 25px rgba(0, 0, 0, 0.15);
      display: flex;
      flex-direction: column;
      overflow: hidden;

      .modal-header {
        display: flex;
        align-items: center;
        justify-content: space-between;
        padding: 1rem 1.25rem;
        border-bottom: 1px solid #e2e8f0;

        h3 {
          margin: 0;
          font-size: 1.05rem;
          font-weight: 700;
          color: #0f172a;
        }

        .modal-close-btn {
          background: transparent;
          border: none;
          font-size: 1.5rem;
          color: #94a3b8;
          cursor: pointer;
          line-height: 1;

          &:hover {
            color: #0f172a;
          }
        }
      }

      .modal-body {
        padding: 1.25rem;
        display: flex;
        flex-direction: column;
        gap: 0.85rem;

        .form-row {
          display: grid;
          grid-template-columns: 1fr 1fr;
          gap: 0.85rem;
        }

        .form-group {
          display: flex;
          flex-direction: column;
          gap: 0.25rem;

          label {
            font-size: 0.75rem;
            font-weight: 700;
            color: #475569;
          }

          .form-control {
            border: 1px solid #cbd5e1;
            border-radius: 6px;
            padding: 0.45rem 0.65rem;
            font-size: 0.8rem;
            color: #0f172a;
            outline: none;

            &:focus {
              border-color: #2563eb;
            }
          }
        }
      }

      .modal-footer {
        display: flex;
        align-items: center;
        justify-content: flex-end;
        gap: 0.65rem;
        padding: 0.85rem 1.25rem;
        border-top: 1px solid #e2e8f0;
        background: #f8fafc;

        .btn-cancel {
          background: #ffffff;
          border: 1px solid #cbd5e1;
          color: #475569;
          padding: 0.42rem 0.85rem;
          border-radius: 6px;
          font-size: 0.8rem;
          font-weight: 600;
          cursor: pointer;

          &:hover {
            background: #f1f5f9;
          }
        }
      }
    }

    /* Modal Window Custom - Matches Exact User Design */
    .modal-window-custom {
      width: 700px;
      max-width: 95vw;
      border-radius: 14px;
      box-shadow: 0 20px 45px rgba(15, 23, 42, 0.2);
      border: 1px solid #e2e8f0;

      .modal-header-left {
        display: flex;
        align-items: center;
        gap: 12px;

        .modal-header-icon {
          width: 38px;
          height: 38px;
          border-radius: 8px;
          background: #eff6ff;
          display: flex;
          align-items: center;
          justify-content: center;
          flex-shrink: 0;
        }

        .modal-header-sub {
          font-size: 0.75rem;
          color: #64748b;
          font-weight: 500;
          margin-top: 2px;
        }
      }

      .custom-trip-body {
        padding: 1.25rem 1.5rem;
        display: flex;
        flex-direction: column;
        gap: 1.2rem;
        max-height: 80vh;
        overflow-y: auto;
      }

      /* Section Header */
      .tf-section {
        display: flex;
        flex-direction: column;
        gap: 0.75rem;
      }

      .tf-section-header {
        background: #f0f7ff;
        border-radius: 8px;
        padding: 0.5rem 0.85rem;
        display: flex;
        align-items: center;
        gap: 0.5rem;
        color: #1e3a8a;
        font-weight: 700;
        font-size: 0.875rem;
        border: 1px solid #dbeafe;
      }

      .tf-label {
        font-size: 0.8125rem;
        font-weight: 600;
        color: #334155;
        display: block;
        margin-bottom: 0.35rem;

        .tf-required {
          color: #ef4444;
          font-weight: bold;
        }
      }

      .tf-label-row {
        display: flex;
        align-items: center;
        justify-content: space-between;
        margin-bottom: 0.35rem;

        .tf-label {
          margin-bottom: 0;
        }

        .tf-origin-badge {
          font-size: 0.6875rem;
          font-weight: 700;
          color: #15803d;
          background: #dcfce7;
          border: 1px solid #bbf7d0;
          padding: 0.1rem 0.45rem;
          border-radius: 9999px;
        }
      }

      .tf-recommended-pill {
        margin-top: 0.35rem;
        font-size: 0.72rem;
        color: #15803d;
        background: #f0fdf4;
        border: 1px solid #bbf7d0;
        padding: 0.2rem 0.5rem;
        border-radius: 6px;
        display: inline-flex;
        align-items: center;
        gap: 4px;
        font-weight: 500;

        strong {
          font-weight: 700;
          color: #166534;
        }
      }

      /* Trip Type Toggle Cards */
      .tf-type-grid {
        display: grid;
        grid-template-columns: 1fr 1fr;
        gap: 12px;
      }

      .tf-type-card {
        position: relative;
        border: 1.5px solid #e2e8f0;
        background: #ffffff;
        border-radius: 10px;
        padding: 0.85rem 1rem;
        display: flex;
        align-items: center;
        gap: 12px;
        cursor: pointer;
        transition: all 0.2s ease;

        &:hover {
          border-color: #93c5fd;
          background: #f8fafc;
        }

        &.tf-type-card-active {
          border-color: #2563eb;
          background: #f0f7ff;
          box-shadow: 0 0 0 1px #2563eb;
        }

        .tf-type-icon-box {
          width: 40px;
          height: 40px;
          border-radius: 8px;
          background: #eff6ff;
          display: flex;
          align-items: center;
          justify-content: center;
          flex-shrink: 0;
        }

        .tf-type-title {
          font-size: 0.9375rem;
          font-weight: 700;
          color: #0f172a;
        }

        .tf-type-desc {
          font-size: 0.75rem;
          color: #64748b;
          font-weight: 500;
          margin-top: 1px;
        }

        .tf-type-check {
          position: absolute;
          top: 10px;
          right: 10px;
          width: 20px;
          height: 20px;
          border-radius: 50%;
          background: #2563eb;
          display: flex;
          align-items: center;
          justify-content: center;
        }
      }

      /* 2-Column Grid */
      .tf-grid-2col {
        display: grid;
        grid-template-columns: 1fr 1fr;
        gap: 14px;
      }

      .tf-field {
        display: flex;
        flex-direction: column;
      }

      /* Input with Action Button */
      .tf-input-with-action {
        position: relative;
        display: flex;
        align-items: center;

        .tf-input {
          width: 100%;
          border: 1.5px solid #cbd5e1;
          border-radius: 8px;
          padding: 0.55rem 2.5rem 0.55rem 0.85rem;
          font-size: 0.875rem;
          font-weight: 600;
          color: #0f172a;
          outline: none;
          background: #ffffff;
          transition: border-color 0.2s;

          &:focus {
            border-color: #2563eb;
          }
        }

        .tf-input-btn {
          position: absolute;
          right: 6px;
          background: transparent;
          border: none;
          width: 28px;
          height: 28px;
          border-radius: 6px;
          display: flex;
          align-items: center;
          justify-content: center;
          cursor: pointer;
          transition: background 0.2s;

          &:hover {
            background: #f1f5f9;
            svg { stroke: #2563eb; }
          }
        }
      }

      /* Datetime Group */
      .tf-datetime-group {
        display: grid;
        grid-template-columns: 1.25fr 1fr;
        gap: 8px;

        .tf-input-icon-box {
          position: relative;
          display: flex;
          align-items: center;

          .tf-field-icon {
            position: absolute;
            left: 10px;
            pointer-events: none;
          }

          .tf-input-with-icon {
            padding-left: 2rem;
          }
        }
      }

      .tf-input {
        width: 100%;
        border: 1.5px solid #cbd5e1;
        border-radius: 8px;
        padding: 0.55rem 0.75rem;
        font-size: 0.85rem;
        color: #0f172a;
        outline: none;
        background: #ffffff;

        &:focus {
          border-color: #2563eb;
        }
      }

      /* Route Row */
      .tf-route-row {
        display: flex;
        align-items: flex-end;
        gap: 10px;

        .tf-field-route {
          flex: 1;
        }

        .tf-swap-btn {
          height: 40px;
          width: 40px;
          border-radius: 8px;
          background: #eff6ff;
          border: 1px solid #bfdbfe;
          display: flex;
          align-items: center;
          justify-content: center;
          cursor: pointer;
          flex-shrink: 0;
          margin-bottom: 2px;
          transition: all 0.2s;

          &:hover {
            background: #dbeafe;
            transform: scale(1.05);
          }
        }
      }

      /* Select with Leading Icon */
      .tf-select-wrap {
        position: relative;
        display: flex;
        align-items: center;

        .tf-select-icon {
          position: absolute;
          left: 10px;
          pointer-events: none;
        }

        .tf-select {
          width: 100%;
          border: 1.5px solid #cbd5e1;
          border-radius: 8px;
          padding: 0.55rem 0.85rem 0.55rem 2.25rem;
          font-size: 0.85rem;
          font-weight: 500;
          color: #0f172a;
          outline: none;
          background: #ffffff;
          cursor: pointer;
          transition: border-color 0.2s;

          &:focus {
            border-color: #2563eb;
          }
        }
      }
    }

    /* STANDARD SUPER ADMIN DASHBOARD STYLES */
    .dashboard-page {
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
    }

    .hero-card {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 12px;
      padding: 0.65rem 1.15rem;
      display: flex;
      align-items: center;
      justify-content: space-between;
      box-shadow: 0 1px 2px rgba(0, 0, 0, 0.02);
      position: relative;
      overflow: hidden;

      .hero-left {
        display: flex;
        align-items: center;
        gap: 0.85rem;
        z-index: 2;

        .hero-icon-box {
          width: 36px;
          height: 36px;
          border-radius: 10px;
          background-color: #e0f2fe;
          display: flex;
          align-items: center;
          justify-content: center;
          flex-shrink: 0;

          svg {
            width: 18px;
            height: 18px;
          }
        }

        .hero-tag {
          font-size: 0.6875rem;
          font-weight: 700;
          color: #64748b;
          margin-bottom: 0.1rem;
        }

        .hero-title {
          font-size: 0.9375rem;
          font-weight: 700;
          color: #0f172a;
          line-height: 1.25;
        }

        .hero-subtext {
          font-size: 0.72rem;
          color: #64748b;
          margin-top: 0.1rem;
        }
      }

      .hero-right {
        display: flex;
        align-items: center;
        gap: 1.15rem;
        z-index: 2;

        .hero-art {
          width: 240px;
          height: 52px;
          display: flex;
          align-items: center;
          justify-content: center;

          .terminal-svg {
            width: 100%;
            height: 100%;
          }
        }

        .btn-refresh {
          display: flex;
          align-items: center;
          gap: 0.35rem;
          background: #ffffff;
          border: 1px solid #cbd5e1;
          color: #334155;
          padding: 0.38rem 0.75rem;
          border-radius: 6px;
          font-size: 0.75rem;
          font-weight: 600;
          cursor: pointer;
          transition: all 0.15s;

          &:hover:not([disabled]) {
            background: #f8fafc;
            border-color: #94a3b8;
          }

          &[disabled] {
            opacity: 0.6;
            cursor: not-allowed;
          }
        }
      }
    }

    .kpi-grid {
      display: grid;
      grid-template-columns: repeat(4, 1fr);
      gap: 0.75rem;
    }

    .kpi-card {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 12px;
      padding: 0.75rem 1rem;
      min-height: 98px;
      display: flex;
      justify-content: space-between;
      position: relative;
      overflow: hidden;
      box-shadow: 0 1px 2px rgba(0, 0, 0, 0.02);

      &.wave-blue { background: linear-gradient(135deg, #ffffff 65%, #f0f9ff 100%); }
      &.wave-purple { background: linear-gradient(135deg, #ffffff 65%, #faf5ff 100%); }
      &.wave-green { background: linear-gradient(135deg, #ffffff 65%, #f0fdf4 100%); }
      &.wave-magenta { background: linear-gradient(135deg, #ffffff 65%, #fdf2f8 100%); }

      .kpi-content {
        z-index: 2;
        display: flex;
        flex-direction: column;

        .kpi-top {
          display: flex;
          align-items: center;
          gap: 0.4rem;
          margin-bottom: 0.15rem;

          .kpi-badge {
            width: 22px;
            height: 22px;
            border-radius: 6px;
            display: flex;
            align-items: center;
            justify-content: center;

            &.badge-blue { background: #e0f2fe; color: #0284c7; }
            &.badge-purple { background: #ede9fe; color: #7c3aed; }
            &.badge-green { background: #dcfce7; color: #16a34a; }
            &.badge-magenta { background: #fce7f3; color: #db2777; }
          }

          .kpi-title {
            font-size: 0.6875rem;
            font-weight: 700;
            color: #64748b;
            letter-spacing: 0.04em;
          }
        }

        .kpi-number {
          font-size: 1.65rem;
          font-weight: 800;
          color: #0f172a;
          line-height: 1.1;
          letter-spacing: -0.02em;
        }

        .kpi-trend {
          font-size: 0.6875rem;
          font-weight: 600;
          margin-top: 0.15rem;

          &.trend-green { color: #16a34a; }
          &.trend-purple { color: #7c3aed; }
          &.trend-gray { color: #64748b; }
        }

        .kpi-pills {
          display: flex;
          gap: 0.35rem;
          margin-top: 0.35rem;

          .tag-pill {
            font-size: 0.65rem;
            font-weight: 600;
            padding: 0.12rem 0.4rem;
            border-radius: 9999px;

            &.tag-green { background: #dcfce7; color: #166534; }
            &.tag-orange { background: #ffedd5; color: #9a3412; }
            &.tag-blue { background: #e0f2fe; color: #0369a1; }
            &.tag-indigo { background: #e0e7ff; color: #3730a3; }
          }
        }
      }

      .card-side-art {
        position: absolute;
        right: 0;
        bottom: 0;
        width: 100px;
        height: 85px;
        pointer-events: none;
        z-index: 1;

        .side-svg {
          width: 100%;
          height: 100%;
        }
      }
    }

    .quick-actions-bar {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 10px;
      padding: 0.45rem 1rem;
      display: flex;
      align-items: center;
      gap: 1.25rem;

      .qa-title {
        display: flex;
        align-items: center;
        gap: 0.35rem;
        font-size: 0.75rem;
        font-weight: 700;
        color: #0f172a;
      }

      .qa-buttons {
        display: flex;
        align-items: center;
        gap: 0.5rem;

        .btn-qa {
          display: inline-flex;
          align-items: center;
          gap: 0.35rem;
          padding: 0.35rem 0.75rem;
          border-radius: 6px;
          font-size: 0.75rem;
          font-weight: 600;
          text-decoration: none;
          cursor: pointer;

          &.btn-qa-primary {
            background: #0284c7;
            color: #ffffff;
            border: 1px solid #0284c7;
            &:hover { background: #0369a1; }
          }

          &.btn-qa-outline {
            background: #ffffff;
            border: 1px solid #cbd5e1;
            color: #334155;
            &:hover { background: #f8fafc; border-color: #94a3b8; }
          }
        }
      }
    }

    .tables-grid {
      display: grid;
      grid-template-columns: 1.1fr 1fr;
      gap: 0.75rem;
    }

    .panel-card {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 12px;
      display: flex;
      flex-direction: column;
      overflow: hidden;

      .panel-header {
        padding: 0.65rem 1rem;
        display: flex;
        align-items: center;
        justify-content: space-between;
        border-bottom: 1px solid #f1f5f9;

        .panel-title {
          font-size: 0.8125rem;
          font-weight: 700;
          color: #0f172a;
          display: flex;
          align-items: center;
          gap: 0.4rem;
        }

        .btn-panel-action {
          font-size: 0.72rem;
          font-weight: 600;
          color: #0284c7;
          text-decoration: none;
          &:hover { text-decoration: underline; }
        }
      }

      .table-container {
        padding: 0.5rem;
      }

      .empty-state-box {
        display: flex;
        flex-direction: column;
        align-items: center;
        justify-content: center;
        padding: 1.5rem 1rem;
        text-align: center;

        .empty-illustration {
          width: 110px;
          height: 65px;
          margin-bottom: 0.5rem;
        }

        .empty-title {
          font-size: 0.875rem;
          font-weight: 700;
          color: #0f172a;
        }

        .empty-subtitle {
          font-size: 0.75rem;
          color: #64748b;
          margin: 0.2rem 0 0.75rem;
        }

        .btn-dispatch-shipment {
          display: inline-flex;
          align-items: center;
          gap: 0.35rem;
          border: 1px solid #cbd5e1;
          background: #ffffff;
          color: #0284c7;
          font-size: 0.75rem;
          font-weight: 600;
          padding: 0.35rem 0.85rem;
          border-radius: 6px;
          text-decoration: none;
          &:hover { background: #f0f9ff; }
        }
      }

      .panel-table {
        width: 100%;
        border-collapse: collapse;
        font-size: 0.75rem;

        th {
          padding: 0.45rem 0.65rem;
          font-size: 0.6875rem;
          font-weight: 700;
          color: #64748b;
          text-align: left;
          background: #f8fafc;
        }

        td {
          padding: 0.45rem 0.65rem;
          color: #334155;
          border-top: 1px solid #f1f5f9;
        }

        .site-badge-pill {
          background: #f1f5f9;
          padding: 0.15rem 0.4rem;
          border-radius: 4px;
          font-size: 0.6875rem;
        }

        .status-pill {
          font-size: 0.6875rem;
          font-weight: 600;
          &.status-delivered { color: #16a34a; }
        }

        .empty-state-cell {
          text-align: center;
          padding: 1.5rem;
          color: #94a3b8;
        }
      }
    }

    /* Responsive */
    @media (max-width: 1024px) {
      .tp-kpi-row {
        grid-template-columns: repeat(3, 1fr);
      }
      .tp-middle-grid {
        grid-template-columns: 1fr;
      }
      .tp-live-tracking-panel {
        min-width: 0;
        width: 100%;
      }
      .tp-bottom-grid {
        grid-template-columns: repeat(2, 1fr);
      }
    }

    @media (max-width: 768px) {
      .tp-kpi-row {
        grid-template-columns: repeat(2, 1fr);
      }
      .tp-bottom-grid {
        grid-template-columns: 1fr;
      }
      .tp-quick-actions-2x2 {
        grid-template-columns: repeat(2, 1fr);
      }
    }
  `]
})
export class DashboardComponent implements OnInit, OnDestroy, AfterViewInit {
  authService = inject(AuthService);
  private dashboardService = inject(DashboardService);
  private tripService = inject(TripService);
  private vehicleService = inject(VehicleService);
  private driverService = inject(DriverService);
  private invoiceService = inject(InvoiceService);
  private auditService = inject(AuditService);
  private tenantService = inject(TenantService);
  private siteService = inject(SiteService);
  private userService = inject(UserService);
  private billingService = inject(BillingService);
  private trailerService = inject(TrailerService);

  stats = signal<DashboardStats | null>(null);
  trips = signal<Trip[]>([]);
  vehicles = signal<Vehicle[]>([]);
  trailers = signal<Trailer[]>([]);
  drivers = signal<Driver[]>([]);
  invoices = signal<FreightInvoice[]>([]);
  auditLogs = signal<AuditLog[]>([]);
  tenants = signal<Tenant[]>([]);
  sites = signal<Site[]>([]);
  users = signal<User[]>([]);
  configuredRatesList = signal<ConfiguredTripRate[]>([]);
  saData = signal<SuperAdminDashboard | null>(null);
  growthMode = signal<'tenants' | 'growth'>('tenants');
  viewSiteOperationalMode = signal<boolean>(false);
  tenantSearchQuery = '';
  liveLocation = signal<TripLiveLocation | null>(null);
  selectedTripNumber = signal<string | null>(null);
  isSatelliteMap = signal<boolean>(false);
  private dashMap: L.Map | null = null;
  private dashTileLayer: L.TileLayer | null = null;
  private dashRouteLine: L.Polyline | null = null;
  private dashRouteGlow: L.Polyline | null = null;
  private dashRemainingLine: L.Polyline | null = null;
  private dashVehicleMarker: L.Marker | null = null;
  private dashOriginMarker: L.Marker | null = null;
  private dashDestMarker: L.Marker | null = null;
  private dashWaypointMarkers: L.Marker[] = [];
  private dashStoppageMarkers: L.Marker[] = [];
  private dashPollSub?: Subscription;
  private liveTrackingSub?: Subscription;
  private dashVehicleAnimState: MarkerAnimationState = { frameId: null };

  loading = signal(false);
  transporterPreview = signal(false);

  // Active Trips Table State
  searchTripQuery = '';
  rowsPerPage = 5;
  currentPage = 1;
  showCreateTripModal = false;
  submittingTrip = false;

  originSuggestions: PlaceSuggestion[] = [];
  destinationSuggestions: PlaceSuggestion[] = [];
  isSearchingOrigin = false;
  isSearchingDestination = false;
  private originSearch$ = new Subject<string>();
  private destSearch$ = new Subject<string>();

  // Interactive Pin Dropper Map State for Dashboard
  showMapPicker = false;
  mapPickerTarget: 'origin' | 'destination' = 'origin';
  pickerLat = 18.5975499;
  pickerLng = 73.8030571;
  pickerAddress = '';
  pickerSearchQuery = '';
  pickerSuggestions: PlaceSuggestion[] = [];
  private pickerSearch$ = new Subject<string>();
  private pickerMap: any = null;
  private pickerMarker: any = null;

  parseCoordinateString(input: string): { lat: number, lng: number } | null {
    if (!input) return null;
    const match = input.match(/([+-]?\d{1,2}\.\d{3,})[,\s]+([+-]?\d{1,3}\.\d{3,})/);
    if (match) {
      const lat = parseFloat(match[1]);
      const lng = parseFloat(match[2]);
      if (!isNaN(lat) && !isNaN(lng) && lat >= -90 && lat <= 90 && lng >= -180 && lng <= 180) {
        return { lat, lng };
      }
    }
    return null;
  }

  openMapPicker(target: 'origin' | 'destination'): void {
    this.mapPickerTarget = target;
    const existingLat = target === 'origin' ? this.tripFormData.originLatitude : this.tripFormData.destinationLatitude;
    const existingLng = target === 'origin' ? this.tripFormData.originLongitude : this.tripFormData.destinationLongitude;

    if (existingLat && existingLng) {
      this.pickerLat = existingLat;
      this.pickerLng = existingLng;
      this.pickerAddress = (target === 'origin' ? this.tripFormData.origin : this.tripFormData.destination) || '';
    } else {
      // Default directly to Prosper Infotech LLC at Ganesham Commercial
      this.pickerLat = 18.596688;
      this.pickerLng = 73.804736;
      this.pickerAddress = 'Prosper Infotech LLC, Ganesham Commercial, Pimple Saudagar';
    }
    this.pickerSearchQuery = '';
    this.pickerSuggestions = [];
    this.showMapPicker = true;

    setTimeout(() => {
      this.initPickerMap();
    }, 150);
  }

  private initPickerMap(): void {
    const container = document.getElementById('dashboard-location-picker-map');
    if (!container) return;

    if (this.pickerMap) {
      this.pickerMap.remove();
      this.pickerMap = null;
    }

    this.pickerMap = L.map('dashboard-location-picker-map', {
      center: [this.pickerLat, this.pickerLng],
      zoom: 19,
      zoomControl: true
    });

    // High resolution Google Hybrid Satellite + Vector Street layer
    L.tileLayer('https://{s}.google.com/vt/lyrs=y&x={x}&y={y}&z={z}', {
      maxZoom: 21,
      subdomains: ['mt0', 'mt1', 'mt2', 'mt3'],
      attribution: '&copy; Google Maps'
    }).addTo(this.pickerMap);

    this.updatePickerMarker();

    this.pickerMap.on('click', (e: any) => {
      this.pickerLat = e.latlng.lat;
      this.pickerLng = e.latlng.lng;
      this.updatePickerMarker();
      this.reverseGeocodePicker(e.latlng.lat, e.latlng.lng);
    });

    setTimeout(() => {
      if (this.pickerMap) {
        this.pickerMap.invalidateSize();
      }
    }, 300);

    setTimeout(() => {
      if (this.pickerMap) {
        this.pickerMap.invalidateSize();
      }
    }, 600);
  }

  private updatePickerMarker(): void {
    if (!this.pickerMap) return;
    const color = this.mapPickerTarget === 'origin' ? '#10b981' : '#ef4444';
    const label = this.mapPickerTarget === 'origin' ? 'ORIGIN' : 'DESTINATION';

    const customPin = L.divIcon({
      className: 'picker-needle-marker',
      html: `
        <div style="position: relative; width: 0; height: 0;">
          <div style="position: absolute; transform: translate(-50%, -100%); pointer-events: auto; cursor: grab;">
            <svg width="40" height="48" viewBox="0 0 40 48" fill="none" style="filter: drop-shadow(0 4px 6px rgba(0,0,0,0.5));">
              <path d="M20 0C8.954 0 0 8.954 0 20c0 15 20 28 20 28s20-13 20-28C40 8.954 31.046 0 20 0z" fill="${color}" stroke="#ffffff" stroke-width="2"/>
              <circle cx="20" cy="18" r="7" fill="#ffffff"/>
              <circle cx="20" cy="18" r="4" fill="${color}"/>
            </svg>
            <div style="position: absolute; top: -14px; left: 50%; transform: translateX(-50%); background: #0f172a; color: #ffffff; font-size: 9px; font-weight: 800; padding: 2px 6px; border-radius: 4px; white-space: nowrap; border: 1px solid rgba(255,255,255,0.2);">
              ${label} PIN
            </div>
          </div>
        </div>
      `,
      iconSize: [0, 0],
      iconAnchor: [0, 0]
    });

    if (this.pickerMarker) {
      this.pickerMarker.setLatLng([this.pickerLat, this.pickerLng]);
      this.pickerMarker.setIcon(customPin);
    } else {
      this.pickerMarker = L.marker([this.pickerLat, this.pickerLng], {
        icon: customPin,
        draggable: true
      }).addTo(this.pickerMap);

      this.pickerMarker.on('dragend', (ev: any) => {
        const pt = ev.target.getLatLng();
        this.pickerLat = pt.lat;
        this.pickerLng = pt.lng;
        this.reverseGeocodePicker(pt.lat, pt.lng);
      });
    }
  }

  jumpPickerTo(lat: number, lng: number, address: string): void {
    this.pickerLat = lat;
    this.pickerLng = lng;
    this.pickerAddress = address;
    if (this.pickerMap) {
      this.pickerMap.setView([lat, lng], 19);
      this.updatePickerMarker();
    }
  }

  onPickerSearchInput(value: string): void {
    const q = (value || '').trim();
    if (!q || this.parseCoordinateString(q)) {
      this.pickerSuggestions = [];
      return;
    }
    this.pickerSearch$.next(q);
  }

  selectPickerPlace(place: PlaceSuggestion): void {
    const label = place.name + (place.description ? `, ${place.description}` : '');
    this.pickerSearchQuery = label;
    this.pickerSuggestions = [];
    this.jumpPickerTo(place.latitude, place.longitude, label);
  }

  searchAndFlyPicker(): void {
    this.pickerSuggestions = [];
    if (!this.pickerSearchQuery || !this.pickerSearchQuery.trim()) return;
    const parsed = this.parseCoordinateString(this.pickerSearchQuery);
    if (parsed) {
      this.jumpPickerTo(parsed.lat, parsed.lng, `GPS (${parsed.lat.toFixed(5)}, ${parsed.lng.toFixed(5)})`);
      return;
    }
    this.tripService.searchPlaces(this.pickerSearchQuery).subscribe(results => {
      if (results && results.length > 0) {
        const first = results[0];
        this.jumpPickerTo(first.latitude, first.longitude, first.name + (first.description ? `, ${first.description}` : ''));
      }
    });
  }

  private reverseGeocodePicker(lat: number, lng: number): void {
    const distProsper = Math.sqrt(Math.pow(lat - 18.596688, 2) + Math.pow(lng - 73.804736, 2));
    if (distProsper < 0.002) {
      this.pickerAddress = 'Prosper Infotech LLC, Ganesham Commercial, Pimple Saudagar';
      return;
    }
    this.pickerAddress = `Pinned Location (${lat.toFixed(6)}, ${lng.toFixed(6)})`;
  }

  confirmMapPicker(): void {
    const formatted = this.pickerAddress || `📍 Location (${this.pickerLat.toFixed(5)}, ${this.pickerLng.toFixed(5)})`;
    if (this.mapPickerTarget === 'origin') {
      this.tripFormData.origin = formatted;
      this.tripFormData.originLatitude = this.pickerLat;
      this.tripFormData.originLongitude = this.pickerLng;
      this.autoSelectRecommendedDriver();
    } else {
      this.tripFormData.destination = formatted;
      this.tripFormData.destinationLatitude = this.pickerLat;
      this.tripFormData.destinationLongitude = this.pickerLng;
    }
    this.closeMapPicker();
    this.updateCalculatedRate();
  }

  closeMapPicker(): void {
    this.showMapPicker = false;
    if (this.pickerMap) {
      this.pickerMap.remove();
      this.pickerMap = null;
      this.pickerMarker = null;
    }
  }

  tripFormData: {
    tripType: 'CFS_PORT' | 'PORT_CFS';
    tripNumber: string;
    tripDate: string;
    tripTime: string;
    origin: string;
    destination: string;
    originLatitude?: number;
    originLongitude?: number;
    destinationLatitude?: number;
    destinationLongitude?: number;
    vehicleId: string | null;
    trailerId?: string | null;
    driverId: string | null;
    containerNumber?: string;
    containerSize?: string;
    commodityType?: string;
    targetTempC?: number | null;
    sealNumber?: string;
    basePrice?: number;
    isRateFetched?: boolean;
    rateNote?: string;
    milestone: string;
    status: string;
  } = {
      tripType: 'CFS_PORT',
      tripNumber: 'TRD-2026-000145',
      tripDate: '2026-11-18',
      tripTime: '09:30',
      origin: 'Trident Packhouse, Nashik',
      destination: 'JNPT Port Export Terminal',
      vehicleId: null,
      driverId: null,
      trailerId: null,
      containerNumber: '',
      containerSize: '40ft Reefer',
      commodityType: 'Fresh Grapes (Export)',
      targetTempC: 2.0,
      sealNumber: '',
      basePrice: undefined,
      isRateFetched: false,
      rateNote: '',
      milestone: 'Trip Assigned',
      status: 'Assigned'
    };

  onOriginFocus(): void {
    if (this.originSuggestions.length === 0) {
      this.isSearchingOrigin = true;
      this.tripService.searchPlaces(this.tripFormData.origin || '').subscribe({
        next: (places) => {
          this.originSuggestions = places || [];
          this.isSearchingOrigin = false;
        },
        error: () => {
          this.isSearchingOrigin = false;
        }
      });
    }
  }

  onDestinationFocus(): void {
    if (this.destinationSuggestions.length === 0) {
      this.isSearchingDestination = true;
      this.tripService.searchPlaces(this.tripFormData.destination || '').subscribe({
        next: (places) => {
          this.destinationSuggestions = places || [];
          this.isSearchingDestination = false;
        },
        error: () => {
          this.isSearchingDestination = false;
        }
      });
    }
  }

  onOriginInput(value: string): void {
    this.tripFormData.origin = value;
    const parsed = this.parseCoordinateString(value);
    if (parsed) {
      this.tripFormData.originLatitude = parsed.lat;
      this.tripFormData.originLongitude = parsed.lng;
      this.originSuggestions = [{
        name: '📍 Exact GPS Pinpoint',
        description: `${parsed.lat.toFixed(6)}, ${parsed.lng.toFixed(6)}`,
        latitude: parsed.lat,
        longitude: parsed.lng
      }];
      this.isSearchingOrigin = false;
      this.autoSelectRecommendedDriver();
      return;
    }
    this.tripFormData.originLatitude = undefined;
    this.tripFormData.originLongitude = undefined;
    this.autoSelectRecommendedDriver();
    this.isSearchingOrigin = true;
    this.originSearch$.next(value || '');
  }

  selectOriginPlace(place: PlaceSuggestion): void {
    this.tripFormData.origin = place.name + (place.description ? `, ${place.description}` : '');
    this.tripFormData.originLatitude = place.latitude;
    this.tripFormData.originLongitude = place.longitude;
    this.originSuggestions = [];
    this.isSearchingOrigin = false;
    this.autoSelectRecommendedDriver();
    this.updateCalculatedRate();
  }

  onDestinationInput(value: string): void {
    this.tripFormData.destination = value;
    const parsed = this.parseCoordinateString(value);
    if (parsed) {
      this.tripFormData.destinationLatitude = parsed.lat;
      this.tripFormData.destinationLongitude = parsed.lng;
      this.destinationSuggestions = [{
        name: '📍 Exact GPS Pinpoint',
        description: `${parsed.lat.toFixed(6)}, ${parsed.lng.toFixed(6)}`,
        latitude: parsed.lat,
        longitude: parsed.lng
      }];
      this.isSearchingDestination = false;
      this.updateCalculatedRate();
      return;
    }
    this.tripFormData.destinationLatitude = undefined;
    this.tripFormData.destinationLongitude = undefined;
    this.isSearchingDestination = true;
    this.destSearch$.next(value || '');
  }

  selectDestinationPlace(place: PlaceSuggestion): void {
    this.tripFormData.destination = place.name + (place.description ? `, ${place.description}` : '');
    this.tripFormData.destinationLatitude = place.latitude;
    this.tripFormData.destinationLongitude = place.longitude;
    this.destinationSuggestions = [];
    this.isSearchingDestination = false;
    this.updateCalculatedRate();
  }

  clearSuggestions(): void {
    setTimeout(() => {
      this.originSuggestions = [];
      this.destinationSuggestions = [];
    }, 250);
  }

  private subs = new Subscription();

  ngAfterViewInit(): void {
    setTimeout(() => this.initDashboardMap(), 250);
  }

  ngOnInit(): void {
    this.loadAllData();
    this.startDashboardPolling();

    this.subs.add(
      this.originSearch$.pipe(
        debounceTime(280),
        switchMap(q => this.tripService.searchPlaces(q).pipe(catchError(() => of([]))))
      ).subscribe(places => {
        this.originSuggestions = places || [];
        this.isSearchingOrigin = false;
      })
    );

    this.subs.add(
      this.destSearch$.pipe(
        debounceTime(280),
        switchMap(q => this.tripService.searchPlaces(q).pipe(catchError(() => of([]))))
      ).subscribe(places => {
        this.destinationSuggestions = places || [];
        this.isSearchingDestination = false;
      })
    );

    this.subs.add(
      this.pickerSearch$.pipe(
        debounceTime(280),
        switchMap(q => this.tripService.searchPlaces(q).pipe(catchError(() => of([]))))
      ).subscribe(places => {
        this.pickerSuggestions = places || [];
      })
    );

    this.subs.add(
      this.authService.siteChanged$.subscribe(() => {
        this.loadAllData();
      })
    );
    this.subs.add(
      this.authService.tenantChanged$.subscribe(() => {
        this.loadAllData();
      })
    );
  }

  ngOnDestroy(): void {
    this.stopDashboardPolling();
    this.liveTrackingSub?.unsubscribe();
    this.subs.unsubscribe();
    if (this.dashVehicleAnimState.frameId !== null) {
      cancelAnimationFrame(this.dashVehicleAnimState.frameId);
      this.dashVehicleAnimState.frameId = null;
    }
    this.clearDashboardMapElements();
    if (this.dashMap) {
      try {
        this.dashMap.stop();
        this.dashMap.remove();
      } catch (e) { }
      this.dashMap = null;
    }
  }

  initDashboardMap(): void {
    if (typeof window === 'undefined') return;
    const container = document.getElementById('dashboard-live-map');
    if (!container || this.dashMap) return;

    try {
      this.dashMap = L.map('dashboard-live-map', {
        center: [18.5204, 73.8567],
        zoom: 11,
        zoomControl: false,
        attributionControl: false
      });

      L.control.zoom({ position: 'bottomright' }).addTo(this.dashMap);
      attachMapInteractionGuard(this.dashMap, this.dashVehicleAnimState);

      this.updateTileLayer();

      const loc = this.liveLocation();
      if (loc) {
        this.renderDashboardMapElements(loc);
      }

      setTimeout(() => {
        this.dashMap?.invalidateSize();
      }, 350);
    } catch (err) {
      console.warn('Dashboard Leaflet map init error:', err);
    }
  }

  toggleDashboardMapLayer(): void {
    this.isSatelliteMap.update(v => !v);
    this.updateTileLayer();
  }

  private updateTileLayer(): void {
    if (!this.dashMap) return;
    if (this.dashTileLayer) {
      this.dashMap.removeLayer(this.dashTileLayer);
    }

    if (this.isSatelliteMap()) {
      // Google Maps Hybrid Satellite Tiles (Exact Google Maps Satellite + Street Overlay)
      this.dashTileLayer = L.tileLayer(
        'https://{s}.google.com/vt/lyrs=y&x={x}&y={y}&z={z}',
        { maxZoom: 21, subdomains: ['mt0', 'mt1', 'mt2', 'mt3'], attribution: '&copy; Google Maps' }
      ).addTo(this.dashMap);
    } else {
      // Google Maps Standard RoadMap Tiles (Exact Google Maps Vector Road Overlay)
      this.dashTileLayer = L.tileLayer(
        'https://{s}.google.com/vt/lyrs=m&x={x}&y={y}&z={z}',
        { maxZoom: 21, subdomains: ['mt0', 'mt1', 'mt2', 'mt3'], attribution: '&copy; Google Maps' }
      ).addTo(this.dashMap);
    }
  }

  recenterDashboardMap(): void {
    if (!this.dashMap) return;
    if (this.dashRouteLine) {
      this.dashMap.fitBounds(this.dashRouteLine.getBounds(), { padding: [35, 35], maxZoom: 16 });
    } else if (this.dashVehicleMarker) {
      this.dashMap.setView(this.dashVehicleMarker.getLatLng(), 13);
    } else {
      const loc = this.liveLocation();
      if (loc?.latitude && loc?.longitude) {
        this.dashMap.setView([loc.latitude, loc.longitude], 12);
      } else {
        this.dashMap.setView([18.5204, 73.8567], 11);
      }
    }
  }

  clearDashboardMapElements(): void {
    if (this.dashVehicleAnimState.frameId !== null) {
      cancelAnimationFrame(this.dashVehicleAnimState.frameId);
      this.dashVehicleAnimState.frameId = null;
    }
    this.dashVehicleAnimState.lastTripNumber = undefined;
    this.dashVehicleAnimState.lastRenderKey = undefined;
    this.dashVehicleAnimState.lastIsStopped = undefined;

    if (!this.dashMap) return;
    if (this.dashRouteGlow) { this.dashMap.removeLayer(this.dashRouteGlow); this.dashRouteGlow = null; }
    if (this.dashRouteLine) { this.dashMap.removeLayer(this.dashRouteLine); this.dashRouteLine = null; }
    if (this.dashRemainingLine) { this.dashMap.removeLayer(this.dashRemainingLine); this.dashRemainingLine = null; }
    if (this.dashVehicleMarker) { this.dashMap.removeLayer(this.dashVehicleMarker); this.dashVehicleMarker = null; }
    if (this.dashOriginMarker) { this.dashMap.removeLayer(this.dashOriginMarker); this.dashOriginMarker = null; }
    if (this.dashDestMarker) { this.dashMap.removeLayer(this.dashDestMarker); this.dashDestMarker = null; }
    this.dashWaypointMarkers.forEach(m => this.dashMap?.removeLayer(m));
    this.dashWaypointMarkers = [];
    this.dashStoppageMarkers.forEach(m => this.dashMap?.removeLayer(m));
    this.dashStoppageMarkers = [];
  }

  renderDashboardMapElements(loc: TripLiveLocation, autoFitBounds: boolean = true): void {
    if (!this.dashMap || !loc) return;

    const isIncrementalPoll =
      !autoFitBounds &&
      this.dashVehicleAnimState.lastTripNumber === loc.tripNumber &&
      !!this.dashVehicleMarker;

    if (!isIncrementalPoll) {
      this.clearDashboardMapElements();
      this.dashVehicleAnimState.lastTripNumber = loc.tripNumber;
    }

    // Resolve Origin Coordinates
    const originWp = loc.routeWaypoints?.[0];
    const originLat = (loc as any).originLatitude ?? originWp?.lat ?? (originWp as any)?.latitude ?? loc.latitude ?? 18.5204;
    const originLng = (loc as any).originLongitude ?? originWp?.lng ?? (originWp as any)?.longitude ?? loc.longitude ?? 73.8567;

    // Resolve Destination Coordinates
    const dashDestWp = loc.routeWaypoints?.[loc.routeWaypoints.length - 1];
    const destLat = (loc as any).destinationLatitude ?? dashDestWp?.lat ?? (dashDestWp as any)?.latitude ?? (originLat + 0.15);
    const destLng = (loc as any).destinationLongitude ?? dashDestWp?.lng ?? (dashDestWp as any)?.longitude ?? (originLng + 0.05);

    // Strict rule: Trip is only started if driver actually tapped 'Start Trip' on mobile (Status === 'In Transit')
    const isCompleted = loc.status === 'Completed' || !!loc.completedAt;
    const isTripStarted = loc.status === 'In Transit' || isCompleted;

    // Resolve vehicle's live coordinates
    const vLat = (loc as any).currentLatitude ?? loc.latitude ?? originLat;
    const vLng = (loc as any).currentLongitude ?? loc.longitude ?? originLng;

    // Check for actual live GPS breadcrumb history recorded by vehicle
    const rawTrail: any[] = (loc.locationTrail && loc.locationTrail.length >= 2)
      ? loc.locationTrail
      : ((loc as any).routeCoordinates && (loc as any).routeCoordinates.length >= 2
        ? (loc as any).routeCoordinates
        : []);

    const gpsTrailCoords: [number, number][] = rawTrail.length >= 2
      ? rawTrail.map((p: any) => Array.isArray(p) ? [p[0], p[1]] : [p.latitude || p.lat, p.longitude || p.lng])
      : [];

    // Prioritize snapped road geometry (Ola/Rapido style road curve) from backend, fallback to raw GPS trail if road snap empty
    let roadCoords: [number, number][] = (loc.roadCoordinates && loc.roadCoordinates.length > 1)
      ? loc.roadCoordinates.map((c: any) => [c[0], c[1]])
      : ((loc as any).routeCoordinates && (loc as any).routeCoordinates.length > 1
        ? (loc as any).routeCoordinates.map((c: any) => [c[0], c[1]])
        : (gpsTrailCoords.length >= 2 ? gpsTrailCoords : []));

    let traveledCoords: [number, number][] = [];
    let remainingCoords: [number, number][] = [];

    if (isCompleted) {
      traveledCoords = [...roadCoords];
      if (traveledCoords.length > 0) {
        if (Math.abs(traveledCoords[0][0] - originLat) > 0.0001 || Math.abs(traveledCoords[0][1] - originLng) > 0.0001) {
          traveledCoords.unshift([originLat, originLng]);
        }
        // If vehicle moved beyond destination pin, ensure route line covers both destination and actual halt stop
        const distBeyondDest = Math.hypot(vLat - destLat, vLng - destLng);
        if (distBeyondDest > 0.0005) {
          const hasDestInRoute = traveledCoords.some(c => Math.hypot(c[0] - destLat, c[1] - destLng) < 0.0005);
          if (!hasDestInRoute) {
            traveledCoords.push([destLat, destLng]);
          }
          if (Math.hypot(traveledCoords[traveledCoords.length - 1][0] - vLat, traveledCoords[traveledCoords.length - 1][1] - vLng) > 0.0002) {
            traveledCoords.push([vLat, vLng]);
          }
        } else {
          if (Math.abs(traveledCoords[traveledCoords.length - 1][0] - destLat) > 0.0001 || Math.abs(traveledCoords[traveledCoords.length - 1][1] - destLng) > 0.0001) {
            traveledCoords.push([destLat, destLng]);
          }
        }
      }
    } else if (isTripStarted) {
      if (roadCoords.length > 0) {
        traveledCoords = [...roadCoords];
        if (Math.hypot(traveledCoords[0][0] - originLat, traveledCoords[0][1] - originLng) > 0.0001) {
          traveledCoords.unshift([originLat, originLng]);
        }
        if (Math.hypot(traveledCoords[traveledCoords.length - 1][0] - vLat, traveledCoords[traveledCoords.length - 1][1] - vLng) > 0.0002) {
          traveledCoords.push([vLat, vLng]);
        }
      } else {
        traveledCoords = [[originLat, originLng], [vLat, vLng]];
      }
    }

    // Remaining road route (from current moving position to destination)
    if (!isCompleted && isTripStarted) {
      if (loc.remainingRoadCoordinates && loc.remainingRoadCoordinates.length > 0) {
        remainingCoords = loc.remainingRoadCoordinates.map((c: any) => [c[0], c[1]]);
        if (Math.hypot(remainingCoords[0][0] - vLat, remainingCoords[0][1] - vLng) > 0.0001) {
          remainingCoords.unshift([vLat, vLng]);
        }
        if (Math.hypot(remainingCoords[remainingCoords.length - 1][0] - destLat, remainingCoords[remainingCoords.length - 1][1] - destLng) > 0.0001) {
          remainingCoords.push([destLat, destLng]);
        }
      } else if (roadCoords.length > 0) {
        let closestIdx = 0;
        let minDistance = Infinity;
        for (let i = 0; i < roadCoords.length; i++) {
          const dist = Math.hypot(roadCoords[i][0] - vLat, roadCoords[i][1] - vLng);
          if (dist < minDistance) {
            minDistance = dist;
            closestIdx = i;
          }
        }
        remainingCoords = roadCoords.slice(closestIdx);
        remainingCoords.unshift([vLat, vLng]);
        if (remainingCoords.length > 0 && Math.hypot(remainingCoords[remainingCoords.length - 1][0] - destLat, remainingCoords[remainingCoords.length - 1][1] - destLng) > 0.0001) {
          remainingCoords.push([destLat, destLng]);
        }
      } else {
        remainingCoords = [[vLat, vLng], [destLat, destLng]];
      }
    }

    const vSpeedNow = loc.speed ?? 0;
    const isStoppedNow = loc.isCurrentlyStopped || vSpeedNow <= 2;
    const renderKey = `${loc.tripNumber}|${loc.status}|${vLat.toFixed(6)},${vLng.toFixed(6)}|${vSpeedNow}|${isStoppedNow}|${!!loc.isLongHalt20Min}|${!!loc.isRouteDeviated}|${loc.deviationDistanceMeters ?? 0}|${traveledCoords.length}|${remainingCoords.length}`;
    if (isIncrementalPoll && this.dashVehicleAnimState.lastRenderKey === renderKey) {
      return;
    }
    this.dashVehicleAnimState.lastRenderKey = renderKey;

    if (isTripStarted && traveledCoords.length > 1) {
      if (isIncrementalPoll && this.dashRouteGlow && this.dashRouteLine) {
        this.dashRouteGlow.setLatLngs(traveledCoords);
        this.dashRouteLine.setLatLngs(traveledCoords);
      } else {
        // Route Glow Underlay (Green actual travelled path)
        this.dashRouteGlow = L.polyline(traveledCoords, {
          color: '#4ade80',
          weight: 9,
          opacity: 0.4,
          lineCap: 'round',
          lineJoin: 'round'
        }).addTo(this.dashMap);

        // Main Active Route Line (Green solid actual travelled path)
        this.dashRouteLine = L.polyline(traveledCoords, {
          color: '#16a34a',
          weight: 4.5,
          opacity: 0.95,
          lineCap: 'round',
          lineJoin: 'round'
        }).addTo(this.dashMap);
      }

      // Remaining Route Line to Destination (Blue dashed planned route)
      if (!isCompleted && remainingCoords.length > 1) {
        if (isIncrementalPoll && this.dashRemainingLine) {
          this.dashRemainingLine.setLatLngs(remainingCoords);
        } else {
          this.dashRemainingLine = L.polyline(remainingCoords, {
            color: '#2563eb',
            weight: 3.5,
            opacity: 0.85,
            dashArray: '8, 8',
            lineCap: 'round',
            lineJoin: 'round'
          }).addTo(this.dashMap);
        }
      } else if (this.dashRemainingLine) {
        this.dashMap.removeLayer(this.dashRemainingLine);
        this.dashRemainingLine = null;
      }

      // Fit bounds nicely with maxZoom: 16 to avoid over-zooming on short routes
      if (autoFitBounds) {
        const bounds = L.latLngBounds([[originLat, originLng], [vLat, vLng], [destLat, destLng]]);
        this.dashMap.fitBounds(bounds, { padding: [50, 50], maxZoom: 16 });
      }
    } else if (autoFitBounds) {
      // When Status is 'Assigned': Show ONLY start and destination pin points, zero route lines
      const bounds = L.latLngBounds([[originLat, originLng], [destLat, destLng]]);
      this.dashMap.fitBounds(bounds, { padding: [50, 50], maxZoom: 16 });
    }

    if (!isIncrementalPoll) {
      // 2. Origin (Start) Pinpoint Marker (Exact Google Maps Teardrop Needle Pin)
      const originIcon = L.divIcon({
        className: 'gmaps-needle-pin',
        html: `
        <div style="position: relative; display: flex; flex-direction: column; align-items: center; pointer-events: auto; transform: translate(-50%, -100%);">
          <div style="background: #1e293b; color: #ffffff; font-size: 11px; font-weight: 700; padding: 4px 10px; border-radius: 5px; white-space: nowrap; box-shadow: 0 3px 8px rgba(0,0,0,0.5); margin-bottom: 2px; border: 1px solid rgba(255,255,255,0.25); font-family: system-ui, -apple-system, sans-serif;">
            🟢 Start: ${loc.origin || 'Origin'}
          </div>
          <svg width="28" height="38" viewBox="0 0 28 38" fill="none" style="filter: drop-shadow(0 3px 4px rgba(0,0,0,0.45));">
            <path d="M14 0C6.268 0 0 6.268 0 14c0 10.5 14 24 14 24s14-13.5 14-24C28 6.268 21.732 0 14 0z" fill="#2563eb"/>
            <circle cx="14" cy="14" r="5.5" fill="#ffffff"/>
          </svg>
        </div>
      `,
        iconSize: [0, 0],
        iconAnchor: [0, 0]
      });
      this.dashOriginMarker = L.marker([originLat, originLng], { icon: originIcon })
        .bindPopup(`<strong>Start:</strong> ${loc.origin}`)
        .addTo(this.dashMap);

      // 3. Destination Pinpoint Marker (Exact Google Maps Teardrop Needle Pin)
      const destIcon = L.divIcon({
        className: 'gmaps-needle-pin',
        html: `
        <div style="position: relative; display: flex; flex-direction: column; align-items: center; pointer-events: auto; transform: translate(-50%, -100%);">
          <div style="background: #1e293b; color: #ffffff; font-size: 11px; font-weight: 700; padding: 4px 10px; border-radius: 5px; white-space: nowrap; box-shadow: 0 3px 8px rgba(0,0,0,0.5); margin-bottom: 2px; border: 1px solid rgba(255,255,255,0.25); font-family: system-ui, -apple-system, sans-serif;">
            🏁 Destination: ${loc.destination || 'Destination'}
          </div>
          <svg width="28" height="38" viewBox="0 0 28 38" fill="none" style="filter: drop-shadow(0 3px 4px rgba(0,0,0,0.45));">
            <path d="M14 0C6.268 0 0 6.268 0 14c0 10.5 14 24 14 24s14-13.5 14-24C28 6.268 21.732 0 14 0z" fill="#dc2626"/>
            <circle cx="14" cy="14" r="5.5" fill="#ffffff"/>
          </svg>
        </div>
      `,
        iconSize: [0, 0],
        iconAnchor: [0, 0]
      });
      this.dashDestMarker = L.marker([destLat, destLng], { icon: destIcon })
        .bindPopup(`<strong>Destination:</strong> ${loc.destination}<br>ETA: ${loc.eta}`)
        .addTo(this.dashMap);

      // 4. Stoppage / Halt Markers
      if (loc.stoppages && loc.stoppages.length > 0) {
        for (let i = 0; i < loc.stoppages.length; i++) {
          const st = loc.stoppages[i];
          const haltNum = st.haltNumber || (i + 1);
          const isCurrent = !!st.isCurrentStoppage;
          const stopBadgeBg = isCurrent ? '#991b1b' : '#7f1d1d';
          const stopBadgeBorder = isCurrent ? '#f87171' : '#fca5a5';
          const stopDotBg = isCurrent ? '#ef4444' : '#dc2626';

          const stopIcon = L.divIcon({
            className: 'stoppage-halt-pin',
            html: `
            <div style="position: relative; display: flex; flex-direction: column; align-items: center; pointer-events: auto; transform: translate(-50%, -100%);">
              <div style="background: ${stopBadgeBg}; color: #ffffff; font-size: 10px; font-weight: 700; padding: 2px 7px; border-radius: 4px; white-space: nowrap; box-shadow: 0 2px 6px rgba(0,0,0,0.4); margin-bottom: 2px; border: 1px solid ${stopBadgeBorder}; font-family: system-ui, sans-serif;">
                🛑 Halt #${haltNum}: ${st.durationFormatted}
              </div>
              <div style="width: 22px; height: 22px; background: ${stopDotBg}; border: 2px solid #ffffff; border-radius: 50%; display: flex; align-items: center; justify-content: center; font-size: 11px; font-weight: 800; box-shadow: 0 0 0 2px #b91c1c, 0 3px 6px rgba(0,0,0,0.5); color: #fff;">
                ${haltNum}
              </div>
            </div>
          `,
            iconSize: [0, 0],
            iconAnchor: [0, 0]
          });

          const stopMarker = L.marker([st.latitude, st.longitude], { icon: stopIcon })
            .bindPopup(`
            <div style="font-size:12px; line-height: 1.5; min-width: 180px;">
              <strong style="color:#dc2626; font-size:13px;">🛑 Vehicle Halt #${haltNum}</strong><br>
              <strong>Duration:</strong> <span style="font-weight:700; color:#b91c1c;">${st.durationFormatted}</span> (${st.durationMinutes} mins)<br>
              <strong>From:</strong> ${new Date(st.startTime).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}<br>
              <strong>To:</strong> ${new Date(st.endTime).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}<br>
              ${(st.address || st.locationName) ? `<strong>Location:</strong> ${(st.address || st.locationName)}` : ''}
            </div>
          `)
            .addTo(this.dashMap);
          this.dashStoppageMarkers.push(stopMarker);
        }
      }
    }

    // 5. Real-time Live Moving Vehicle Marker (Animated smoothly like Ola/Uber when In Transit)
    if (isTripStarted) {
      const vLat = (loc as any).currentLatitude ?? loc.latitude ?? originLat;
      const vLng = (loc as any).currentLongitude ?? loc.longitude ?? originLng;
      const vPlate = loc.vehiclePlate || 'TRUCK';
      const vSpeed = loc.speed ?? 0;
      const isStopped = loc.isCurrentlyStopped || vSpeed <= 2;
      const stopDuration = loc.currentStopDurationFormatted || '';

      const prevPos = this.dashVehicleMarker ? this.dashVehicleMarker.getLatLng() : null;
      const movedEnough = prevPos && Math.hypot(vLat - prevPos.lat, vLng - prevPos.lng) > 0.00003;
      const headingDeg = movedEnough
        ? calculateMapBearing(prevPos!.lat, prevPos!.lng, vLat, vLng)
        : ((loc as any).heading ?? 0);

      const truckIcon = buildLiveVehicleIcon(vPlate, vSpeed, isStopped, stopDuration, headingDeg);
      const popupHtml = `
          <div style="font-size:12px; line-height: 1.4;">
            <strong>${loc.vehiclePlate}</strong> (${loc.vehicleModel || 'Heavy Haulage'})<br>
            <strong>Status:</strong> <span style="font-weight:600; color:#10b981">${loc.status}</span><br>
            <strong>Movement:</strong> <span style="font-weight:700; color:${isStopped ? '#dc2626' : '#16a34a'}">${isStopped ? `🛑 Stopped (${stopDuration || 'Stationary'})` : `🚚 Moving (${vSpeed} km/h)`}</span><br>
            <strong>Driver:</strong> ${loc.driverName}<br>
            <strong>Location:</strong> ${loc.locationName}
          </div>
        `;

      if (isIncrementalPoll && this.dashVehicleMarker && prevPos) {
        updateLiveVehicleMarkerInPlace(this.dashVehicleMarker, vPlate, vSpeed, isStopped, stopDuration, headingDeg, this.dashVehicleAnimState);
        this.dashVehicleMarker.setPopupContent(popupHtml);
        animateMarkerSmoothly(this.dashVehicleMarker, [prevPos.lat, prevPos.lng], [vLat, vLng], 3500, this.dashVehicleAnimState);
      } else {
        this.dashVehicleAnimState.lastIsStopped = isStopped;
        this.dashVehicleMarker = L.marker([vLat, vLng], { icon: truckIcon })
          .bindPopup(popupHtml)
          .addTo(this.dashMap);
      }
    }
  }

  startDashboardPolling(): void {
    this.stopDashboardPolling();
    this.dashPollSub = timer(5000, 5000).pipe(
      exhaustMap(() => {
        const activeTripNum = this.selectedTripNumber() ?? this.liveLocation()?.tripNumber;
        if (!activeTripNum || this.loading()) return EMPTY;
        return this.tripService.getLiveLocation(activeTripNum).pipe(
          catchError(() => EMPTY)
        );
      })
    ).subscribe((loc) => {
      if (loc) {
        const expectedTrip = this.selectedTripNumber();
        if (expectedTrip && loc.tripNumber !== expectedTrip) {
          return;
        }
        const prev = this.liveLocation();
        const unchanged =
          prev &&
          prev.tripNumber === loc.tripNumber &&
          prev.status === loc.status &&
          prev.currentLatitude === loc.currentLatitude &&
          prev.currentLongitude === loc.currentLongitude &&
          prev.speed === loc.speed &&
          prev.isCurrentlyStopped === loc.isCurrentlyStopped &&
          prev.milestone === loc.milestone &&
          (prev.roadCoordinates?.length ?? 0) === (loc.roadCoordinates?.length ?? 0) &&
          (prev.remainingRoadCoordinates?.length ?? 0) === (loc.remainingRoadCoordinates?.length ?? 0);

        if (!unchanged) {
          this.liveLocation.set(loc);
        }
        if (this.dashMap) {
          this.renderDashboardMapElements(loc, false);
        }
      }
    });
  }

  stopDashboardPolling(): void {
    if (this.dashPollSub) {
      this.dashPollSub.unsubscribe();
      this.dashPollSub = undefined;
    }
  }

  loadLiveTracking(tripNumber?: string): void {
    this.liveTrackingSub?.unsubscribe();
    if (!tripNumber) {
      this.selectedTripNumber.set(null);
      this.liveLocation.set(null);
      this.clearDashboardMapElements();
      return;
    }

    this.selectedTripNumber.set(tripNumber);
    this.liveTrackingSub = this.tripService.getLiveLocation(tripNumber).subscribe({
      next: (loc) => {
        if (this.selectedTripNumber() && tripNumber !== this.selectedTripNumber()) {
          return;
        }
        this.liveLocation.set(loc);
        if (loc && this.dashMap) {
          this.renderDashboardMapElements(loc);
        }
      },
      error: (err) => {
        if (this.selectedTripNumber() && tripNumber !== this.selectedTripNumber()) {
          return;
        }
        console.warn('Could not load live location for trip:', tripNumber, err);
        this.liveLocation.set(null);
        this.clearDashboardMapElements();
      }
    });
  }

  loadAllData(): void {
    this.loading.set(true);

    this.dashboardService.getStats().subscribe({
      next: (data) => this.stats.set(data),
      error: (err) => console.error('Error loading dashboard stats:', err)
    });

    this.tripService.getAll().subscribe({
      next: (data) => {
        const tripList = data || [];
        this.trips.set(tripList);
        this.loading.set(false);
        // Always show the first trip from Active Trips on the Live Tracking map
        const firstTrip = this.filteredTrips[0] || tripList[0];
        this.loadLiveTracking(firstTrip?.tripNumber);
      },
      error: () => {
        this.loading.set(false);
        this.loadLiveTracking(undefined);
      }
    });

    this.vehicleService.getAll().subscribe({
      next: (data) => this.vehicles.set(data || []),
      error: () => { }
    });

    this.driverService.getAll().subscribe({
      next: (data) => this.drivers.set(data || []),
      error: () => { }
    });
    this.trailerService.getAll().subscribe({
      next: (data) => this.trailers.set(data || []),
      error: () => { }
    });

    this.invoiceService.getAll().subscribe({
      next: (data) => this.invoices.set(data || []),
      error: () => { }
    });

    this.tripService.getLiveAlerts().subscribe({
      next: (liveAlerts) => {
        const mappedLive: AuditLog[] = (liveAlerts || []).map(a => ({
          id: a.id,
          tenantId: a.tenantId || '',
          siteId: a.siteId || '',
          userId: '',
          userName: a.userName || 'GPS Telematics',
          userEmail: '',
          action: a.action,
          module: a.module,
          details: a.details,
          timestamp: a.createdAt || new Date().toISOString()
        }));
        this.auditService.getAll().subscribe({
          next: (data) => {
            const seen = new Set(mappedLive.map(x => x.id));
            this.auditLogs.set([...mappedLive, ...(data || []).filter(l => !seen.has(l.id))]);
          },
          error: () => this.auditLogs.set(mappedLive)
        });
      },
      error: () => {
        this.auditService.getAll().subscribe({
          next: (data) => this.auditLogs.set(data || []),
          error: () => { }
        });
      }
    });

    this.billingService.getRates().subscribe({
      next: (data) => {
        this.configuredRatesList.set(data || []);
        this.updateCalculatedRate();
      },
      error: () => { }
    });

    if (this.authService.isSuperAdmin()) {
      this.dashboardService.getSuperAdminStats().subscribe({
        next: (data) => this.saData.set(data),
        error: (err) => console.error('Error loading Super Admin stats:', err)
      });
      this.tenantService.getAll().subscribe({
        next: (data) => this.tenants.set(data || []),
        error: () => { }
      });
      this.siteService.getAll().subscribe({
        next: (data) => this.sites.set(data || []),
        error: () => { }
      });
      this.userService.getAll().subscribe({
        next: (data) => this.users.set(data || []),
        error: () => { }
      });
    }
  }

  toggleViewSiteOperationalMode(): void {
    this.viewSiteOperationalMode.update(v => !v);
    setTimeout(() => {
      this.dashMap?.invalidateSize();
    }, 200);
  }

  onSuperAdminTenantChange(tId: string | null): void {
    this.authService.switchTenant(tId);
  }

  getActiveTenantsCount(): number {
    return this.tenants().filter(t => t.isActive !== false).length;
  }

  getFilteredTenants(): Tenant[] {
    const q = (this.tenantSearchQuery || '').toLowerCase().trim();
    if (!q) return this.tenants();
    return this.tenants().filter(t =>
      t.name.toLowerCase().includes(q) ||
      t.code.toLowerCase().includes(q) ||
      (t.contactEmail && t.contactEmail.toLowerCase().includes(q))
    );
  }

  getTenantSitesCount(tenantId: string): number {
    return this.sites().filter(s => s.tenantId === tenantId).length;
  }

  getTenantVehiclesCount(tenantId: string): number {
    return this.vehicles().filter(v => v.tenantId === tenantId).length;
  }

  getTenantActiveTripsCount(tenantId: string): number {
    return this.trips().filter(t => t.tenantId === tenantId && (t.status === 'In Transit' || t.status === 'On Route')).length;
  }

  toggleTransporterPreview(): void {
    this.transporterPreview.set(!this.transporterPreview());
  }

  // --- REAL COMPUTED KPI COUNTS (0 DUMMY DATA) ---
  getTotalTrucksCount(): number {
    return this.stats()?.totalVehicles ?? this.vehicles().length ?? 0;
  }

  getActiveVehiclesCount(): number {
    return this.stats()?.activeVehicles ?? this.vehicles().filter(v => v.status === 'Active').length ?? 0;
  }

  getMaintenanceVehiclesCount(): number {
    return this.stats()?.vehiclesInMaintenance ?? this.vehicles().filter(v => v.status === 'Maintenance').length ?? 0;
  }

  getIdleVehiclesCount(): number {
    const total = this.getTotalTrucksCount();
    const active = this.getActiveVehiclesCount();
    const maint = this.getMaintenanceVehiclesCount();
    return Math.max(0, total - active - maint);
  }

  getUtilizationPercent(): number {
    const total = this.getTotalTrucksCount();
    const active = this.getActiveVehiclesCount();
    if (total === 0) return 0;
    return Math.round((active / total) * 100);
  }

  getDonutDashArray(): string {
    const percent = this.getUtilizationPercent();
    const circumference = 282.74; // 2 * PI * 45
    const stroke = (percent / 100) * circumference;
    const gap = circumference - stroke;
    return `${stroke.toFixed(1)} ${gap.toFixed(1)}`;
  }

  getDonutOffset(): string {
    return '0';
  }

  getTotalDriversCount(): number {
    return this.stats()?.totalDrivers ?? this.drivers().length ?? 0;
  }

  getAvailableDriversCount(): number {
    return this.stats()?.availableDrivers ?? this.drivers().filter(d => d.status === 'Available').length ?? 0;
  }

  getActiveTripsCount(): number {
    return this.trips().filter(t =>
      t.status?.toLowerCase().includes('route') ||
      t.status?.toLowerCase().includes('transit') ||
      t.status?.toLowerCase() === 'active'
    ).length;
  }

  getCompletedTripsCount(): number {
    return this.trips().filter(t =>
      t.status?.toLowerCase().includes('complete') ||
      t.status?.toLowerCase().includes('deliver')
    ).length;
  }

  getDelayedTripsCount(): number {
    return this.trips().filter(t =>
      t.status?.toLowerCase().includes('delay')
    ).length;
  }

  getTotalEarnings(): number {
    return this.invoices()
      .filter(i => i.status?.toLowerCase() === 'paid' || i.status?.toLowerCase() === 'approved')
      .reduce((sum, inv) => sum + (inv.netPayable || 0), 0);
  }

  getOutwardTripsCount(): number {
    return this.trips().filter(t => t.origin?.toLowerCase().includes('cfs') || t.origin?.toLowerCase().includes('hub')).length;
  }

  getInwardTripsCount(): number {
    return this.trips().filter(t => t.destination?.toLowerCase().includes('cfs') || t.destination?.toLowerCase().includes('hub')).length;
  }

  get last7DaysLabels(): string[] {
    const labels: string[] = [];
    const now = new Date();
    for (let i = 6; i >= 0; i--) {
      const d = new Date(now);
      d.setDate(d.getDate() - i);
      labels.push(d.toLocaleDateString('en-GB', { day: 'numeric', month: 'short' }));
    }
    return labels;
  }

  getTripCountForDay(dayIdx: number): number {
    const targetDate = new Date();
    targetDate.setDate(targetDate.getDate() - (6 - dayIdx));
    const targetYMD = targetDate.toISOString().slice(0, 10);
    return this.trips().filter(t => {
      const tripDate = t.createdAt ? new Date(t.createdAt).toISOString().slice(0, 10) : '';
      return tripDate === targetYMD;
    }).length;
  }

  getTripFlowY(dayIdx: number): number {
    const count = this.getTripCountForDay(dayIdx);
    if (count === 0) return 115;
    return Math.max(15, 115 - (count * 25));
  }

  getTripFlowPath(): string {
    let path = `M 36 ${this.getTripFlowY(0)}`;
    for (let i = 1; i < 7; i++) {
      path += ` L ${36 + i * 45} ${this.getTripFlowY(i)}`;
    }
    return path;
  }

  getTripFlowAreaPath(): string {
    return `${this.getTripFlowPath()} L 306 115 L 36 115 Z`;
  }

  // --- TRIPS FILTERING & PAGINATION (BOUND TO REAL TRIPS) ---
  get filteredTrips(): Trip[] {
    if (!this.searchTripQuery.trim()) {
      return this.trips();
    }
    const q = this.searchTripQuery.toLowerCase();
    return this.trips().filter(t =>
      t.tripNumber?.toLowerCase().includes(q) ||
      t.origin?.toLowerCase().includes(q) ||
      t.destination?.toLowerCase().includes(q) ||
      t.vehiclePlate?.toLowerCase().includes(q) ||
      t.driverName?.toLowerCase().includes(q) ||
      t.milestone?.toLowerCase().includes(q) ||
      t.status?.toLowerCase().includes(q)
    );
  }

  get pagedTrips(): Trip[] {
    const start = (this.currentPage - 1) * this.rowsPerPage;
    return this.filteredTrips.slice(start, start + this.rowsPerPage);
  }

  getEndIndex(): number {
    return Math.min(this.currentPage * this.rowsPerPage, this.filteredTrips.length);
  }

  getTotalPages(): number {
    return Math.max(1, Math.ceil(this.filteredTrips.length / this.rowsPerPage));
  }

  getPageNumbers(): number[] {
    const total = this.getTotalPages();
    const pages: number[] = [];
    for (let i = 1; i <= Math.min(total, 5); i++) {
      pages.push(i);
    }
    return pages;
  }

  changePage(p: number): void {
    if (p >= 1 && p <= this.getTotalPages()) {
      this.currentPage = p;
    }
  }

  getStatusBadgeClass(status: string): string {
    const s = (status || '').toLowerCase();
    if (s.includes('transit') || s.includes('route')) return 'badge-in-transit';
    if (s.includes('gate') || s.includes('arrived')) return 'badge-gate-in';
    if (s.includes('delay')) return 'badge-delayed';
    if (s.includes('complete') || s.includes('deliver')) return 'badge-completed';
    return 'badge-in-transit';
  }

  // --- REAL ALERTS & AUDIT LOGS (Filtered for Important Operational Alerts Only) ---
  get recentAlerts(): AuditLog[] {
    const ignored = ['login', 'logout', 'switchsite', 'cleanstateinit', 'createdriverlogin', 'createtrip', 'updatetrip', 'deletetrip', 'completetrip', 'starttrip', 'accepttrip', 'accepttriprequest', 'createinvoice', 'recordpayment'];
    return this.auditLogs()
      .filter(l => {
        const a = (l.action || '').toLowerCase();
        const d = (l.details || '').toLowerCase();
        const m = (l.module || '').toLowerCase();
        if (m === 'auth' || m === 'navigation' || ignored.includes(a)) return false;
        return (
          a.includes('haltalert') ||
          a.includes('deviation') ||
          a.includes('reject') ||
          a.includes('delay') ||
          a.includes('breakdown') ||
          a.includes('geofence') ||
          a.includes('sos') ||
          a.includes('warning') ||
          a.includes('critical') ||
          a.includes('error') ||
          d.includes('long halt') ||
          d.includes('route deviation')
        );
      })
      .slice(0, 4);
  }

  getAlertIcon(action: string): string {
    const a = (action || '').toLowerCase();
    if (a.includes('deviation')) return '🚨';
    if (a.includes('delete') || a.includes('error') || a.includes('haltalert')) return '⚠️';
    return '✓';
  }

  getAlertIconBg(action: string): string {
    const a = (action || '').toLowerCase();
    if (a.includes('delete') || a.includes('error')) return 'alert-bg-amber';
    return 'alert-bg-green';
  }

  // --- STRICT ALLOCATION & DRIVER LOCATION ---
  getBusyDriverTrip(driverId?: string | null): any {
    if (!driverId) return null;
    return this.trips().find(t =>
      t.driverId === driverId &&
      ['assigned', 'scheduled', 'in transit', 'on route'].includes((t.status || '').toLowerCase())
    ) || null;
  }

  getBusyVehicleTrip(vehicleId?: string | null): any {
    if (!vehicleId) return null;
    return this.trips().find(t =>
      t.vehicleId === vehicleId &&
      ['assigned', 'scheduled', 'in transit', 'on route'].includes((t.status || '').toLowerCase())
    ) || null;
  }

  isOriginCfs(): boolean {
    const orig = (this.tripFormData.origin || '').toLowerCase();
    return orig.includes('cfs') || orig.includes('depot') || orig.includes('hub') || orig.includes('sarveshwar') || orig.includes('yard');
  }

  getDriverLocation(d: Driver): 'CFS' | 'Port' | 'On Route' {
    // 1. Check if driver is currently assigned to an active trip
    const activeTrip = this.trips().find(t =>
      (t.driverId === d.id || (t.driverName && t.driverName.toLowerCase() === d.fullName.toLowerCase())) &&
      ['assigned', 'scheduled', 'on route', 'in transit'].includes((t.status || '').toLowerCase())
    );
    if (activeTrip) {
      return 'On Route';
    }

    // 2. Check last completed trip destination
    const completedTrips = this.trips()
      .filter(t => (t.driverId === d.id || (t.driverName && t.driverName.toLowerCase() === d.fullName.toLowerCase())) && t.status?.toLowerCase() === 'completed')
      .sort((a, b) => new Date(b.createdAt || '').getTime() - new Date(a.createdAt || '').getTime());

    if (completedTrips.length > 0) {
      const lastDest = (completedTrips[0].destination || '').toLowerCase();
      if (lastDest.includes('port') || lastDest.includes('jnpt')) {
        return 'Port';
      }
      if (lastDest.includes('cfs') || lastDest.includes('depot') || lastDest.includes('yard') || lastDest.includes('hub')) {
        return 'CFS';
      }
    }

    // 3. Fallback based on driver name or site context
    const nameLower = (d.fullName || '').toLowerCase();
    if (nameLower.includes('ramesh') || nameLower.includes('port')) {
      return 'Port';
    }
    return 'CFS';
  }

  getDriverDisplayLabel(d: Driver): string {
    const loc = this.getDriverLocation(d);
    const originIsCfs = this.isOriginCfs();
    const isRecommended = (originIsCfs && loc === 'CFS') || (!originIsCfs && loc === 'Port');

    if (loc === 'CFS') {
      return `${d.fullName} (At CFS) 🟢${isRecommended ? ' ⭐ Recommended' : ''}`;
    } else if (loc === 'Port') {
      return `${d.fullName} (At Port) 📍${isRecommended ? ' ⭐ Recommended' : ''}`;
    } else {
      return `${d.fullName} (On Route) ⏳`;
    }
  }

  getSortedDriversForRoute(): Driver[] {
    const originIsCfs = this.isOriginCfs();
    const targetLoc = originIsCfs ? 'CFS' : 'Port';

    return [...this.drivers()].sort((a, b) => {
      const locA = this.getDriverLocation(a);
      const locB = this.getDriverLocation(b);
      const aMatches = locA === targetLoc ? 1 : 0;
      const bMatches = locB === targetLoc ? 1 : 0;
      return bMatches - aMatches;
    });
  }

  autoSelectRecommendedDriver(): void {
    const available = this.getSortedDriversForRoute().filter(d => !this.getBusyDriverTrip(d.id));
    if (available.length > 0) {
      const originIsCfs = this.isOriginCfs();
      const targetLoc = originIsCfs ? 'CFS' : 'Port';
      const bestMatch = available.find(d => this.getDriverLocation(d) === targetLoc);
      this.tripFormData.driverId = bestMatch ? bestMatch.id : available[0].id;
    } else {
      this.tripFormData.driverId = null;
    }
  }

  getRecommendedDriverName(): string | null {
    const available = this.getSortedDriversForRoute().filter(d => !this.getBusyDriverTrip(d.id));
    if (available.length > 0) {
      const originIsCfs = this.isOriginCfs();
      const targetLoc = originIsCfs ? 'CFS' : 'Port';
      const bestMatch = available.find(d => this.getDriverLocation(d) === targetLoc);
      return bestMatch ? bestMatch.fullName : null;
    }
    return null;
  }

  onOriginChange(): void {
    this.autoSelectRecommendedDriver();
  }

  // --- TRIP CREATION CONNECTED TO API (CUSTOM DESIGNED) ---
  selectTripType(type: 'CFS_PORT' | 'PORT_CFS'): void {
    this.tripFormData.tripType = type;
    if (!this.tripFormData.origin && !this.tripFormData.destination) {
      if (type === 'CFS_PORT') {
        this.tripFormData.origin = 'Sarveshwar Main Depot (CFS)';
        this.tripFormData.originLatitude = 18.9502;
        this.tripFormData.originLongitude = 72.9514;
        this.tripFormData.destination = 'JNPT Port Terminal 4';
        this.tripFormData.destinationLatitude = 18.9496;
        this.tripFormData.destinationLongitude = 72.9525;
      } else {
        this.tripFormData.origin = 'JNPT Port Terminal 4';
        this.tripFormData.originLatitude = 18.9496;
        this.tripFormData.originLongitude = 72.9525;
        this.tripFormData.destination = 'Sarveshwar Main Depot (CFS)';
        this.tripFormData.destinationLatitude = 18.9502;
        this.tripFormData.destinationLongitude = 72.9514;
      }
    }
    this.originSuggestions = [];
    this.destinationSuggestions = [];
    this.autoSelectRecommendedDriver();
  }

  swapRoute(): void {
    const temp = this.tripFormData.origin;
    this.tripFormData.origin = this.tripFormData.destination;
    this.tripFormData.destination = temp;

    const tempLat = this.tripFormData.originLatitude;
    const tempLng = this.tripFormData.originLongitude;
    this.tripFormData.originLatitude = this.tripFormData.destinationLatitude;
    this.tripFormData.originLongitude = this.tripFormData.destinationLongitude;
    this.tripFormData.destinationLatitude = tempLat;
    this.tripFormData.destinationLongitude = tempLng;

    this.originSuggestions = [];
    this.destinationSuggestions = [];
    this.tripFormData.tripType = this.tripFormData.tripType === 'CFS_PORT' ? 'PORT_CFS' : 'CFS_PORT';
    this.autoSelectRecommendedDriver();
  }

  generateTripNumber(): void {
    const randomSeq = String(Math.floor(100000 + Math.random() * 900000)).slice(0, 6);
    this.tripFormData.tripNumber = `TRD-2026-${randomSeq}`;
  }

  openCreateTripModal(): void {
    const now = new Date();
    const yyyy = now.getFullYear();
    const mm = String(now.getMonth() + 1).padStart(2, '0');
    const dd = String(now.getDate()).padStart(2, '0');
    const hh = String(now.getHours()).padStart(2, '0');
    const min = String(now.getMinutes()).padStart(2, '0');

    const randomSeq = String(Math.floor(100000 + Math.random() * 900000)).slice(0, 6);
    this.originSuggestions = [];
    this.destinationSuggestions = [];
    this.tripFormData = {
      tripType: 'CFS_PORT',
      tripNumber: `TRD-${yyyy}-${randomSeq}`,
      tripDate: `${yyyy}-${mm}-${dd}`,
      tripTime: `${hh}:${min}`,
      origin: '',
      destination: '',
      originLatitude: undefined,
      originLongitude: undefined,
      destinationLatitude: undefined,
      destinationLongitude: undefined,
      vehicleId: this.vehicles().length ? this.vehicles()[0].id : null,
      driverId: null,
      trailerId: null,
      containerNumber: '',
      containerSize: '40ft Reefer',
      commodityType: 'Fresh Grapes (Export)',
      targetTempC: 2.0,
      sealNumber: '',
      basePrice: undefined,
      isRateFetched: false,
      rateNote: '',
      milestone: 'Trip Assigned',
      status: 'Assigned'
    };
    this.autoSelectRecommendedDriver();
    this.updateCalculatedRate();
    this.showCreateTripModal = true;
  }

  updateCalculatedRate(): void {
    const orig = (this.tripFormData.origin || '').trim().toLowerCase();
    const dest = (this.tripFormData.destination || '').trim().toLowerCase();
    const sz = this.tripFormData.containerSize || '40 ft';

    if (!orig && !dest) {
      this.tripFormData.basePrice = undefined;
      this.tripFormData.isRateFetched = false;
      this.tripFormData.rateNote = 'Select Origin & Destination to calculate freight rate';
      return;
    }

    const rates = this.configuredRatesList();
    const matched = rates.find(r =>
      r.origin && r.destination &&
      (r.origin.toLowerCase().includes(orig) || orig.includes(r.origin.toLowerCase())) &&
      (r.destination.toLowerCase().includes(dest) || dest.includes(r.destination.toLowerCase())) &&
      (!r.containerSize || r.containerSize.trim() === sz.trim())
    );

    let dist = 45;
    if (this.tripFormData.originLatitude && this.tripFormData.destinationLatitude && this.tripFormData.originLongitude && this.tripFormData.destinationLongitude) {
      dist = this.calculateDistanceKm(
        this.tripFormData.originLatitude,
        this.tripFormData.originLongitude,
        this.tripFormData.destinationLatitude,
        this.tripFormData.destinationLongitude
      );
    } else if (matched && matched.distanceKm > 0) {
      dist = matched.distanceKm;
    }

    if (matched) {
      const perKm = (matched as any).ratePerKm && (matched as any).ratePerKm > 0 ? (matched as any).ratePerKm : (sz === '20 ft' ? 25 : 35);
      const computed = Math.round(dist * perKm);
      this.tripFormData.basePrice = Math.max((matched as any).minBaseFare || 0, computed);
      this.tripFormData.isRateFetched = true;
      this.tripFormData.rateNote = `Configured route tariff (₹${perKm}/km × ${Math.round(dist)} km = ₹${this.tripFormData.basePrice})`;
    } else {
      const perKm = sz === '20 ft' ? 25 : 35;
      const computed = Math.round(dist * perKm);
      this.tripFormData.basePrice = Math.max(3000, computed);
      this.tripFormData.isRateFetched = true;
      this.tripFormData.rateNote = `Standard distance tariff (₹${perKm}/km × ${Math.round(dist)} km = ₹${this.tripFormData.basePrice})`;
    }
  }

  private calculateDistanceKm(lat1: number, lon1: number, lat2: number, lon2: number): number {
    const R = 6371;
    const dLat = (lat2 - lat1) * Math.PI / 180;
    const dLon = (lon2 - lon1) * Math.PI / 180;
    const a =
      Math.sin(dLat / 2) * Math.sin(dLat / 2) +
      Math.cos(lat1 * Math.PI / 180) * Math.cos(lat2 * Math.PI / 180) *
      Math.sin(dLon / 2) * Math.sin(dLon / 2);
    const c = 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a));
    return Math.max(15, Math.round(R * c * 1.3));
  }

  submitCreateTrip(): void {
    if (!this.tripFormData.origin || !this.tripFormData.origin.trim() || !this.tripFormData.destination || !this.tripFormData.destination.trim()) {
      alert('Please enter both Origin and Destination locations.');
      return;
    }

    this.submittingTrip = true;
    let departureIso = new Date().toISOString();
    if (this.tripFormData.tripDate && this.tripFormData.tripTime) {
      try {
        departureIso = new Date(`${this.tripFormData.tripDate}T${this.tripFormData.tripTime}:00`).toISOString();
      } catch {
        departureIso = new Date().toISOString();
      }
    }

    if (!this.tripFormData.vehicleId || !this.tripFormData.driverId) {
      this.submittingTrip = false;
      alert('Strict Allocation: Please select both an available Vehicle and an available Driver.');
      return;
    }
    if (this.getBusyVehicleTrip(this.tripFormData.vehicleId) || this.getBusyDriverTrip(this.tripFormData.driverId)) {
      this.submittingTrip = false;
      alert('Strict Allocation: The selected Driver or Vehicle is already assigned to an active trip.');
      return;
    }

    const payload: any = {
      tripNumber: this.tripFormData.tripNumber,
      origin: this.tripFormData.origin,
      destination: this.tripFormData.destination,
      originLatitude: this.tripFormData.originLatitude,
      originLongitude: this.tripFormData.originLongitude,
      destinationLatitude: this.tripFormData.destinationLatitude,
      destinationLongitude: this.tripFormData.destinationLongitude,
      vehicleId: this.tripFormData.vehicleId,
      trailerId: this.tripFormData.trailerId || undefined,
      driverId: this.tripFormData.driverId,
      containerNumber: this.tripFormData.containerNumber,
      containerSize: this.tripFormData.containerSize || '40ft Reefer',
      commodityType: this.tripFormData.commodityType || undefined,
      targetTempC: this.tripFormData.targetTempC != null ? Number(this.tripFormData.targetTempC) : undefined,
      sealNumber: this.tripFormData.sealNumber,
      customRate: this.tripFormData.basePrice && this.tripFormData.basePrice > 0 ? this.tripFormData.basePrice : undefined,
      milestone: 'Trip Assigned',
      status: 'Assigned',
      departureTime: departureIso,
      estimatedArrival: new Date(Date.now() + 4 * 3600 * 1000).toISOString()
    };

    if (this.authService.activeSiteId()) {
      payload.siteId = this.authService.activeSiteId();
    } else if (this.authService.authorizedSites().length) {
      payload.siteId = this.authService.authorizedSites()[0].id;
    }

    this.tripService.create(payload).subscribe({
      next: () => {
        this.submittingTrip = false;
        this.showCreateTripModal = false;
        alert(`Trip ${payload.tripNumber} dispatched successfully!`);
        this.loadAllData();
      },
      error: (err) => {
        this.submittingTrip = false;
        alert(err.error?.message || 'Failed to dispatch trip.');
      }
    });
  }

  onViewTrip(trip: Trip): void {
    if (!trip) return;
    this.loadLiveTracking(trip.tripNumber);
    this.startDashboardPolling();
    const mapElement = document.getElementById('dashboard-live-map');
    if (mapElement) {
      mapElement.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
    }
  }

  openTripMenu(trip: Trip): void {
    const action = prompt(`Actions for Trip ${trip.tripNumber}:\n1. View Details\n2. Delete Trip\n\nEnter 1 or 2:`, '1');
    if (action === '2') {
      if (confirm(`Delete Trip ${trip.tripNumber}?`)) {
        this.tripService.delete(trip.id).subscribe({
          next: () => {
            alert('Trip deleted successfully.');
            this.loadAllData();
          },
          error: (err) => alert(err.error?.message || 'Failed to delete trip.')
        });
      }
    } else if (action === '1') {
      this.onViewTrip(trip);
    }
  }

  exportSiteData(): void {
    alert('Exporting site analytics report...');
  }

  getSiteContextName(): string {
    const desc = this.stats()?.scopeDescription;
    if (desc && desc.includes('Site:')) {
      const parts = desc.split('•');
      return parts[0].replace('Site:', '').trim();
    }
    if (desc) return desc;
    if (this.authService.activeSite()) {
      return `${this.authService.activeSite()!.name} (${this.authService.activeSite()!.code})`;
    }
    return this.authService.isSuperAdmin() ? 'Global Overview (All Sites)' : 'All Operating Sites in Scope';
  }

  getShipmentStatusClass(status: string): string {
    switch (status?.toLowerCase()) {
      case 'intransit': return 'status-delivered';
      case 'delivered': return 'status-delivered';
      default: return 'status-delivered';
    }
  }
}
