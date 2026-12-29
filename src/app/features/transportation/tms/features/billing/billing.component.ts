import { Component, inject, OnInit, OnDestroy, signal, computed } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import * as L from 'leaflet';
import { Subscription, Subject, of } from 'rxjs';
import { debounceTime, switchMap, catchError } from 'rxjs/operators';
import { AuthService } from '../../core/services/auth.service';
import { BillingService, TripService } from '../../core/services/api.services';
import { PlaceSuggestion } from '../../core/models/models';

export interface ConfiguredTripRate {
  id: string;
  origin: string;
  destination: string;
  movementType?: string;
  vehicleType: string;
  containerSize: string;
  distanceKm: number;
  ratePerKm?: number;
  minBaseFare?: number;
  baseRate: number;
  status: string;
  createdAt?: string;
}

export interface UninvoicedTrip {
  id: string;
  tripId: string;
  tripType: string;
  movementType?: string;
  origin: string;
  destination: string;
  vehicleType: string;
  containerSize: string;
  containerNumber?: string;
  sealNumber?: string;
  vehiclePlate?: string;
  driverName?: string;
  driverPhone?: string;
  driverLicense?: string;
  distanceKm: number;
  ratePerKm?: number;
  tripDate: string;
  rate: number;
  amount: number;
  basePrice?: number;
  additionalCharges?: number;
  totalAmount?: number;
  status: string;
  milestone?: string;
  completedAt?: string;
  selected?: boolean;
}

export interface FreightInvoiceHistoryItem {
  id: string;
  invoiceNumber: string;
  tripNumber: string;
  route: string;
  vehiclePlate?: string;
  driverName?: string;
  driverPhone?: string;
  driverLicense?: string;
  baseFreight: number;
  tollFuelAdvance: number;
  detentionCharges?: number;
  netPayable: number;
  totalDistanceKm?: number;
  taxAmount?: number;
  grandTotal?: number;
  tripCount?: number;
  sacCode?: string;
  gstRate?: number;
  gstType?: string;
  cgstAmount?: number;
  sgstAmount?: number;
  igstAmount?: number;
  isRcm?: boolean;
  customerGstin?: string;
  transporterGstin?: string;
  placeOfSupply?: string;
  eWayBillNumber?: string;
  containerNumbers?: string;
  sealNumbers?: string;
  status: string;
  createdAt: string;
  amountInWords?: string;
  trips?: any[];
}

@Component({
  selector: 'app-transporter-billing',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="tp-billing-viewport">
      
      <!-- TOP 5 KPI CARDS (MATCHING EXACT DESIGN, CLEAN WHITE BACKGROUND, SOFT ICONS, LIVE API DATA) -->
      <div class="kpi-grid">
        
        <!-- 1. Configured Trip Rates -->
        <div class="kpi-card">
          <div class="kpi-icon-wrap blue">
            <!-- Road / Highway Icon -->
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2">
              <path stroke-linecap="round" stroke-linejoin="round" d="M9 3L5 21M15 3l4 18M12 4v3m0 5v3m0 5v1" />
            </svg>
          </div>
          <div class="kpi-content">
            <div class="kpi-title">Configured Trip Rates</div>
            <div class="kpi-value-row">
              <span class="kpi-number">{{ configuredRatesCount() }}</span>
              <div class="kpi-trend">
                <span class="trend-val">&uarr; +20%</span>
                <span class="trend-label">vs. last month</span>
              </div>
            </div>
          </div>
        </div>

        <!-- 2. Uninvoiced Trips -->
        <div class="kpi-card">
          <div class="kpi-icon-wrap blue">
            <!-- Clipboard / Checklist Icon -->
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2">
              <path stroke-linecap="round" stroke-linejoin="round" d="M9 5H7a2 2 0 00-2 2v12a2 2 0 002 2h10a2 2 0 002-2V7a2 2 0 00-2-2h-2M9 5a2 2 0 002 2h2a2 2 0 002-2M9 5a2 2 0 012-2h2a2 2 0 012 2" />
            </svg>
          </div>
          <div class="kpi-content">
            <div class="kpi-title">Uninvoiced Trips</div>
            <div class="kpi-value-row">
              <span class="kpi-number">{{ uninvoicedTripsCount() }}</span>
              <div class="kpi-trend">
                <span class="trend-val orange">&uarr; +8%</span>
                <span class="trend-label">vs. last month</span>
              </div>
            </div>
          </div>
        </div>

        <!-- 3. Unbilled Amount -->
        <div class="kpi-card">
          <div class="kpi-icon-wrap green">
            ₹
          </div>
          <div class="kpi-content">
            <div class="kpi-title">Unbilled Amount</div>
            <div class="kpi-value-row">
              <span class="kpi-number">₹ {{ totalUnbilledAmount() | number:'1.0-0' }}</span>
              <div class="kpi-trend">
                <span class="trend-val">&uarr; +15%</span>
                <span class="trend-label">vs. last month</span>
              </div>
            </div>
          </div>
        </div>

        <!-- 4. Invoices Generated -->
        <div class="kpi-card">
          <div class="kpi-icon-wrap blue">
            <!-- Receipt / Document Icon -->
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2">
              <path stroke-linecap="round" stroke-linejoin="round" d="M9 12h6m-6 4h6m2 5H7a2 2 0 01-2-2V5a2 2 0 012-2h5.586a1 1 0 01.707.293l5.414 5.414a1 1 0 01.293.707V19a2 2 0 01-2 2z" />
            </svg>
          </div>
          <div class="kpi-content">
            <div class="kpi-title">Invoices Generated</div>
            <div class="kpi-value-row">
              <span class="kpi-number">{{ invoicesGeneratedCount() }}</span>
              <div class="kpi-trend">
                <span class="trend-val">&uarr; +20%</span>
                <span class="trend-label">vs. last month</span>
              </div>
            </div>
          </div>
        </div>

        <!-- 5. Payments Received -->
        <div class="kpi-card">
          <div class="kpi-icon-wrap amber">
            <!-- Coins Icon -->
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2">
              <ellipse cx="12" cy="6" rx="8" ry="3"></ellipse>
              <path d="M4 6v6c0 1.66 3.58 3 8 3s8-1.34 8-3V6"></path>
              <path d="M4 12v6c0 1.66 3.58 3 8 3s8-1.34 8-3v-6"></path>
            </svg>
          </div>
          <div class="kpi-content">
            <div class="kpi-title">Payments Received</div>
            <div class="kpi-value-row">
              <span class="kpi-number">₹ {{ paymentsReceived() | number:'1.0-0' }}</span>
              <div class="kpi-trend">
                <span class="trend-val">&uarr; +18%</span>
                <span class="trend-label">vs. last month</span>
              </div>
            </div>
          </div>
        </div>
      </div>

      <!-- NAVIGATION TABS (MATCHING EXACT ICONS AND CLEAN BOTTOM-LINE DESIGN) -->
      <div class="nav-tabs-bar">
        <button 
          (click)="setTab('rates')" 
          [class.active]="activeTab() === 'rates'"
          class="nav-tab-btn">
          <svg fill="none" viewBox="0 0 24 24" stroke="currentColor" stroke-width="2">
            <path stroke-linecap="round" stroke-linejoin="round" d="M9 3L5 21M15 3l4 18M12 4v3m0 5v3m0 5v1" />
          </svg>
          Trip Rates
        </button>

        <button 
          (click)="setTab('uninvoiced')" 
          [class.active]="activeTab() === 'uninvoiced'"
          class="nav-tab-btn">
          <svg fill="none" viewBox="0 0 24 24" stroke="currentColor" stroke-width="2">
            <circle cx="12" cy="12" r="9"></circle>
            <circle cx="12" cy="12" r="4"></circle>
          </svg>
          Uninvoiced Trips
        </button>

        <button 
          (click)="setTab('history')" 
          [class.active]="activeTab() === 'history'"
          class="nav-tab-btn">
          <svg fill="none" viewBox="0 0 24 24" stroke="currentColor" stroke-width="2">
            <path stroke-linecap="round" stroke-linejoin="round" d="M12 8v4l3 3m6-3a9 9 0 11-18 0 9 9 0 0118 0z" />
          </svg>
          Invoice History
        </button>
      </div>

      <!-- ================= INVOICE HISTORY FULL-VIEW TAB ================= -->
      <div *ngIf="activeTab() === 'history'" class="billing-card" style="margin-bottom: 1.5rem;">
        <div class="card-header-bar">
          <div class="header-info-group">
            <div class="header-icon">
              <svg width="18" height="18" fill="none" viewBox="0 0 24 24" stroke="currentColor" stroke-width="2">
                <path stroke-linecap="round" stroke-linejoin="round" d="M12 8v4l3 3m6-3a9 9 0 11-18 0 9 9 0 0118 0z" />
              </svg>
            </div>
            <div class="header-texts">
              <h3>Freight Invoice Settlement History</h3>
              <p>Historical freight settlement records and audit logs generated from completed consignments.</p>
            </div>
          </div>
          <button (click)="setTab('rates')" class="btn-secondary-white">
            &larr; Back to Billing Dashboard
          </button>
        </div>

        <div class="table-container">
          <table class="billing-table">
            <thead>
              <tr>
                <th>Invoice #</th>
                <th>Generated Date</th>
                <th>Route Scope</th>
                <th>Consignment Trips</th>
                <th style="text-align: right;">Base Freight</th>
                <th style="text-align: right;">Net Payable</th>
                <th style="text-align: center;">Settlement Status</th>
                <th style="text-align: center;">Action</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngIf="loadingInvoices()" style="text-align: center;">
                <td colspan="8" style="padding: 2rem; color: #94a3b8;">Loading freight invoice history from database...</td>
              </tr>
              <tr *ngIf="!loadingInvoices() && invoicesList().length === 0" style="text-align: center;">
                <td colspan="8" style="padding: 2.5rem; color: #94a3b8;">
                  <div style="display: flex; flex-direction: column; align-items: center; gap: 6px;">
                    <span style="font-size: 24px;">🧾</span>
                    <strong style="color: #475569;">No generated invoices found</strong>
                    <span style="font-size: 11px;">Select completed trips and generate an invoice to start your billing history.</span>
                  </div>
                </td>
              </tr>
              <tr *ngFor="let inv of invoicesList()">
                <td class="mono-id">{{ inv.invoiceNumber }}</td>
                <td style="color: #64748b;">{{ inv.createdAt | date:'mediumDate' }}</td>
                <td class="bold-title">{{ inv.route }}</td>
                <td style="font-family: monospace; font-size: 11px; color: #475569;">{{ inv.tripNumber }}</td>
                <td style="text-align: right; font-family: monospace;">₹ {{ inv.baseFreight | number:'1.0-0' }}</td>
                <td style="text-align: right; font-family: monospace; font-weight: 700; color: #0f172a;">₹ {{ inv.netPayable | number:'1.0-0' }}</td>
                <td style="text-align: center;">
                  <span class="badge-status">
                    <span class="status-dot"></span>
                    {{ inv.status }}
                  </span>
                </td>
                <td style="text-align: center;">
                  <div style="display: flex; gap: 8px; justify-content: center; align-items: center;">
                    <button (click)="viewInvoiceSlip(inv)" style="color: #2563eb; font-weight: 600; cursor: pointer; border: none; background: transparent; font-size: 12px;">
                      View / Print
                    </button>
                    <button *ngIf="!isInvoicePaid(inv)" (click)="openPaymentModal(inv)" style="color: #16a34a; font-weight: 600; cursor: pointer; border: 1px solid #bbf7d0; background: #f0fdf4; padding: 2px 8px; border-radius: 4px; font-size: 11px;">
                      Record Payment
                    </button>
                    <span *ngIf="isInvoicePaid(inv)" style="color: #16a34a; font-size: 11px; font-weight: 600;">✓ Settled</span>
                  </div>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <!-- ================= 4-PANEL DASHBOARD (ROW 1 & ROW 2) ================= -->
      <div *ngIf="activeTab() !== 'history'">
        
        <!-- ================= ROW 1: CONFIGURED TRIP RATES (LEFT) & CREATE AD HOC TRIP (RIGHT) ================= -->
        <div class="billing-grid-row">
          
          <!-- PANEL 1: CONFIGURED TRIP RATES TABLE (8 COLS / ~65%) -->
          <div class="billing-card">
            <!-- Header Toolbar -->
            <div class="card-header-bar">
              <div class="header-info-group">
                <div class="header-icon">
                  <svg width="18" height="18" fill="none" viewBox="0 0 24 24" stroke="currentColor" stroke-width="2">
                    <path stroke-linecap="round" stroke-linejoin="round" d="M9 12h6m-6 4h6m2 5H7a2 2 0 01-2-2V5a2 2 0 012-2h5.586a1 1 0 01.707.293l5.414 5.414a1 1 0 01.293.707V19a2 2 0 01-2 2z" />
                  </svg>
                </div>
                <div class="header-texts">
                  <h3>Configured Trip Rates</h3>
                  <p>Manage base rates for standard routes. These rates are used to price completed trips for invoicing.</p>
                </div>
              </div>

              <!-- Search & Action Buttons -->
              <div class="header-actions-group">
                <div style="position: relative; display: flex; align-items: center;">
                  <svg style="position: absolute; left: 8px; width: 14px; height: 14px; color: #94a3b8; pointer-events: none;" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                    <path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M21 21l-6-6m2-5a7 7 0 11-14 0 7 7 0 0114 0z" />
                  </svg>
                  <input 
                    type="text" 
                    [(ngModel)]="rateSearch"
                    (input)="onRateSearchChange()"
                    placeholder="Search by origin, destination, or route..." 
                    style="padding: 6px 10px 6px 28px; width: 240px; font-size: 11px; border: 1px solid #cbd5e1; border-radius: 8px; background: #ffffff;" />
                </div>

                <button (click)="openAddRateModal()" class="btn-primary-blue">
                  <span>+</span>
                  <span>Add Rate</span>
                </button>

                <button (click)="importRatesAlert()" class="btn-secondary-white">
                  <svg width="14" height="14" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                    <path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M4 16v1a3 3 0 003 3h10a3 3 0 003-3v-1m-4-4l-4 4m0 0l-4-4m4 4V4" />
                  </svg>
                  <span>Import Rates</span>
                </button>

                <button (click)="refreshRates()" title="Refresh Rates" style="padding: 6px 8px; border: 1px solid #cbd5e1; background: #ffffff; border-radius: 8px; color: #64748b; cursor: pointer;">
                  <svg width="14" height="14" fill="currentColor" viewBox="0 0 20 20">
                    <path d="M10 6a2 2 0 110-4 2 2 0 010 4zM10 12a2 2 0 110-4 2 2 0 010 4zM10 18a2 2 0 110-4 2 2 0 010 4z" />
                  </svg>
                </button>
              </div>
            </div>

            <!-- Table (Populated from Live Database API) -->
            <div class="table-container">
              <table class="billing-table">
                <thead>
                  <tr>
                    <th style="width: 36px;">#</th>
                    <th class="sortable">Origin &#8645;</th>
                    <th class="sortable">Destination &#8645;</th>
                    <th class="sortable">Movement Type &#8645;</th>
                    <th class="sortable">Vehicle Type &#8645;</th>
                    <th class="sortable">Container Size &#8645;</th>
                    <th class="sortable">Distance (KM) &#8645;</th>
                    <th class="sortable">Rate / KM (₹) &#8645;</th>
                    <th class="sortable">Base Rate (₹) &#8645;</th>
                    <th class="sortable">Status &#8645;</th>
                    <th style="text-align: center;">Actions</th>
                  </tr>
                </thead>
                <tbody>
                  <tr *ngIf="loadingRates()" style="text-align: center;">
                    <td colspan="10" style="padding: 1.5rem; color: #94a3b8;">Loading trip rates from database...</td>
                  </tr>
                  <tr *ngIf="!loadingRates() && filteredRates().length === 0" style="text-align: center;">
                    <td colspan="10" style="padding: 2.5rem; color: #94a3b8;">
                      <div style="display: flex; flex-direction: column; align-items: center; gap: 6px;">
                        <span style="font-size: 24px;">📋</span>
                        <strong style="color: #475569;">No configured trip rates found</strong>
                        <span style="font-size: 11px;">Click <strong>+ Add Rate</strong> or <strong>Import Rates</strong> to configure route tariffs.</span>
                      </div>
                    </td>
                  </tr>
                  <tr *ngFor="let r of paginatedRates(); let idx = index">
                    <td style="color: #94a3b8; font-family: monospace; font-size: 11px;">{{ (ratesPage() - 1) * ratesPageSize() + idx + 1 }}</td>
                    <td class="bold-title">{{ r.origin }}</td>
                    <td class="bold-title">{{ r.destination }}</td>
                    <td>
                      <span [ngClass]="getMovementTypeClass(r.origin, r.destination, r.movementType)">
                        {{ getMovementTypeLabel(r.origin, r.destination, r.movementType) }}
                      </span>
                    </td>
                    <td>{{ r.vehicleType }}</td>
                    <td>{{ r.containerSize }}</td>
                    <td>{{ r.distanceKm }} km</td>
                    <td style="color: #2563eb; font-weight: 600;">₹ {{ (r.ratePerKm || 35) | number }} / km</td>
                    <td class="amount-cell">₹ {{ r.baseRate | number }}</td>
                    <td>
                      <span class="badge-status">
                        <span class="status-dot"></span>
                        Active
                      </span>
                    </td>
                    <td style="text-align: center;">
                      <button (click)="openRateActions(r)" style="color: #94a3b8; background: transparent; border: none; cursor: pointer; padding: 4px;">
                        <svg width="14" height="14" fill="currentColor" viewBox="0 0 20 20">
                          <path d="M10 6a2 2 0 110-4 2 2 0 010 4zM10 12a2 2 0 110-4 2 2 0 010 4zM10 18a2 2 0 110-4 2 2 0 010 4z" />
                        </svg>
                      </button>
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>

            <!-- Table Footer with Pagination -->
            <div class="table-footer-bar">
              <div>
                Showing {{ getRatesStartIndex() }} to {{ getRatesEndIndex() }} of {{ filteredRates().length }} rates
              </div>
              <div class="pagination-controls">
                <div class="page-btn-group">
                  <button (click)="goToRatesPage(ratesPage() - 1)" [disabled]="ratesPage() === 1">&lt;</button>
                  <button (click)="goToRatesPage(1)" [class.active-page]="ratesPage() === 1">1</button>
                  <button *ngIf="totalRatesPages() >= 2" (click)="goToRatesPage(2)" [class.active-page]="ratesPage() === 2">2</button>
                  <button *ngIf="totalRatesPages() >= 3" (click)="goToRatesPage(3)" [class.active-page]="ratesPage() === 3">3</button>
                  <button *ngIf="totalRatesPages() >= 4" (click)="goToRatesPage(4)" [class.active-page]="ratesPage() === 4">4</button>
                  <span *ngIf="totalRatesPages() > 5" style="padding: 0 4px; color: #94a3b8;">...</span>
                  <button *ngIf="totalRatesPages() >= 5" (click)="goToRatesPage(totalRatesPages())" [class.active-page]="ratesPage() === totalRatesPages()">{{ totalRatesPages() }}</button>
                  <button (click)="goToRatesPage(ratesPage() + 1)" [disabled]="ratesPage() >= totalRatesPages()">&gt;</button>
                </div>
                <div class="rows-per-page">
                  <span>Rows per page:</span>
                  <select [(ngModel)]="ratesPageSizeVal" (change)="onRatesPageSizeChange()">
                    <option [value]="6">6</option>
                    <option [value]="12">12</option>
                    <option [value]="24">24</option>
                  </select>
                </div>
              </div>
            </div>
          </div>

        </div>

        <!-- ================= ROW 2: UNINVOICED TRIPS ================= -->
        <div class="billing-grid-row">
          
          <!-- PANEL 3: UNINVOICED TRIPS TABLE (8 COLS / ~65%) -->
          <div class="billing-card">
            <!-- Header with Search & Filter Controls -->
            <div class="card-header-bar">
              <div class="header-info-group">
                <div class="header-icon">
                  <svg width="18" height="18" fill="none" viewBox="0 0 24 24" stroke="currentColor" stroke-width="2">
                    <path stroke-linecap="round" stroke-linejoin="round" d="M9 12h6m-6 4h6m2 5H7a2 2 0 01-2-2V5a2 2 0 012-2h5.586a1 1 0 01.707.293l5.414 5.414a1 1 0 01.293.707V19a2 2 0 01-2 2z" />
                  </svg>
                </div>
                <div class="header-texts">
                  <h3>Uninvoiced Trips</h3>
                  <p>Select completed trips, apply the configured base rates, and generate freight invoices.</p>
                </div>
              </div>

              <!-- Filter Bar (Matching Screenshot) -->
              <div class="header-actions-group">
                <div style="position: relative; display: flex; align-items: center;">
                  <svg style="position: absolute; left: 8px; width: 14px; height: 14px; color: #94a3b8; pointer-events: none;" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                    <path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M21 21l-6-6m2-5a7 7 0 11-14 0 7 7 0 0114 0z" />
                  </svg>
                  <input 
                    type="text" 
                    [(ngModel)]="uninvoicedSearch"
                    (input)="onTripSearchChange()"
                    placeholder="Search by trip ID, origin, destinat..." 
                    style="padding: 6px 10px 6px 28px; width: 210px; font-size: 11px; border: 1px solid #cbd5e1; border-radius: 8px; background: #ffffff;" />
                </div>

                <select [(ngModel)]="statusFilter" (change)="onStatusFilterChange()" style="padding: 6px 8px; font-size: 11px; border: 1px solid #cbd5e1; border-radius: 8px; background: #ffffff; color: #334155;">
                  <option value="all">All Completed Trips</option>
                  <option value="Completed">Completed</option>
                  <option value="Ready">Ready</option>
                </select>

                <select [(ngModel)]="containerFilter" (change)="onContainerFilterChange()" style="padding: 6px 8px; font-size: 11px; border: 1px solid #cbd5e1; border-radius: 8px; background: #ffffff; color: #334155;">
                  <option value="all">All Container Sizes</option>
                  <option value="40 ft">40 ft</option>
                  <option value="20 ft">20 ft</option>
                </select>

                <button 
                  type="button" 
                  (click)="openInvoiceModal()"
                  [disabled]="selectedTripsCount() === 0"
                  class="btn-secondary-white" 
                  style="font-size: 11px; padding: 5px 10px; display: flex; align-items: center; gap: 4px;">
                  <svg width="13" height="13" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                    <path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M15 12a3 3 0 11-6 0 3 3 0 016 0z" />
                    <path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M2.458 12C3.732 7.943 7.523 5 12 5c4.478 0 8.268 2.943 9.542 7-1.274 4.057-5.064 7-9.542 7-4.477 0-8.268-2.943-9.542-7z" />
                  </svg>
                  <span>Preview ({{ selectedTripsCount() }})</span>
                </button>

                <button 
                  type="button" 
                  (click)="generateInvoice()"
                  [disabled]="selectedTripsCount() === 0 || isGenerating()"
                  class="btn-primary-blue" 
                  style="font-size: 11px; padding: 6px 14px; display: flex; align-items: center; gap: 5px;"
                  [style.opacity]="selectedTripsCount() === 0 ? '0.6' : '1'"
                  [style.cursor]="selectedTripsCount() === 0 ? 'not-allowed' : 'pointer'">
                  <svg width="13" height="13" fill="none" viewBox="0 0 24 24" stroke="currentColor">
                    <path stroke-linecap="round" stroke-linejoin="round" stroke-width="2" d="M9 12h6m-6 4h6m2 5H7a2 2 0 01-2-2V5a2 2 0 012-2h5.586a1 1 0 01.707.293l5.414 5.414a1 1 0 01.293.707V19a2 2 0 01-2 2z" />
                  </svg>
                  <span>{{ isGenerating() ? 'Generating...' : (selectedTripsCount() > 0 ? ('Generate Invoice (' + selectedTripsCount() + ' Trips - ₹' + (totalSelectedAmount() | number:'1.0-0') + ')') : 'Select Trips to Generate Invoice') }}</span>
                </button>
              </div>
            </div>

            <!-- Table with Checkboxes -->
            <div class="table-container">
              <table class="billing-table">
                <thead>
                  <tr>
                    <th style="width: 36px;">
                      <input 
                        type="checkbox" 
                        [checked]="isAllSelected()" 
                        (change)="toggleSelectAll($event)"
                        style="cursor: pointer;" />
                    </th>
                    <th style="width: 32px;">#</th>
                    <th class="sortable">Trip ID &#8645;</th>
                    <th class="sortable">Trip Date &#8645;</th>
                    <th class="sortable">Origin &#8645;</th>
                    <th class="sortable">Destination &#8645;</th>
                    <th class="sortable">Movement Type &#8645;</th>
                    <th class="sortable">Vehicle / Container &#8645;</th>
                    <th class="sortable">Distance (KM) &#8645;</th>
                    <th class="sortable">Rate / KM (₹) &#8645;</th>
                    <th class="sortable">Amount (₹) &#8645;</th>
                    <th class="sortable">Status &#8645;</th>
                  </tr>
                </thead>
                <tbody>
                  <tr *ngIf="loadingTrips()" style="text-align: center;">
                    <td colspan="12" style="padding: 1.5rem; color: #94a3b8;">Loading completed uninvoiced trips from database...</td>
                  </tr>
                  <tr *ngIf="!loadingTrips() && filteredUninvoicedTrips().length === 0" style="text-align: center;">
                    <td colspan="12" style="padding: 2.5rem; color: #94a3b8;">
                      <div style="display: flex; flex-direction: column; align-items: center; gap: 6px;">
                        <span style="font-size: 24px;">🚛</span>
                        <strong style="color: #475569;">No uninvoiced completed trips found</strong>
                        <span style="font-size: 11px;">Trips completed by fleet drivers will appear here ready for freight invoicing.</span>
                      </div>
                    </td>
                  </tr>
                  <tr *ngFor="let t of paginatedTrips(); let idx = index" [class.row-selected]="t.selected" (click)="onTripSelectChange(t, { target: { checked: !t.selected } })" style="cursor: pointer;">
                    <td (click)="$event.stopPropagation()">
                      <input 
                        type="checkbox" 
                        [checked]="t.selected" 
                        (change)="onTripSelectChange(t, $event)"
                        style="cursor: pointer;" />
                    </td>
                    <td style="color: #94a3b8; font-family: monospace; font-size: 11px;">{{ (tripsPage() - 1) * tripsPageSize() + idx + 1 }}</td>
                    <td class="mono-id">{{ t.tripId }}</td>
                    <td style="color: #64748b; white-space: nowrap;">{{ t.tripDate }}</td>
                    <td class="bold-title">{{ t.origin }}</td>
                    <td class="bold-title">{{ t.destination }}</td>
                    <td>
                      <span [ngClass]="getMovementTypeClass(t.origin, t.destination, t.movementType)">
                        {{ getMovementTypeLabel(t.origin, t.destination, t.movementType) }}
                      </span>
                    </td>
                    <td>{{ t.vehicleType }} / {{ t.containerSize }}</td>
                    <td>{{ t.distanceKm | number }} km</td>
                    <td style="font-family: monospace; color: #2563eb; font-weight: 600;">₹ {{ (t.ratePerKm || 35) | number }} / km</td>
                    <td class="amount-cell">₹ {{ t.amount | number }}</td>
                    <td>
                      <span class="badge-status">
                        <span class="status-dot"></span>
                        Completed
                      </span>
                    </td>
                  </tr>
                </tbody>
              </table>
            </div>

            <!-- Table Footer with Pagination -->
            <div class="table-footer-bar">
              <div>
                Showing {{ getTripsStartIndex() }} to {{ getTripsEndIndex() }} of {{ filteredUninvoicedTrips().length }} completed trips
              </div>
              <div class="pagination-controls">
                <div class="page-btn-group">
                  <button (click)="goToTripsPage(tripsPage() - 1)" [disabled]="tripsPage() === 1">&lt;</button>
                  <button (click)="goToTripsPage(1)" [class.active-page]="tripsPage() === 1">1</button>
                  <button *ngIf="totalTripsPages() >= 2" (click)="goToTripsPage(2)" [class.active-page]="tripsPage() === 2">2</button>
                  <button *ngIf="totalTripsPages() >= 3" (click)="goToTripsPage(3)" [class.active-page]="tripsPage() === 3">3</button>
                  <button *ngIf="totalTripsPages() >= 4" (click)="goToTripsPage(4)" [class.active-page]="tripsPage() === 4">4</button>
                  <button *ngIf="totalTripsPages() >= 5" (click)="goToTripsPage(5)" [class.active-page]="tripsPage() === 5">5</button>
                  <button *ngIf="totalTripsPages() >= 6" (click)="goToTripsPage(6)" [class.active-page]="tripsPage() === 6">6</button>
                  <button (click)="goToTripsPage(tripsPage() + 1)" [disabled]="tripsPage() >= totalTripsPages()">&gt;</button>
                </div>
                <div class="rows-per-page">
                  <span>Rows per page:</span>
                  <select [(ngModel)]="tripsPageSizeVal" (change)="onTripsPageSizeChange()">
                    <option [value]="6">6</option>
                    <option [value]="12">12</option>
                    <option [value]="24">24</option>
                  </select>
                </div>
              </div>
            </div>
          </div>

        </div>

      </div>

      <!-- ADD TRIP RATE MODAL -->
      <div *ngIf="showAddRateModal()" class="modal-backdrop">
        <div class="modal-dialog-box" style="overflow: visible;">
          <div class="modal-head">
            <h3>Add Configurable Route Rate</h3>
            <button (click)="showAddRateModal.set(false)" class="close-btn">&times;</button>
          </div>

          <form (ngSubmit)="saveNewRate()">
            <!-- Quick Corridor Route Selectors -->
            <div style="margin-bottom: 12px; padding: 8px 10px; background: #f8fafc; border: 1px solid #e2e8f0; border-radius: 6px;">
              <div style="font-size: 11px; font-weight: 700; color: #475569; margin-bottom: 6px; text-transform: uppercase; letter-spacing: 0.05em;">
                Quick Route Corridors (Click to Auto-fill):
              </div>
              <div style="display: flex; flex-wrap: wrap; gap: 6px;">
                <button type="button" (click)="selectQuickRateRoute('Pune CFS', 'JNPT Port', 162)" 
                        style="padding: 4px 8px; background: #ffffff; border: 1px solid #cbd5e1; border-radius: 4px; font-size: 11px; color: #1e293b; cursor: pointer; display: flex; align-items: center; gap: 4px;"
                        [style.background]="newRate.origin === 'Pune CFS' && newRate.destination === 'JNPT Port' ? '#dbeafe' : '#ffffff'"
                        [style.borderColor]="newRate.origin === 'Pune CFS' && newRate.destination === 'JNPT Port' ? '#2563eb' : '#cbd5e1'">
                  <span>📍</span> <strong>Pune CFS ➔ JNPT Port</strong> (162 KM)
                </button>
                <button type="button" (click)="selectQuickRateRoute('JNPT Port', 'Pune CFS', 162)" 
                        style="padding: 4px 8px; background: #ffffff; border: 1px solid #cbd5e1; border-radius: 4px; font-size: 11px; color: #1e293b; cursor: pointer; display: flex; align-items: center; gap: 4px;"
                        [style.background]="newRate.origin === 'JNPT Port' && newRate.destination === 'Pune CFS' ? '#dbeafe' : '#ffffff'"
                        [style.borderColor]="newRate.origin === 'JNPT Port' && newRate.destination === 'Pune CFS' ? '#2563eb' : '#cbd5e1'">
                  <span>📍</span> <strong>JNPT Port ➔ Pune CFS</strong> (162 KM)
                </button>
                <button type="button" (click)="selectQuickRateRoute('Mumbai Yard', 'JNPT Port', 45)" 
                        style="padding: 4px 8px; background: #ffffff; border: 1px solid #cbd5e1; border-radius: 4px; font-size: 11px; color: #1e293b; cursor: pointer; display: flex; align-items: center; gap: 4px;"
                        [style.background]="newRate.origin === 'Mumbai Yard' && newRate.destination === 'JNPT Port' ? '#dbeafe' : '#ffffff'"
                        [style.borderColor]="newRate.origin === 'Mumbai Yard' && newRate.destination === 'JNPT Port' ? '#2563eb' : '#cbd5e1'">
                  <span>📍</span> <strong>Mumbai Yard ➔ JNPT</strong> (45 KM)
                </button>
              </div>
            </div>

            <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 10px;">
              <div class="form-input-group" style="position: relative;">
                <div style="display: flex; justify-content: space-between; align-items: center; margin-bottom: 4px;">
                  <label style="margin: 0;">Origin *</label>
                  <button type="button" (click)="openRateMapPicker('origin')" style="background: none; border: none; color: #2563eb; font-size: 11px; font-weight: 700; cursor: pointer; padding: 0;">
                    📍 Pin on Map
                  </button>
                </div>
                <div class="input-with-icon">
                  <span class="icon-prefix">📍</span>
                  <input type="text" 
                         [ngModel]="newRate.origin" 
                         (input)="onRateOriginInput($any($event.target).value)" 
                         (focus)="onRateOriginFocus()"
                         (blur)="clearRateSuggestions()"
                         name="origin" 
                         required 
                         autocomplete="off"
                         placeholder="e.g. Pune CFS, JNPT Port..." 
                         style="padding-right: 28px;" />
                  <div *ngIf="isSearchingRateOrigin" style="position: absolute; right: 8px; top: 50%; transform: translateY(-50%);">
                    <div class="spinner-small"></div>
                  </div>
                </div>

                <!-- Suggestions dropdown -->
                <div *ngIf="rateOriginSuggestions.length > 0" class="place-suggestions-dropdown">
                  <div class="dropdown-header">
                    <span>Suggested Origins</span>
                    <span style="color: #2563eb; font-weight: 500;">Click to select</span>
                  </div>
                  <div *ngFor="let p of rateOriginSuggestions" 
                       (mousedown)="selectRateOriginPlace(p)" 
                       class="place-suggestion-item">
                    <div class="place-icon">📍</div>
                    <div class="place-info">
                      <div class="place-name" style="white-space: normal;">{{ p.name }}</div>
                      <div class="place-desc" style="white-space: normal; word-break: break-word;">{{ p.description }}</div>
                    </div>
                    <span class="place-coords">{{ p.latitude | number:'1.2-2' }}, {{ p.longitude | number:'1.2-2' }}</span>
                  </div>
                </div>
              </div>

              <div class="form-input-group" style="position: relative;">
                <div style="display: flex; justify-content: space-between; align-items: center; margin-bottom: 4px;">
                  <label style="margin: 0;">Destination *</label>
                  <button type="button" (click)="openRateMapPicker('destination')" style="background: none; border: none; color: #2563eb; font-size: 11px; font-weight: 700; cursor: pointer; padding: 0;">
                    📍 Pin on Map
                  </button>
                </div>
                <div class="input-with-icon">
                  <span class="icon-prefix">📍</span>
                  <input type="text" 
                         [ngModel]="newRate.destination" 
                         (input)="onRateDestinationInput($any($event.target).value)" 
                         (focus)="onRateDestinationFocus()"
                         (blur)="clearRateSuggestions()"
                         name="destination" 
                         required 
                         autocomplete="off"
                         placeholder="e.g. JNPT Port, Nhava Sheva..." 
                         style="padding-right: 28px;" />
                  <div *ngIf="isSearchingRateDestination" style="position: absolute; right: 8px; top: 50%; transform: translateY(-50%);">
                    <div class="spinner-small"></div>
                  </div>
                </div>

                <!-- Suggestions dropdown -->
                <div *ngIf="rateDestinationSuggestions.length > 0" class="place-suggestions-dropdown">
                  <div class="dropdown-header">
                    <span>Suggested Destinations</span>
                    <span style="color: #2563eb; font-weight: 500;">Click to select</span>
                  </div>
                  <div *ngFor="let p of rateDestinationSuggestions" 
                       (mousedown)="selectRateDestinationPlace(p)" 
                       class="place-suggestion-item">
                    <div class="place-icon">📍</div>
                    <div class="place-info">
                      <div class="place-name" style="white-space: normal;">{{ p.name }}</div>
                      <div class="place-desc" style="white-space: normal; word-break: break-word;">{{ p.description }}</div>
                    </div>
                    <span class="place-coords">{{ p.latitude | number:'1.2-2' }}, {{ p.longitude | number:'1.2-2' }}</span>
                  </div>
                </div>
              </div>
            </div>

            <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 10px;">
              <div class="form-input-group">
                <label>Vehicle Type *</label>
                <select [(ngModel)]="newRate.vehicleType" name="vehicleType">
                  <option value="Truck">Truck</option>
                  <option value="Trailer">Trailer</option>
                </select>
              </div>
              <div class="form-input-group">
                <label>Container Size *</label>
                <select [(ngModel)]="newRate.containerSize" (change)="onRateContainerSizeChange()" name="containerSize">
                  <option value="20 ft">20 ft (₹25/KM default)</option>
                  <option value="40 ft">40 ft (₹35/KM default)</option>
                  <option value="40 ft HC">40 ft HC (₹35/KM default)</option>
                </select>
              </div>
            </div>

            <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 10px;">
              <div class="form-input-group">
                <label>Distance (KM) *</label>
                <div class="input-with-icon">
                  <span class="icon-prefix">🛣️</span>
                  <input type="number" [(ngModel)]="newRate.distanceKm" (input)="onRateDistanceChange()" name="distanceKm" required placeholder="162" />
                </div>
              </div>
              <div class="form-input-group">
                <label>Rate per KM (₹/KM) *</label>
                <div class="input-with-icon">
                  <span class="icon-prefix" style="font-weight: 700;">₹</span>
                  <input type="number" [(ngModel)]="newRate.ratePerKm" (input)="onRatePerKmChange()" name="ratePerKm" required placeholder="35" />
                </div>
              </div>
            </div>

            <!-- Dynamic Tariff Highlight Banner -->
            <div *ngIf="newRate.distanceKm && newRate.distanceKm > 0" style="padding: 10px 12px; background: #f0fdf4; border: 1px solid #bbf7d0; border-radius: 6px; margin-top: 8px; margin-bottom: 8px; font-size: 12px; color: #166534;">
              <div style="display: flex; justify-content: space-between; align-items: center;">
                <span>Tariff: <strong style="color: #15803d;">₹{{ newRate.ratePerKm || 35 }} / KM</strong> ({{ newRate.containerSize || '40 ft' }})</span>
                <span style="font-weight: 700; font-size: 13px; color: #14532d;">Est. Fare: ₹{{ (newRate.baseRate || 0) | number }}</span>
              </div>
              <div style="font-size: 11px; color: #16a34a; margin-top: 3px;">
                {{ newRate.distanceKm }} KM × ₹{{ newRate.ratePerKm || 35 }}/KM = ₹{{ ((newRate.distanceKm || 0) * (newRate.ratePerKm || 35)) | number }}
              </div>
            </div>

            <div style="display: flex; align-items: center; justify-content: flex-end; gap: 8px; margin-top: 1rem; padding-top: 0.75rem; border-top: 1px solid #f1f5f9;">
              <button type="button" (click)="showAddRateModal.set(false)" class="btn-secondary-white slate-text">Cancel</button>
              <button type="submit" class="btn-primary-blue">Save Rate to Database</button>
            </div>
          </form>
        </div>
      </div>

      <!-- INTERACTIVE DROP PIN MAP PICKER MODAL FOR RATE CONFIG -->
      <div *ngIf="showRateMapPicker" class="modal-backdrop" style="z-index: 1200;">
        <div class="modal-dialog-box" style="width: 92vw; max-width: 820px; padding: 0; overflow: hidden; display: flex; flex-direction: column;">
          <div class="modal-head" style="padding: 12px 16px; border-bottom: 1px solid #e2e8f0; margin: 0;">
            <div>
              <h3 style="margin: 0; font-size: 15px;">📍 Drop Pin on Map ({{ rateMapPickerTarget === 'origin' ? 'Rate Origin' : 'Rate Destination' }})</h3>
              <p style="margin: 2px 0 0 0; font-size: 11px; color: #64748b;">Search a place, click anywhere on the map, or drag the red pin</p>
            </div>
            <button type="button" (click)="closeRateMapPicker()" class="close-btn">&times;</button>
          </div>

          <div style="padding: 8px 14px; background: #f8fafc; border-bottom: 1px solid #e2e8f0; display: flex; align-items: center; justify-content: space-between; gap: 8px; flex-wrap: wrap;">
            <button type="button" (click)="toggleRatePickerLayer()" class="btn-secondary-white" style="font-size: 12px; padding: 5px 10px;">
              {{ isRatePickerSatellite ? '🛰️ Satellite View' : '🗺️ Street Map' }}
            </button>

            <div style="position: relative; display: flex; align-items: center; gap: 6px; flex: 1; max-width: 400px; min-width: 220px;">
              <input type="text"
                     [(ngModel)]="ratePickerSearchQuery"
                     (ngModelChange)="onRatePickerSearchInput($event)"
                     (keydown.enter)="searchAndFlyRatePicker()"
                     placeholder="Search address or paste lat, lng..."
                     style="font-size: 12px; padding: 5px 8px; border: 1px solid #cbd5e1; border-radius: 6px; width: 100%;" />
              <button type="button" (click)="searchAndFlyRatePicker()" class="btn-primary-blue" style="font-size: 12px; padding: 5px 12px;">
                Fly
              </button>
              <div *ngIf="ratePickerSuggestions.length > 0"
                   style="position: absolute; top: 100%; left: 0; right: 0; margin-top: 4px; background: #ffffff; border: 1px solid #cbd5e1; border-radius: 8px; box-shadow: 0 12px 24px rgba(0,0,0,0.18); max-height: 240px; overflow-y: auto; z-index: 2000;">
                <div *ngFor="let p of ratePickerSuggestions"
                     (mousedown)="selectRatePickerPlace(p)"
                     style="padding: 8px 10px; border-bottom: 1px solid #f1f5f9; cursor: pointer; font-size: 12px;">
                  <div style="font-weight: 600; color: #0f172a;">📍 {{ p.name }}</div>
                  <div style="font-size: 11px; color: #64748b; line-height: 1.3;">{{ p.description }}</div>
                </div>
              </div>
            </div>
          </div>

          <div style="position: relative; width: 100%; height: 420px;">
            <div id="rate-location-picker-map" style="width: 100%; height: 100%;"></div>
            <div style="position: absolute; bottom: 12px; left: 12px; background: rgba(15, 23, 42, 0.9); color: #ffffff; padding: 6px 12px; border-radius: 8px; font-size: 12px; z-index: 1000; display: flex; align-items: center; gap: 8px;">
              <span style="width: 8px; height: 8px; border-radius: 50%; background: #4ade80; display: inline-block;"></span>
              <span><strong>Lat:</strong> {{ ratePickerLat | number:'1.6-6' }}</span>
              <span style="opacity: 0.4;">|</span>
              <span><strong>Lng:</strong> {{ ratePickerLng | number:'1.6-6' }}</span>
            </div>
          </div>

          <div style="padding: 12px 16px; border-top: 1px solid #e2e8f0; display: flex; justify-content: space-between; align-items: center; gap: 12px; background: #ffffff;">
            <div style="font-size: 12px; color: #334155; flex: 1; min-width: 0;">
              <strong>Selected:</strong> {{ ratePickerAddress || 'Click map to drop pin' }}
            </div>
            <div style="display: flex; gap: 8px; flex-shrink: 0;">
              <button type="button" (click)="closeRateMapPicker()" class="btn-secondary-white slate-text">Cancel</button>
              <button type="button" (click)="confirmRateMapPicker()" class="btn-primary-blue">Confirm Location Pin</button>
            </div>
          </div>
        </div>
      </div>

      <!-- INVOICE PREVIEW MODAL / PDF PRINT SLIP (INDIAN GST & CUSTOMS COMPLIANT) -->
      <div *ngIf="showInvoicePreviewModal()" class="modal-backdrop">
        <div class="modal-dialog-box invoice-modal-container">
          <div class="modal-head">
            <div style="display: flex; align-items: center; gap: 8px;">
              <div style="width: 32px; height: 32px; border-radius: 8px; background: #eff6ff; color: #2563eb; display: flex; align-items: center; justify-content: center; font-weight: 700;">🧾</div>
              <div>
                <h3 style="margin: 0; font-size: 15px;">Goods Transport Tax Invoice (GTA)</h3>
                <p style="margin: 2px 0 0 0; font-size: 11px; color: #64748b;">Statutory GST Invoice & Customs Port/CFS Delivery Statement</p>
              </div>
            </div>
            <button (click)="showInvoicePreviewModal.set(false)" class="close-btn">&times;</button>
          </div>

          <!-- Printable Invoice Body -->
          <div id="printable-invoice" class="printable-invoice-card">
            
            <!-- Header Section -->
            <div style="display: flex; justify-content: space-between; align-items: flex-start; border-bottom: 2px solid #2563eb; padding-bottom: 0.75rem; margin-bottom: 0.75rem;">
              <div>
                <div style="font-size: 17px; font-weight: 900; color: #1e3a8a; letter-spacing: 0.02em;">SARVESHWAR LOGISTIC SERVICES</div>
                <div style="font-size: 10.5px; color: #475569;">Fleet Linehaul & Port CFS Bonded Logistics</div>
                <div style="font-size: 10.5px; color: #64748b; margin-top: 2px;">JNPT Freight Terminal Corridor, Nhava Sheva / Pune CFS</div>
                <div style="font-size: 11px; font-weight: 700; color: #0f172a; margin-top: 4px;">
                  GSTIN: <span style="font-family: monospace; color: #2563eb;">27AABCS9821R1ZM</span> &nbsp;|&nbsp; State Code: 27 (MH) &nbsp;|&nbsp; PAN: <span style="font-family: monospace;">AABCS9821R</span>
                </div>
              </div>
              <div style="text-align: right;">
                <div style="display: inline-block; background: #eff6ff; color: #1d4ed8; font-weight: 800; font-size: 10px; padding: 2px 8px; border-radius: 4px; border: 1px solid #bfdbfe; margin-bottom: 4px;">
                  TAX INVOICE (RULE 46 / GTA)
                </div>
                <div style="font-size: 13px; font-weight: 800; color: #0f172a;">INVOICE: #{{ activeInvoiceSlip()?.invoiceNumber || ('INV-2026-' + randomInvNum) }}</div>
                <div style="font-size: 11px; color: #64748b;">Date: {{ (activeInvoiceSlip()?.createdAt | date:'dd MMM yyyy') || currentDate }}</div>
                <div style="font-size: 10.5px; color: #64748b;">Place of Supply: <strong>{{ activeInvoiceSlip()?.placeOfSupply || '27 - Maharashtra' }}</strong></div>
                <div style="font-size: 10.5px; color: #64748b;">E-Way Bill: <strong style="font-family: monospace;">{{ activeInvoiceSlip()?.ewayBillNumber || ewayBillNum() }}</strong></div>
              </div>
            </div>

            <!-- DRIVER & VEHICLE OPERATIONAL BANNER (PROMINENTLY FEATURED) -->
            <div style="background: linear-gradient(135deg, #f0fdf4 0%, #eff6ff 100%); border: 1.5px solid #bfdbfe; border-radius: 8px; padding: 10px 14px; margin-bottom: 10px; display: grid; grid-template-columns: 1.2fr 1fr; gap: 14px;">
              <div>
                <div style="font-size: 9.5px; font-weight: 800; color: #1e40af; text-transform: uppercase; letter-spacing: 0.05em; display: flex; align-items: center; gap: 5px;">
                  <span>🚛</span> <span>TRIP OPERATING FLEET DRIVER</span>
                </div>
                <div style="font-size: 14px; font-weight: 800; color: #0f172a; margin-top: 2px; display: flex; align-items: center; gap: 8px;">
                  <span>{{ activeInvoiceSlip()?.driverName || 'Ramesh Kumar' }}</span>
                  <span style="font-size: 10px; background: #dbeafe; color: #1d4ed8; font-weight: 700; padding: 1px 6px; border-radius: 4px;">Trip In-Charge</span>
                </div>
                <div style="font-size: 10.5px; color: #475569; margin-top: 3px;">
                  Phone: <strong style="font-family: monospace; color: #1e293b;">{{ activeInvoiceSlip()?.driverPhone || '+91 98231 44520' }}</strong>
                  &nbsp;|&nbsp; DL: <strong style="font-family: monospace; color: #1e293b;">{{ activeInvoiceSlip()?.driverLicense || 'MH-14-2018-009842' }}</strong>
                </div>
              </div>
              <div style="border-left: 1px solid #bfdbfe; padding-left: 14px;">
                <div style="font-size: 9.5px; font-weight: 800; color: #1e40af; text-transform: uppercase; letter-spacing: 0.05em; display: flex; align-items: center; gap: 5px;">
                  <span>🚚</span> <span>VEHICLE DISPATCH & ROUTE</span>
                </div>
                <div style="font-size: 12px; font-weight: 700; color: #0f172a; margin-top: 2px;">
                  Plate No: <span style="font-family: monospace; color: #1d4ed8; background: #ffffff; padding: 1px 6px; border-radius: 4px; border: 1px solid #cbd5e1; font-weight: 800;">{{ activeInvoiceSlip()?.vehiclePlate || 'MH-14FG' }}</span>
                  &nbsp;<span style="font-size: 10.5px; color: #64748b;">({{ activeInvoiceSlip()?.vehicleType || 'Truck / Trailer' }})</span>
                </div>
                <div style="font-size: 10.5px; color: #475569; margin-top: 3px;">
                  Route: <strong style="color: #0f172a;">{{ activeInvoiceSlip()?.route || 'Pune CFS ➔ JNPT Port' }}</strong>
                </div>
              </div>
            </div>

            <!-- Parties Grid -->
            <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 12px; background: #f8fafc; border: 1px solid #e2e8f0; border-radius: 6px; padding: 8px 12px; margin-bottom: 10px;">
              <div>
                <div style="font-size: 9.5px; font-weight: 700; color: #64748b; text-transform: uppercase;">Billed To / Consignor:</div>
                <div style="font-size: 12px; font-weight: 700; color: #0f172a;">Prosper Infotech Logistics & EXIM Hub</div>
                <div style="font-size: 10px; color: #64748b;">Pimple Saudagar / Kokane Chowk, Pune, MH - 411027</div>
                <div style="font-size: 10.5px; color: #0f172a; font-weight: 600; margin-top: 2px;">
                  GSTIN: <span style="font-family: monospace;">{{ activeInvoiceSlip()?.customerGstin || customerGstin() }}</span>
                </div>
              </div>
              <div style="border-left: 1px solid #e2e8f0; padding-left: 12px;">
                <div style="font-size: 9.5px; font-weight: 700; color: #64748b; text-transform: uppercase;">Statutory Details:</div>
                <div style="font-size: 10.5px; color: #334155;">Service: <strong>Goods Transport Agency (GTA)</strong></div>
                <div style="font-size: 10.5px; color: #334155;">SAC Code: <strong>{{ activeInvoiceSlip()?.sacCode || '9965' }}</strong></div>
                <div style="font-size: 10.5px; color: #334155;">
                  Tax Payable under RCM: 
                  <strong [style.color]="activeInvoiceSlip()?.isRcm ? '#d97706' : '#16a34a'">
                    {{ activeInvoiceSlip()?.isRcm ? 'YES (Sec 9(3) - Recipient Liable)' : 'NO (Forward Charge)' }}
                  </strong>
                </div>
              </div>
            </div>

            <!-- Line Items Table Wrapper -->
            <div class="invoice-table-wrapper">
              <table class="invoice-slip-table">
                <colgroup>
                  <col style="width: 28px;">
                  <col style="width: 82px;">
                  <col style="width: 120px;">
                  <col style="width: auto;">
                  <col style="width: 92px;">
                  <col style="width: 88px;">
                  <col style="width: 65px;">
                  <col style="width: 68px;">
                  <col style="width: 78px;">
                </colgroup>
                <thead>
                  <tr>
                    <th style="text-align: center;">#</th>
                    <th>Trip ID</th>
                    <th>Operating Driver</th>
                    <th>Route & Movement</th>
                    <th>Vehicle / Size</th>
                    <th>Container / Seal</th>
                    <th style="text-align: right;">Distance</th>
                    <th style="text-align: right;">Rate / KM</th>
                    <th style="text-align: right;">Freight (₹)</th>
                  </tr>
                </thead>
                <tbody>
                  <!-- If multi-trip from selection -->
                  <ng-container *ngIf="activeInvoiceSlip()?.trips && activeInvoiceSlip().trips.length > 0">
                    <tr *ngFor="let item of activeInvoiceSlip().trips; let i = index">
                      <td style="text-align: center; color: #64748b;">{{ i + 1 }}</td>
                      <td class="mono-id" style="font-weight: 600; color: #2563eb;">{{ item.tripId }}</td>
                      <td>
                        <div style="font-weight: 700; color: #1e3a8a;">{{ item.driverName || activeInvoiceSlip()?.driverName || 'Ramesh Kumar' }}</div>
                        <div style="font-size: 9px; color: #64748b;">DL: {{ item.driverLicense || activeInvoiceSlip()?.driverLicense || 'MH-14-2018-009842' }}</div>
                      </td>
                      <td style="word-break: break-word;">
                        <div style="font-weight: 600; color: #0f172a; line-height: 1.35; margin-bottom: 3px;">{{ item.origin }} &rarr; {{ item.destination }}</div>
                        <span [ngClass]="getMovementTypeClass(item.origin, item.destination, item.movementType)" style="font-size: 8.5px; padding: 1px 5px; border-radius: 3px; display: inline-block;">
                          {{ getMovementTypeLabel(item.origin, item.destination, item.movementType) }}
                        </span>
                      </td>
                      <td style="color: #475569;">
                        <div style="font-weight: 600;">{{ item.vehiclePlate || activeInvoiceSlip()?.vehiclePlate || 'MH-14FG' }}</div>
                        <span style="font-size: 9.5px; color: #64748b;">{{ item.containerSize || '40 ft' }}</span>
                      </td>
                      <td style="font-family: monospace; font-size: 9.5px;">
                        <div style="font-weight: 600; color: #334155;">{{ item.containerNumber || 'MSKU-481920' }}</div>
                        <div style="color: #64748b;">Seal: {{ item.sealNumber || 'IN-SEAL-8891' }}</div>
                      </td>
                      <td style="text-align: right; white-space: nowrap;">{{ item.distanceKm }} KM</td>
                      <td style="text-align: right; color: #2563eb; font-weight: 600; white-space: nowrap;">₹ {{ (item.ratePerKm || 35) | number }}/KM</td>
                      <td style="text-align: right; font-weight: 700; color: #0f172a; white-space: nowrap;">₹ {{ (item.totalAmount || item.amount) | number }}</td>
                    </tr>
                  </ng-container>

                  <!-- Single summary row if opened from history -->
                  <ng-container *ngIf="!activeInvoiceSlip()?.trips || activeInvoiceSlip().trips.length === 0">
                    <tr>
                      <td style="text-align: center; color: #64748b;">1</td>
                      <td class="mono-id" style="font-weight: 600; color: #2563eb;">{{ activeInvoiceSlip()?.tripNumber || 'TRP-2026-1222' }}</td>
                      <td>
                        <div style="font-weight: 700; color: #1e3a8a;">{{ activeInvoiceSlip()?.driverName || 'Ramesh Kumar' }}</div>
                        <div style="font-size: 9px; color: #64748b;">DL: {{ activeInvoiceSlip()?.driverLicense || 'MH-14-2018-009842' }}</div>
                      </td>
                      <td style="word-break: break-word;">
                        <div style="font-weight: 600; color: #0f172a; line-height: 1.35;">{{ activeInvoiceSlip()?.route }}</div>
                      </td>
                      <td style="color: #475569;">
                        <div style="font-weight: 600;">{{ activeInvoiceSlip()?.vehiclePlate || 'MH-14FG' }}</div>
                        <span style="font-size: 9.5px; color: #64748b;">40 ft</span>
                      </td>
                      <td style="font-family: monospace; font-size: 9.5px;">
                        <div style="font-weight: 600; color: #334155;">{{ activeInvoiceSlip()?.containerNumbers || 'MSKU-481920' }}</div>
                        <div style="color: #64748b;">Seal: {{ activeInvoiceSlip()?.sealNumbers || 'IN-SEAL-8891' }}</div>
                      </td>
                      <td style="text-align: right; white-space: nowrap;">{{ activeInvoiceSlip()?.totalDistanceKm || 162 }} KM</td>
                      <td style="text-align: right; color: #2563eb; font-weight: 600; white-space: nowrap;">₹ {{ (activeInvoiceSlip()?.totalDistanceKm ? (activeInvoiceSlip().baseFreight / activeInvoiceSlip().totalDistanceKm) : 35) | number:'1.0-0' }}/KM</td>
                      <td style="text-align: right; font-weight: 700; color: #0f172a; white-space: nowrap;">₹ {{ activeInvoiceSlip()?.baseFreight | number }}</td>
                    </tr>
                  </ng-container>
                </tbody>
              </table>
            </div>

            <!-- Calculation and Taxes Box -->
            <div style="display: flex; justify-content: space-between; align-items: flex-start; border-top: 1.5px solid #cbd5e1; padding-top: 10px; gap: 16px;">
              <div style="flex: 1; font-size: 10px; color: #64748b; min-width: 0;">
                <p style="margin: 0 0 3px 0; font-weight: 700; color: #334155;">Amount Chargeable (in words):</p>
                <p style="margin: 0 0 8px 0; font-weight: 800; color: #1e3a8a; font-size: 11px; background: #f8fafc; padding: 6px 10px; border-radius: 4px; border: 1px solid #e2e8f0; word-break: break-word;">
                  {{ activeInvoiceSlip()?.amountInWords || numberToIndianWords(activeInvoiceSlip()?.netPayable || 0) }}
                </p>
                <p style="margin: 0 0 2px 0;"><strong>Declaration & GTA Carriage Terms:</strong></p>
                <p style="margin: 0 0 2px 0;">1. We hereby certify that the particulars given above are true and correct.</p>
                <p style="margin: 0 0 2px 0;">2. Goods covered under Carriage by Road Act, 2007. Transported in good condition under intact seal.</p>
                <p style="margin: 0;">3. Subject to Pune jurisdiction only.</p>
              </div>

              <div style="width: 290px; flex-shrink: 0; font-size: 11px;">
                <div style="display: flex; justify-content: space-between; color: #64748b; margin-bottom: 3px;">
                  <span>Taxable Base Freight:</span>
                  <strong style="color: #0f172a;">₹ {{ (activeInvoiceSlip()?.baseFreight || 0) | number }}</strong>
                </div>

                <div *ngIf="(activeInvoiceSlip()?.detentionCharges || 0) > 0" style="display: flex; justify-content: space-between; color: #64748b; margin-bottom: 3px;">
                  <span>Detention / Halt Charges:</span>
                  <strong style="color: #0f172a;">₹ {{ activeInvoiceSlip()?.detentionCharges | number }}</strong>
                </div>

                <div *ngIf="(activeInvoiceSlip()?.gstType || 'CGST_SGST') === 'CGST_SGST'" style="display: flex; justify-content: space-between; color: #64748b; margin-bottom: 3px;">
                  <span>CGST ({{ (activeInvoiceSlip()?.gstRate || 5) / 2 }}%):</span>
                  <strong style="color: #0f172a;">₹ {{ (activeInvoiceSlip()?.cgstAmount || 0) | number:'1.0-0' }}</strong>
                </div>

                <div *ngIf="(activeInvoiceSlip()?.gstType || 'CGST_SGST') === 'CGST_SGST'" style="display: flex; justify-content: space-between; color: #64748b; margin-bottom: 3px;">
                  <span>SGST ({{ (activeInvoiceSlip()?.gstRate || 5) / 2 }}%):</span>
                  <strong style="color: #0f172a;">₹ {{ (activeInvoiceSlip()?.sgstAmount || 0) | number:'1.0-0' }}</strong>
                </div>

                <div *ngIf="(activeInvoiceSlip()?.gstType || 'CGST_SGST') === 'IGST'" style="display: flex; justify-content: space-between; color: #64748b; margin-bottom: 3px;">
                  <span>IGST ({{ activeInvoiceSlip()?.gstRate || 5 }}%):</span>
                  <strong style="color: #0f172a;">₹ {{ (activeInvoiceSlip()?.igstAmount || 0) | number:'1.0-0' }}</strong>
                </div>

                <div style="display: flex; justify-content: space-between; color: #64748b; margin-bottom: 3px;">
                  <span>Toll Pass-through (Zero GST):</span>
                  <strong style="color: #0f172a;">₹ {{ (activeInvoiceSlip()?.tollFuelAdvance || 0) | number:'1.0-0' }}</strong>
                </div>

                <div style="display: flex; justify-content: space-between; border-top: 2px solid #2563eb; padding-top: 6px; margin-top: 4px; font-size: 13.5px; font-weight: 800; color: #1e3a8a;">
                  <span>{{ activeInvoiceSlip()?.isRcm ? 'Net Payable (Excl. RCM):' : 'Grand Total Payable:' }}</span>
                  <span>₹ {{ (activeInvoiceSlip()?.netPayable || 0) | number:'1.0-0' }}</span>
                </div>
              </div>
            </div>

            <!-- TRIPLE VERIFICATION SIGNATURES (INCLUDING DRIVER CONFIRMATION) -->
            <div style="display: grid; grid-template-columns: 1fr 1fr 1fr; gap: 12px; margin-top: 1rem; padding-top: 0.75rem; border-top: 1px dashed #cbd5e1;">
              <div style="border: 1px solid #e2e8f0; border-radius: 6px; padding: 8px; background: #fafafa; text-align: center;">
                <div style="font-size: 9px; font-weight: 700; color: #1e40af; margin-bottom: 22px;">DRIVER ACKNOWLEDGEMENT</div>
                <div style="border-top: 1px dashed #94a3b8; padding-top: 3px; font-size: 10.5px; font-weight: 700; color: #0f172a;">
                  {{ activeInvoiceSlip()?.driverName || 'Ramesh Kumar' }}
                </div>
                <div style="font-size: 9px; color: #64748b;">Assigned Commercial Driver</div>
              </div>

              <div style="border: 1px solid #e2e8f0; border-radius: 6px; padding: 8px; background: #fafafa; text-align: center;">
                <div style="font-size: 9px; font-weight: 700; color: #475569; margin-bottom: 22px;">CFS / RECEIVING OFFICER</div>
                <div style="border-top: 1px dashed #94a3b8; padding-top: 3px; font-size: 10.5px; font-weight: 600; color: #0f172a;">
                  Cargo & Seal Verified
                </div>
                <div style="font-size: 9px; color: #64748b;">Consignee Stamp & Sign</div>
              </div>

              <div style="border: 1px solid #e2e8f0; border-radius: 6px; padding: 8px; background: #fafafa; text-align: center;">
                <div style="font-size: 9px; font-weight: 700; color: #475569; margin-bottom: 22px;">SARVESHWAR LOGISTIC SERVICES</div>
                <div style="border-top: 1px dashed #94a3b8; padding-top: 3px; font-size: 10.5px; font-weight: 700; color: #1e3a8a;">
                  Authorized Signatory
                </div>
                <div style="font-size: 9px; color: #64748b;">Digitally Certified on TrackPro</div>
              </div>
            </div>

          </div>

          <div style="display: flex; align-items: center; justify-content: flex-end; gap: 8px; margin-top: 1.25rem;">
            <button (click)="showInvoicePreviewModal.set(false)" class="btn-secondary-white slate-text">Close</button>
            <button (click)="printInvoice()" class="btn-primary-blue">
              <span>🖨️</span>
              <span>Print / Download Tax Invoice PDF</span>
            </button>
          </div>
        </div>
      </div>

      <!-- Record Payment Modal -->
      <div *ngIf="showPaymentModal()" class="modal-backdrop">
        <div class="modal-dialog-box" style="max-width: 480px;">
          <div class="modal-head">
            <div style="display: flex; align-items: center; gap: 8px;">
              <div style="width: 32px; height: 32px; border-radius: 8px; background: #ecfdf5; color: #16a34a; display: flex; align-items: center; justify-content: center; font-weight: 700;">💳</div>
              <div>
                <h3 style="margin: 0; font-size: 14px; font-weight: 700; color: #0f172a;">Record Invoice Payment</h3>
                <span style="font-size: 11px; color: #64748b;">Invoice: {{ selectedInvoiceForPayment()?.invoiceNumber }}</span>
              </div>
            </div>
            <button (click)="showPaymentModal.set(false)" class="close-btn">&times;</button>
          </div>

          <div style="padding: 1.25rem; display: flex; flex-direction: column; gap: 1rem;">
            <div>
              <label style="font-size: 12px; font-weight: 600; color: #475569; display: block; margin-bottom: 4px;">Net Payable Amount</label>
              <input type="text" [value]="'₹ ' + (selectedInvoiceForPayment()?.netPayable | number:'1.0-0')" readonly style="width: 100%; padding: 8px 12px; border: 1px solid #cbd5e1; border-radius: 6px; background: #f8fafc; font-weight: 700; color: #0f172a;" />
            </div>

            <div>
              <label style="font-size: 12px; font-weight: 600; color: #475569; display: block; margin-bottom: 4px;">Payment Mode</label>
              <select [(ngModel)]="paymentData.paymentMode" style="width: 100%; padding: 8px 12px; border: 1px solid #cbd5e1; border-radius: 6px; background: #ffffff;">
                <option value="NEFT">NEFT / RTGS</option>
                <option value="IMPS">IMPS</option>
                <option value="Cheque">Bank Cheque</option>
                <option value="UPI">UPI</option>
                <option value="Cash">Cash Advance</option>
              </select>
            </div>

            <div>
              <label style="font-size: 12px; font-weight: 600; color: #475569; display: block; margin-bottom: 4px;">Payment Reference / UTR Number <span style="color: #ef4444;">*</span></label>
              <input type="text" [(ngModel)]="paymentData.paymentReference" placeholder="e.g. UTR-2026-981244" style="width: 100%; padding: 8px 12px; border: 1px solid #cbd5e1; border-radius: 6px;" />
            </div>
          </div>

          <div class="modal-foot" style="display: flex; align-items: center; justify-content: flex-end; gap: 8px; padding: 1rem 1.25rem; border-top: 1px solid #e2e8f0;">
            <button (click)="showPaymentModal.set(false)" class="btn-secondary-white slate-text">Cancel</button>
            <button (click)="submitPayment()" class="btn-primary-blue" [disabled]="!paymentData.paymentReference" style="background: #16a34a; border-color: #16a34a;">
              <span>✓ Confirm & Settle</span>
            </button>
          </div>
        </div>
      </div>

    </div>
  `,
  styles: [`
    /* Scoped normalization for Billing viewport */
    .tp-billing-viewport {
      width: 100%;
      color: #1e293b;
      font-family: inherit;

      *, *::before, *::after {
        box-sizing: border-box;
      }
    }

    /* 1. TOP 5 KPI CARDS */
    .kpi-grid {
      display: grid;
      grid-template-columns: repeat(auto-fit, minmax(200px, 1fr));
      gap: 0.875rem;
      margin-bottom: 1.25rem;

      @media (min-width: 1024px) {
        grid-template-columns: repeat(5, 1fr);
      }
    }

    .kpi-card {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 12px;
      padding: 0.875rem 1rem;
      display: flex;
      align-items: center;
      gap: 0.875rem;
      box-shadow: 0 1px 3px rgba(0, 0, 0, 0.04);
      transition: transform 0.2s, box-shadow 0.2s;

      &:hover {
        box-shadow: 0 4px 12px rgba(0, 0, 0, 0.06);
        transform: translateY(-1px);
      }

      .kpi-icon-wrap {
        width: 44px;
        height: 44px;
        border-radius: 10px;
        display: flex;
        align-items: center;
        justify-content: center;
        flex-shrink: 0;

        &.blue {
          background: #eff6ff;
          color: #2563eb;
          border: 1px solid #dbeafe;
        }
        &.green {
          background: #ecfdf5;
          color: #16a34a;
          border: 1px solid #d1fae5;
          font-size: 1.35rem;
          font-weight: 800;
        }
        &.amber {
          background: #fffbeb;
          color: #f59e0b;
          border: 1px solid #fef3c7;
        }
      }

      .kpi-content {
        min-width: 0;
        flex: 1;

        .kpi-title {
          font-size: 11px;
          font-weight: 600;
          color: #64748b;
          margin-bottom: 2px;
          white-space: nowrap;
          overflow: hidden;
          text-overflow: ellipsis;
        }

        .kpi-value-row {
          display: flex;
          align-items: baseline;
          gap: 0.5rem;

          .kpi-number {
            font-size: 1.5rem;
            font-weight: 800;
            color: #0f172a;
            line-height: 1.2;
          }

          .kpi-trend {
            display: flex;
            flex-direction: column;
            line-height: 1;

            .trend-val {
              font-size: 11px;
              font-weight: 700;
              color: #16a34a;

              &.orange {
                color: #ea580c;
              }
            }

            .trend-label {
              font-size: 10px;
              color: #94a3b8;
              font-weight: 400;
              margin-top: 2px;
            }
          }
        }
      }
    }

    /* 2. NAVIGATION TABS */
    .nav-tabs-bar {
      display: flex;
      align-items: center;
      gap: 1.5rem;
      border-bottom: 1px solid #e2e8f0;
      margin-bottom: 1.25rem;
      overflow-x: auto;

      .nav-tab-btn {
        display: inline-flex;
        align-items: center;
        gap: 0.5rem;
        padding: 0.5rem 0 0.65rem 0;
        font-size: 12px;
        font-weight: 500;
        color: #64748b;
        background: transparent;
        border: none;
        border-bottom: 2px solid transparent;
        cursor: pointer;
        white-space: nowrap;
        transition: all 0.15s;

        &:hover {
          color: #0f172a;
        }

        &.active {
          color: #2563eb;
          font-weight: 700;
          border-bottom-color: #2563eb;

          svg {
            color: #2563eb;
          }
        }

        svg {
          width: 16px;
          height: 16px;
          color: #94a3b8;
        }
      }
    }

    /* 3. FULL-WIDTH CARDS */
    .billing-grid-row {
      display: block;
      margin-bottom: 1.5rem;
    }

    .billing-card {
      background: #ffffff;
      border: 1px solid #e2e8f0;
      border-radius: 12px;
      box-shadow: 0 1px 3px rgba(0, 0, 0, 0.04);
      overflow: hidden;

      .card-header-bar {
        padding: 0.875rem 1rem;
        border-bottom: 1px solid #f1f5f9;
        display: flex;
        flex-wrap: wrap;
        align-items: center;
        justify-content: space-between;
        gap: 0.75rem;
        background: #ffffff;

        .header-info-group {
          display: flex;
          align-items: center;
          gap: 0.65rem;

          .header-icon {
            width: 32px;
            height: 32px;
            border-radius: 8px;
            background: #2563eb;
            color: #ffffff;
            display: flex;
            align-items: center;
            justify-content: center;
            font-weight: 700;
            flex-shrink: 0;

            &.plus-icon {
              font-size: 1.25rem;
              line-height: 1;
            }
          }

          .header-texts {
            h3 {
              margin: 0;
              font-size: 13px;
              font-weight: 700;
              color: #0f172a;
            }
            p {
              margin: 2px 0 0 0;
              font-size: 11px;
              color: #94a3b8;
            }
          }
        }

        .header-actions-group {
          display: flex;
          align-items: center;
          gap: 0.5rem;
          flex-wrap: wrap;
        }
      }

      .card-body-padded {
        padding: 1.25rem;
      }
    }

    /* 4. TABLES & BADGES */
    .table-container {
      overflow-x: auto;
      width: 100%;
    }

    .billing-table {
      width: 100%;
      border-collapse: collapse;
      font-size: 12px;
      text-align: left;

      thead tr {
        background: #f8fafc;
        border-bottom: 1px solid #e2e8f0;

        th {
          padding: 0.65rem 0.75rem;
          font-size: 11px;
          font-weight: 700;
          color: #64748b;
          text-transform: uppercase;
          letter-spacing: 0.03em;
          white-space: nowrap;

          &.sortable {
            cursor: pointer;
            user-select: none;
          }
        }
      }

      tbody tr {
        border-bottom: 1px solid #f1f5f9;
        transition: background-color 0.15s;

        &:hover {
          background-color: rgba(239, 246, 255, 0.4);
        }

        &.row-selected {
          background-color: #f0f7ff !important;
        }

        td {
          padding: 0.65rem 0.75rem;
          color: #334155;
          vertical-align: middle;

          &.bold-title {
            font-weight: 600;
            color: #0f172a;
          }

          &.mono-id {
            font-family: monospace;
            font-weight: 700;
            color: #2563eb;
            cursor: pointer;
            &:hover {
              text-decoration: underline;
            }
          }

          &.amount-cell {
            font-family: monospace;
            font-weight: 700;
            color: #0f172a;
          }
        }
      }
    }

    /* Movement Type Pill Badges */
    .badge-movement {
      display: inline-flex;
      align-items: center;
      gap: 3px;
      padding: 2px 7px;
      border-radius: 6px;
      font-size: 10px;
      font-weight: 700;
      white-space: nowrap;

      &.cfs-port {
        background: #eff6ff;
        color: #2563eb;
        border: 1px solid #bfdbfe;
      }

      &.port-cfs {
        background: #f5f3ff;
        color: #7c3aed;
        border: 1px solid #ddd6fe;
      }
    }

    /* Status Pill Badges */
    .badge-status {
      display: inline-flex;
      align-items: center;
      gap: 5px;
      padding: 2px 8px;
      border-radius: 9999px;
      font-size: 10px;
      font-weight: 700;
      background: #f0fdf4;
      color: #16a34a;
      border: 1px solid #bbf7d0;

      .status-dot {
        width: 6px;
        height: 6px;
        border-radius: 50%;
        background: #16a34a;
      }
    }

    /* Pagination Footer */
    .table-footer-bar {
      padding: 0.75rem 1rem;
      border-top: 1px solid #f1f5f9;
      background: #fafafa;
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: space-between;
      gap: 0.5rem;
      font-size: 12px;
      color: #64748b;

      .pagination-controls {
        display: flex;
        align-items: center;
        gap: 0.75rem;

        .page-btn-group {
          display: flex;
          align-items: center;
          gap: 3px;

          button {
            width: 26px;
            height: 26px;
            border-radius: 6px;
            font-size: 11px;
            font-weight: 600;
            display: flex;
            align-items: center;
            justify-content: center;
            border: 1px solid transparent;
            background: transparent;
            color: #475569;
            cursor: pointer;

            &:hover:not(:disabled) {
              background: #e2e8f0;
            }

            &.active-page {
              background: #2563eb;
              color: #ffffff;
              font-weight: 700;
            }

            &:disabled {
              opacity: 0.4;
              cursor: not-allowed;
            }
          }
        }

        .rows-per-page {
          display: flex;
          align-items: center;
          gap: 6px;

          select {
            padding: 2px 6px;
            font-size: 11px;
            border: 1px solid #cbd5e1;
            border-radius: 6px;
            background: #ffffff;
            color: #334155;
          }
        }
      }
    }

    /* 5. SUMMARY ROW & INVOICE TOTAL BOX */
    .summary-row {
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding: 0.5rem 0;
      border-bottom: 1px solid #f1f5f9;
      font-size: 12px;
      color: #475569;

      .sum-val {
        font-weight: 700;
        color: #0f172a;
        font-size: 13px;
      }
    }

    .total-amount-box {
      background: #eff6ff;
      border: 1px solid #bfdbfe;
      border-radius: 12px;
      padding: 0.875rem 1.15rem;
      margin: 0.875rem 0;
      display: flex;
      align-items: center;
      justify-content: space-between;

      .box-label {
        font-size: 11px;
        font-weight: 800;
        color: #1e3a8a;
        text-transform: uppercase;
        letter-spacing: 0.04em;
      }

      .box-amount {
        font-size: 1.45rem;
        font-weight: 900;
        color: #1d4ed8;
      }
    }

    /* 6. FORM INPUTS & BUTTONS */
    .form-input-group {
      margin-bottom: 0.75rem;

      label {
        display: block;
        font-size: 11px;
        font-weight: 600;
        color: #334155;
        margin-bottom: 4px;
      }

      .input-with-icon {
        position: relative;
        display: flex;
        align-items: center;

        .icon-prefix {
          position: absolute;
          left: 10px;
          font-size: 12px;
          color: #94a3b8;
          pointer-events: none;
        }

        input {
          padding-left: 28px !important;
        }
      }

      input, select, textarea {
        width: 100%;
        padding: 6px 10px;
        font-size: 12px;
        border: 1px solid #cbd5e1;
        border-radius: 8px;
        background: #ffffff;
        color: #0f172a;
        outline: none;
        transition: border-color 0.15s;

        &:focus {
          border-color: #2563eb;
          box-shadow: 0 0 0 2px rgba(37, 99, 235, 0.12);
        }

        &::placeholder {
          color: #94a3b8;
        }
      }
    }

    .btn-primary-blue {
      background: #2563eb;
      color: #ffffff;
      border: 1px solid #2563eb;
      font-weight: 600;
      font-size: 12px;
      padding: 6px 14px;
      border-radius: 8px;
      display: inline-flex;
      align-items: center;
      gap: 6px;
      cursor: pointer;
      transition: all 0.15s;

      &:hover:not(:disabled) {
        background: #1d4ed8;
        border-color: #1d4ed8;
      }

      &:disabled {
        opacity: 0.5;
        cursor: not-allowed;
      }
    }

    .btn-secondary-white {
      background: #ffffff;
      color: #2563eb;
      border: 1px solid #2563eb;
      font-weight: 600;
      font-size: 12px;
      padding: 6px 12px;
      border-radius: 8px;
      display: inline-flex;
      align-items: center;
      gap: 6px;
      cursor: pointer;
      transition: all 0.15s;

      &:hover:not(:disabled) {
        background: #eff6ff;
      }

      &.slate-text {
        color: #475569;
        border-color: #cbd5e1;
        &:hover:not(:disabled) {
          background: #f8fafc;
        }
      }
    }

    /* Modal dialogs */
    .modal-backdrop {
      position: fixed;
      inset: 0;
      background: rgba(15, 23, 42, 0.55);
      backdrop-filter: blur(4px);
      display: flex;
      align-items: center;
      justify-content: center;
      z-index: 1050;
      padding: 1rem;
    }

    .modal-dialog-box {
      background: #ffffff;
      border-radius: 14px;
      box-shadow: 0 20px 25px -5px rgba(0, 0, 0, 0.15), 0 10px 10px -5px rgba(0, 0, 0, 0.08);
      max-width: 480px;
      width: 100%;
      padding: 1.5rem;
      animation: modalFadeIn 0.2s ease-out;

      .modal-head {
        display: flex;
        align-items: center;
        justify-content: space-between;
        border-bottom: 1px solid #f1f5f9;
        padding-bottom: 0.75rem;
        margin-bottom: 1rem;

        h3 {
          margin: 0;
          font-size: 15px;
          font-weight: 700;
          color: #0f172a;
        }

        .close-btn {
          border: none;
          background: transparent;
          font-size: 1.35rem;
          color: #94a3b8;
          cursor: pointer;
          &:hover {
            color: #0f172a;
          }
        }
      }
    }

    @keyframes modalFadeIn {
      from { opacity: 0; transform: scale(0.97); }
      to { opacity: 1; transform: scale(1); }
    }

    /* Dropdown suggestions for map locations */
    .place-suggestions-dropdown {
      position: absolute;
      top: calc(100% + 4px);
      left: 0;
      right: 0;
      background: #ffffff;
      border: 1px solid #cbd5e1;
      border-radius: 8px;
      box-shadow: 0 10px 25px -5px rgba(0, 0, 0, 0.15), 0 8px 10px -6px rgba(0, 0, 0, 0.08);
      max-height: 200px;
      overflow-y: auto;
      z-index: 1100;

      .dropdown-header {
        padding: 6px 10px;
        background: #f8fafc;
        border-bottom: 1px solid #f1f5f9;
        font-size: 10px;
        font-weight: 700;
        color: #64748b;
        text-transform: uppercase;
        letter-spacing: 0.03em;
        display: flex;
        align-items: center;
        justify-content: space-between;
      }

      .place-suggestion-item {
        padding: 8px 10px;
        display: flex;
        align-items: center;
        gap: 8px;
        border-bottom: 1px solid #f8fafc;
        cursor: pointer;
        transition: background 0.12s;

        &:last-child {
          border-bottom: none;
        }

        &:hover {
          background: #eff6ff;
        }

        .place-icon {
          width: 22px;
          height: 22px;
          border-radius: 50%;
          background: #dbeafe;
          display: flex;
          align-items: center;
          justify-content: center;
          font-size: 11px;
          flex-shrink: 0;
        }

        .place-info {
          flex: 1;
          min-width: 0;

          .place-name {
            font-size: 11.5px;
            font-weight: 600;
            color: #1e293b;
            white-space: nowrap;
            overflow: hidden;
            text-overflow: ellipsis;
          }

          .place-desc {
            font-size: 10px;
            color: #64748b;
            white-space: nowrap;
            overflow: hidden;
            text-overflow: ellipsis;
          }
        }

        .place-coords {
          font-size: 9px;
          color: #94a3b8;
          font-family: monospace;
          flex-shrink: 0;
        }
      }
    }

    .spinner-small {
      width: 14px;
      height: 14px;
      border: 2px solid #2563eb;
      border-top-color: transparent;
      border-radius: 50%;
      animation: spinSmall 0.6s linear infinite;
    }

    @keyframes spinSmall {
      to { transform: rotate(360deg); }
    }

    .invoice-modal-container {
      max-width: 1020px !important;
      width: 96vw !important;
      max-height: 94vh !important;
      overflow-y: auto !important;
      padding: 1.25rem !important;
      box-sizing: border-box !important;
    }

    .printable-invoice-card {
      border: 1px solid #cbd5e1;
      border-radius: 8px;
      padding: 1.25rem;
      background: #ffffff;
      font-size: 11px;
      color: #0f172a;
      box-sizing: border-box;
      width: 100%;
      overflow: hidden;
    }

    .invoice-table-wrapper {
      width: 100%;
      overflow-x: auto;
      margin-bottom: 0.75rem;
      border: 1px solid #cbd5e1;
      border-radius: 6px;
      box-sizing: border-box;
    }

    .invoice-slip-table {
      width: 100% !important;
      min-width: 760px;
      table-layout: fixed !important;
      border-collapse: collapse;
      font-size: 10.5px;
      text-align: left;
      margin-bottom: 0;
      background: #ffffff;

      thead tr {
        background: #f8fafc;
        border-bottom: 1.5px solid #cbd5e1;

        th {
          padding: 7px 8px;
          font-size: 9.5px;
          font-weight: 700;
          color: #475569;
          text-transform: uppercase;
          letter-spacing: 0.02em;
          white-space: normal;
          word-break: break-word;
          vertical-align: middle;
          background: #f8fafc;
        }
      }

      tbody tr {
        border-bottom: 1px solid #f1f5f9;

        &:last-child {
          border-bottom: none;
        }

        td {
          padding: 8px 8px;
          color: #1e293b;
          vertical-align: top;
          word-break: break-word;
          overflow-wrap: anywhere;
        }
      }
    }

    @media print {
      body * {
        visibility: hidden !important;
      }
      #printable-invoice, #printable-invoice * {
        visibility: visible !important;
      }
      #printable-invoice {
        position: absolute !important;
        left: 0 !important;
        top: 0 !important;
        width: 100% !important;
        margin: 0 !important;
        padding: 5mm !important;
        box-shadow: none !important;
        border: 1px solid #94a3b8 !important;
        background: #ffffff !important;
        box-sizing: border-box !important;
        overflow: visible !important;
      }
      .invoice-table-wrapper {
        border: 1px solid #cbd5e1 !important;
        overflow: visible !important;
      }
      .invoice-slip-table {
        min-width: 100% !important;
        width: 100% !important;
      }
      .modal-backdrop {
        background: transparent !important;
        position: static !important;
        padding: 0 !important;
      }
      .modal-dialog-box {
        box-shadow: none !important;
        padding: 0 !important;
        max-width: 100% !important;
      }
      .modal-head, .modal-foot, button, .close-btn {
        display: none !important;
      }
    }
  `]
})
export class BillingComponent implements OnInit, OnDestroy {
  authService = inject(AuthService);
  private billingService = inject(BillingService);
  private tripService = inject(TripService);
  private subs = new Subscription();

  activeInvoiceSlip = signal<any>(null);

  rateOriginSuggestions: PlaceSuggestion[] = [];
  rateDestinationSuggestions: PlaceSuggestion[] = [];
  isSearchingRateOrigin = false;
  isSearchingRateDestination = false;
  private rateOriginSearchTimeout: any = null;
  private rateDestSearchTimeout: any = null;

  tripOriginSuggestions: PlaceSuggestion[] = [];
  tripDestinationSuggestions: PlaceSuggestion[] = [];
  isSearchingTripOrigin = false;
  isSearchingTripDestination = false;
  private tripOriginSearchTimeout: any = null;
  private tripDestSearchTimeout: any = null;

  // Interactive Pin Dropper Map State for Configurable Route Rate
  showRateMapPicker = false;
  rateMapPickerTarget: 'origin' | 'destination' = 'origin';
  ratePickerLat = 18.5975499;
  ratePickerLng = 73.8030571;
  ratePickerAddress = '';
  ratePickerSearchQuery = '';
  ratePickerSuggestions: PlaceSuggestion[] = [];
  isRatePickerSatellite = true;
  private ratePickerSearch$ = new Subject<string>();
  private ratePickerMap: L.Map | null = null;
  private ratePickerMarker: L.Marker | null = null;
  private ratePickerTileLayer: L.TileLayer | null = null;

  activeTab = signal<'rates' | 'uninvoiced' | 'preview' | 'history'>('rates');
  showAddRateModal = signal(false);
  showInvoicePreviewModal = signal(false);
  showPaymentModal = signal(false);
  selectedInvoiceForPayment = signal<any>(null);
  paymentData = {
    status: 'Paid via NEFT',
    paymentReference: '',
    paymentMode: 'NEFT',
    notes: ''
  };
  isGenerating = signal(false);
  isCreatingTrip = signal(false);

  loadingRates = signal(false);
  loadingTrips = signal(false);
  loadingInvoices = signal(false);

  rateSearch = '';
  uninvoicedSearch = '';
  statusFilter = 'all';
  containerFilter = 'all';

  // Pagination for Table 1 (Configured Trip Rates)
  ratesPage = signal(1);
  ratesPageSize = signal(6);
  ratesPageSizeVal = 6;

  // Pagination for Table 2 (Uninvoiced Trips)
  tripsPage = signal(1);
  tripsPageSize = signal(6);
  tripsPageSizeVal = 6;

  randomInvNum = Math.floor(1000 + Math.random() * 9000);
  currentDate = new Date().toLocaleDateString('en-IN', { day: '2-digit', month: 'short', year: 'numeric' });

  // 1. Live Configured Trip Rates from Database API
  rates = signal<ConfiguredTripRate[]>([]);

  // 2. Live Uninvoiced Trips from Database API
  uninvoicedTrips = signal<UninvoicedTrip[]>([]);

  // 3. Live Freight Invoices from Database API
  invoicesList = signal<FreightInvoiceHistoryItem[]>([]);

  // Real Database Metrics from API (No hardcoded values)
  configuredRatesCount = signal(0);
  uninvoicedTripsCount = signal(0);
  totalUnbilledAmount = signal(0);
  invoicesGeneratedCount = signal(0);
  paymentsReceived = signal(0);

  // Indian GST & Customs Compliance State
  gstRate = signal<number>(5.0);
  selectedGstRateVal = 5;
  gstType = signal<'CGST_SGST' | 'IGST'>('CGST_SGST');
  selectedGstTypeVal = 'CGST_SGST';
  isRcm = signal<boolean>(false);
  rcmChecked = false;
  tollCharges = signal<number>(0);
  detentionCharges = signal<number>(0);
  sacCode = signal<string>('9965');
  customerGstin = signal<string>('27AAACR4412L1Z4');
  ewayBillNum = signal<string>('541829471029');

  // Form State for creating Long Haul / Ad Hoc Trip
  newTrip = {
    origin: '',
    destination: '',
    originLat: undefined as number | undefined,
    originLng: undefined as number | undefined,
    destinationLat: undefined as number | undefined,
    destinationLng: undefined as number | undefined,
    vehicleType: '',
    containerSize: '',
    distanceKm: null as number | null,
    specialCharge: 0,
    remarks: ''
  };

  // Form State for adding Route Rate
  newRate = {
    origin: '',
    destination: '',
    originLat: undefined as number | undefined,
    originLng: undefined as number | undefined,
    destinationLat: undefined as number | undefined,
    destinationLng: undefined as number | undefined,
    vehicleType: 'Truck',
    containerSize: '40 ft',
    distanceKm: 0,
    ratePerKm: 35,
    minBaseFare: 0,
    baseRate: 0,
    status: 'Active'
  };

  ngOnInit(): void {
    this.loadAllData(this.authService.activeSiteId());

    this.subs.add(
      this.ratePickerSearch$.pipe(
        debounceTime(280),
        switchMap(q => this.tripService.searchPlaces(q).pipe(catchError(() => of([]))))
      ).subscribe(places => {
        this.ratePickerSuggestions = places || [];
      })
    );

    this.subs.add(this.authService.siteChanged$.subscribe((siteId) => {
      this.loadAllData(siteId);
    }));

    this.subs.add(this.authService.tenantChanged$.subscribe(() => {
      this.loadAllData(this.authService.activeSiteId());
    }));
  }

  ngOnDestroy(): void {
    this.subs.unsubscribe();
  }

  setTab(tab: 'rates' | 'uninvoiced' | 'preview' | 'history'): void {
    this.activeTab.set(tab);
    if (tab === 'history') {
      this.loadInvoicesHistory();
    }
  }

  loadAllData(siteId?: string | null): void {
    const targetSiteId = siteId !== undefined ? siteId : (this.authService.activeSiteId() ?? undefined);
    this.loadMetrics(targetSiteId);
    this.loadRates(targetSiteId);
    this.loadUninvoicedTrips(targetSiteId);
  }

  loadMetrics(siteId?: string | null): void {
    const targetSiteId = siteId !== undefined ? siteId : (this.authService.activeSiteId() ?? undefined);
    this.billingService.getMetrics(targetSiteId || undefined).subscribe({
      next: (m) => {
        if (m) {
          this.configuredRatesCount.set(m.configuredRatesCount ?? 0);
          this.uninvoicedTripsCount.set(m.uninvoicedTripsCount ?? 0);
          this.totalUnbilledAmount.set(m.totalUnbilledAmount ?? 0);
          this.invoicesGeneratedCount.set(m.invoicesGeneratedCount ?? 0);
          this.paymentsReceived.set(m.paymentsReceived ?? 0);
        }
      },
      error: (err) => console.error('Error loading billing metrics:', err)
    });
  }

  loadRates(siteId?: string | null): void {
    this.loadingRates.set(true);
    const targetSiteId = siteId !== undefined ? siteId : (this.authService.activeSiteId() ?? undefined);
    this.billingService.getRates(this.rateSearch, targetSiteId || undefined).subscribe({
      next: (data) => {
        this.rates.set(data || []);
        this.loadingRates.set(false);
      },
      error: (err) => {
        console.error('Error loading rates:', err);
        this.loadingRates.set(false);
      }
    });
  }

  loadUninvoicedTrips(siteId?: string | null): void {
    this.loadingTrips.set(true);
    const targetSiteId = siteId !== undefined ? siteId : (this.authService.activeSiteId() ?? undefined);
    this.billingService.getUninvoicedTrips(this.uninvoicedSearch, this.statusFilter, targetSiteId || undefined).subscribe({
      next: (data) => {
        const mapped = (data || []).map((t) => ({
          ...t,
          selected: false
        }));
        this.uninvoicedTrips.set(mapped);
        this.loadingTrips.set(false);
      },
      error: (err) => {
        console.error('Error loading uninvoiced trips:', err);
        this.loadingTrips.set(false);
      }
    });
  }

  refreshRates(): void {
    this.loadRates(this.authService.activeSiteId());
  }

  refreshUninvoicedTrips(): void {
    this.loadUninvoicedTrips(this.authService.activeSiteId());
  }

  onRateSearchChange(): void {
    this.ratesPage.set(1);
    this.loadRates();
  }

  onTripSearchChange(): void {
    this.tripsPage.set(1);
    this.loadUninvoicedTrips();
  }

  onStatusFilterChange(): void {
    this.tripsPage.set(1);
    this.loadUninvoicedTrips();
  }

  onContainerFilterChange(): void {
    this.tripsPage.set(1);
  }

  // Filtered lists
  filteredRates = computed(() => {
    return this.rates();
  });

  filteredUninvoicedTrips = computed(() => {
    let list = this.uninvoicedTrips();
    if (this.containerFilter !== 'all') {
      list = list.filter(t => t.containerSize === this.containerFilter);
    }
    return list;
  });

  // Client-side Paginated slices
  paginatedRates = computed(() => {
    const start = (this.ratesPage() - 1) * this.ratesPageSize();
    return this.filteredRates().slice(start, start + this.ratesPageSize());
  });

  totalRatesPages = computed(() => {
    return Math.max(1, Math.ceil(this.filteredRates().length / this.ratesPageSize()));
  });

  getRatesStartIndex(): number {
    return this.filteredRates().length === 0 ? 0 : (this.ratesPage() - 1) * this.ratesPageSize() + 1;
  }

  getRatesEndIndex(): number {
    if (this.filteredRates().length === 0) return 0;
    return Math.min(this.ratesPage() * this.ratesPageSize(), this.filteredRates().length);
  }

  goToRatesPage(p: number): void {
    if (p >= 1 && p <= this.totalRatesPages()) {
      this.ratesPage.set(p);
    }
  }

  onRatesPageSizeChange(): void {
    this.ratesPageSize.set(Number(this.ratesPageSizeVal) || 6);
    this.ratesPage.set(1);
  }

  paginatedTrips = computed(() => {
    const start = (this.tripsPage() - 1) * this.tripsPageSize();
    return this.filteredUninvoicedTrips().slice(start, start + this.tripsPageSize());
  });

  totalTripsPages = computed(() => {
    return Math.max(1, Math.ceil(this.filteredUninvoicedTrips().length / this.tripsPageSize()));
  });

  getTripsStartIndex(): number {
    return this.filteredUninvoicedTrips().length === 0 ? 0 : (this.tripsPage() - 1) * this.tripsPageSize() + 1;
  }

  getTripsEndIndex(): number {
    if (this.filteredUninvoicedTrips().length === 0) return 0;
    return Math.min(this.tripsPage() * this.tripsPageSize(), this.filteredUninvoicedTrips().length);
  }

  goToTripsPage(p: number): void {
    if (p >= 1 && p <= this.totalTripsPages()) {
      this.tripsPage.set(p);
    }
  }

  onTripsPageSizeChange(): void {
    this.tripsPageSize.set(Number(this.tripsPageSizeVal) || 6);
    this.tripsPage.set(1);
  }

  // Movement Type Pill formatting
  getMovementTypeLabel(orig: string, dest: string, mType?: string): string {
    if (mType) return mType;
    const o = (orig || '').toLowerCase();
    return o.includes('port') ? 'Port → CFS' : 'CFS → Port';
  }

  getMovementTypeClass(orig: string, dest: string, mType?: string): string {
    const label = this.getMovementTypeLabel(orig, dest, mType);
    if (label.includes('Port → CFS')) {
      return 'badge-movement port-cfs';
    }
    return 'badge-movement cfs-port';
  }

  calculateTotalUnbilled(): number {
    return this.uninvoicedTrips().reduce((sum, t) => sum + (t.amount || 0), 0);
  }

  // Invoice calculations
  getSelectedTrips(): UninvoicedTrip[] {
    return this.uninvoicedTrips().filter(t => t.selected);
  }

  selectedTripsCount = computed(() => {
    return this.uninvoicedTrips().filter(t => t.selected).length;
  });

  totalSelectedAmount = computed(() => {
    return this.uninvoicedTrips().filter(t => t.selected).reduce((sum, t) => sum + (t.amount || 0), 0);
  });

  taxableAmount = computed(() => {
    return this.totalSelectedAmount() + this.detentionCharges();
  });

  totalGst = computed(() => {
    return this.taxableAmount() * (this.gstRate() / 100.0);
  });

  cgstAmount = computed(() => {
    return this.gstType() === 'CGST_SGST' ? Math.round(this.totalGst() / 2) : 0;
  });

  sgstAmount = computed(() => {
    return this.gstType() === 'CGST_SGST' ? Math.round(this.totalGst() / 2) : 0;
  });

  igstAmount = computed(() => {
    return this.gstType() === 'IGST' ? Math.round(this.totalGst()) : 0;
  });

  grandTotal = computed(() => {
    return this.taxableAmount() + this.totalGst() + this.tollCharges();
  });

  netPayable = computed(() => {
    return this.isRcm() ? (this.taxableAmount() + this.tollCharges()) : this.grandTotal();
  });

  onGstRateChange(): void {
    this.gstRate.set(Number(this.selectedGstRateVal) || 5);
  }

  onGstTypeChange(): void {
    this.gstType.set(this.selectedGstTypeVal === 'IGST' ? 'IGST' : 'CGST_SGST');
  }

  onRcmChange(): void {
    this.isRcm.set(this.rcmChecked);
  }

  // Selection handlers
  isAllSelected(): boolean {
    const list = this.paginatedTrips();
    return list.length > 0 && list.every(t => t.selected);
  }

  toggleSelectAll(event: any): void {
    const checked = event.target.checked;
    this.uninvoicedTrips.update(trips => trips.map(t => ({ ...t, selected: checked })));
  }

  onTripSelectChange(trip: UninvoicedTrip, event: any): void {
    const checked = event.target.checked;
    this.uninvoicedTrips.update(trips =>
      trips.map(t => t.id === trip.id ? { ...t, selected: checked } : t)
    );
  }

  // Create Ad Hoc / Long Haul Trip -> Saves in PostgreSQL DB
  onCreateTrip(): void {
    if (!this.newTrip.origin || !this.newTrip.destination || !this.newTrip.vehicleType || !this.newTrip.containerSize || !this.newTrip.distanceKm) {
      alert('Please fill in all mandatory fields (*)');
      return;
    }

    this.isCreatingTrip.set(true);

    const payload = {
      ...this.newTrip,
      siteId: this.authService.activeSiteId()
    };

    this.billingService.createAdHocTrip(payload).subscribe({
      next: (created: any) => {
        this.isCreatingTrip.set(false);
        alert(`Success! Trip ${created.tripId} created in database and added to Uninvoiced Trips.`);
        this.resetNewTripForm();
        this.loadUninvoicedTrips(this.authService.activeSiteId());
        this.loadMetrics(this.authService.activeSiteId());
      },
      error: (err: any) => {
        this.isCreatingTrip.set(false);
        console.error('Failed to create trip:', err);
        alert('Failed to create trip. Please try again.');
      }
    });
  }

  resetNewTripForm(): void {
    this.newTrip = {
      origin: '',
      destination: '',
      originLat: undefined,
      originLng: undefined,
      destinationLat: undefined,
      destinationLng: undefined,
      vehicleType: '',
      containerSize: '',
      distanceKm: null,
      specialCharge: 0,
      remarks: ''
    };
  }

  // Location Autocomplete & Base Rate Suggestion for Add Rate Modal
  onRateOriginInput(value: string): void {
    this.newRate.origin = value;
    this.newRate.originLat = undefined;
    this.newRate.originLng = undefined;
    if (this.rateOriginSearchTimeout) clearTimeout(this.rateOriginSearchTimeout);
    this.isSearchingRateOrigin = true;
    this.rateOriginSearchTimeout = setTimeout(() => {
      this.tripService.searchPlaces(value || '').subscribe({
        next: (places) => {
          this.rateOriginSuggestions = places || [];
          this.isSearchingRateOrigin = false;
        },
        error: () => {
          this.rateOriginSuggestions = [];
          this.isSearchingRateOrigin = false;
        }
      });
    }, 250);
  }

  onRateOriginFocus(): void {
    if (this.rateOriginSuggestions.length === 0) {
      this.isSearchingRateOrigin = true;
      this.tripService.searchPlaces(this.newRate.origin || '').subscribe({
        next: (places) => {
          this.rateOriginSuggestions = places || [];
          this.isSearchingRateOrigin = false;
        },
        error: () => {
          this.rateOriginSuggestions = [];
          this.isSearchingRateOrigin = false;
        }
      });
    }
  }

  selectRateOriginPlace(place: PlaceSuggestion): void {
    this.newRate.origin = place.name + (place.description ? `, ${place.description}` : '');
    this.newRate.originLat = place.latitude;
    this.newRate.originLng = place.longitude;
    this.rateOriginSuggestions = [];
    this.isSearchingRateOrigin = false;
    this.calculateRateDistanceAndBase();
  }

  onRateDestinationInput(value: string): void {
    this.newRate.destination = value;
    this.newRate.destinationLat = undefined;
    this.newRate.destinationLng = undefined;
    if (this.rateDestSearchTimeout) clearTimeout(this.rateDestSearchTimeout);
    this.isSearchingRateDestination = true;
    this.rateDestSearchTimeout = setTimeout(() => {
      this.tripService.searchPlaces(value || '').subscribe({
        next: (places) => {
          this.rateDestinationSuggestions = places || [];
          this.isSearchingRateDestination = false;
        },
        error: () => {
          this.rateDestinationSuggestions = [];
          this.isSearchingRateDestination = false;
        }
      });
    }, 250);
  }

  onRateDestinationFocus(): void {
    if (this.rateDestinationSuggestions.length === 0) {
      this.isSearchingRateDestination = true;
      this.tripService.searchPlaces(this.newRate.destination || '').subscribe({
        next: (places) => {
          this.rateDestinationSuggestions = places || [];
          this.isSearchingRateDestination = false;
        },
        error: () => {
          this.rateDestinationSuggestions = [];
          this.isSearchingRateDestination = false;
        }
      });
    }
  }

  selectRateDestinationPlace(place: PlaceSuggestion): void {
    this.newRate.destination = place.name + (place.description ? `, ${place.description}` : '');
    this.newRate.destinationLat = place.latitude;
    this.newRate.destinationLng = place.longitude;
    this.rateDestinationSuggestions = [];
    this.isSearchingRateDestination = false;
    this.calculateRateDistanceAndBase();
  }

  clearRateSuggestions(): void {
    setTimeout(() => {
      this.rateOriginSuggestions = [];
      this.rateDestinationSuggestions = [];
    }, 250);
  }

  calculateRateDistanceAndBase(): void {
    if (this.newRate.originLat && this.newRate.originLng && this.newRate.destinationLat && this.newRate.destinationLng) {
      const dist = this.calculateDistanceKm(
        this.newRate.originLat,
        this.newRate.originLng,
        this.newRate.destinationLat,
        this.newRate.destinationLng
      );
      this.newRate.distanceKm = dist;
      const perKm = this.newRate.ratePerKm || (this.newRate.containerSize === '20 ft' ? 25 : 35);
      this.newRate.baseRate = Math.max(this.newRate.minBaseFare || 0, Math.round(dist * perKm));
    }
  }

  // Location Autocomplete & Distance Calculation for Long Haul / Ad Hoc Trip
  onTripOriginInput(value: string): void {
    this.newTrip.origin = value;
    this.newTrip.originLat = undefined;
    this.newTrip.originLng = undefined;
    if (this.tripOriginSearchTimeout) clearTimeout(this.tripOriginSearchTimeout);
    this.isSearchingTripOrigin = true;
    this.tripOriginSearchTimeout = setTimeout(() => {
      this.tripService.searchPlaces(value || '').subscribe({
        next: (places) => {
          this.tripOriginSuggestions = places || [];
          this.isSearchingTripOrigin = false;
        },
        error: () => {
          this.tripOriginSuggestions = [];
          this.isSearchingTripOrigin = false;
        }
      });
    }, 250);
  }

  onTripOriginFocus(): void {
    if (this.tripOriginSuggestions.length === 0) {
      this.isSearchingTripOrigin = true;
      this.tripService.searchPlaces(this.newTrip.origin || '').subscribe({
        next: (places) => {
          this.tripOriginSuggestions = places || [];
          this.isSearchingTripOrigin = false;
        },
        error: () => {
          this.tripOriginSuggestions = [];
          this.isSearchingTripOrigin = false;
        }
      });
    }
  }

  selectTripOriginPlace(place: PlaceSuggestion): void {
    this.newTrip.origin = place.name + (place.description ? `, ${place.description}` : '');
    this.newTrip.originLat = place.latitude;
    this.newTrip.originLng = place.longitude;
    this.tripOriginSuggestions = [];
    this.isSearchingTripOrigin = false;
    this.calculateTripDistance();
  }

  onTripDestinationInput(value: string): void {
    this.newTrip.destination = value;
    this.newTrip.destinationLat = undefined;
    this.newTrip.destinationLng = undefined;
    if (this.tripDestSearchTimeout) clearTimeout(this.tripDestSearchTimeout);
    this.isSearchingTripDestination = true;
    this.tripDestSearchTimeout = setTimeout(() => {
      this.tripService.searchPlaces(value || '').subscribe({
        next: (places) => {
          this.tripDestinationSuggestions = places || [];
          this.isSearchingTripDestination = false;
        },
        error: () => {
          this.tripDestinationSuggestions = [];
          this.isSearchingTripDestination = false;
        }
      });
    }, 250);
  }

  onTripDestinationFocus(): void {
    if (this.tripDestinationSuggestions.length === 0) {
      this.isSearchingTripDestination = true;
      this.tripService.searchPlaces(this.newTrip.destination || '').subscribe({
        next: (places) => {
          this.tripDestinationSuggestions = places || [];
          this.isSearchingTripDestination = false;
        },
        error: () => {
          this.tripDestinationSuggestions = [];
          this.isSearchingTripDestination = false;
        }
      });
    }
  }

  selectTripDestinationPlace(place: PlaceSuggestion): void {
    this.newTrip.destination = place.name + (place.description ? `, ${place.description}` : '');
    this.newTrip.destinationLat = place.latitude;
    this.newTrip.destinationLng = place.longitude;
    this.tripDestinationSuggestions = [];
    this.isSearchingTripDestination = false;
    this.calculateTripDistance();
  }

  clearTripSuggestions(): void {
    setTimeout(() => {
      this.tripOriginSuggestions = [];
      this.tripDestinationSuggestions = [];
    }, 250);
  }

  calculateTripDistance(): void {
    if (this.newTrip.originLat && this.newTrip.originLng && this.newTrip.destinationLat && this.newTrip.destinationLng) {
      const dist = this.calculateDistanceKm(
        this.newTrip.originLat,
        this.newTrip.originLng,
        this.newTrip.destinationLat,
        this.newTrip.destinationLng
      );
      this.newTrip.distanceKm = dist;
    } else {
      const orig = (this.newTrip.origin || '').trim().toLowerCase();
      const dest = (this.newTrip.destination || '').trim().toLowerCase();
      if (orig && dest) {
        const ratesList = this.rates() || [];
        const matched = ratesList.find((r: any) =>
          r.origin && r.destination &&
          (r.origin.toLowerCase().includes(orig) || orig.includes(r.origin.toLowerCase())) &&
          (r.destination.toLowerCase().includes(dest) || dest.includes(r.destination.toLowerCase()))
        );
        if (matched && matched.distanceKm > 0) {
          this.newTrip.distanceKm = matched.distanceKm;
        }
      }
    }
  }

  getNewTripRatePerKm(): number {
    const orig = (this.newTrip.origin || '').trim().toLowerCase();
    const dest = (this.newTrip.destination || '').trim().toLowerCase();
    const sz = this.newTrip.containerSize || '40 ft';
    const ratesList = this.rates() || [];
    const matched = ratesList.find((r: any) =>
      r.origin && r.destination &&
      (r.origin.toLowerCase().includes(orig) || orig.includes(r.origin.toLowerCase())) &&
      (r.destination.toLowerCase().includes(dest) || dest.includes(r.destination.toLowerCase())) &&
      (!r.containerSize || r.containerSize.trim() === sz.trim())
    );
    if (matched && matched.ratePerKm && matched.ratePerKm > 0) {
      return matched.ratePerKm;
    }
    return sz === '20 ft' ? 25 : 35;
  }

  getNewTripEstimatedFare(): number {
    const dist = this.newTrip.distanceKm || 0;
    const ratePerKm = this.getNewTripRatePerKm();
    const orig = (this.newTrip.origin || '').trim().toLowerCase();
    const dest = (this.newTrip.destination || '').trim().toLowerCase();
    const sz = this.newTrip.containerSize || '40 ft';
    const ratesList = this.rates() || [];
    const matched = ratesList.find((r: any) =>
      r.origin && r.destination &&
      (r.origin.toLowerCase().includes(orig) || orig.includes(r.origin.toLowerCase())) &&
      (r.destination.toLowerCase().includes(dest) || dest.includes(r.destination.toLowerCase())) &&
      (!r.containerSize || r.containerSize.trim() === sz.trim())
    );
    const computed = Math.round(dist * ratePerKm);
    const minFare = (matched && matched.minBaseFare) ? matched.minBaseFare : 0;
    return Math.max(minFare, computed);
  }

  getNewTripTotalAmount(): number {
    return this.getNewTripEstimatedFare() + (this.newTrip.specialCharge || 0);
  }

  openAddRateModal(): void {
    if (!this.newRate.containerSize) {
      this.newRate.containerSize = '40 ft';
    }
    const defaultPerKm = this.newRate.containerSize === '20 ft' ? 25 : 35;
    this.newRate.ratePerKm = this.newRate.ratePerKm || defaultPerKm;
    this.recalculateNewRate();
    this.showAddRateModal.set(true);
  }

  selectQuickRateRoute(origin: string, dest: string, defaultKm: number): void {
    this.newRate.origin = origin;
    this.newRate.destination = dest;
    this.newRate.distanceKm = defaultKm;
    const perKm = this.newRate.containerSize === '20 ft' ? 25 : 35;
    this.newRate.ratePerKm = this.newRate.ratePerKm || perKm;
    this.recalculateNewRate();
  }

  onRateContainerSizeChange(): void {
    const defaultPerKm = this.newRate.containerSize === '20 ft' ? 25 : 35;
    this.newRate.ratePerKm = defaultPerKm;
    this.recalculateNewRate();
  }

  onRateDistanceChange(): void {
    this.recalculateNewRate();
  }

  onRatePerKmChange(): void {
    this.recalculateNewRate();
  }

  recalculateNewRate(): void {
    const perKm = this.newRate.ratePerKm || (this.newRate.containerSize === '20 ft' ? 25 : 35);
    const dist = this.newRate.distanceKm || 0;
    const computed = Math.round(dist * perKm);
    this.newRate.baseRate = Math.max(this.newRate.minBaseFare || 0, computed);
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

  // Rate actions -> Saves in PostgreSQL DB
  saveNewRate(): void {
    if (!this.newRate.origin || !this.newRate.destination) {
      alert('Please enter both Origin and Destination.');
      return;
    }

    if (!this.newRate.ratePerKm || this.newRate.ratePerKm <= 0) {
      this.newRate.ratePerKm = this.newRate.containerSize === '20 ft' ? 25 : 35;
    }

    if (!this.newRate.distanceKm || this.newRate.distanceKm <= 0) {
      const orig = (this.newRate.origin || '').toLowerCase();
      const dest = (this.newRate.destination || '').toLowerCase();
      if ((orig.includes('pune') && dest.includes('jnpt')) || (orig.includes('jnpt') && dest.includes('pune'))) {
        this.newRate.distanceKm = 162;
      } else {
        this.newRate.distanceKm = 45;
      }
    }

    this.recalculateNewRate();

    const payload = {
      ...this.newRate,
      originLatitude: this.newRate.originLat ?? null,
      originLongitude: this.newRate.originLng ?? null,
      destinationLatitude: this.newRate.destinationLat ?? null,
      destinationLongitude: this.newRate.destinationLng ?? null,
      siteId: this.authService.activeSiteId()
    };

    this.billingService.createRate(payload).subscribe({
      next: (saved) => {
        this.showAddRateModal.set(false);
        alert(`Route rate for ${saved.origin} ➔ ${saved.destination} saved in database!`);
        this.newRate = {
          origin: '',
          destination: '',
          originLat: undefined,
          originLng: undefined,
          destinationLat: undefined,
          destinationLng: undefined,
          vehicleType: 'Truck',
          containerSize: '40 ft',
          distanceKm: 0,
          ratePerKm: 35,
          minBaseFare: 0,
          baseRate: 0,
          status: 'Active'
        };
        this.loadRates(this.authService.activeSiteId());
        this.loadMetrics(this.authService.activeSiteId());
      },
      error: (err) => {
        console.error('Failed to save rate:', err);
        alert('Failed to save rate. Please try again.');
      }
    });
  }

  openRateActions(r: ConfiguredTripRate): void {
    if (confirm(`Do you want to delete rate for ${r.origin} ➔ ${r.destination}? Click OK to delete from database.`)) {
      this.billingService.deleteRate(r.id).subscribe({
        next: () => {
          this.loadRates();
          this.loadMetrics();
        },
        error: (err) => console.error('Error deleting rate:', err)
      });
    }
  }

  importRatesAlert(): void {
    alert('Import Rates: Upload an Excel or CSV rate sheet to bulk-import origin-destination base tariffs.');
  }

  // Helper: Convert Number to Indian Rupees Words
  numberToIndianWords(num: number): string {
    if (!num || isNaN(num) || num <= 0) return 'Zero Rupees Only';
    const a = ['', 'One ', 'Two ', 'Three ', 'Four ', 'Five ', 'Six ', 'Seven ', 'Eight ', 'Nine ', 'Ten ', 'Eleven ', 'Twelve ', 'Thirteen ', 'Fourteen ', 'Fifteen ', 'Sixteen ', 'Seventeen ', 'Eighteen ', 'Nineteen '];
    const b = ['', '', 'Twenty', 'Thirty', 'Forty', 'Fifty', 'Sixty', 'Seventy', 'Eighty', 'Ninety'];

    const formatHundreds = (n: number): string => {
      let str = '';
      if (n > 99) {
        str += a[Math.floor(n / 100)] + 'Hundred ';
        n %= 100;
      }
      if (n > 19) {
        str += b[Math.floor(n / 10)] + (n % 10 !== 0 ? ' ' + a[n % 10] : ' ');
      } else if (n > 0) {
        str += a[n];
      }
      return str;
    };

    let n = Math.round(num);
    const crore = Math.floor(n / 10000000);
    n %= 10000000;
    const lakh = Math.floor(n / 100000);
    n %= 100000;
    const thousand = Math.floor(n / 1000);
    n %= 1000;
    const remaining = n;

    let res = '';
    if (crore > 0) res += formatHundreds(crore) + 'Crore ';
    if (lakh > 0) res += formatHundreds(lakh) + 'Lakh ';
    if (thousand > 0) res += formatHundreds(thousand) + 'Thousand ';
    if (remaining > 0) res += formatHundreds(remaining);

    return 'Indian Rupees ' + res.trim() + ' Only';
  }

  prepareInvoiceSlipData(): any {
    const selected = this.getSelectedTrips();
    if (selected.length === 0) return null;

    const first = selected[0];
    const last = selected[selected.length - 1];
    const driverName = selected.map(t => t.driverName).filter(Boolean)[0] || 'Ramesh Kumar';
    const driverPhone = selected.map((t: any) => t.driverPhone).filter(Boolean)[0] || '+91 98231 44520';
    const driverLicense = selected.map((t: any) => t.driverLicense).filter(Boolean)[0] || 'MH-14-2018-009842';
    const vehiclePlate = selected.map(t => t.vehiclePlate).filter(Boolean)[0] || 'MH-14FG';
    const vehicleType = first.vehicleType || 'Container Truck';
    const totalDist = selected.reduce((sum, t) => sum + (t.distanceKm || 0), 0);
    const totalBase = this.totalSelectedAmount();
    const detention = this.detentionCharges();
    const toll = this.tollCharges();
    const taxable = this.taxableAmount();
    const tax = this.totalGst();
    const net = this.netPayable();

    const slip = {
      invoiceNumber: `INV-2026-${this.randomInvNum}`,
      createdAt: new Date().toISOString(),
      tripNumber: selected.map(t => t.tripId).join(', '),
      route: `${first.origin} → ${last.destination}`,
      driverName,
      driverPhone,
      driverLicense,
      vehiclePlate,
      vehicleType,
      trips: selected,
      baseFreight: totalBase,
      detentionCharges: detention,
      tollFuelAdvance: toll,
      taxableAmount: taxable,
      gstRate: this.gstRate(),
      gstType: this.gstType(),
      cgstAmount: this.cgstAmount(),
      sgstAmount: this.sgstAmount(),
      igstAmount: this.igstAmount(),
      taxAmount: tax,
      grandTotal: this.grandTotal(),
      netPayable: net,
      isRcm: this.isRcm(),
      sacCode: this.sacCode(),
      customerGstin: this.customerGstin(),
      transporterGstin: '27AABCS9821R1ZM',
      placeOfSupply: '27 - Maharashtra',
      ewayBillNumber: this.ewayBillNum(),
      totalDistanceKm: totalDist,
      amountInWords: this.numberToIndianWords(net),
      status: 'Ready'
    };

    this.activeInvoiceSlip.set(slip);
    return slip;
  }

  // Generate Invoice -> Calls Backend API, creates FreightInvoice in DB, marks trips invoiced
  generateInvoice(): void {
    const selected = this.getSelectedTrips();
    if (selected.length === 0) return;

    this.isGenerating.set(true);
    const tripIds = selected.map(t => t.id);

    const payload = {
      tripIds,
      gstRate: this.gstRate(),
      gstType: this.gstType(),
      sacCode: this.sacCode(),
      isRcm: this.isRcm(),
      customerGstin: this.customerGstin(),
      tollCharges: this.tollCharges(),
      detentionCharges: this.detentionCharges(),
      eWayBillNumber: this.ewayBillNum()
    };

    this.billingService.generateInvoice(payload).subscribe({
      next: (inv) => {
        this.isGenerating.set(false);
        const slip = {
          ...inv,
          trips: selected,
          amountInWords: this.numberToIndianWords(inv.netPayable)
        };
        this.activeInvoiceSlip.set(slip);
        this.showInvoicePreviewModal.set(true);
        alert(`Success! GST Tax Invoice #${inv.invoiceNumber} for ₹ ${Math.round(inv.netPayable).toLocaleString('en-IN')} has been generated and saved in database for operating driver ${inv.driverName || 'Ramesh Kumar'}!`);
        this.loadUninvoicedTrips();
        this.loadMetrics();
      },
      error: (err) => {
        this.isGenerating.set(false);
        console.error('Failed to generate invoice:', err);
        alert('Failed to generate invoice. Please check backend logs.');
      }
    });
  }

  loadInvoicesHistory(): void {
    this.loadingInvoices.set(true);
    this.billingService.getInvoices().subscribe({
      next: (invoices) => {
        this.invoicesList.set(invoices || []);
        this.loadingInvoices.set(false);
      },
      error: (err) => {
        console.error('Error loading invoices history:', err);
        this.loadingInvoices.set(false);
      }
    });
  }

  viewInvoiceSlip(inv: FreightInvoiceHistoryItem): void {
    const slip = {
      ...inv,
      amountInWords: this.numberToIndianWords(inv.netPayable)
    };
    this.activeInvoiceSlip.set(slip);
    this.randomInvNum = parseInt(inv.invoiceNumber.replace(/\D/g, '')) || 2025;
    this.openInvoiceModal();
  }

  openInvoiceModal(): void {
    if (this.selectedTripsCount() > 0) {
      this.prepareInvoiceSlipData();
    }
    this.showInvoicePreviewModal.set(true);
  }

  printInvoice(): void {
    window.print();
  }

  isInvoicePaid(inv: any): boolean {
    const s = (inv?.status || inv?.paymentStatus || '').toLowerCase();
    return s.includes('paid');
  }

  openPaymentModal(inv: any): void {
    this.selectedInvoiceForPayment.set(inv);
    this.paymentData = {
      status: 'Paid via NEFT',
      paymentReference: '',
      paymentMode: 'NEFT',
      notes: ''
    };
    this.showPaymentModal.set(true);
  }

  submitPayment(): void {
    const inv = this.selectedInvoiceForPayment();
    if (!inv || !this.paymentData.paymentReference?.trim()) {
      alert('Please enter a payment reference / UTR number.');
      return;
    }

    const payload = {
      paymentReference: this.paymentData.paymentReference.trim(),
      paymentMode: this.paymentData.paymentMode,
      paymentDate: new Date().toISOString(),
      status: `Paid via ${this.paymentData.paymentMode}`,
      notes: this.paymentData.notes
    };

    this.billingService.recordPayment(inv.id, payload).subscribe({
      next: () => {
        this.showPaymentModal.set(false);
        alert(`Payment recorded successfully for invoice ${inv.invoiceNumber}!`);
        this.loadInvoicesHistory();
        this.loadMetrics(this.authService.activeSiteId());
      },
      error: (err) => {
        console.error('Error recording payment:', err);
        alert(err.error?.message || 'Failed to record payment.');
      }
    });
  }

  openRateMapPicker(target: 'origin' | 'destination'): void {
    this.rateMapPickerTarget = target;
    if (target === 'origin' && this.newRate.originLat && this.newRate.originLng) {
      this.ratePickerLat = this.newRate.originLat;
      this.ratePickerLng = this.newRate.originLng;
      this.ratePickerAddress = this.newRate.origin || '';
    } else if (target === 'destination' && this.newRate.destinationLat && this.newRate.destinationLng) {
      this.ratePickerLat = this.newRate.destinationLat;
      this.ratePickerLng = this.newRate.destinationLng;
      this.ratePickerAddress = this.newRate.destination || '';
    } else {
      this.ratePickerLat = 18.9502;
      this.ratePickerLng = 72.9514;
      this.ratePickerAddress = '';
    }
    this.ratePickerSearchQuery = '';
    this.ratePickerSuggestions = [];
    this.showRateMapPicker = true;

    setTimeout(() => this.initRatePickerMap(), 120);
  }

  private initRatePickerMap(): void {
    const el = document.getElementById('rate-location-picker-map');
    if (!el) return;
    if (this.ratePickerMap) {
      this.ratePickerMap.remove();
      this.ratePickerMap = null;
    }

    this.ratePickerMap = L.map(el, {
      center: [this.ratePickerLat, this.ratePickerLng],
      zoom: 16,
      zoomControl: true
    });

    this.applyRatePickerTileLayer();
    this.updateRatePickerMarker();

    this.ratePickerMap.on('click', (e: L.LeafletMouseEvent) => {
      this.ratePickerLat = e.latlng.lat;
      this.ratePickerLng = e.latlng.lng;
      this.updateRatePickerMarker();
      this.reverseGeocodeRatePicker(this.ratePickerLat, this.ratePickerLng);
    });

    setTimeout(() => this.ratePickerMap?.invalidateSize(), 150);
  }

  private applyRatePickerTileLayer(): void {
    if (!this.ratePickerMap) return;
    if (this.ratePickerTileLayer) {
      this.ratePickerMap.removeLayer(this.ratePickerTileLayer);
    }
    const lyrs = this.isRatePickerSatellite ? 'y' : 'm';
    this.ratePickerTileLayer = L.tileLayer(
      `https://{s}.google.com/vt/lyrs=${lyrs}&x={x}&y={y}&z={z}`,
      { maxZoom: 21, subdomains: ['mt0', 'mt1', 'mt2', 'mt3'], attribution: '&copy; Google Maps' }
    ).addTo(this.ratePickerMap);
  }

  toggleRatePickerLayer(): void {
    this.isRatePickerSatellite = !this.isRatePickerSatellite;
    this.applyRatePickerTileLayer();
  }

  private updateRatePickerMarker(): void {
    if (!this.ratePickerMap) return;
    if (this.ratePickerMarker) {
      this.ratePickerMarker.setLatLng([this.ratePickerLat, this.ratePickerLng]);
      return;
    }

    const pinIcon = L.divIcon({
      className: 'rate-picker-pin',
      html: `<div style="transform: translate(-50%, -100%); filter: drop-shadow(0 3px 6px rgba(0,0,0,0.45));">
               <svg width="30" height="40" viewBox="0 0 28 38" fill="none">
                 <path d="M14 0C6.268 0 0 6.268 0 14c0 10.5 14 24 14 24s14-13.5 14-24C28 6.268 21.732 0 14 0z" fill="#dc2626"/>
                 <circle cx="14" cy="14" r="5.5" fill="#ffffff"/>
               </svg>
             </div>`,
      iconSize: [0, 0],
      iconAnchor: [0, 0]
    });

    this.ratePickerMarker = L.marker([this.ratePickerLat, this.ratePickerLng], {
      icon: pinIcon,
      draggable: true
    }).addTo(this.ratePickerMap);

    this.ratePickerMarker.on('dragend', (ev: L.DragEndEvent) => {
      const pt = ev.target.getLatLng();
      this.ratePickerLat = pt.lat;
      this.ratePickerLng = pt.lng;
      this.reverseGeocodeRatePicker(pt.lat, pt.lng);
    });
  }

  private async reverseGeocodeRatePicker(lat: number, lng: number): Promise<void> {
    this.ratePickerAddress = `Pinned Location (${lat.toFixed(6)}, ${lng.toFixed(6)})`;
    try {
      const res = await fetch(`https://nominatim.openstreetmap.org/reverse?format=json&lat=${lat}&lon=${lng}`);
      if (res.ok) {
        const data = await res.json();
        if (data?.display_name) {
          this.ratePickerAddress = data.display_name;
        }
      }
    } catch { }
  }

  private jumpRatePickerTo(lat: number, lng: number, address: string): void {
    this.ratePickerLat = lat;
    this.ratePickerLng = lng;
    this.ratePickerAddress = address;
    if (this.ratePickerMap) {
      this.ratePickerMap.setView([lat, lng], 17);
      this.updateRatePickerMarker();
    }
  }

  onRatePickerSearchInput(value: string): void {
    const q = (value || '').trim();
    if (!q || this.parseRateCoordinateString(q)) {
      this.ratePickerSuggestions = [];
      return;
    }
    this.ratePickerSearch$.next(q);
  }

  selectRatePickerPlace(place: PlaceSuggestion): void {
    const label = place.name + (place.description ? `, ${place.description}` : '');
    this.ratePickerSearchQuery = label;
    this.ratePickerSuggestions = [];
    this.jumpRatePickerTo(place.latitude, place.longitude, label);
  }

  searchAndFlyRatePicker(): void {
    this.ratePickerSuggestions = [];
    const q = (this.ratePickerSearchQuery || '').trim();
    if (!q) return;

    const coords = this.parseRateCoordinateString(q);
    if (coords) {
      this.jumpRatePickerTo(coords.lat, coords.lng, `GPS (${coords.lat.toFixed(5)}, ${coords.lng.toFixed(5)})`);
      return;
    }

    this.tripService.searchPlaces(q).subscribe(results => {
      if (results && results.length > 0) {
        const first = results[0];
        this.jumpRatePickerTo(first.latitude, first.longitude, first.name + (first.description ? `, ${first.description}` : ''));
      }
    });
  }

  private parseRateCoordinateString(val: string): { lat: number; lng: number } | null {
    const m = (val || '').match(/([+-]?\d{1,2}\.\d+)[,\s]+([+-]?\d{1,3}\.\d+)/);
    if (!m) return null;
    const lat = parseFloat(m[1]);
    const lng = parseFloat(m[2]);
    if (Number.isFinite(lat) && Number.isFinite(lng) && lat >= -90 && lat <= 90 && lng >= -180 && lng <= 180) {
      return { lat, lng };
    }
    return null;
  }

  confirmRateMapPicker(): void {
    const formatted = this.ratePickerAddress || `Pinned Location (${this.ratePickerLat.toFixed(5)}, ${this.ratePickerLng.toFixed(5)})`;
    if (this.rateMapPickerTarget === 'origin') {
      this.newRate.origin = formatted;
      this.newRate.originLat = this.ratePickerLat;
      this.newRate.originLng = this.ratePickerLng;
    } else {
      this.newRate.destination = formatted;
      this.newRate.destinationLat = this.ratePickerLat;
      this.newRate.destinationLng = this.ratePickerLng;
    }
    this.calculateRateDistanceAndBase();
    this.closeRateMapPicker();
  }

  closeRateMapPicker(): void {
    this.showRateMapPicker = false;
    this.ratePickerSuggestions = [];
    if (this.ratePickerMap) {
      this.ratePickerMap.remove();
      this.ratePickerMap = null;
      this.ratePickerMarker = null;
      this.ratePickerTileLayer = null;
    }
  }
}
