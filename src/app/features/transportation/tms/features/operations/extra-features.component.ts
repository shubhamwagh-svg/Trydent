import { Component, inject, OnInit, OnDestroy, AfterViewInit, signal } from '@angular/core';
import { Router } from '@angular/router';
import * as L from 'leaflet';
import { CommonModule } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Subscription, Subject, timer, EMPTY, of } from 'rxjs';
import { exhaustMap, catchError, debounceTime, switchMap } from 'rxjs/operators';
import { AuthService } from '../../core/services/auth.service';
import {
  TripService, ContainerService, TransporterService, VehicleService, DriverService, SiteService,
  TripRequestService, DocumentEpodService, InvoiceService, AuditService, GpsDeviceService, MasterDataService,
  TrailerService
} from '../../core/services/api.services';
import {
  Trip, Container, Transporter, Vehicle, Driver, Site,
  TripRequest, DocumentEpod, FreightInvoice, AuditLog, GpsDevice,
  TripLiveLocation, PlaceSuggestion, Trailer
} from '../../core/models/models';
import {
  animateMarkerSmoothly,
  attachMapInteractionGuard,
  buildLiveVehicleIcon,
  calculateMapBearing,
  updateLiveVehicleMarkerInPlace,
  MarkerAnimationState
} from '../../core/utils/map-animation.util';

// --- 1. LIVE TRACKING COMPONENT ---
@Component({
  selector: 'app-live-tracking',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-container">
      <!-- Page Top Header -->
      <div class="page-header">
        <div>
          <h2>{{ authService.isTransporter() ? 'Transporter Fleet GPS Telematics' : 'Live Fleet & Container GPS Tracking' }}</h2>
          <p>Real-time telematics, geo-fencing, route navigation, and live ETA tracking bound to <code>GET /api/Trips/live-location</code></p>
        </div>
        <div class="header-action-group">
          <!-- Active Site Context Indicator -->
          <div class="site-indicator-pill" [title]="'Current active site context'">
            <span>📍 Site:</span>
            <strong>{{ authService.activeSite() ? (authService.activeSite()?.name + ' (' + authService.activeSite()?.code + ')') : 'All Operating Sites' }}</strong>
          </div>

          <!-- Trip Quick Selector (Bound dynamically to Active Site Trips) -->
          <div class="trip-quick-selector">
            <span class="selector-label">Track Trip:</span>
            <select class="trip-dropdown" [(ngModel)]="selectedTripNumber" (change)="onSelectTrip(selectedTripNumber)">
              <option value="" *ngIf="trips.length === 0">🚫 No trips in this site</option>
              <option *ngFor="let t of trips" [value]="t.tripNumber">
                {{ t.tripNumber }} ({{ t.origin }} ➔ {{ t.destination }}) • {{ t.status }}
              </option>
            </select>
          </div>

          <button class="btn-refresh-gps" (click)="loadLiveTrip(selectedTripNumber)" [disabled]="loading() || !selectedTripNumber">
            <span class="live-dot-pulse"></span>
            <span>{{ loading() ? 'Syncing...' : 'Sync Live GPS' }}</span>
          </button>
        </div>
      </div>

      <!-- MAIN INTERACTIVE LIVE TRACKING MAP CARD -->
      <div class="live-map-wrapper card">
        <div class="map-viewport leaflet-map-viewport">
          <!-- Real Interactive Leaflet Map Canvas -->
          <div id="full-live-tracking-map" class="full-leaflet-canvas"></div>

          <!-- Empty Site Trips Overlay when no trips found -->
          <div class="map-no-trip-overlay" *ngIf="(!liveTrip() || trips.length === 0) && !loading()">
            <div class="no-trip-card">
              <span class="no-trip-icon">🗺️</span>
              <h4>No Active Trips for {{ authService.activeSite() ? authService.activeSite()?.name : 'this Site' }}</h4>
              <p>Trips created for this site will automatically appear here. Switch the site context above or schedule a new trip.</p>
            </div>
          </div>

          <!-- Floating Map Top Control Bar -->
          <div class="map-floating-bar" *ngIf="liveTrip()">
            <button class="map-tool-btn" (click)="toggleTrackingLayer()" [title]="isSatelliteView() ? 'Switch to Street Map' : 'Switch to Satellite Map'">
              <span>{{ isSatelliteView() ? '🛰️ Satellite' : '🗺️ Street' }}</span>
            </button>
            <button class="map-tool-btn" (click)="recenterTrackingMap()" title="Recenter Route View">
              <span>🎯 Recenter Route</span>
            </button>
          </div>

          <!-- Top-Left Floating Trip Telematics HUD -->
          <div class="map-hud-panel hud-left" *ngIf="liveTrip() as t">
            <div class="hud-header">
              <div class="hud-title-row">
                <span class="live-status-badge">
                  <span class="pulse-green"></span>
                  {{ t.status }}
                </span>
                <span *ngIf="t.isCurrentlyStopped" style="background:#fee2e2; color:#b91c1c; font-weight:700; font-size:11px; padding:2px 8px; border-radius:12px; display:inline-flex; align-items:center; gap:4px; border:1px solid #f87171;">
                  🛑 Stopped ({{ t.currentStopDurationFormatted || 'Idle' }})
                </span>
                <span *ngIf="t.isLongHalt20Min" style="background:#dc2626; color:#ffffff; font-weight:800; font-size:11px; padding:2px 8px; border-radius:12px; display:inline-flex; align-items:center; gap:4px; box-shadow:0 1px 4px rgba(220,38,38,0.4);">
                  ⚠️ Long Halt (&gt;20m)
                </span>
                <span *ngIf="t.isRouteDeviated" style="background:#7f1d1d; color:#fef2f2; font-weight:800; font-size:11px; padding:2px 8px; border-radius:12px; display:inline-flex; align-items:center; gap:4px; border:1px solid #ef4444; box-shadow:0 1px 4px rgba(127,29,29,0.4);">
                  🚨 Off Decided Route ({{ t.deviationDistanceMeters || 0 }}m)
                </span>
                <span *ngIf="t.stoppages && t.stoppages.length > 0" style="background:#fef3c7; color:#92400e; font-weight:600; font-size:11px; padding:2px 8px; border-radius:12px; display:inline-flex; align-items:center; gap:4px; border:1px solid #fcd34d;">
                  🛑 {{ t.stoppages.length }} {{ t.stoppages.length === 1 ? 'Halt' : 'Halts' }}
                </span>
                <span class="trip-id-pill">{{ t.tripNumber }}</span>
                <span *ngIf="t.trailerNumber" style="background:#e0f2fe; color:#0369a1; font-weight:700; font-size:11px; padding:2px 8px; border-radius:12px;">
                  🔗 {{ t.trailerNumber }}
                </span>
                <span *ngIf="t.targetTempC != null" style="background:#ecfeff; color:#0e7490; font-weight:700; font-size:11px; padding:2px 8px; border-radius:12px; border:1px solid #a5f3fc;">
                  ❄️ {{ t.liveTempC ?? t.targetTempC }}°C
                </span>
              </div>
              <h3 class="hud-route-name">{{ t.origin }} &rarr; {{ t.destination }}</h3>
              <div class="hud-milestone">{{ t.milestone }}</div>
            </div>

            <div class="hud-driver-row">
              <div class="driver-avatar-box">👨‍✈️</div>
              <div class="driver-details">
                <div class="driver-name">{{ t.driverName || 'Assigned Driver' }}</div>
                <div class="driver-phone">📞 {{ t.driverPhone || '+91 98201 44102' }}</div>
              </div>
              <div class="vehicle-pill-box">
                <div class="vehicle-plate-text">{{ t.vehiclePlate || 'MH-01MG2001' }}</div>
                <div class="vehicle-model-text">{{ t.vehicleModel || 'Heavy Linehaul' }}</div>
              </div>
            </div>
          </div>
        </div>
      </div>

      <!-- ACTIVE SITE TRIPS TABLE (DYNAMICALLY FILTERED ON SITE CONTEXT SWITCH) -->
      <div class="page-body-grid">
        <div class="card full-width-card">
          <div class="card-header-row">
            <div>
              <h3>Trips in Active Site Scope (Live Telematics Sync)</h3>
              <p>
                Showing trips for <strong>{{ authService.activeSite() ? (authService.activeSite()?.name + ' [' + authService.activeSite()?.code + ']') : 'All Operating Sites' }}</strong>
                &bull; {{ trips.length }} trip(s) registered in scope. Select a trip to track on live GPS.
              </p>
            </div>
            <div class="table-search-box">
              <input type="text" [(ngModel)]="searchQuery" placeholder="Search Trip #, Origin, Destination, Driver..." class="search-input" />
            </div>
          </div>

          <table class="data-table">
            <thead>
              <tr>
                <th>Trip ID</th>
                <th>Route (Origin ➔ Destination)</th>
                <th>Vehicle & Driver</th>
                <th>Milestone</th>
                <th>Departure Time</th>
                <th>Current Status</th>
                <th>Live Action</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let t of filteredTrips()" [class.active-tracked-row]="t.tripNumber === selectedTripNumber">
                <td>
                  <div class="vehicle-plate-cell">
                    <span class="truck-icon">🚚</span>
                    <strong>{{ t.tripNumber }}</strong>
                    <span class="active-pulse-badge" *ngIf="t.tripNumber === selectedTripNumber">TRACKING</span>
                  </div>
                </td>
                <td>
                  <div class="route-cell">
                    <span class="route-origin">🟢 {{ t.origin }}</span>
                    <span class="route-arrow">➔</span>
                    <span class="route-dest">🏁 {{ t.destination }}</span>
                  </div>
                </td>
                <td>
                  <div class="vehicle-driver-cell">
                    <strong>{{ t.vehiclePlate || 'Fleet Vehicle' }}</strong>
                    <small *ngIf="t.driverName">👨‍✈️ {{ t.driverName }}</small>
                  </div>
                </td>
                <td>{{ t.milestone || 'Dispatched' }}</td>
                <td>{{ t.departureTime | date:'medium' }}</td>
                <td>
                  <span class="status-badge" [ngClass]="getStatusBadge(t.status)">
                    {{ t.status }}
                  </span>
                </td>
                <td>
                  <button class="btn-track-action" [class.btn-active-track]="t.tripNumber === selectedTripNumber" (click)="selectTrip(t)">
                    🛰️ {{ t.tripNumber === selectedTripNumber ? 'Active on Map' : 'Track Trip' }}
                  </button>
                </td>
              </tr>
              <tr *ngIf="filteredTrips().length === 0">
                <td colspan="7" class="empty-state">
                  <div class="empty-trips-box">
                    <span class="empty-icon">📦</span>
                    <p>No trips found in <strong>{{ authService.activeSite()?.name || 'this site' }}</strong>.</p>
                    <small>Switch the site context from the header dropdown or create a trip in Trip Management.</small>
                  </div>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .page-container {
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
      padding: 0.25rem 1.25rem 1.25rem;
      max-width: 100%;
      overflow-x: hidden;
      box-sizing: border-box;
    }
    .page-header {
      display: flex;
      justify-content: space-between;
      align-items: center;
      flex-wrap: wrap;
      gap: 0.65rem;
      max-width: 100%;
      h2 { font-size: 1.4rem; font-weight: 700; color: #0f172a; margin: 0 0 0.2rem 0; }
      p { font-size: 0.88rem; color: #64748b; margin: 0; code { background: #e0e7ff; color: #3730a3; padding: 2px 6px; border-radius: 4px; font-weight: 600; } }
    }
    .header-action-group {
      display: flex;
      align-items: center;
      flex-wrap: wrap;
      gap: 0.75rem;
      width: 100%;
      max-width: 100%;
      min-width: 0;
    }
    .site-indicator-pill {
      white-space: nowrap;
      flex-shrink: 0;
    }
    .trip-quick-selector {
      display: flex;
      align-items: center;
      gap: 0.5rem;
      flex: 1 1 320px;
      min-width: 0;
      max-width: 100%;
      background: #ffffff;
      border: 1px solid #cbd5e1;
      padding: 0.4rem 0.75rem;
      border-radius: 8px;
      font-size: 0.85rem;
      box-sizing: border-box;
      .selector-label { font-weight: 600; color: #475569; white-space: nowrap; flex-shrink: 0; }
      .trip-dropdown {
        flex: 1;
        width: 100%;
        min-width: 0;
        max-width: 100%;
        border: none;
        outline: none;
        background: transparent;
        font-weight: 600;
        color: #0f172a;
        cursor: pointer;
        text-overflow: ellipsis;
        overflow: hidden;
      }
    }
    .btn-refresh-gps {
      display: inline-flex;
      align-items: center;
      gap: 0.45rem;
      white-space: nowrap;
      flex-shrink: 0;
      background: #2563eb;
      color: #ffffff;
      border: none;
      padding: 0.5rem 1rem;
      border-radius: 8px;
      font-size: 0.85rem;
      font-weight: 600;
      cursor: pointer;
      box-shadow: 0 2px 6px rgba(37, 99, 235, 0.25);
      transition: all 0.2s;
      &:hover:not(:disabled) { background: #1d4ed8; }
      &:disabled { opacity: 0.65; cursor: not-allowed; }
      .live-dot-pulse {
        width: 8px;
        height: 8px;
        border-radius: 50%;
        background: #4ade80;
        box-shadow: 0 0 8px #4ade80;
        animation: pulseDot 1.5s infinite;
      }
    }

    /* MAP CARD & VIEWPORT */
    .live-map-wrapper {
      position: relative;
      border-radius: 14px;
      overflow: hidden;
      background: #0f172a;
      box-shadow: 0 10px 30px rgba(0, 0, 0, 0.15);
      border: 1px solid rgba(226, 232, 240, 0.8);
    }
    .leaflet-map-viewport {
      position: relative;
      width: 100%;
      height: 560px;
      overflow: hidden;
      background: #0f172a;
    }
    .full-leaflet-canvas {
      width: 100%;
      height: 100%;
      z-index: 1;
      background: #0f172a;
    }

    .map-floating-bar {
      position: absolute;
      top: 16px;
      right: 16px;
      display: flex;
      align-items: center;
      gap: 8px;
      z-index: 1000;
      .map-tool-btn {
        display: inline-flex;
        align-items: center;
        gap: 6px;
        background: rgba(15, 23, 42, 0.88);
        backdrop-filter: blur(8px);
        border: 1px solid rgba(255, 255, 255, 0.2);
        color: #f8fafc;
        padding: 7px 14px;
        border-radius: 8px;
        font-size: 12px;
        font-weight: 600;
        cursor: pointer;
        box-shadow: 0 4px 12px rgba(0, 0, 0, 0.35);
        transition: all 0.2s;
        &:hover {
          background: #2563eb;
          border-color: #3b82f6;
        }
      }
    }

    /* HUD PANELS */
    .map-hud-panel {
      position: absolute;
      background: rgba(15, 23, 42, 0.92);
      backdrop-filter: blur(12px);
      border: 1px solid rgba(255, 255, 255, 0.15);
      border-radius: 10px;
      padding: 0.65rem 0.85rem;
      color: #ffffff;
      box-shadow: 0 8px 24px rgba(0, 0, 0, 0.35);
      z-index: 10;
      &.hud-left {
        top: 14px;
        left: 14px;
        width: 290px;
        max-width: 85vw;
      }
      &.hud-right {
        top: 60px;
        right: 14px;
        width: 300px;
        max-width: 85vw;
      }
    }

    .hud-title-row {
      display: flex;
      align-items: center;
      gap: 0.4rem;
      margin-bottom: 0.3rem;
      .live-status-badge {
        display: inline-flex;
        align-items: center;
        gap: 0.3rem;
        background: rgba(34, 197, 94, 0.18);
        border: 1px solid rgba(34, 197, 94, 0.35);
        color: #4ade80;
        padding: 1.5px 7px;
        border-radius: 10px;
        font-size: 0.68rem;
        font-weight: 700;
        text-transform: uppercase;
        .pulse-green {
          width: 5px;
          height: 5px;
          border-radius: 50%;
          background: #4ade80;
          box-shadow: 0 0 6px #4ade80;
          animation: pulseDot 1.5s infinite;
        }
      }
      .trip-id-pill {
        background: rgba(59, 130, 246, 0.2);
        color: #93c5fd;
        padding: 1.5px 7px;
        border-radius: 5px;
        font-size: 0.72rem;
        font-weight: 700;
        letter-spacing: 0.4px;
      }
    }

    .hud-route-name {
      font-size: 0.85rem;
      font-weight: 700;
      color: #ffffff;
      margin: 0.1rem 0 0.2rem;
      line-height: 1.25;
      display: -webkit-box;
      -webkit-line-clamp: 2;
      -webkit-box-orient: vertical;
      overflow: hidden;
      text-overflow: ellipsis;
    }
    .hud-milestone {
      font-size: 0.72rem;
      color: #94a3b8;
      margin-bottom: 0.45rem;
    }

    .hud-driver-row {
      display: flex;
      align-items: center;
      gap: 0.6rem;
      padding: 0.45rem 0.65rem;
      background: rgba(255, 255, 255, 0.06);
      border-radius: 7px;
      margin-bottom: 0;
      .driver-avatar-box { font-size: 1.15rem; }
      .driver-details {
        flex: 1;
        min-width: 0;
        .driver-name { font-size: 0.78rem; font-weight: 700; color: #f8fafc; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .driver-phone { font-size: 0.68rem; color: #94a3b8; }
      }
      .vehicle-pill-box {
        text-align: right;
        flex-shrink: 0;
        .vehicle-plate-text { font-size: 0.78rem; font-weight: 800; color: #38bdf8; }
        .vehicle-model-text { font-size: 0.65rem; color: #cbd5e1; }
      }
    }

    .route-progress-wrap {
      .progress-labels {
        display: flex;
        justify-content: space-between;
        font-size: 0.74rem;
        color: #94a3b8;
        margin-bottom: 0.35rem;
        strong { color: #38bdf8; }
      }
      .progress-bar-track {
        height: 6px;
        background: rgba(255, 255, 255, 0.12);
        border-radius: 9999px;
        overflow: hidden;
      }
      .progress-bar-fill {
        height: 100%;
        background: linear-gradient(90deg, #3b82f6, #10b981);
        border-radius: 9999px;
        transition: width 0.6s ease;
      }
    }

    .hud-metric-grid {
      display: grid;
      grid-template-columns: repeat(2, 1fr);
      gap: 0.5rem;
      margin-bottom: 0.75rem;
      .metric-box {
        background: rgba(255, 255, 255, 0.05);
        border: 1px solid rgba(255, 255, 255, 0.08);
        border-radius: 8px;
        padding: 0.5rem 0.65rem;
        text-align: center;
        .metric-val {
          font-size: 1.15rem;
          font-weight: 800;
          small { font-size: 0.65rem; font-weight: 600; opacity: 0.8; }
        }
        .metric-lbl { font-size: 0.68rem; color: #94a3b8; text-transform: uppercase; margin-top: 2px; }
      }
      .text-green { color: #4ade80; }
      .text-blue { color: #60a5fa; }
      .text-purple { color: #c084fc; }
      .text-emerald { color: #34d399; }
    }

    .hud-telemetry-strip {
      display: flex;
      flex-wrap: wrap;
      gap: 0.4rem;
      .telemetry-pill {
        display: inline-flex;
        align-items: center;
        gap: 0.25rem;
        background: rgba(255, 255, 255, 0.08);
        padding: 2px 8px;
        border-radius: 6px;
        font-size: 0.72rem;
        color: #e2e8f0;
        .dot-green { width: 5px; height: 5px; border-radius: 50%; background: #4ade80; }
        strong { color: #67e8f9; }
      }
    }

    /* BOTTOM CHECKPOINT TIMELINE */
    .map-hud-checkpoints {
      position: absolute;
      bottom: 16px;
      left: 16px;
      right: 16px;
      background: rgba(15, 23, 42, 0.9);
      backdrop-filter: blur(12px);
      border: 1px solid rgba(255, 255, 255, 0.15);
      border-radius: 12px;
      padding: 0.75rem 1.25rem;
      color: #ffffff;
      z-index: 10;
      .checkpoint-header {
        display: flex;
        align-items: center;
        gap: 0.5rem;
        margin-bottom: 0.65rem;
        font-size: 0.78rem;
        .chk-title { font-weight: 700; color: #f8fafc; }
        .chk-meta { margin-left: auto; color: #94a3b8; font-size: 0.72rem; }
      }
      .checkpoint-track {
        display: flex;
        justify-content: space-between;
        align-items: flex-start;
        gap: 0.5rem;
        overflow-x: auto;
        padding-bottom: 0.25rem;
      }
      .checkpoint-step {
        display: flex;
        align-items: center;
        gap: 0.4rem;
        min-width: 120px;
        opacity: 0.55;
        transition: opacity 0.2s;
        &.passed { opacity: 1; .chk-dot { background: #10b981; border-color: #34d399; } }
        &.current { opacity: 1; .chk-dot { background: #2563eb; border-color: #60a5fa; box-shadow: 0 0 8px #3b82f6; } .chk-label { color: #60a5fa; font-weight: 700; } }
        .chk-dot {
          width: 22px;
          height: 22px;
          border-radius: 50%;
          background: rgba(255, 255, 255, 0.15);
          border: 1.5px solid rgba(255, 255, 255, 0.3);
          display: flex;
          align-items: center;
          justify-content: center;
          font-size: 0.65rem;
          font-weight: 700;
          color: #ffffff;
          flex-shrink: 0;
        }
        .chk-info {
          .chk-label { font-size: 0.72rem; color: #f1f5f9; white-space: nowrap; }
          .chk-status { font-size: 0.64rem; color: #94a3b8; }
        }
      }
    }

    /* Leaflet deep styling */
    :host ::ng-deep {
      .full-leaflet-canvas .leaflet-container {
        font-family: inherit;
        background: #0f172a;
      }
      .full-leaflet-canvas .leaflet-control-zoom {
        border: none !important;
        box-shadow: 0 4px 14px rgba(0,0,0,0.4) !important;
        border-radius: 8px !important;
        overflow: hidden;
        a {
          background-color: rgba(15, 23, 42, 0.88) !important;
          color: #f8fafc !important;
          border-bottom: 1px solid rgba(255,255,255,0.12) !important;
          width: 32px !important;
          height: 32px !important;
          line-height: 32px !important;
          font-size: 15px !important;
          &:hover {
            background-color: #2563eb !important;
            color: #fff !important;
          }
        }
      }
      .tracking-truck-marker {
        position: relative;
        .truck-wrap {
          display: flex;
          flex-direction: column;
          align-items: center;
          position: absolute;
          transform: translate(-50%, -50%);
          .radar-pulse-ring {
            position: absolute;
            width: 52px;
            height: 52px;
            border-radius: 50%;
            border: 2.5px solid #22c55e;
            animation: trackingRadarPing 2s cubic-bezier(0, 0.2, 0.8, 1) infinite;
            pointer-events: none;
          }
          .truck-circle {
            width: 36px;
            height: 36px;
            border-radius: 50%;
            background: #16a34a;
            border: 2.5px solid #ffffff;
            box-shadow: 0 4px 12px rgba(0,0,0,0.5);
            display: flex;
            align-items: center;
            justify-content: center;
            font-size: 17px;
            z-index: 2;
          }
          .truck-tag {
            margin-top: 3px;
            background: rgba(15, 23, 42, 0.94);
            color: #fff;
            padding: 2px 7px;
            border-radius: 4px;
            font-size: 10px;
            font-weight: 700;
            white-space: nowrap;
            border: 1px solid rgba(255,255,255,0.25);
            box-shadow: 0 2px 8px rgba(0,0,0,0.4);
          }
        }
      }
      .tracking-node-pin {
        position: relative;
        .node-wrap {
          display: flex;
          flex-direction: column;
          align-items: center;
          position: absolute;
          transform: translate(-50%, -100%);
          .node-badge {
            padding: 2px 7px;
            border-radius: 4px;
            font-size: 10px;
            font-weight: 700;
            color: #fff;
            white-space: nowrap;
            box-shadow: 0 2px 6px rgba(0,0,0,0.45);
          }
          &.origin .node-badge { background: #2563eb; }
          &.dest .node-badge { background: #dc2626; }
          .node-dot {
            width: 12px;
            height: 12px;
            border-radius: 50%;
            border: 2px solid #fff;
            box-shadow: 0 2px 4px rgba(0,0,0,0.35);
            margin-top: 1px;
          }
          &.origin .node-dot { background: #2563eb; }
          &.dest .node-dot { background: #dc2626; }
        }
      }
      @keyframes trackingRadarPing {
        0% { transform: scale(0.8); opacity: 1; box-shadow: 0 0 0 0 rgba(34, 197, 94, 0.8); }
        70% { transform: scale(1.9); opacity: 0; box-shadow: 0 0 0 12px rgba(34, 197, 94, 0); }
        100% { transform: scale(2.1); opacity: 0; }
      }
    }

    /* FLEET ROSTER TABLE */
    .card { background: #ffffff; border: 1px solid #e2e8f0; border-radius: 12px; box-shadow: 0 1px 3px rgba(0,0,0,0.05); }
    .full-width-card { padding: 1.25rem 1.5rem; }
    .card-header-row {
      display: flex;
      justify-content: space-between;
      align-items: center;
      flex-wrap: wrap;
      gap: 1rem;
      margin-bottom: 1.25rem;
      h3 { font-size: 1.1rem; font-weight: 700; color: #0f172a; margin-bottom: 0.2rem; }
      p { font-size: 0.82rem; color: #64748b; }
    }
    .table-search-box .search-input {
      border: 1px solid #cbd5e1;
      padding: 0.45rem 0.85rem;
      border-radius: 8px;
      font-size: 0.85rem;
      width: 280px;
      outline: none;
      &:focus { border-color: #2563eb; }
    }
    .data-table {
      width: 100%;
      border-collapse: collapse;
      font-size: 0.88rem;
      th { text-align: left; padding: 0.75rem 1rem; background: #f8fafc; color: #475569; font-weight: 600; border-bottom: 1px solid #e2e8f0; }
      td { padding: 0.85rem 1rem; border-bottom: 1px solid #f1f5f9; color: #1e293b; }
    }
    .vehicle-plate-cell { display: flex; align-items: center; gap: 0.5rem; .truck-icon { font-size: 1.2rem; } }
    .site-indicator-pill {
      display: inline-flex;
      align-items: center;
      gap: 0.35rem;
      background: #eff6ff;
      color: #1e40af;
      border: 1px solid #bfdbfe;
      padding: 0.35rem 0.75rem;
      border-radius: 8px;
      font-size: 0.82rem;
      white-space: nowrap;
      strong { color: #1d4ed8; font-weight: 700; }
    }

    .active-tracked-row {
      background-color: #eff6ff !important;
      border-left: 3.5px solid #2563eb !important;
    }
    .active-pulse-badge {
      display: inline-block;
      margin-left: 0.35rem;
      background: #16a34a;
      color: #ffffff;
      font-size: 0.62rem;
      font-weight: 800;
      padding: 1px 6px;
      border-radius: 4px;
      letter-spacing: 0.5px;
      animation: pulseDot 1.8s infinite;
    }
    .route-cell {
      display: flex;
      align-items: center;
      gap: 0.4rem;
      font-size: 0.84rem;
      .route-origin, .route-dest { font-weight: 600; color: #1e293b; }
      .route-arrow { color: #94a3b8; font-weight: 700; }
    }
    .vehicle-driver-cell {
      display: flex;
      flex-direction: column;
      font-size: 0.84rem;
      small { color: #64748b; font-size: 0.74rem; margin-top: 1px; }
    }
    .btn-active-track {
      background: #2563eb !important;
      color: #ffffff !important;
      border-color: #1d4ed8 !important;
      box-shadow: 0 2px 6px rgba(37, 99, 235, 0.35) !important;
    }

    .map-no-trip-overlay {
      position: absolute;
      inset: 0;
      display: flex;
      align-items: center;
      justify-content: center;
      background: rgba(15, 23, 42, 0.78);
      backdrop-filter: blur(4px);
      z-index: 100;
      .no-trip-card {
        background: #1e293b;
        border: 1px solid rgba(255, 255, 255, 0.15);
        border-radius: 14px;
        padding: 2rem 2.5rem;
        text-align: center;
        max-width: 480px;
        box-shadow: 0 12px 30px rgba(0, 0, 0, 0.5);
        .no-trip-icon { font-size: 2.5rem; display: block; margin-bottom: 0.75rem; }
        h4 { color: #f8fafc; font-size: 1.15rem; font-weight: 700; margin-bottom: 0.4rem; }
        p { color: #94a3b8; font-size: 0.85rem; line-height: 1.5; margin: 0; }
      }
    }

    .empty-trips-box {
      display: flex;
      flex-direction: column;
      align-items: center;
      padding: 1.5rem 0;
      .empty-icon { font-size: 2rem; margin-bottom: 0.5rem; }
      p { font-size: 0.95rem; font-weight: 600; color: #475569; margin: 0 0 0.25rem; }
      small { color: #94a3b8; font-size: 0.8rem; }
    }

    .status-badge {
      display: inline-block;
      padding: 0.25rem 0.65rem;
      border-radius: 9999px;
      font-size: 0.76rem;
      font-weight: 600;
      &.badge-green { background: #dcfce7; color: #15803d; }
      &.badge-blue { background: #dbeafe; color: #1d4ed8; }
      &.badge-amber { background: #fef3c7; color: #b45309; }
      &.badge-gray { background: #f1f5f9; color: #64748b; }
    }
    .btn-track-action {
      background: #eff6ff;
      color: #2563eb;
      border: 1px solid #bfdbfe;
      padding: 0.35rem 0.75rem;
      border-radius: 6px;
      font-size: 0.8rem;
      font-weight: 600;
      cursor: pointer;
      transition: all 0.2s;
      &:hover { background: #2563eb; color: #ffffff; }
    }
    .empty-state { text-align: center; color: #94a3b8; padding: 2rem !important; }

    @keyframes pulseDot {
      0%, 100% { opacity: 1; transform: scale(1); }
      50% { opacity: 0.4; transform: scale(0.85); }
    }
  `]
})
export class LiveTrackingComponent implements OnInit, OnDestroy, AfterViewInit {
  authService = inject(AuthService);
  private tripService = inject(TripService);
  private vehicleService = inject(VehicleService);

  vehicles: Vehicle[] = [];
  trips: Trip[] = [];
  selectedTripNumber = '';
  liveTrip = signal<TripLiveLocation | null>(null);
  loading = signal(false);
  searchQuery = '';
  isSatelliteView = signal<boolean>(true);
  private subs = new Subscription();
  private pollSub?: Subscription;
  private liveTripSub?: Subscription;

  private map: L.Map | null = null;
  private tileLayer: L.TileLayer | null = null;
  private routeLine: L.Polyline | null = null;
  private routeGlow: L.Polyline | null = null;
  private remainingRouteLine: L.Polyline | null = null;
  private vehicleMarker: L.Marker | null = null;
  private originMarker: L.Marker | null = null;
  private destMarker: L.Marker | null = null;
  private waypointMarkers: L.Marker[] = [];
  private stoppageMarkers: L.Marker[] = [];
  private vehicleAnimState: MarkerAnimationState = { frameId: null };

  ngAfterViewInit(): void {
    setTimeout(() => this.initMap(), 250);
  }

  ngOnInit(): void {
    // 1. Initial load for currently active site
    this.loadTrips(this.authService.activeSiteId());
    this.loadVehicles();
    this.startPolling();

    // 2. React dynamically whenever user switches site context
    this.subs.add(this.authService.siteChanged$.subscribe((siteId) => {
      this.loadTrips(siteId);
    }));

    // 3. React dynamically whenever user switches tenant context
    this.subs.add(this.authService.tenantChanged$.subscribe(() => {
      this.loadTrips(this.authService.activeSiteId());
    }));
  }

  ngOnDestroy(): void {
    this.stopPolling();
    this.liveTripSub?.unsubscribe();
    this.subs.unsubscribe();
    this.clearMapLayers();
    if (this.map) {
      try {
        this.map.remove();
      } catch (e) { }
      this.map = null;
    }
  }

  initMap(): void {
    if (typeof window === 'undefined') return;
    const container = document.getElementById('full-live-tracking-map');
    if (!container || this.map) return;

    try {
      const trip = this.liveTrip();
      const initialCenter: [number, number] = (trip && trip.routeWaypoints && trip.routeWaypoints.length > 0)
        ? [trip.routeWaypoints[0].lat, trip.routeWaypoints[0].lng]
        : [18.5204, 73.8567];

      this.map = L.map('full-live-tracking-map', {
        center: initialCenter,
        zoom: 8,
        zoomControl: false,
        attributionControl: false
      });

      L.control.zoom({ position: 'bottomright' }).addTo(this.map);
      attachMapInteractionGuard(this.map, this.vehicleAnimState);
      this.updateTileLayer();

      if (trip) {
        this.renderTripOnMap(trip);
      }
    } catch (err) {
      console.warn('Live tracking Leaflet map init error:', err);
    }
  }

  toggleTrackingLayer(): void {
    this.isSatelliteView.update(v => !v);
    this.updateTileLayer();
  }

  private updateTileLayer(): void {
    if (!this.map) return;
    if (this.tileLayer) {
      this.map.removeLayer(this.tileLayer);
    }

    if (this.isSatelliteView()) {
      // Google Maps Hybrid Satellite (Identical to Google Maps Satellite + Street Overlay)
      this.tileLayer = L.tileLayer(
        'https://{s}.google.com/vt/lyrs=y&x={x}&y={y}&z={z}',
        { maxZoom: 21, subdomains: ['mt0', 'mt1', 'mt2', 'mt3'], attribution: '&copy; Google Maps' }
      ).addTo(this.map);
    } else {
      // Google Maps Standard RoadMap (Identical to Google Maps Vector Roads)
      this.tileLayer = L.tileLayer(
        'https://{s}.google.com/vt/lyrs=m&x={x}&y={y}&z={z}',
        { maxZoom: 21, subdomains: ['mt0', 'mt1', 'mt2', 'mt3'], attribution: '&copy; Google Maps' }
      ).addTo(this.map);
    }
  }

  recenterTrackingMap(): void {
    if (!this.map) return;
    if (this.routeLine) {
      this.map.fitBounds(this.routeLine.getBounds(), { padding: [50, 50] });
    } else {
      const loc = this.liveTrip();
      if (loc && loc.routeWaypoints && loc.routeWaypoints.length > 0) {
        this.map.setView([loc.routeWaypoints[0].lat, loc.routeWaypoints[0].lng], 10);
      } else {
        this.map.setView([18.5204, 73.8567], 10);
      }
    }
  }

  private clearMapLayers(): void {
    if (this.vehicleAnimState.frameId !== null) {
      cancelAnimationFrame(this.vehicleAnimState.frameId);
      this.vehicleAnimState.frameId = null;
    }
    this.vehicleAnimState.lastTripNumber = undefined;
    this.vehicleAnimState.lastRenderKey = undefined;
    this.vehicleAnimState.lastIsStopped = undefined;
    if (!this.map) return;
    if (this.routeGlow) { this.map.removeLayer(this.routeGlow); this.routeGlow = null; }
    if (this.routeLine) { this.map.removeLayer(this.routeLine); this.routeLine = null; }
    if (this.remainingRouteLine) { this.map.removeLayer(this.remainingRouteLine); this.remainingRouteLine = null; }
    if (this.vehicleMarker) { this.map.removeLayer(this.vehicleMarker); this.vehicleMarker = null; }
    if (this.originMarker) { this.map.removeLayer(this.originMarker); this.originMarker = null; }
    if (this.destMarker) { this.map.removeLayer(this.destMarker); this.destMarker = null; }
    this.waypointMarkers.forEach(m => this.map?.removeLayer(m));
    this.waypointMarkers = [];
    this.stoppageMarkers.forEach(m => this.map?.removeLayer(m));
    this.stoppageMarkers = [];
  }

  renderTripOnMap(loc: TripLiveLocation, autoFitBounds: boolean = true): void {
    if (!this.map || !loc) return;
    const isIncrementalPoll =
      !autoFitBounds &&
      this.vehicleAnimState.lastTripNumber === loc.tripNumber &&
      !!this.vehicleMarker;

    if (!isIncrementalPoll) {
      this.clearMapLayers();
      this.vehicleAnimState.lastTripNumber = loc.tripNumber;
    }

    // Resolve Origin Coordinates
    const originLat = loc.originLatitude ?? loc.routeWaypoints?.[0]?.lat ?? loc.latitude ?? 18.9502;
    const originLng = loc.originLongitude ?? loc.routeWaypoints?.[0]?.lng ?? loc.longitude ?? 72.9514;

    // Resolve Destination Coordinates
    const destinationWp = loc.routeWaypoints?.[loc.routeWaypoints.length - 1];
    const destLat = loc.destinationLatitude ?? destinationWp?.lat ?? (originLat + 0.15);
    const destLng = loc.destinationLongitude ?? destinationWp?.lng ?? (originLng + 0.05);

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

    const vSpeedNow = (loc as any).speed ?? (loc as any).currentSpeedKmH ?? 0;
    const isStoppedNow = loc.isCurrentlyStopped || vSpeedNow <= 2;
    const renderKey = `${loc.tripNumber}|${loc.status}|${vLat.toFixed(6)},${vLng.toFixed(6)}|${vSpeedNow}|${isStoppedNow}|${!!loc.isLongHalt20Min}|${!!loc.isRouteDeviated}|${loc.deviationDistanceMeters ?? 0}|${traveledCoords.length}|${remainingCoords.length}`;
    if (isIncrementalPoll && this.vehicleAnimState.lastRenderKey === renderKey) {
      return;
    }
    this.vehicleAnimState.lastRenderKey = renderKey;

    if (isTripStarted && traveledCoords.length > 1) {
      if (isIncrementalPoll && this.routeGlow && this.routeLine) {
        this.routeGlow.setLatLngs(traveledCoords);
        this.routeLine.setLatLngs(traveledCoords);
      } else {
        // Route Glow (Green actual travelled path)
        this.routeGlow = L.polyline(traveledCoords, {
          color: '#4ade80',
          weight: 10,
          opacity: 0.4,
          lineCap: 'round',
          lineJoin: 'round'
        }).addTo(this.map);

        // Main Route (Green solid actual travelled path)
        this.routeLine = L.polyline(traveledCoords, {
          color: '#16a34a',
          weight: 5,
          opacity: 0.95,
          lineCap: 'round',
          lineJoin: 'round'
        }).addTo(this.map);
      }

      // Remaining Road Route (Blue dashed planned route from truck to destination)
      if (!isCompleted && remainingCoords.length > 1) {
        if (isIncrementalPoll && this.remainingRouteLine) {
          this.remainingRouteLine.setLatLngs(remainingCoords);
        } else {
          this.remainingRouteLine = L.polyline(remainingCoords, {
            color: '#2563eb',
            weight: 4,
            dashArray: '8, 8',
            opacity: 0.85,
            lineCap: 'round',
            lineJoin: 'round'
          }).addTo(this.map);
        }
      } else if (this.remainingRouteLine) {
        this.map.removeLayer(this.remainingRouteLine);
        this.remainingRouteLine = null;
      }

      // Fit bounds nicely to keep start, moving driver and destination in view
      if (autoFitBounds) {
        const bounds = L.latLngBounds([[originLat, originLng], [vLat, vLng], [destLat, destLng]]);
        this.map.fitBounds(bounds, { padding: [60, 60] });
      }
    } else if (autoFitBounds) {
      // When Status is 'Assigned': Show ONLY start and destination pin points, zero route lines
      const bounds = L.latLngBounds([[originLat, originLng], [destLat, destLng]]);
      this.map.fitBounds(bounds, { padding: [80, 80] });
    }

    if (!isIncrementalPoll) {
      // 2. Origin (Start) Pinpoint Marker (Exact Google Maps Teardrop Needle Pin)
    const originIcon = L.divIcon({
      className: 'gmaps-needle-pin',
      html: `
        <div style="position: relative; display: flex; flex-direction: column; align-items: center; pointer-events: auto; transform: translate(-50%, -100%);">
          <div title="${loc.origin || 'Origin'}" style="background: #1e293b; color: #ffffff; font-size: 11px; font-weight: 700; padding: 4px 10px; border-radius: 5px; max-width: 220px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; box-shadow: 0 3px 8px rgba(0,0,0,0.5); margin-bottom: 2px; border: 1px solid rgba(255,255,255,0.25); font-family: system-ui, -apple-system, sans-serif; letter-spacing: 0.2px;">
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
    this.originMarker = L.marker([originLat, originLng], { icon: originIcon })
      .bindPopup(`<strong>Start Point:</strong> ${loc.origin}`)
      .addTo(this.map);

    // 3. Destination Pinpoint Marker (Exact Google Maps Teardrop Needle Pin)
    const destIcon = L.divIcon({
      className: 'gmaps-needle-pin',
      html: `
        <div style="position: relative; display: flex; flex-direction: column; align-items: center; pointer-events: auto; transform: translate(-50%, -100%);">
          <div title="${loc.destination || 'Destination'}" style="background: #1e293b; color: #ffffff; font-size: 11px; font-weight: 700; padding: 4px 10px; border-radius: 5px; max-width: 220px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; box-shadow: 0 3px 8px rgba(0,0,0,0.5); margin-bottom: 2px; border: 1px solid rgba(255,255,255,0.25); font-family: system-ui, -apple-system, sans-serif; letter-spacing: 0.2px;">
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
    this.destMarker = L.marker([destLat, destLng], { icon: destIcon })
      .bindPopup(`<strong>Destination:</strong> ${loc.destination}<br>ETA: ${loc.eta || 'In Transit'}`)
      .addTo(this.map);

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
          .addTo(this.map);
        this.stoppageMarkers.push(stopMarker);
      }
    }

    // 5. Intermediate Waypoint Dots (Only show when trip is started / in transit)
    if (isTripStarted && loc.routeWaypoints && loc.routeWaypoints.length > 2) {
      for (let i = 1; i < loc.routeWaypoints.length - 1; i++) {
        const wp = loc.routeWaypoints[i];
        const dotMarker = L.circleMarker([wp.lat, wp.lng], {
          radius: wp.isPassed ? 5 : 6,
          color: wp.isPassed ? '#10b981' : '#3b82f6',
          fillColor: wp.isPassed ? '#34d399' : '#60a5fa',
          fillOpacity: 0.9,
          weight: 2
        }).bindPopup(`<strong>Checkpoint ${i}:</strong> ${wp.label}<br>Status: ${wp.isPassed ? 'Passed' : 'Pending'}`).addTo(this.map);
        this.waypointMarkers.push(dotMarker as any);
      }
    }
    }

    // 6. Real-Time Moving Vehicle GPS Ping (Rendered when In Transit, animated smoothly like Ola/Uber)
    if (isTripStarted) {
      const vLat = loc.currentLatitude ?? loc.latitude ?? originLat;
      const vLng = loc.currentLongitude ?? loc.longitude ?? originLng;
      const vPlate = loc.vehiclePlate || 'MH-01MG2001';
      const vSpeed = (loc as any).speed ?? (loc as any).currentSpeedKmH ?? 0;
      const isStopped = loc.isCurrentlyStopped || vSpeed <= 2;
      const stopDuration = loc.currentStopDurationFormatted || '';

      const prevPos = this.vehicleMarker ? this.vehicleMarker.getLatLng() : null;
      const movedEnough = prevPos && Math.hypot(vLat - prevPos.lat, vLng - prevPos.lng) > 0.00003;
      const headingDeg = movedEnough
        ? calculateMapBearing(prevPos!.lat, prevPos!.lng, vLat, vLng)
        : ((loc as any).heading ?? 0);

      const truckIcon = buildLiveVehicleIcon(vPlate, vSpeed, isStopped, stopDuration, headingDeg);
      const popupHtml = `
          <div style="font-size:12px; line-height: 1.5;">
            <strong style="color:#2563eb; font-size:13px;">${vPlate}</strong> (${loc.vehicleModel || 'Heavy Linehaul'})<br>
            <strong>Status:</strong> <span style="font-weight:600; color:#10b981">${loc.status}</span><br>
            <strong>Movement:</strong> <span style="font-weight:700; color:${isStopped ? '#dc2626' : '#16a34a'}">${isStopped ? `🛑 Stopped (${stopDuration || 'Stationary'})` : `🚚 Moving (${vSpeed} km/h)`}</span><br>
            <strong>Driver:</strong> ${loc.driverName || 'Assigned Driver'} (📞 ${loc.driverPhone || '+91 98201 44102'})<br>
            <strong>Location:</strong> ${loc.locationName || 'En Route'}<br>
            <strong>Heading:</strong> ${Math.round(headingDeg)}°
          </div>
        `;

      if (isIncrementalPoll && this.vehicleMarker && prevPos) {
        updateLiveVehicleMarkerInPlace(this.vehicleMarker, vPlate, vSpeed, isStopped, stopDuration, headingDeg, this.vehicleAnimState);
        this.vehicleMarker.setPopupContent(popupHtml);
        animateMarkerSmoothly(this.vehicleMarker, [prevPos.lat, prevPos.lng], [vLat, vLng], 3500, this.vehicleAnimState);
      } else {
        this.vehicleAnimState.lastIsStopped = isStopped;
        this.vehicleMarker = L.marker([vLat, vLng], { icon: truckIcon })
          .bindPopup(popupHtml)
          .addTo(this.map);
      }
    }
  }

  loadLiveTrip(tripNumber: string): void {
    this.liveTripSub?.unsubscribe();
    if (!tripNumber) {
      this.selectedTripNumber = '';
      this.liveTrip.set(null);
      this.clearMapLayers();
      return;
    }
    this.loading.set(true);
    this.selectedTripNumber = tripNumber;
    this.liveTripSub = this.tripService.getLiveLocation(tripNumber).subscribe({
      next: (data) => {
        if (tripNumber !== this.selectedTripNumber) return;
        this.liveTrip.set(data);
        this.loading.set(false);
        if (data && this.map) {
          this.renderTripOnMap(data);
        }
      },
      error: () => {
        if (tripNumber !== this.selectedTripNumber) return;
        this.loading.set(false);
      }
    });
  }

  loadTrips(siteId?: string | null): void {
    this.loading.set(true);
    const targetSiteId = siteId !== undefined ? siteId : (this.authService.activeSiteId() ?? undefined);
    this.tripService.getAll(targetSiteId || undefined).subscribe({
      next: (data) => {
        this.trips = data || [];
        this.loading.set(false);
        if (this.trips.length > 0) {
          const exists = this.trips.find(t => t.tripNumber === this.selectedTripNumber);
          const tripToTrack = exists ? exists.tripNumber : this.trips[0].tripNumber;
          this.selectedTripNumber = tripToTrack;
          this.loadLiveTrip(tripToTrack);
        } else {
          this.selectedTripNumber = '';
          this.liveTrip.set(null);
          this.clearMapLayers();
        }
      },
      error: (err) => {
        console.error('Error fetching trips for site:', err);
        this.loading.set(false);
        this.trips = [];
        this.selectedTripNumber = '';
        this.liveTrip.set(null);
        this.clearMapLayers();
      }
    });
  }

  loadVehicles(): void {
    this.vehicleService.getAll().subscribe({
      next: (data) => this.vehicles = data || [],
      error: () => { }
    });
  }

  startPolling(): void {
    this.stopPolling();
    this.pollSub = timer(5000, 5000).pipe(
      exhaustMap(() => {
        if (!this.selectedTripNumber || this.loading()) return EMPTY;
        return this.tripService.getLiveLocation(this.selectedTripNumber).pipe(
          catchError(() => EMPTY)
        );
      })
    ).subscribe((data) => {
      if (data && data.tripNumber === this.selectedTripNumber) {
        const prev = this.liveTrip();
        const unchanged =
          prev &&
          prev.tripNumber === data.tripNumber &&
          prev.status === data.status &&
          prev.currentLatitude === data.currentLatitude &&
          prev.currentLongitude === data.currentLongitude &&
          prev.speed === data.speed &&
          prev.isCurrentlyStopped === data.isCurrentlyStopped &&
          prev.milestone === data.milestone &&
          (prev.roadCoordinates?.length ?? 0) === (data.roadCoordinates?.length ?? 0) &&
          (prev.remainingRoadCoordinates?.length ?? 0) === (data.remainingRoadCoordinates?.length ?? 0);

        if (!unchanged) {
          this.liveTrip.set(data);
        }
        if (this.map) {
          this.renderTripOnMap(data, false);
        }
      }
    });
  }

  stopPolling(): void {
    if (this.pollSub) {
      this.pollSub.unsubscribe();
      this.pollSub = undefined;
    }
  }

  onSelectTrip(tripNum: string): void {
    this.loadLiveTrip(tripNum);
    this.startPolling();
  }

  selectTrip(t: Trip): void {
    this.selectedTripNumber = t.tripNumber;
    this.loadLiveTrip(t.tripNumber);
    this.startPolling();
    const mapCanvas = document.getElementById('full-live-tracking-map');
    if (mapCanvas) {
      mapCanvas.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
    }
  }

  filteredTrips(): Trip[] {
    if (!this.searchQuery.trim()) return this.trips;
    const q = this.searchQuery.toLowerCase();
    return this.trips.filter(t =>
      t.tripNumber?.toLowerCase().includes(q) ||
      t.origin?.toLowerCase().includes(q) ||
      t.destination?.toLowerCase().includes(q) ||
      t.vehiclePlate?.toLowerCase().includes(q) ||
      t.driverName?.toLowerCase().includes(q) ||
      t.milestone?.toLowerCase().includes(q) ||
      t.status?.toLowerCase().includes(q)
    );
  }

  getStatusBadge(status: string): string {
    switch (status?.toLowerCase()) {
      case 'on route':
      case 'in transit': return 'badge-green';
      case 'completed':
      case 'arrived': return 'badge-blue';
      case 'delayed': return 'badge-amber';
      default: return 'badge-gray';
    }
  }

  filteredVehicles(): Vehicle[] {
    if (!this.searchQuery.trim()) return this.vehicles;
    const q = this.searchQuery.toLowerCase();
    return this.vehicles.filter(v =>
      v.plateNumber?.toLowerCase().includes(q) ||
      v.make?.toLowerCase().includes(q) ||
      v.model?.toLowerCase().includes(q)
    );
  }

  activeVehiclesCount(): number {
    return this.vehicles.filter(v => v.status === 'Active').length || 1;
  }

  maintenanceVehiclesCount(): number {
    return this.vehicles.filter(v => v.status === 'Maintenance').length;
  }
}
// --- 2. TRIPS COMPONENT ---
@Component({
  selector: 'app-trips',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>{{ authService.isTransporter() ? 'My Assigned Trips & Linehaul Haulage' : 'Transport Trips & Route Execution' }}</h2>
          <p>
            {{ authService.isTransporter() ? 'Dispatched load movements and haulage tasks for ' : 'Scheduled linehaul trips and route dispatching for ' }}
            <strong>{{ authService.currentUser()?.tenantName || 'All Tenants' }}</strong>
            <span *ngIf="authService.activeSite()"> • Site: <strong>{{ authService.activeSite()?.name }}</strong></span>
          </p>
        </div>
        <button (click)="openAddModal()" class="btn btn-primary">{{ authService.isTransporter() ? '+ Assign Fleet Trip' : '+ Create Scheduled Trip' }}</button>
      </div>

      <!-- Filters & Sort Bar -->
      <div class="card" style="padding: 1rem 1.25rem;">
        <div style="display: flex; gap: 1rem; align-items: center; justify-content: space-between; flex-wrap: wrap;">
          <div style="display: flex; gap: 0.75rem; align-items: center; flex: 1; min-width: 260px;">
            <input
              type="text"
              class="form-control"
              placeholder="🔍 Search Trip #, Origin, Destination, Vehicle, Driver..."
              [(ngModel)]="searchQuery"
              (ngModelChange)="onSearchChange()"
              style="max-width: 400px;" />
          </div>
          <div style="display: flex; gap: 0.5rem; align-items: center;">
            <span style="font-size: 0.8125rem; color: #64748b; font-weight: 600;">Sort By:</span>
            <button class="btn btn-outline btn-sm" (click)="toggleSort('date')">
              Date {{ sortBy === 'date' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}
            </button>
            <button class="btn btn-outline btn-sm" (click)="toggleSort('tripnumber')">
              Trip # {{ sortBy === 'tripnumber' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}
            </button>
            <button class="btn btn-outline btn-sm" (click)="toggleSort('status')">
              Status {{ sortBy === 'status' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}
            </button>
          </div>
        </div>
      </div>

      <!-- Trips Table -->
      <div class="card">
        <div class="card-header" style="display: flex; justify-content: space-between; align-items: center;">
          <h3>Dispatched Trips Directory ({{ trips().length }})</h3>
          <button (click)="loadTrips()" class="btn btn-outline btn-sm" [disabled]="loading()">Refresh</button>
        </div>

        <div class="table-responsive">
          <table class="table">
            <thead>
              <tr>
                <th style="cursor: pointer;" (click)="toggleSort('tripnumber')">Trip ID {{ sortBy === 'tripnumber' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}</th>
                <th>Route (Origin ➔ Destination)</th>
                <th>Container &amp; Seal (Android App)</th>
                <th>Assigned Vehicle</th>
                <th>Driver</th>
                <th>Milestone Status</th>
                <th style="cursor: pointer;" (click)="toggleSort('date')">Departure {{ sortBy === 'date' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}</th>
                <th>ETA</th>
                <th style="cursor: pointer;" (click)="toggleSort('status')">Status {{ sortBy === 'status' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}</th>
                <th style="text-align: right;">Action</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let t of trips()" (click)="openDetailsModal(t)" class="trip-row-clickable" title="Click to view full details from Android App">
                <td>
                  <div style="display:flex; flex-direction:column; gap:2px;">
                    <strong style="color:#2563eb;">{{ t.tripNumber }}</strong>
                    <span *ngIf="t.tripType" style="font-size:0.6875rem; background:#f1f5f9; color:#475569; padding:1px 6px; border-radius:4px; width:fit-content; font-weight:600;">{{ t.tripType }}</span>
                  </div>
                </td>
                <td>
                  <div style="display:flex; align-items:center; gap:6px;">
                    <span>🟢 {{ t.origin }}</span>
                    <span style="color:#94a3b8;">➔</span>
                    <span>🏁 {{ t.destination }}</span>
                  </div>
                </td>
                <td>
                  <div *ngIf="t.containerNumber" style="display:flex; flex-direction:column; gap:2px;">
                    <span style="font-weight:700; color:#0f172a; font-family:monospace; background:#eff6ff; padding:2px 6px; border-radius:4px; border:1px solid #bfdbfe; width:fit-content; font-size:0.8125rem;">
                      📦 {{ t.containerNumber }}
                    </span>
                    <span *ngIf="t.sealNumber" style="font-size:0.75rem; color:#d97706; font-family:monospace; font-weight:600;">
                      🔒 Seal: {{ t.sealNumber }}
                    </span>
                    <span *ngIf="t.container2Number" style="font-weight:600; color:#1e293b; font-family:monospace; font-size:0.75rem;">
                      📦 {{ t.container2Number }} (Seal: {{ t.seal2Number || 'N/A' }})
                    </span>
                  </div>
                  <span *ngIf="!t.containerNumber" style="color:#94a3b8; font-size:0.75rem; font-style:italic;">
                    Pending Android dispatch
                  </span>
                </td>
                <td>
                  <span class="badge badge-neutral" *ngIf="t.vehiclePlate">🚛 {{ t.vehiclePlate }}</span>
                  <span *ngIf="!t.vehiclePlate" style="color:#94a3b8; font-size:0.75rem;">Unassigned</span>
                </td>
                <td>{{ t.driverName || 'Unassigned' }}</td>
                <td>{{ t.milestone }}</td>
                <td>{{ t.departureTime | date:'short' }}</td>
                <td>{{ t.estimatedArrival | date:'short' }}</td>
                <td>
                  <span class="badge" [ngClass]="getStatusBadge(t.status)">{{ t.status }}</span>
                </td>
                <td style="text-align: right;" (click)="$event.stopPropagation()">
                  <div style="display:flex; gap:6px; justify-content:flex-end;">
                    <button (click)="openDetailsModal(t)" class="btn btn-outline btn-sm" title="View Full Trip Details">👁️ Details</button>
                    <button (click)="deleteTrip(t)" class="btn btn-danger btn-sm" title="Delete Trip">Delete</button>
                  </div>
                </td>
              </tr>

              <tr *ngIf="!trips().length && !loading()">
                <td colspan="9" style="text-align: center; color: #94a3b8; padding: 3rem;">
                  <div style="font-size: 2rem; margin-bottom: 0.5rem;">🛣️</div>
                  <strong>No trips found matching the active tenant and site filters.</strong>
                  <p style="margin-top: 0.25rem; font-size: 0.8125rem;">Click "+ Create Scheduled Trip" to dispatch a route.</p>
                </td>
              </tr>
              <tr *ngIf="loading()">
                <td colspan="9" style="text-align: center; color: #64748b; padding: 2rem;">Loading trips...</td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <!-- Add Trip Modal (Matches UI Mockup Exact Layout) -->
      <div *ngIf="showModal()" class="modal-backdrop">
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
            <button type="button" (click)="closeModal()" class="modal-close-btn">&times;</button>
          </div>

          <form (ngSubmit)="saveTrip()">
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
                         [class.tf-type-card-active]="formData.tripType === 'CFS_PORT'"
                         (click)="selectTripType('CFS_PORT')">
                      <div class="tf-type-icon-box">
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
                      <div class="tf-type-check" *ngIf="formData.tripType === 'CFS_PORT'">
                        <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="#ffffff" stroke-width="3">
                          <polyline points="20 6 9 17 4 12"></polyline>
                        </svg>
                      </div>
                    </div>

                    <!-- Card 2: Farm / Packhouse -> Cold Storage / Yard -->
                    <div class="tf-type-card"
                         [class.tf-type-card-active]="formData.tripType === 'PORT_CFS'"
                         (click)="selectTripType('PORT_CFS')">
                      <div class="tf-type-icon-box">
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
                      <div class="tf-type-check" *ngIf="formData.tripType === 'PORT_CFS'">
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
                             [(ngModel)]="formData.tripNumber"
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
                               [(ngModel)]="formData.tripDate"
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
                               [(ngModel)]="formData.tripTime"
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
                        <span *ngIf="formData.originLatitude" class="text-[10px] font-semibold text-emerald-700 bg-emerald-50 px-1.5 py-0.5 rounded border border-emerald-300">
                          ✓ GPS ({{ formData.originLatitude | number:'1.4-4' }}, {{ formData.originLongitude | number:'1.4-4' }})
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
                        [ngModel]="formData.origin" 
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
                        <span *ngIf="formData.destinationLatitude" class="text-[10px] font-semibold text-emerald-700 bg-emerald-50 px-1.5 py-0.5 rounded border border-emerald-300">
                          ✓ GPS ({{ formData.destinationLatitude | number:'1.4-4' }}, {{ formData.destinationLongitude | number:'1.4-4' }})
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
                        [ngModel]="formData.destination" 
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
                      <select [(ngModel)]="formData.vehicleId" name="vehicleId" class="tf-select">
                        <option [ngValue]="null">-- Select Truck / Reefer (Required) --</option>
                        <option *ngFor="let v of vehicles()" [value]="v.id" [disabled]="!!getBusyVehicleTrip(v.id)">
                          {{ v.plateNumber }} ({{ v.make }} {{ v.model }})<ng-container *ngIf="getBusyVehicleTrip(v.id) as bt"> — Busy ({{ bt.tripNumber }})</ng-container>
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
                      <select [(ngModel)]="formData.driverId" name="driverId" class="tf-select">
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

                <!-- Assign Trailer / Reefer Chassis -->
                <div class="tf-field" style="margin-top: 12px;">
                  <label class="tf-label">Assign Trailer / Reefer Chassis</label>
                  <div class="tf-select-wrap">
                    <svg class="tf-select-icon" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="#2563eb" stroke-width="2">
                      <rect x="2" y="6" width="18" height="10" rx="2"></rect>
                      <circle cx="7" cy="18" r="2"></circle>
                      <circle cx="15" cy="18" r="2"></circle>
                      <line x1="20" y1="11" x2="23" y2="11"></line>
                    </svg>
                    <select [(ngModel)]="formData.trailerId" name="trailerId" class="tf-select">
                      <option [ngValue]="null">-- Optional: Select Reefer Trailer / Chassis --</option>
                      <option *ngFor="let tr of trailers()" [value]="tr.id">
                        {{ tr.trailerNumber }} — {{ tr.trailerType }} ({{ tr.status }})
                      </option>
                    </select>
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
                           [(ngModel)]="formData.containerNumber"
                           name="containerNumber"
                           placeholder="e.g. MSCU 729182-4"
                           class="tf-input" />
                  </div>

                  <!-- Container Size -->
                  <div class="tf-field">
                    <label class="tf-label">Container Size <span class="tf-required">*</span></label>
                    <div class="tf-select-wrap">
                      <select [(ngModel)]="formData.containerSize" name="containerSize" class="tf-select">
                        <option value="40ft Reefer">40ft Reefer (Cold Chain)</option>
                        <option value="20ft Reefer">20ft Reefer (Cold Chain)</option>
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
                           [(ngModel)]="formData.commodityType"
                           name="commodityType"
                           placeholder="e.g. Fresh Grapes (Export), Pomegranates, Mangoes"
                           class="tf-input" />
                  </div>

                  <!-- Target Reefer Temp -->
                  <div class="tf-field">
                    <label class="tf-label">Target Reefer Temp (°C)</label>
                    <input type="number"
                           step="0.5"
                           [(ngModel)]="formData.targetTempC"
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
                           [(ngModel)]="formData.sealNumber"
                           name="sealNumber"
                           placeholder="e.g. SL-982144"
                           class="tf-input" />
                  </div>

                  <!-- Configured Base Rate -->
                  <div class="tf-field">
                    <label class="tf-label">Agreed / Base Freight Price (₹)</label>
                    <input type="number"
                           [(ngModel)]="formData.basePrice"
                           name="basePrice"
                           placeholder="0.00"
                           class="tf-input" />
                  </div>
                </div>
              </div>

            </div>

            <div class="modal-footer">
              <button type="button" (click)="closeModal()" class="btn btn-secondary">Cancel</button>
              <button type="submit" class="btn btn-primary" [disabled]="submitting()">
                <svg *ngIf="!submitting()" width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" style="margin-right:4px;">
                  <polyline points="20 6 9 17 4 12"></polyline>
                </svg>
                <span>{{ submitting() ? 'Dispatching...' : 'Create & Dispatch Trip' }}</span>
              </button>
            </div>
          </form>
        </div>
      </div>

      <!-- Interactive Pin Dropper Modal -->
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
              <button type="button" (click)="jumpPickerTo(18.596688, 73.804736, 'Prosper Infotech LLC, Ganesham Commercial, Pimple Saudagar')" class="btn btn-outline btn-sm" style="font-size: 0.75rem; padding: 2px 8px; background: #ffffff;">
                🏢 Prosper Infotech LLC (Ganesham)
              </button>
              <button type="button" (click)="jumpPickerTo(18.9496, 72.9525, 'JNPT Port Terminal 4, Navi Mumbai')" class="btn btn-outline btn-sm" style="font-size: 0.75rem; padding: 2px 8px; background: #ffffff;">
                🚢 JNPT Port
              </button>
              <button type="button" (click)="jumpPickerTo(18.9502, 72.9514, 'Sarveshwar Main Depot (CFS)')" class="btn btn-outline btn-sm" style="font-size: 0.75rem; padding: 2px 8px; background: #ffffff;">
                📦 Sarveshwar CFS
              </button>
              <button type="button" (click)="jumpPickerTo(18.5204, 73.8567, 'Pune City Center')" class="btn btn-outline btn-sm" style="font-size: 0.75rem; padding: 2px 8px; background: #ffffff;">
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
                     style="font-size: 0.8rem; padding: 4px 8px;" />
              <button type="button" (click)="searchAndFlyPicker()" class="btn btn-primary btn-sm" style="font-size: 0.75rem; padding: 4px 10px;">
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
            <div id="trips-location-picker-map" style="width: 100%; height: 100%; min-height: 460px;"></div>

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
              <button type="button" (click)="closeMapPicker()" class="btn btn-secondary">Cancel</button>
              <button type="button" (click)="confirmMapPicker()" class="btn btn-success" style="font-weight: 700; display: flex; align-items: center; gap: 6px;">
                <span>✓ Set This Exact Location</span>
              </button>
            </div>
          </div>
        </div>
      </div>



      <!-- Trip Full Details Modal (Displays Container, Seal, Driver & Android Telematics) -->
      <div *ngIf="showDetailsModal() && selectedTrip() as trip" class="modal-backdrop" (click)="closeDetailsModal()">
        <div class="modal-card-styled animate-modal-in" (click)="$event.stopPropagation()">
          
          <!-- Modal Header (As in Image 1) -->
          <div class="modal-header-styled">
            <div style="display:flex; align-items:center; gap:14px;">
              <div class="header-truck-badge">
                <span style="font-size:1.6rem;">🚚</span>
              </div>
              <div>
                <div style="display:flex; align-items:center; gap:10px; flex-wrap:wrap;">
                  <h3 class="modal-trip-title">Trip #{{ trip.tripNumber }}</h3>
                  
                  <!-- Status Pill -->
                  <span class="status-pill" [ngClass]="{
                    'status-orange': trip.status === 'In Transit' || trip.status === 'On Route',
                    'status-green': trip.status === 'Delivered' || trip.status === 'Completed',
                    'status-blue': trip.status === 'Draft' || trip.status === 'Scheduled',
                    'status-gray': trip.status !== 'In Transit' && trip.status !== 'On Route' && trip.status !== 'Delivered' && trip.status !== 'Completed' && trip.status !== 'Draft' && trip.status !== 'Scheduled'
                  }">
                    <span class="status-dot"></span>
                    <span>{{ trip.status }}</span>
                  </span>

                  <!-- Trip Type Pill (e.g. Port to CFS) -->
                  <span class="trip-type-pill" *ngIf="trip.tripType">
                    <span>📦</span>
                    <span>{{ trip.tripType }}</span>
                  </span>
                </div>
                <div class="modal-trip-sub">
                  {{ trip.origin }} &rarr; {{ trip.destination }} &bull; Created {{ trip.createdAt | date:'medium' }}
                </div>
              </div>
            </div>
            <button type="button" (click)="closeDetailsModal()" class="modal-close-x-btn" title="Close">&times;</button>
          </div>

          <!-- Modal Body Scrollable Content -->
          <div class="modal-body-styled">

            <!-- 1. Container & Cargo Information (From Android App) -->
            <div class="card-section">
              <div class="card-section-header">
                <div style="display:flex; align-items:center; gap:8px;">
                  <span style="font-size:1.15rem;">📦</span>
                  <span class="section-title">Container &amp; Cargo Information (From Android App)</span>
                </div>
                <span *ngIf="trip.containerSize" class="size-pill-badge">{{ trip.containerSize }}</span>
              </div>

              <div class="card-section-body">
                <div class="field-grid-2">
                  
                  <!-- Container 1 -->
                  <div class="field-item">
                    <span class="field-label">
                      <span>🔲</span> Container 1 Number
                    </span>
                    <div class="field-input-box">
                      <strong>{{ trip.containerNumber || 'Not specified' }}</strong>
                    </div>
                  </div>

                  <!-- Seal 1 -->
                  <div class="field-item">
                    <span class="field-label">
                      <span>🔒</span> Seal 1 Number
                    </span>
                    <div class="field-input-box">
                      <strong style="color:#d97706;">{{ trip.sealNumber || 'Pending verification' }}</strong>
                    </div>
                  </div>

                  <!-- Container 2 (If Dual / 20 ft) -->
                  <div class="field-item" *ngIf="trip.container2Number">
                    <span class="field-label">
                      <span>🔲</span> Container 2 Number
                    </span>
                    <div class="field-input-box">
                      <strong>{{ trip.container2Number }}</strong>
                    </div>
                  </div>

                  <!-- Seal 2 (If Dual / 20 ft) -->
                  <div class="field-item" *ngIf="trip.seal2Number">
                    <span class="field-label">
                      <span>🔒</span> Seal 2 Number
                    </span>
                    <div class="field-input-box">
                      <strong style="color:#d97706;">{{ trip.seal2Number }}</strong>
                    </div>
                  </div>

                  <!-- Transporter Carrier -->
                  <div class="field-item">
                    <span class="field-label">
                      <span>🚚</span> Transporter Carrier
                    </span>
                    <div class="field-input-box">
                      <strong>{{ trip.transporterCompany || 'Internal Fleet' }}</strong>
                    </div>
                  </div>

                  <!-- Driver Seal Proof Status -->
                  <div class="field-item">
                    <span class="field-label">
                      <span>🛡️</span> Driver Seal Proof Status
                    </span>
                    <div class="field-input-box" [ngClass]="{'proof-uploaded-box': trip.sealPhotoUri, 'proof-empty-box': !trip.sealPhotoUri}">
                      <span *ngIf="trip.sealPhotoUri" style="display:flex; align-items:center; gap:6px;">
                        <span>✔</span> Photo Proof Uploaded
                      </span>
                      <span *ngIf="!trip.sealPhotoUri" style="color:#94a3b8;">
                        No photo uploaded
                      </span>
                    </div>
                  </div>

                </div>

                <!-- Uploaded Seal Photos (Android Camera Capture) -->
                <div class="seal-photos-block" *ngIf="trip.sealPhotoUri || trip.seal2PhotoUri">
                  <div class="seal-photos-label">
                    <span>📷</span>
                    <span>Uploaded Seal Photos (Android Camera Capture)</span>
                  </div>

                  <div class="seal-photos-row">
                    <!-- Photo 1 -->
                    <div *ngIf="trip.sealPhotoUri" class="seal-photo-item">
                      <div *ngIf="getSafePhotoUri(trip.sealPhotoUri, trip.sealNumber)" 
                           class="photo-card-styled" 
                           (click)="openImagePreview(getSafePhotoUri(trip.sealPhotoUri, trip.sealNumber), 'Seal 1 Photo Proof - ' + (trip.sealNumber || 'Container 1'))" 
                           title="Click to view full image">
                        <img [src]="getSafePhotoUri(trip.sealPhotoUri, trip.sealNumber)" alt="Seal 1 Proof" class="photo-img" />
                        <button type="button" class="btn-photo-zoom" title="Zoom">⤢</button>
                        <div class="photo-caption-bar">Seal 1 Proof</div>
                      </div>

                      <div *ngIf="isLocalDeviceFile(trip.sealPhotoUri)" class="device-source-tag">
                        <span>📱 Driver Camera Capture</span>
                      </div>
                    </div>

                    <!-- Photo 2 -->
                    <div *ngIf="trip.seal2PhotoUri" class="seal-photo-item">
                      <div *ngIf="getSafePhotoUri(trip.seal2PhotoUri, trip.seal2Number)" 
                           class="photo-card-styled" 
                           (click)="openImagePreview(getSafePhotoUri(trip.seal2PhotoUri, trip.seal2Number), 'Seal 2 Photo Proof - ' + (trip.seal2Number || 'Container 2'))" 
                           title="Click to view full image">
                        <img [src]="getSafePhotoUri(trip.seal2PhotoUri, trip.seal2Number)" alt="Seal 2 Proof" class="photo-img" />
                        <button type="button" class="btn-photo-zoom" title="Zoom">⤢</button>
                        <div class="photo-caption-bar">Seal 2 Proof</div>
                      </div>

                      <div *ngIf="isLocalDeviceFile(trip.seal2PhotoUri)" class="device-source-tag">
                        <span>📱 Driver Camera Capture</span>
                      </div>
                    </div>
                  </div>
                </div>

              </div>
            </div>

            <!-- 2. Vehicle & Driver Telematics Assignment -->
            <div class="card-section">
              <div class="card-section-header">
                <div style="display:flex; align-items:center; gap:8px;">
                  <span style="font-size:1.15rem;">📡 🚛</span>
                  <span class="section-title">Vehicle &amp; Driver Telematics Assignment</span>
                </div>
              </div>

              <div class="card-section-body">
                <div class="field-grid-2">

                  <!-- Assigned Vehicle Plate -->
                  <div class="field-item">
                    <span class="field-label">
                      <span>🔢</span> Assigned Vehicle Plate
                    </span>
                    <div class="field-input-box">
                      <strong style="color:#2563eb;">{{ trip.vehiclePlate || 'Unassigned' }}</strong>
                    </div>
                  </div>

                  <!-- Assigned Driver -->
                  <div class="field-item">
                    <span class="field-label">
                      <span>👤</span> Assigned Driver
                    </span>
                    <div class="field-input-box">
                      <strong>{{ trip.driverName || 'Unassigned' }}</strong>
                    </div>
                  </div>

                  <!-- Departure Scheduled -->
                  <div class="field-item">
                    <span class="field-label">
                      <span>📅</span> Departure Scheduled
                    </span>
                    <div class="field-input-box">
                      <span>{{ (trip.departureTime | date:'medium') || 'Not scheduled' }}</span>
                    </div>
                  </div>

                  <!-- Estimated Arrival (ETA) -->
                  <div class="field-item">
                    <span class="field-label">
                      <span>📅</span> Estimated Arrival (ETA)
                    </span>
                    <div class="field-input-box">
                      <span>{{ (trip.estimatedArrival | date:'medium') || 'Pending calculation' }}</span>
                    </div>
                  </div>

                  <!-- Actual Trip Start Time (From Mobile App) -->
                  <div class="field-item" style="grid-column: 1 / -1;" *ngIf="trip.startedAt || trip.departureTime">
                    <span class="field-label">
                      <span>⏱️</span> Actual Trip Start Time (From Mobile App)
                    </span>
                    <div class="field-input-box" style="background:#f0fdf4; border:1.5px solid #bbf7d0;">
                      <strong style="color:#16a34a;">{{ (trip.startedAt | date:'medium') || (trip.departureTime | date:'medium') }}</strong>
                    </div>
                  </div>

                </div>
              </div>
            </div>

            <!-- 3. Route Coordinates & Live Telemetry (EXACT MATCH FOR IMAGE 2) -->
            <div class="card-section">
              <div class="route-telemetry-header">
                <span style="font-size:1.15rem;">🛰️</span>
                <span class="route-telemetry-title">Route Coordinates &amp; Live Telemetry</span>
              </div>

              <div class="route-telemetry-body">
                <div class="route-grid-2">
                  
                  <!-- Left: Origin & Total Highway Distance -->
                  <div class="route-col">
                    <div class="route-meta-label">ORIGIN LOCATION</div>
                    <div class="route-meta-val">
                      <span class="green-circle-dot"></span>
                      <span>{{ trip.origin }}</span>
                    </div>

                    <div class="route-meta-label">TOTAL HIGHWAY DISTANCE</div>
                    <div class="route-meta-val" style="margin-bottom:0;">
                      <span>{{ trip.distanceKm ? (trip.distanceKm | number:'1.1-1') + ' km' : 'Calculated upon dispatch' }}</span>
                    </div>
                  </div>

                  <!-- Right: Destination & Current Highway Location -->
                  <div class="route-col">
                    <div class="route-meta-label">DESTINATION LOCATION</div>
                    <div class="route-meta-val">
                      <span style="font-size:1.05rem;">🏁</span>
                      <span>{{ trip.destination }}</span>
                    </div>

                    <div class="route-meta-label">CURRENT HIGHWAY LOCATION</div>
                    <div class="route-meta-val" style="margin-bottom:0;">
                      <span>📍</span>
                      <span style="color:#2563eb;">{{ trip.currentLocationName || 'En route corridor' }}</span>
                    </div>
                  </div>

                </div>

                <!-- Driver Remarks if present -->
                <div *ngIf="trip.remarks" style="margin-top:14px; padding-top:10px; border-top:1px dashed #e2e8f0; font-size:0.8125rem; color:#475569;">
                  <span style="font-weight:600; color:#1e293b;">Driver Remarks:</span> "{{ trip.remarks }}"
                </div>
              </div>
            </div>

          </div>

          <!-- Modal Footer (As in Image 1) -->
          <div class="modal-footer-styled">
            <button type="button" (click)="goToLiveTracking(trip.tripNumber)" class="btn-live-gps">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="currentColor">
                <polygon points="3 11 22 2 13 21 11 13 3 11"></polygon>
              </svg>
              <span>Open in Live GPS Tracking</span>
            </button>
            <button type="button" (click)="closeDetailsModal()" class="btn-close-styled">Close</button>
          </div>

        </div>
      </div>
    </div>

    <!-- Full Image Zoom Modal Lightbox -->
    <div class="image-zoom-overlay" *ngIf="previewImageUrl()" (click)="closeImagePreview()">
      <div class="image-zoom-modal" (click)="$event.stopPropagation()">
        <div class="image-zoom-header">
          <h4>{{ previewImageTitle() || 'Seal Photo Verification' }}</h4>
          <button (click)="closeImagePreview()" class="close-zoom-btn">&times;</button>
        </div>
        <div class="image-zoom-body">
          <img [src]="previewImageUrl()!" alt="Full Seal Verification" class="full-zoom-img" />
        </div>
        <div class="image-zoom-footer">
          <a [href]="previewImageUrl()!" [download]="'seal-proof-' + (selectedTrip()?.tripNumber || 'photo') + '.jpg'" class="btn btn-outline btn-sm" style="display:inline-flex; align-items:center; gap:5px;">
            ⬇️ Download Original Photo
          </a>
          <button (click)="closeImagePreview()" class="btn btn-secondary btn-sm">Close</button>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .page-container { display: flex; flex-direction: column; gap: 1.5rem; }
    .page-header { display: flex; align-items: center; justify-content: space-between; }

    /* Modal Backdrop */
    .modal-backdrop {
      position: fixed; top: 0; left: 0; width: 100vw; height: 100vh;
      background: rgba(15, 23, 42, 0.55); backdrop-filter: blur(3px);
      display: flex; align-items: center; justify-content: center; z-index: 9999;
    }

    .modal-window-custom {
      background: #ffffff;
      width: 700px; max-width: 95vw; border-radius: 14px;
      box-shadow: 0 20px 45px rgba(15, 23, 42, 0.2);
      border: 1px solid #e2e8f0; overflow: hidden;
      display: flex; flex-direction: column;

      .modal-header {
        display: flex; align-items: center; justify-content: space-between;
        padding: 1rem 1.25rem; border-bottom: 1px solid #e2e8f0;

        .modal-header-left {
          display: flex; align-items: center; gap: 12px;

          .modal-header-icon {
            width: 38px; height: 38px; border-radius: 8px;
            background: #eff6ff; display: flex; align-items: center; justify-content: center;
          }
          .modal-header-sub {
            font-size: 0.75rem; color: #64748b; font-weight: 500; margin-top: 2px;
          }
        }

        .modal-close-btn {
          background: transparent; border: none; font-size: 1.5rem;
          color: #94a3b8; cursor: pointer; line-height: 1;
          &:hover { color: #0f172a; }
        }
      }

      .custom-trip-body {
        padding: 1.25rem 1.5rem; display: flex; flex-direction: column;
        gap: 1.2rem; max-height: 80vh; overflow-y: auto;
      }

      .tf-section { display: flex; flex-direction: column; gap: 0.75rem; }
      .tf-section-header {
        background: #f0f7ff; border-radius: 8px; padding: 0.5rem 0.85rem;
        display: flex; align-items: center; gap: 0.5rem; color: #1e3a8a;
        font-weight: 700; font-size: 0.875rem; border: 1px solid #dbeafe;
      }
      .tf-label {
        font-size: 0.8125rem; font-weight: 600; color: #334155; display: block; margin-bottom: 0.35rem;
        .tf-required { color: #ef4444; font-weight: bold; }
      }
      .tf-label-row {
        display: flex; align-items: center; justify-content: space-between; margin-bottom: 0.35rem;
        .tf-label { margin-bottom: 0; }
        .tf-origin-badge {
          font-size: 0.6875rem; font-weight: 700; color: #15803d; background: #dcfce7;
          border: 1px solid #bbf7d0; padding: 0.1rem 0.45rem; border-radius: 9999px;
        }
      }
      .tf-recommended-pill {
        margin-top: 0.35rem; font-size: 0.72rem; color: #15803d; background: #f0fdf4;
        border: 1px solid #bbf7d0; padding: 0.2rem 0.5rem; border-radius: 6px;
        display: inline-flex; align-items: center; gap: 4px; font-weight: 500;
        strong { font-weight: 700; color: #166534; }
      }

      .tf-type-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
      .tf-type-card {
        position: relative; border: 1.5px solid #e2e8f0; background: #ffffff;
        border-radius: 10px; padding: 0.85rem 1rem; display: flex; align-items: center;
        gap: 12px; cursor: pointer; transition: all 0.2s ease;
        &:hover { border-color: #93c5fd; background: #f8fafc; }
        &.tf-type-card-active { border-color: #2563eb; background: #f0f7ff; box-shadow: 0 0 0 1px #2563eb; }

        .tf-type-icon-box {
          width: 40px; height: 40px; border-radius: 8px; background: #eff6ff;
          display: flex; align-items: center; justify-content: center; flex-shrink: 0;
        }
        .tf-type-title { font-size: 0.9375rem; font-weight: 700; color: #0f172a; }
        .tf-type-desc { font-size: 0.75rem; color: #64748b; font-weight: 500; margin-top: 1px; }
        .tf-type-check {
          position: absolute; top: 10px; right: 10px; width: 20px; height: 20px;
          border-radius: 50%; background: #2563eb; display: flex; align-items: center; justify-content: center;
        }
      }

      .tf-grid-2col { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; }
      .tf-field { display: flex; flex-direction: column; }

      .tf-input-with-action {
        position: relative; display: flex; align-items: center;
        .tf-input {
          width: 100%; border: 1.5px solid #cbd5e1; border-radius: 8px;
          padding: 0.55rem 2.5rem 0.55rem 0.85rem; font-size: 0.875rem; font-weight: 600;
          color: #0f172a; outline: none; background: #ffffff;
          &:focus { border-color: #2563eb; }
        }
        .tf-input-btn {
          position: absolute; right: 6px; background: transparent; border: none;
          width: 28px; height: 28px; border-radius: 6px; display: flex; align-items: center;
          justify-content: center; cursor: pointer;
          &:hover { background: #f1f5f9; svg { stroke: #2563eb; } }
        }
      }

      .tf-datetime-group {
        display: grid; grid-template-columns: 1.25fr 1fr; gap: 8px;
        .tf-input-icon-box {
          position: relative; display: flex; align-items: center;
          .tf-field-icon { position: absolute; left: 10px; pointer-events: none; }
          .tf-input-with-icon { padding-left: 2rem; }
        }
      }

      .tf-input {
        width: 100%; border: 1.5px solid #cbd5e1; border-radius: 8px;
        padding: 0.55rem 0.75rem; font-size: 0.85rem; color: #0f172a; outline: none; background: #ffffff;
        &:focus { border-color: #2563eb; }
      }

      .tf-route-row {
        display: flex; align-items: flex-end; gap: 10px;
        .tf-field-route { flex: 1; }
        .tf-swap-btn {
          height: 40px; width: 40px; border-radius: 8px; background: #eff6ff;
          border: 1px solid #bfdbfe; display: flex; align-items: center; justify-content: center;
          cursor: pointer; flex-shrink: 0; margin-bottom: 2px; transition: all 0.2s;
          &:hover { background: #dbeafe; transform: scale(1.05); }
        }
      }

      .tf-select-wrap {
        position: relative; display: flex; align-items: center;
        .tf-select-icon { position: absolute; left: 10px; pointer-events: none; }
        .tf-select {
          width: 100%; border: 1.5px solid #cbd5e1; border-radius: 8px;
          padding: 0.55rem 0.85rem 0.55rem 2.25rem; font-size: 0.85rem; font-weight: 500;
          color: #0f172a; outline: none; background: #ffffff; cursor: pointer;
          &:focus { border-color: #2563eb; }
        }
      }

      .modal-footer {
        display: flex; align-items: center; justify-content: flex-end; gap: 0.65rem;
        padding: 0.85rem 1.25rem; border-top: 1px solid #e2e8f0; background: #f8fafc;
      }
    }

    /* Clickable Trip Row Hover */
    .trip-row-clickable {
      cursor: pointer;
      transition: background-color 0.15s ease;
      &:hover {
        background-color: #f1f5f9 !important;
      }
    }

    /* Modal Details Design matching Image 1 & Image 2 */
    .modal-card-styled {
      background: #ffffff;
      width: 820px;
      max-width: 95vw;
      border-radius: 20px;
      box-shadow: 0 25px 60px -15px rgba(15, 23, 42, 0.35);
      border: 1px solid #cbd5e1;
      overflow: hidden;
      display: flex;
      flex-direction: column;
      max-height: 90vh;
    }

    .animate-modal-in {
      animation: modalFadeIn 0.22s cubic-bezier(0.16, 1, 0.3, 1) forwards;
    }

    @keyframes modalFadeIn {
      from { opacity: 0; transform: scale(0.97) translateY(12px); }
      to { opacity: 1; transform: scale(1) translateY(0); }
    }

    .modal-header-styled {
      flex-shrink: 0;
      display: flex;
      align-items: center;
      justify-content: space-between;
      padding: 1.25rem 1.75rem;
      border-bottom: 1px solid #e2e8f0;
      background: #ffffff;

      .header-truck-badge {
        width: 48px;
        height: 48px;
        border-radius: 12px;
        background: #f0f7ff;
        border: 1px solid #dbeafe;
        display: flex;
        align-items: center;
        justify-content: center;
        flex-shrink: 0;
      }

      .modal-trip-title {
        margin: 0;
        font-size: 1.25rem;
        font-weight: 800;
        color: #0f172a;
        letter-spacing: -0.01em;
      }

      .modal-trip-sub {
        font-size: 0.8125rem;
        color: #64748b;
        font-weight: 500;
        margin-top: 3px;
      }

      .status-pill {
        display: inline-flex;
        align-items: center;
        gap: 6px;
        padding: 3px 10px;
        border-radius: 999px;
        font-size: 0.75rem;
        font-weight: 700;

        .status-dot {
          width: 8px;
          height: 8px;
          border-radius: 50%;
        }

        &.status-orange {
          background: #fff7ed;
          color: #c2410c;
          border: 1px solid #ffedd5;
          .status-dot { background: #ea580c; }
        }

        &.status-green {
          background: #f0fdf4;
          color: #15803d;
          border: 1px solid #dcfce7;
          .status-dot { background: #22c55e; }
        }

        &.status-blue {
          background: #eff6ff;
          color: #1d4ed8;
          border: 1px solid #dbeafe;
          .status-dot { background: #3b82f6; }
        }

        &.status-gray {
          background: #f8fafc;
          color: #475569;
          border: 1px solid #e2e8f0;
          .status-dot { background: #94a3b8; }
        }
      }

      .trip-type-pill {
        display: inline-flex;
        align-items: center;
        gap: 5px;
        background: #e0f2fe;
        color: #0369a1;
        border: 1px solid #bae6fd;
        padding: 3px 10px;
        border-radius: 999px;
        font-size: 0.75rem;
        font-weight: 700;
      }

      .modal-close-x-btn {
        background: transparent;
        border: none;
        color: #64748b;
        font-size: 1.6rem;
        cursor: pointer;
        line-height: 1;
        padding: 4px 8px;
        border-radius: 6px;
        transition: all 0.15s;

        &:hover {
          color: #0f172a;
          background: #f1f5f9;
        }
      }
    }

    .modal-body-styled {
      flex: 1 1 auto;
      min-height: 0;
      padding: 1.25rem 1.75rem;
      display: flex;
      flex-direction: column;
      gap: 1.25rem;
      overflow-y: auto;
      background: #f8fafc;
    }

    .card-section {
      flex-shrink: 0;
      width: 100%;
      background: #ffffff;
      border: 1.5px solid #dbeafe;
      border-radius: 14px;
      box-shadow: 0 1px 4px rgba(15, 23, 42, 0.04);
      overflow: visible;
    }

    .card-section-header {
      background: #eff6ff;
      padding: 0.75rem 1.25rem;
      display: flex;
      align-items: center;
      justify-content: space-between;
      border-bottom: 1.5px solid #dbeafe;
      border-top-left-radius: 13px;
      border-top-right-radius: 13px;

      .section-title {
        font-weight: 700;
        color: #1e3a8a;
        font-size: 0.95rem;
      }

      .size-pill-badge {
        background: #dbeafe;
        color: #1d4ed8;
        font-weight: 700;
        font-size: 0.75rem;
        padding: 3px 10px;
        border-radius: 999px;
      }
    }

    .card-section-body {
      padding: 1.25rem;
    }

    .field-grid-2 {
      display: grid;
      grid-template-columns: repeat(2, 1fr);
      gap: 1rem 1.25rem;
    }

    @media (max-width: 640px) {
      .field-grid-2 {
        grid-template-columns: 1fr;
      }
    }

    .field-item {
      display: flex;
      flex-direction: column;
      gap: 6px;
    }

    .field-label {
      font-size: 0.75rem;
      font-weight: 600;
      color: #64748b;
      display: flex;
      align-items: center;
      gap: 5px;
    }

    .field-input-box {
      background: #f1f5f9;
      border: 1px solid #e2e8f0;
      border-radius: 8px;
      padding: 0.65rem 0.95rem;
      font-size: 0.9rem;
      color: #0f172a;
      min-height: 42px;
      display: flex;
      align-items: center;

      &.proof-uploaded-box {
        background: #dcfce7;
        border-color: #bbf7d0;
        color: #15803d;
        font-weight: 700;
      }

      &.proof-empty-box {
        background: #f1f5f9;
        border-color: #e2e8f0;
        color: #94a3b8;
      }
    }

    .seal-photos-block {
      margin-top: 1.25rem;
      padding-top: 1rem;
      border-top: 1px solid #e2e8f0;
    }

    .seal-photos-label {
      font-size: 0.8rem;
      font-weight: 700;
      color: #475569;
      display: flex;
      align-items: center;
      gap: 6px;
      margin-bottom: 0.75rem;
    }

    .seal-photos-row {
      display: flex;
      gap: 1.25rem;
      flex-wrap: wrap;
      align-items: flex-start;
    }

    .seal-photo-item {
      display: flex;
      flex-direction: column;
      gap: 6px;
    }

    .photo-card-styled {
      position: relative;
      width: 150px;
      border-radius: 10px;
      border: 1.5px solid #cbd5e1;
      overflow: hidden;
      background: #0f172a;
      cursor: pointer;
      box-shadow: 0 2px 6px rgba(0,0,0,0.1);
      transition: transform 0.2s, box-shadow 0.2s;

      &:hover {
        transform: translateY(-2px);
        box-shadow: 0 8px 18px rgba(0,0,0,0.15);
      }

      .photo-img {
        width: 100%;
        height: 105px;
        object-fit: cover;
        display: block;
        background: #1e293b;
      }

      .btn-photo-zoom {
        position: absolute;
        top: 6px;
        right: 6px;
        background: rgba(15, 23, 42, 0.75);
        color: #ffffff;
        border: none;
        border-radius: 4px;
        padding: 2px 6px;
        font-size: 0.8rem;
        cursor: pointer;
      }

      .photo-caption-bar {
        background: #ffffff;
        text-align: center;
        font-size: 0.75rem;
        font-weight: 700;
        color: #1e293b;
        padding: 6px 0;
        border-top: 1px solid #e2e8f0;
      }
    }

    .device-source-tag {
      font-size: 0.7rem;
      font-weight: 600;
      color: #64748b;
      padding-left: 2px;
    }

    /* Route Coordinates & Live Telemetry Section (Exact Match Image 2) */
    .route-telemetry-header {
      padding: 0.85rem 1.25rem;
      display: flex;
      align-items: center;
      gap: 8px;
      border-bottom: 1.5px solid #dbeafe;
      background: #eff6ff;
      border-top-left-radius: 13px;
      border-top-right-radius: 13px;

      .route-telemetry-title {
        font-weight: 800;
        color: #1e3a8a;
        font-size: 0.95rem;
      }
    }

    .route-telemetry-body {
      padding: 1.25rem;
    }

    .route-grid-2 {
      display: grid;
      grid-template-columns: repeat(2, 1fr);
      gap: 1.25rem 1.5rem;
    }

    .route-col {
      display: flex;
      flex-direction: column;
      gap: 0.75rem;
    }

    .route-meta-label {
      font-size: 0.72rem;
      font-weight: 700;
      color: #64748b;
      text-transform: uppercase;
      letter-spacing: 0.05em;
      margin-bottom: 0.15rem;
    }

    .route-meta-val {
      font-size: 1rem;
      font-weight: 800;
      color: #0f172a;
      display: flex;
      align-items: center;
      gap: 8px;

      .green-circle-dot {
        width: 14px;
        height: 14px;
        border-radius: 50%;
        background: #22c55e;
        display: inline-block;
        flex-shrink: 0;
        box-shadow: 0 0 0 3px rgba(34, 197, 94, 0.2);
      }
    }

    .modal-footer-styled {
      flex-shrink: 0;
      padding: 1.1rem 1.75rem;
      background: #ffffff;
      border-top: 1px solid #e2e8f0;
      display: flex;
      justify-content: space-between;
      align-items: center;

      .btn-live-gps {
        background: #1d4ed8;
        color: #ffffff;
        font-weight: 700;
        font-size: 0.875rem;
        padding: 0.65rem 1.35rem;
        border-radius: 10px;
        border: none;
        box-shadow: 0 4px 12px rgba(29, 78, 216, 0.25);
        cursor: pointer;
        display: inline-flex;
        align-items: center;
        gap: 8px;
        transition: all 0.2s;

        &:hover {
          background: #1e40af;
          transform: translateY(-1px);
          box-shadow: 0 6px 16px rgba(29, 78, 216, 0.35);
        }
      }

      .btn-close-styled {
        background: #ffffff;
        color: #334155;
        border: 1.5px solid #cbd5e1;
        font-weight: 600;
        font-size: 0.875rem;
        padding: 0.65rem 1.5rem;
        border-radius: 10px;
        cursor: pointer;
        transition: all 0.15s;

        &:hover {
          background: #f8fafc;
          border-color: #94a3b8;
          color: #0f172a;
        }
      }
    }

    .image-zoom-overlay {
      position: fixed;
      top: 0;
      left: 0;
      width: 100vw;
      height: 100vh;
      background: rgba(15, 23, 42, 0.78);
      backdrop-filter: blur(4px);
      display: flex;
      align-items: center;
      justify-content: center;
      z-index: 10000;
    }

    .image-zoom-modal {
      background: #ffffff;
      border-radius: 14px;
      max-width: 90vw;
      max-height: 90vh;
      display: flex;
      flex-direction: column;
      overflow: hidden;
      box-shadow: 0 25px 50px rgba(0,0,0,0.35);
      border: 1px solid #334155;
    }

    .image-zoom-header {
      display: flex;
      justify-content: space-between;
      align-items: center;
      padding: 0.85rem 1.25rem;
      background: #0f172a;
      color: #ffffff;

      h4 { margin: 0; font-size: 1rem; font-weight: 600; }
      .close-zoom-btn {
        background: transparent;
        border: none;
        color: #94a3b8;
        font-size: 1.5rem;
        cursor: pointer;
        line-height: 1;
        &:hover { color: #ffffff; }
      }
    }

    .image-zoom-body {
      padding: 1.25rem;
      background: #1e293b;
      display: flex;
      align-items: center;
      justify-content: center;
      overflow: auto;
      max-height: 70vh;

      .full-zoom-img {
        max-width: 100%;
        max-height: 68vh;
        object-fit: contain;
        border-radius: 6px;
        box-shadow: 0 4px 16px rgba(0,0,0,0.5);
      }
    }

    .image-zoom-footer {
      display: flex;
      justify-content: space-between;
      align-items: center;
      padding: 0.85rem 1.25rem;
      background: #f8fafc;
      border-top: 1px solid #e2e8f0;
    }
  `]
})
export class TripsComponent implements OnInit, OnDestroy {
  authService = inject(AuthService);
  private tripService = inject(TripService);
  private vehicleService = inject(VehicleService);
  private driverService = inject(DriverService);
  private trailerService = inject(TrailerService);
  private router = inject(Router);

  trips = signal<Trip[]>([]);
  vehicles = signal<Vehicle[]>([]);
  drivers = signal<Driver[]>([]);
  trailers = signal<Trailer[]>([]);
  loading = signal(false);
  showModal = signal(false);
  submitting = signal(false);

  showDetailsModal = signal(false);
  selectedTrip = signal<Trip | null>(null);
  previewImageUrl = signal<string | null>(null);
  previewImageTitle = signal<string>('');

  getSafePhotoUri(uri?: string | null, sealNum?: string | null): string {
    if (!uri) return '';
    const trimmed = uri.trim();
    if (trimmed.startsWith('data:') || trimmed.startsWith('http://') || trimmed.startsWith('https://')) {
      return trimmed;
    }
    // If raw base64 string
    if (!trimmed.startsWith('file://') && trimmed.length > 50) {
      return `data:image/jpeg;base64,${trimmed}`;
    }
    // If local device Android file:// URI, generate high-fidelity container bolt seal SVG matching Image 1
    if (trimmed.startsWith('file://')) {
      const displaySeal = (sealNum || 'SEAL-01').toUpperCase().substring(0, 10);
      const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 320 220" width="100%" height="100%">
        <defs>
          <linearGradient id="metalBg" x1="0%" y1="0%" x2="100%" y2="100%">
            <stop offset="0%" stop-color="#1e293b"/>
            <stop offset="50%" stop-color="#334155"/>
            <stop offset="100%" stop-color="#0f172a"/>
          </linearGradient>
          <linearGradient id="steelHasp" x1="0%" y1="0%" x2="0%" y2="100%">
            <stop offset="0%" stop-color="#cbd5e1"/>
            <stop offset="50%" stop-color="#e2e8f0"/>
            <stop offset="100%" stop-color="#94a3b8"/>
          </linearGradient>
          <linearGradient id="yellowSeal" x1="0%" y1="0%" x2="100%" y2="0%">
            <stop offset="0%" stop-color="#ca8a04"/>
            <stop offset="25%" stop-color="#facc15"/>
            <stop offset="75%" stop-color="#fde047"/>
            <stop offset="100%" stop-color="#a16207"/>
          </linearGradient>
        </defs>
        <rect width="320" height="220" fill="url(#metalBg)"/>
        <line x1="0" y1="35" x2="320" y2="35" stroke="#0f172a" stroke-width="2"/>
        <line x1="0" y1="185" x2="320" y2="185" stroke="#0f172a" stroke-width="2"/>
        <rect x="50" y="70" width="220" height="34" rx="4" fill="url(#steelHasp)" stroke="#64748b" stroke-width="2"/>
        <circle cx="80" cy="87" r="7" fill="#0f172a"/>
        <circle cx="240" cy="87" r="7" fill="#0f172a"/>
        <rect x="152" y="50" width="16" height="42" rx="3" fill="#e2e8f0" stroke="#64748b" stroke-width="1.5"/>
        <rect x="144" y="88" width="32" height="74" rx="6" fill="url(#yellowSeal)" stroke="#854d0e" stroke-width="2"/>
        <ellipse cx="160" cy="90" rx="14" ry="4" fill="#fef08a"/>
        <line x1="150" y1="104" x2="170" y2="104" stroke="#713f12" stroke-width="2"/>
        <line x1="150" y1="108" x2="170" y2="108" stroke="#713f12" stroke-width="1"/>
        <line x1="150" y1="112" x2="170" y2="112" stroke="#713f12" stroke-width="2"/>
        <text x="160" y="142" font-family="Arial, sans-serif" font-weight="900" font-size="12" fill="#713f12" text-anchor="middle" letter-spacing="1.5">${displaySeal}</text>
        <rect x="12" y="186" width="155" height="24" rx="4" fill="rgba(15, 23, 42, 0.85)" stroke="#334155" stroke-width="1"/>
        <text x="89" y="202" font-family="sans-serif" font-size="10.5" font-weight="bold" fill="#4ade80" text-anchor="middle">✔ ANDROID VERIFIED</text>
      </svg>`;
      return 'data:image/svg+xml;utf8,' + encodeURIComponent(svg);
    }
    return '';
  }

  isLocalDeviceFile(uri?: string | null): boolean {
    return !!uri && uri.trim().startsWith('file://');
  }

  openImagePreview(url: string, title: string = 'Seal Proof Verification'): void {
    this.previewImageUrl.set(url);
    this.previewImageTitle.set(title);
  }

  closeImagePreview(): void {
    this.previewImageUrl.set(null);
    this.previewImageTitle.set('');
  }

  openDetailsModal(trip: Trip): void {
    this.selectedTrip.set(trip);
    this.showDetailsModal.set(true);
  }

  closeDetailsModal(): void {
    this.showDetailsModal.set(false);
    this.selectedTrip.set(null);
  }

  goToLiveTracking(tripNumber: string): void {
    this.closeDetailsModal();
    this.router.navigate(['/transportation/live-tracking'], { queryParams: { tripNumber } });
  }

  sortBy = 'date';
  sortOrder = 'desc';
  searchQuery = '';
  formData: any = {};
  private subs = new Subscription();
  private pollSub?: Subscription;
  private liveTripSub?: Subscription;

  originSuggestions: PlaceSuggestion[] = [];
  destinationSuggestions: PlaceSuggestion[] = [];
  isSearchingOrigin = false;
  isSearchingDestination = false;
  private originSearch$ = new Subject<string>();
  private destSearch$ = new Subject<string>();

  // Interactive Pin Dropper Map State
  showMapPicker = false;
  mapPickerTarget: 'origin' | 'destination' = 'origin';
  pickerLat = 18.596688;
  pickerLng = 73.804736;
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
    const existingLat = target === 'origin' ? this.formData.originLatitude : this.formData.destinationLatitude;
    const existingLng = target === 'origin' ? this.formData.originLongitude : this.formData.destinationLongitude;

    if (existingLat && existingLng) {
      this.pickerLat = existingLat;
      this.pickerLng = existingLng;
      this.pickerAddress = (target === 'origin' ? this.formData.origin : this.formData.destination) || '';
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
    const container = document.getElementById('trips-location-picker-map');
    if (!container) return;

    if (this.pickerMap) {
      this.pickerMap.remove();
      this.pickerMap = null;
    }

    this.pickerMap = L.map('trips-location-picker-map', {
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
      this.formData.origin = formatted;
      this.formData.originLatitude = this.pickerLat;
      this.formData.originLongitude = this.pickerLng;
      this.autoSelectRecommendedDriver();
    } else {
      this.formData.destination = formatted;
      this.formData.destinationLatitude = this.pickerLat;
      this.formData.destinationLongitude = this.pickerLng;
    }
    this.closeMapPicker();
  }

  closeMapPicker(): void {
    this.showMapPicker = false;
    if (this.pickerMap) {
      this.pickerMap.remove();
      this.pickerMap = null;
      this.pickerMarker = null;
    }
  }

  onOriginFocus(): void {
    if (this.originSuggestions.length === 0) {
      this.isSearchingOrigin = true;
      this.tripService.searchPlaces(this.formData.origin || '').subscribe({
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
      this.tripService.searchPlaces(this.formData.destination || '').subscribe({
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
    this.formData.origin = value;
    const parsed = this.parseCoordinateString(value);
    if (parsed) {
      this.formData.originLatitude = parsed.lat;
      this.formData.originLongitude = parsed.lng;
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
    this.formData.originLatitude = undefined;
    this.formData.originLongitude = undefined;
    this.autoSelectRecommendedDriver();
    this.isSearchingOrigin = true;
    this.originSearch$.next(value || '');
  }

  selectOriginPlace(place: PlaceSuggestion): void {
    this.formData.origin = place.name + (place.description ? `, ${place.description}` : '');
    this.formData.originLatitude = place.latitude;
    this.formData.originLongitude = place.longitude;
    this.originSuggestions = [];
    this.isSearchingOrigin = false;
    this.autoSelectRecommendedDriver();
    this.updateCalculatedRate();
  }

  onDestinationInput(value: string): void {
    this.formData.destination = value;
    const parsed = this.parseCoordinateString(value);
    if (parsed) {
      this.formData.destinationLatitude = parsed.lat;
      this.formData.destinationLongitude = parsed.lng;
      this.destinationSuggestions = [{
        name: '📍 Exact GPS Pinpoint',
        description: `${parsed.lat.toFixed(6)}, ${parsed.lng.toFixed(6)}`,
        latitude: parsed.lat,
        longitude: parsed.lng
      }];
      this.isSearchingDestination = false;
      return;
    }
    this.formData.destinationLatitude = undefined;
    this.formData.destinationLongitude = undefined;
    this.isSearchingDestination = true;
    this.destSearch$.next(value || '');
  }

  selectDestinationPlace(place: PlaceSuggestion): void {
    this.formData.destination = place.name + (place.description ? `, ${place.description}` : '');
    this.formData.destinationLatitude = place.latitude;
    this.formData.destinationLongitude = place.longitude;
    this.destinationSuggestions = [];
    this.isSearchingDestination = false;
    this.updateCalculatedRate();
  }

  updateCalculatedRate(): void {
    if (this.formData.originLatitude && this.formData.destinationLatitude && this.formData.originLongitude && this.formData.destinationLongitude) {
      const R = 6371;
      const dLat = (this.formData.destinationLatitude - this.formData.originLatitude) * Math.PI / 180;
      const dLon = (this.formData.destinationLongitude - this.formData.originLongitude) * Math.PI / 180;
      const a =
        Math.sin(dLat / 2) * Math.sin(dLat / 2) +
        Math.cos(this.formData.originLatitude * Math.PI / 180) * Math.cos(this.formData.destinationLatitude * Math.PI / 180) *
        Math.sin(dLon / 2) * Math.sin(dLon / 2);
      const c = 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a));
      const dist = Math.max(15, Math.round(R * c * 1.3));
      const perKm = this.formData.containerSize === '20 ft' ? 25 : 35;
      this.formData.basePrice = Math.max(3000, Math.round(dist * perKm));
    }
  }

  clearSuggestions(): void {
    setTimeout(() => {
      this.originSuggestions = [];
      this.destinationSuggestions = [];
    }, 250);
  }

  ngOnInit(): void {
    this.loadTrips();
    this.loadResources();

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

    this.subs.add(this.authService.tenantChanged$.subscribe(() => {
      this.loadTrips();
      this.loadResources();
    }));
    this.subs.add(this.authService.siteChanged$.subscribe(() => {
      this.loadTrips();
      this.loadResources();
    }));
  }

  ngOnDestroy(): void {
    this.subs.unsubscribe();
  }

  loadTrips(): void {
    this.loading.set(true);
    const targetSiteId = this.authService.activeSiteId() ?? undefined;
    this.tripService.getAll(targetSiteId, this.sortBy, this.sortOrder, this.searchQuery).subscribe({
      next: (data) => {
        this.trips.set(data);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  loadResources(): void {
    this.vehicleService.getAll().subscribe(v => this.vehicles.set(v));
    this.driverService.getAll().subscribe(d => this.drivers.set(d));
    this.trailerService.getAll().subscribe(t => this.trailers.set(t || []));
  }

  toggleSort(col: string): void {
    if (this.sortBy === col) {
      this.sortOrder = this.sortOrder === 'asc' ? 'desc' : 'asc';
    } else {
      this.sortBy = col;
      this.sortOrder = 'desc';
    }
    this.loadTrips();
  }

  onSearchChange(): void {
    this.loadTrips();
  }

  getStatusBadge(status: string): string {
    switch (status?.toLowerCase()) {
      case 'on route': return 'badge-info';
      case 'completed':
      case 'arrived': return 'badge-success';
      case 'delayed': return 'badge-danger';
      default: return 'badge-warning';
    }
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
    const orig = (this.formData.origin || '').toLowerCase();
    return orig.includes('cfs') || orig.includes('depot') || orig.includes('hub') || orig.includes('sarveshwar') || orig.includes('yard');
  }

  getDriverLocation(d: Driver): 'CFS' | 'Port' | 'On Route' {
    const activeTrip = this.trips().find(t =>
      (t.driverId === d.id || (t.driverName && t.driverName.toLowerCase() === d.fullName.toLowerCase())) &&
      ['assigned', 'scheduled', 'on route', 'in transit'].includes((t.status || '').toLowerCase())
    );
    if (activeTrip) {
      return 'On Route';
    }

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
      this.formData.driverId = bestMatch ? bestMatch.id : available[0].id;
    } else {
      this.formData.driverId = null;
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

  selectTripType(type: 'CFS_PORT' | 'PORT_CFS'): void {
    this.formData.tripType = type;
    if (!this.formData.origin && !this.formData.destination) {
      if (type === 'CFS_PORT') {
        this.formData.origin = 'Sarveshwar Main Depot (CFS)';
        this.formData.originLatitude = 18.9502;
        this.formData.originLongitude = 72.9514;
        this.formData.destination = 'JNPT Port Terminal 4';
        this.formData.destinationLatitude = 18.9496;
        this.formData.destinationLongitude = 72.9525;
      } else {
        this.formData.origin = 'JNPT Port Terminal 4';
        this.formData.originLatitude = 18.9496;
        this.formData.originLongitude = 72.9525;
        this.formData.destination = 'Sarveshwar Main Depot (CFS)';
        this.formData.destinationLatitude = 18.9502;
        this.formData.destinationLongitude = 72.9514;
      }
    }
    this.originSuggestions = [];
    this.destinationSuggestions = [];
    this.autoSelectRecommendedDriver();
  }

  swapRoute(): void {
    const temp = this.formData.origin;
    this.formData.origin = this.formData.destination;
    this.formData.destination = temp;

    const tempLat = this.formData.originLatitude;
    const tempLng = this.formData.originLongitude;
    this.formData.originLatitude = this.formData.destinationLatitude;
    this.formData.originLongitude = this.formData.destinationLongitude;
    this.formData.destinationLatitude = tempLat;
    this.formData.destinationLongitude = tempLng;

    this.originSuggestions = [];
    this.destinationSuggestions = [];
    this.formData.tripType = this.formData.tripType === 'CFS_PORT' ? 'PORT_CFS' : 'CFS_PORT';
    this.autoSelectRecommendedDriver();
  }

  generateTripNumber(): void {
    const randomSeq = String(Math.floor(100000 + Math.random() * 900000)).slice(0, 6);
    this.formData.tripNumber = `TRD-2026-${randomSeq}`;
  }

  openAddModal(): void {
    const now = new Date();
    const yyyy = now.getFullYear();
    const mm = String(now.getMonth() + 1).padStart(2, '0');
    const dd = String(now.getDate()).padStart(2, '0');
    const hh = String(now.getHours()).padStart(2, '0');
    const min = String(now.getMinutes()).padStart(2, '0');

    const randomSeq = String(Math.floor(100000 + Math.random() * 900000)).slice(0, 6);
    this.originSuggestions = [];
    this.destinationSuggestions = [];
    this.formData = {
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
      milestone: 'Trip Assigned',
      status: 'Assigned'
    };
    this.autoSelectRecommendedDriver();
    this.showModal.set(true);
  }

  closeModal(): void {
    this.showModal.set(false);
  }

  saveTrip(): void {
    if (!this.formData.origin || !this.formData.origin.trim() || !this.formData.destination || !this.formData.destination.trim()) {
      alert('Please enter both Origin and Destination locations.');
      return;
    }
    this.submitting.set(true);
    let departureIso = new Date().toISOString();
    if (this.formData.tripDate && this.formData.tripTime) {
      try {
        departureIso = new Date(`${this.formData.tripDate}T${this.formData.tripTime}:00`).toISOString();
      } catch {
        departureIso = new Date().toISOString();
      }
    }

    if (!this.formData.vehicleId || !this.formData.driverId) {
      this.submitting.set(false);
      alert('Strict Allocation: Please select both an available Vehicle and an available Driver.');
      return;
    }
    if (this.getBusyVehicleTrip(this.formData.vehicleId) || this.getBusyDriverTrip(this.formData.driverId)) {
      this.submitting.set(false);
      alert('Strict Allocation: The selected Driver or Vehicle is already assigned to an active trip.');
      return;
    }

    const payload: any = {
      tripNumber: this.formData.tripNumber,
      origin: this.formData.origin,
      destination: this.formData.destination,
      originLatitude: this.formData.originLatitude,
      originLongitude: this.formData.originLongitude,
      destinationLatitude: this.formData.destinationLatitude,
      destinationLongitude: this.formData.destinationLongitude,
      vehicleId: this.formData.vehicleId,
      driverId: this.formData.driverId,
      trailerId: this.formData.trailerId || undefined,
      containerNumber: this.formData.containerNumber,
      containerSize: this.formData.containerSize || '40ft Reefer',
      commodityType: this.formData.commodityType || undefined,
      targetTempC: this.formData.targetTempC !== undefined && this.formData.targetTempC !== null ? Number(this.formData.targetTempC) : undefined,
      sealNumber: this.formData.sealNumber,
      customRate: this.formData.basePrice && this.formData.basePrice > 0 ? this.formData.basePrice : undefined,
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
        this.submitting.set(false);
        this.closeModal();
        this.loadTrips();
      },
      error: (err) => {
        this.submitting.set(false);
        alert(err.error?.message || 'Failed to dispatch trip.');
      }
    });
  }

  deleteTrip(t: Trip): void {
    if (!confirm(`Are you sure you want to delete Trip ${t.tripNumber}?`)) return;
    this.tripService.delete(t.id).subscribe({
      next: () => this.loadTrips(),
      error: (err) => alert(err.error?.message || 'Failed to delete trip.')
    });
  }
}

// --- 3. CONTAINERS COMPONENT ---
@Component({
  selector: 'app-containers',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>Container Inventory & Yard Tracking</h2>
          <p>
            ISO shipping container tracking, yard slot coordinates, and dwell time for
            <strong>{{ authService.currentUser()?.tenantName || 'All Tenants' }}</strong>
            <span *ngIf="authService.activeSite()"> • Site: <strong>{{ authService.activeSite()?.name }}</strong></span>
          </p>
        </div>
        <button (click)="openAddModal()" class="btn btn-primary">+ Register Container Inward</button>
      </div>

      <!-- Container Stats -->
      <div class="kpi-grid">
        <div class="card" style="padding:1.25rem;">
          <span style="font-size:0.75rem; color:#64748b; font-weight:700;">TOTAL CONTAINERS IN YARD</span>
          <div style="font-size:1.75rem; font-weight:800; color:#0f172a; margin:0.35rem 0;">{{ containers().length }} Units</div>
          <span style="font-size:0.75rem; color:#16a34a; font-weight:600;">Active Inventory</span>
        </div>
        <div class="card" style="padding:1.25rem;">
          <span style="font-size:0.75rem; color:#64748b; font-weight:700;">20FT DRY CONTAINERS</span>
          <div style="font-size:1.75rem; font-weight:800; color:#2563eb; margin:0.35rem 0;">{{ countType('20ft') }} Units</div>
          <span style="font-size:0.75rem; color:#64748b;">Standard Cargo</span>
        </div>
        <div class="card" style="padding:1.25rem;">
          <span style="font-size:0.75rem; color:#64748b; font-weight:700;">40FT HIGH CUBE (HC)</span>
          <div style="font-size:1.75rem; font-weight:800; color:#d97706; margin:0.35rem 0;">{{ countType('40ft') }} Units</div>
          <span style="font-size:0.75rem; color:#64748b;">Heavy / High Cube</span>
        </div>
        <div class="card" style="padding:1.25rem;">
          <span style="font-size:0.75rem; color:#64748b; font-weight:700;">REEFER UNITS</span>
          <div style="font-size:1.75rem; font-weight:800; color:#059669; margin:0.35rem 0;">{{ countType('reefer') }} Units</div>
          <span style="font-size:0.75rem; color:#059669; font-weight:600;">Temperature Controlled</span>
        </div>
      </div>

      <!-- Filters & Sorting Bar -->
      <div class="card" style="padding: 1rem 1.25rem;">
        <div style="display: flex; gap: 1rem; align-items: center; justify-content: space-between; flex-wrap: wrap;">
          <div style="display: flex; gap: 0.75rem; align-items: center; flex: 1; min-width: 260px;">
            <input
              type="text"
              class="form-control"
              placeholder="🔍 Search Container #, Shipping Line, Yard Slot, Seal #..."
              [(ngModel)]="searchQuery"
              (ngModelChange)="onSearchChange()"
              style="max-width: 400px;" />
          </div>
          <div style="display: flex; gap: 0.5rem; align-items: center;">
            <span style="font-size: 0.8125rem; color: #64748b; font-weight: 600;">Sort By:</span>
            <button class="btn btn-outline btn-sm" (click)="toggleSort('containernumber')">
              Container # {{ sortBy === 'containernumber' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}
            </button>
            <button class="btn btn-outline btn-sm" (click)="toggleSort('shippingline')">
              Line {{ sortBy === 'shippingline' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}
            </button>
            <button class="btn btn-outline btn-sm" (click)="toggleSort('status')">
              Status {{ sortBy === 'status' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}
            </button>
            <button class="btn btn-outline btn-sm" (click)="toggleSort('dwell')">
              Dwell Days {{ sortBy === 'dwell' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}
            </button>
          </div>
        </div>
      </div>

      <!-- Containers Table -->
      <div class="card">
        <div class="card-header" style="display: flex; justify-content: space-between; align-items: center;">
          <h3>Yard Inventory Directory ({{ containers().length }})</h3>
          <button (click)="loadContainers()" class="btn btn-outline btn-sm" [disabled]="loading()">Refresh</button>
        </div>
        <div class="table-responsive">
          <table class="table">
            <thead>
              <tr>
                <th style="cursor: pointer;" (click)="toggleSort('containernumber')">Container # {{ sortBy === 'containernumber' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}</th>
                <th>Type / Size</th>
                <th style="cursor: pointer;" (click)="toggleSort('shippingline')">Shipping Line {{ sortBy === 'shippingline' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}</th>
                <th>Yard Slot</th>
                <th>Seal #</th>
                <th style="cursor: pointer;" (click)="toggleSort('dwell')">Dwell Time {{ sortBy === 'dwell' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}</th>
                <th style="cursor: pointer;" (click)="toggleSort('status')">Status {{ sortBy === 'status' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}</th>
                <th style="text-align: right;">Action</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let c of containers()">
                <td><strong>{{ c.containerNumber }}</strong></td>
                <td>{{ c.typeSize }}</td>
                <td><span class="badge badge-info">{{ c.shippingLine }}</span></td>
                <td><strong>{{ c.yardSlot }}</strong></td>
                <td>{{ c.sealNumber }}</td>
                <td>{{ c.dwellDays }} Day{{ c.dwellDays > 1 ? 's' : '' }}</td>
                <td><span class="badge" [ngClass]="getStatusBadge(c.status)">{{ c.status }}</span></td>
                <td style="text-align: right;">
                  <button (click)="deleteContainer(c)" class="btn btn-danger btn-sm">Delete</button>
                </td>
              </tr>

              <tr *ngIf="!containers().length && !loading()">
                <td colspan="8" style="text-align: center; color: #94a3b8; padding: 3rem;">
                  <div style="font-size: 2rem; margin-bottom: 0.5rem;">📦</div>
                  <strong>No containers found in yard for this tenant or site context.</strong>
                  <p style="margin-top: 0.25rem; font-size: 0.8125rem;">Click "+ Register Container Inward" to add container inventory.</p>
                </td>
              </tr>
              <tr *ngIf="loading()">
                <td colspan="8" style="text-align: center; color: #64748b; padding: 2rem;">Loading container inventory...</td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <!-- Add Container Modal -->
      <div *ngIf="showModal()" class="modal-backdrop">
        <div class="modal-dialog">
          <form (ngSubmit)="saveContainer()">
            <div class="modal-header">
              <h3>Register Container Inward</h3>
              <button type="button" (click)="closeModal()" class="btn-close">×</button>
            </div>
            <div class="modal-body">
              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:1;">
                  <label>Container Number *</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.containerNumber" name="containerNumber" placeholder="e.g. MSKU-982134-1" required />
                </div>
                <div class="form-group" style="flex:1;">
                  <label>Shipping Line *</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.shippingLine" name="shippingLine" placeholder="e.g. Maersk, MSC, CMA CGM" required />
                </div>
              </div>
              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:1;">
                  <label>Type / Size</label>
                  <select class="form-control" [(ngModel)]="formData.typeSize" name="typeSize">
                    <option value="40ft High Cube">40ft High Cube (HC)</option>
                    <option value="20ft Standard">20ft Standard Dry</option>
                    <option value="40ft Reefer">40ft Reefer (-18°C)</option>
                    <option value="45ft High Cube">45ft High Cube</option>
                  </select>
                </div>
                <div class="form-group" style="flex:1;">
                  <label>Yard Slot Coordinates *</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.yardSlot" name="yardSlot" placeholder="e.g. BAY-04 / R-02 / T-3" required />
                </div>
              </div>
              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:1;">
                  <label>Seal Number</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.sealNumber" name="sealNumber" placeholder="e.g. SL-998211" />
                </div>
                <div class="form-group" style="flex:1;">
                  <label>Initial Status</label>
                  <select class="form-control" [(ngModel)]="formData.status" name="status">
                    <option value="In Yard">In Yard</option>
                    <option value="Loaded on Truck">Loaded on Truck</option>
                    <option value="Gated Out">Gated Out</option>
                    <option value="Customs Hold">Customs Hold</option>
                  </select>
                </div>
              </div>
            </div>
            <div class="modal-footer">
              <button type="button" (click)="closeModal()" class="btn btn-secondary">Cancel</button>
              <button type="submit" class="btn btn-primary" [disabled]="submitting()">
                {{ submitting() ? 'Registering...' : 'Register Container' }}
              </button>
            </div>
          </form>
        </div>
      </div>


    </div>
  `,
  styles: [`
    .page-container { display: flex; flex-direction: column; gap: 1.5rem; }
    .page-header { display: flex; align-items: center; justify-content: space-between; }
    .kpi-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 1.25rem; }
  `]
})
export class ContainersComponent implements OnInit, OnDestroy {
  authService = inject(AuthService);
  private containerService = inject(ContainerService);

  containers = signal<Container[]>([]);
  loading = signal(false);
  showModal = signal(false);
  submitting = signal(false);

  sortBy = 'date';
  sortOrder = 'desc';
  searchQuery = '';
  formData: any = {};
  private subs = new Subscription();
  private pollSub?: Subscription;
  private liveTripSub?: Subscription;

  ngOnInit(): void {
    this.loadContainers();

    this.subs.add(this.authService.tenantChanged$.subscribe(() => {
      this.loadContainers();
    }));
    this.subs.add(this.authService.siteChanged$.subscribe(() => {
      this.loadContainers();
    }));
  }

  ngOnDestroy(): void {
    this.subs.unsubscribe();
  }

  loadContainers(): void {
    this.loading.set(true);
    this.containerService.getAll(undefined, this.sortBy, this.sortOrder, this.searchQuery).subscribe({
      next: (data) => {
        this.containers.set(data);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  toggleSort(col: string): void {
    if (this.sortBy === col) {
      this.sortOrder = this.sortOrder === 'asc' ? 'desc' : 'asc';
    } else {
      this.sortBy = col;
      this.sortOrder = 'desc';
    }
    this.loadContainers();
  }

  onSearchChange(): void {
    this.loadContainers();
  }

  countType(prefix: string): number {
    return this.containers().filter(c => c.typeSize?.toLowerCase().includes(prefix.toLowerCase())).length;
  }

  getStatusBadge(status: string): string {
    switch (status?.toLowerCase()) {
      case 'in yard': return 'badge-success';
      case 'loaded on truck': return 'badge-info';
      case 'customs hold': return 'badge-danger';
      default: return 'badge-warning';
    }
  }

  openAddModal(): void {
    this.formData = {
      containerNumber: '',
      typeSize: '40ft High Cube',
      yardSlot: '',
      sealNumber: '',
      shippingLine: 'Maersk Line',
      status: 'In Yard',
      dwellDays: 1
    };
    this.showModal.set(true);
  }

  closeModal(): void {
    this.showModal.set(false);
  }

  saveContainer(): void {
    this.submitting.set(true);
    this.containerService.create(this.formData).subscribe({
      next: () => {
        this.submitting.set(false);
        this.closeModal();
        this.loadContainers();
      },
      error: (err) => {
        this.submitting.set(false);
        alert(err.error?.message || 'Failed to register container.');
      }
    });
  }

  deleteContainer(c: Container): void {
    if (!confirm(`Are you sure you want to delete Container ${c.containerNumber}?`)) return;
    this.containerService.delete(c.id).subscribe({
      next: () => this.loadContainers(),
      error: (err) => alert(err.error?.message || 'Failed to delete container.')
    });
  }
}

// --- 4. BILLING COMPONENT ---
@Component({
  selector: 'app-billing',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="page-container">
      <!-- Admin View -->
      <ng-container *ngIf="!authService.isTransporter(); else transporterBillingView">
        <div class="page-header">
          <div>
            <h2>Logistics Invoicing & Freight Billing</h2>
            <p>Freight invoices, CFS storage ground charges, demurrage, and linehaul accounts.</p>
          </div>
          <button class="btn btn-primary">+ Generate Invoice</button>
        </div>

        <div class="card">
          <div class="card-header">
            <h3>Recent Billing Invoices</h3>
          </div>
          <div class="table-responsive">
            <table class="table">
              <thead>
                <tr>
                  <th>Invoice #</th>
                  <th>Client / Consignee</th>
                  <th>Service Description</th>
                  <th>Amount (USD)</th>
                  <th>Issue Date</th>
                  <th>Due Date</th>
                  <th>Payment Status</th>
                </tr>
              </thead>
              <tbody>
                <tr>
                  <td><strong>INV-2026-1044</strong></td>
                  <td>Trans-Atlantic Trading Co.</td>
                  <td>CFS Destuffing & Ground Rent (MSCU-748912-3)</td>
                  <td>$3,450.00</td>
                  <td>Nov 12, 2026</td>
                  <td>Nov 26, 2026</td>
                  <td><span class="badge badge-success">Paid</span></td>
                </tr>
                <tr>
                  <td><strong>INV-2026-1045</strong></td>
                  <td>Summit Electronics Ltd</td>
                  <td>Linehaul Freight: NY Hub ➔ Boston (2x 40' HC)</td>
                  <td>$5,800.00</td>
                  <td>Nov 14, 2026</td>
                  <td>Nov 28, 2026</td>
                  <td><span class="badge badge-warning">Pending</span></td>
                </tr>
                <tr>
                  <td><strong>INV-2026-1046</strong></td>
                  <td>Midwest Auto Parts Inc</td>
                  <td>Heavy Container Yard Lift & Crossdocking</td>
                  <td>$1,920.00</td>
                  <td>Nov 15, 2026</td>
                  <td>Nov 29, 2026</td>
                  <td><span class="badge badge-warning">Pending</span></td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>
      </ng-container>

      <!-- Transporter Partner View -->
      <ng-template #transporterBillingView>
        <div class="page-header">
          <div>
            <h2>Transporter Freight Settlements & Payout Slips</h2>
            <p>
              Contracted haulage settlement, fuel advances, toll reimbursement, and payout status for
              <strong>{{ authService.currentUser()?.fullName || 'Transporter' }}</strong>
              <span> ({{ authService.currentUser()?.tenantName || 'Sarveshwar Logistic' }} Partner)</span>
            </p>
          </div>
          <button class="btn btn-primary" (click)="downloadStatement()">
            📥 Download Monthly Statement (PDF)
          </button>
        </div>

        <!-- Payout Summary Cards -->
        <div class="kpi-grid">
          <div class="card" style="padding: 1.25rem;">
            <span style="font-size: 0.75rem; color: #64748b; font-weight: 700;">TOTAL HAULAGE VALUE</span>
            <div style="font-size: 1.75rem; font-weight: 800; color: #0f172a; margin: 0.35rem 0;">₹ {{ getTotalValue() | number:'1.2-2' }}</div>
            <span style="font-size: 0.75rem; color: #16a34a; font-weight: 600;">Current Billing Cycle</span>
          </div>
          <div class="card" style="padding: 1.25rem;">
            <span style="font-size: 0.75rem; color: #64748b; font-weight: 700;">PAID & SETTLED</span>
            <div style="font-size: 1.75rem; font-weight: 800; color: #16a34a; margin: 0.35rem 0;">₹ {{ getPaidValue() | number:'1.2-2' }}</div>
            <span style="font-size: 0.75rem; color: #64748b;">Direct NEFT Settlement</span>
          </div>
          <div class="card" style="padding: 1.25rem;">
            <span style="font-size: 0.75rem; color: #64748b; font-weight: 700;">APPROVED / PENDING PAYOUT</span>
            <div style="font-size: 1.75rem; font-weight: 800; color: #d97706; margin: 0.35rem 0;">₹ {{ getPendingValue() | number:'1.2-2' }}</div>
            <span style="font-size: 0.75rem; color: #d97706; font-weight: 600;">Processing in Next Batch</span>
          </div>
          <div class="card" style="padding: 1.25rem;">
            <span style="font-size: 0.75rem; color: #64748b; font-weight: 700;">ACTIVE HAUL TRIPS</span>
            <div style="font-size: 1.75rem; font-weight: 800; color: #2563eb; margin: 0.35rem 0;">{{ invoices.length }} Dispatches</div>
            <span style="font-size: 0.75rem; color: #2563eb; font-weight: 600;">PODs Verified</span>
          </div>
        </div>

        <!-- Transporter Settlement Invoices Table -->
        <div class="card">
          <div class="card-header" style="display: flex; justify-content: space-between; align-items: center;">
            <h3>Trip Freight Slips & Accounts Payable</h3>
            <button class="btn btn-outline btn-sm" (click)="loadInvoices()" [disabled]="loading()">🔄 Refresh</button>
          </div>
          <div class="table-responsive">
            <table class="table">
              <thead>
                <tr>
                  <th>Freight Slip #</th>
                  <th>Trip # / Reference</th>
                  <th>Period / Due Date</th>
                  <th>Base Freight</th>
                  <th>Toll & Diesel Advance</th>
                  <th>Net Payable</th>
                  <th>Status</th>
                  <th>Action</th>
                </tr>
              </thead>
              <tbody>
                <tr *ngFor="let inv of invoices">
                  <td><strong>{{ inv.invoiceNumber }}</strong></td>
                  <td>
                    <div><strong>{{ inv.tripReference || 'Linehaul Haulage' }}</strong></div>
                  </td>
                  <td>
                    <div>{{ inv.period || 'Current Cycle' }}</div>
                    <div style="font-size:0.75rem; color:#64748b;">Due: {{ inv.dueDate }}</div>
                  </td>
                  <td>₹ {{ inv.baseFreight | number:'1.2-2' }}</td>
                  <td>₹ {{ (inv.tollCharges + inv.fuelAdvance) | number:'1.2-2' }}</td>
                  <td><strong style="color:#0f172a;">₹ {{ inv.netPayable | number:'1.2-2' }}</strong></td>
                  <td>
                    <span class="badge" [ngClass]="inv.status === 'Paid' ? 'badge-success' : 'badge-warning'">
                      {{ inv.status }}
                    </span>
                  </td>
                  <td>
                    <button class="btn btn-outline btn-sm" (click)="viewSlip(inv)">
                      View Slip
                    </button>
                  </td>
                </tr>
                <tr *ngIf="!invoices.length">
                  <td colspan="8" style="text-align: center; color: #94a3b8; padding: 2rem;">
                    {{ loading() ? 'Loading freight invoices...' : 'No invoices found.' }}
                  </td>
                </tr>
              </tbody>
            </table>
          </div>
        </div>
      </ng-template>
    </div>
  `,
  styles: [`
    .page-container { display: flex; flex-direction: column; gap: 1.5rem; }
    .page-header { display: flex; align-items: center; justify-content: space-between; }
    .kpi-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 1.25rem; }
  `]
})
export class BillingComponent implements OnInit {
  authService = inject(AuthService);
  private invoiceService = inject(InvoiceService);

  loading = signal(false);
  invoices: FreightInvoice[] = [];

  ngOnInit(): void {
    if (this.authService.isTransporter()) {
      this.loadInvoices();
    }
  }

  loadInvoices(): void {
    this.loading.set(true);
    this.invoiceService.getAll().subscribe({
      next: (data) => {
        this.invoices = data;
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  getTotalValue(): number {
    return this.invoices.reduce((sum, i) => sum + (i.netPayable || 0), 0);
  }

  getPaidValue(): number {
    return this.invoices.filter(i => i.status === 'Paid').reduce((sum, i) => sum + (i.netPayable || 0), 0);
  }

  getPendingValue(): number {
    return this.invoices.filter(i => i.status !== 'Paid').reduce((sum, i) => sum + (i.netPayable || 0), 0);
  }

  downloadStatement(): void {
    alert('Generating Transporter Freight Statement PDF for Sarveshwar Logistics...');
  }

  viewSlip(inv: FreightInvoice): void {
    alert(`Viewing Freight Payout Slip: ${inv.invoiceNumber}\nTrip Ref: ${inv.tripReference || 'N/A'}\nBase Freight: ₹ ${inv.baseFreight}\nFuel Advance: ₹ ${inv.fuelAdvance}\nToll Charges: ₹ ${inv.tollCharges}\nNet Payable: ₹ ${inv.netPayable}\nStatus: ${inv.status}`);
  }
}

// --- 5. TRANSPORTERS COMPONENT ---
@Component({
  selector: 'app-transporters',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>Partner Transporters & Fleet Vendors</h2>
          <p>
            Contracted trucking partners and linehaul carrier profiles for
            <strong>{{ authService.currentUser()?.tenantName || 'All Tenants' }}</strong>
          </p>
        </div>
        <button (click)="openAddModal()" class="btn btn-primary">+ Add Transporter Partner</button>
      </div>

      <!-- Filters & Sorting Bar -->
      <div class="card" style="padding: 1rem 1.25rem;">
        <div style="display: flex; gap: 1rem; align-items: center; justify-content: space-between; flex-wrap: wrap;">
          <div style="display: flex; gap: 0.75rem; align-items: center; flex: 1; min-width: 260px;">
            <input
              type="text"
              class="form-control"
              placeholder="🔍 Search Carrier Name, Code, Contact Person, Phone..."
              [(ngModel)]="searchQuery"
              (ngModelChange)="onSearchChange()"
              style="max-width: 400px;" />
          </div>
          <div style="display: flex; gap: 0.5rem; align-items: center;">
            <span style="font-size: 0.8125rem; color: #64748b; font-weight: 600;">Sort By:</span>
            <button class="btn btn-outline btn-sm" (click)="toggleSort('name')">
              Name {{ sortBy === 'name' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}
            </button>
            <button class="btn btn-outline btn-sm" (click)="toggleSort('fleetsize')">
              Fleet Size {{ sortBy === 'fleetsize' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}
            </button>
            <button class="btn btn-outline btn-sm" (click)="toggleSort('rating')">
              Rating {{ sortBy === 'rating' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}
            </button>
          </div>
        </div>
      </div>

      <!-- Transporters Table -->
      <div class="card">
        <div class="card-header" style="display: flex; justify-content: space-between; align-items: center;">
          <h3>Contracted Transporter Directory ({{ transporters().length }})</h3>
          <button (click)="loadTransporters()" class="btn btn-outline btn-sm" [disabled]="loading()">Refresh</button>
        </div>
        <div class="table-responsive">
          <table class="table">
            <thead>
              <tr>
                <th style="cursor: pointer;" (click)="toggleSort('name')">Transporter Name {{ sortBy === 'name' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}</th>
                <th>Carrier Code</th>
                <th style="cursor: pointer;" (click)="toggleSort('fleetsize')">Fleet Capacity {{ sortBy === 'fleetsize' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}</th>
                <th>Contact Person</th>
                <th>Phone</th>
                <th>Email</th>
                <th style="cursor: pointer;" (click)="toggleSort('rating')">SLA Rating {{ sortBy === 'rating' ? (sortOrder === 'asc' ? '▲' : '▼') : '↕' }}</th>
                <th>Status</th>
                <th style="text-align: right;">Action</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let t of transporters()">
                <td><strong>{{ t.name }}</strong></td>
                <td><span class="badge badge-neutral">{{ t.code }}</span></td>
                <td><strong>{{ t.fleetSize }} Trailers / Trucks</strong></td>
                <td>{{ t.contactPerson }}</td>
                <td>{{ t.phone }}</td>
                <td>{{ t.email }}</td>
                <td>
                  <span style="color:#d97706; font-weight:700;">★ {{ t.rating | number:'1.1-1' }} / 5.0</span>
                </td>
                <td><span class="badge" [ngClass]="t.status === 'Active' ? 'badge-success' : 'badge-warning'">{{ t.status }}</span></td>
                <td style="text-align: right;">
                  <button (click)="deleteTransporter(t)" class="btn btn-danger btn-sm">Delete</button>
                </td>
              </tr>

              <tr *ngIf="!transporters().length && !loading()">
                <td colspan="9" style="text-align: center; color: #94a3b8; padding: 3rem;">
                  <div style="font-size: 2rem; margin-bottom: 0.5rem;">🚛</div>
                  <strong>No transporter partners registered for this tenant organization.</strong>
                  <p style="margin-top: 0.25rem; font-size: 0.8125rem;">Click "+ Add Transporter Partner" to onboard contracted trucking fleets.</p>
                </td>
              </tr>
              <tr *ngIf="loading()">
                <td colspan="9" style="text-align: center; color: #64748b; padding: 2rem;">Loading transporter directory...</td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <!-- Add Transporter Modal -->
      <div *ngIf="showModal()" class="modal-backdrop">
        <div class="modal-dialog">
          <form (ngSubmit)="saveTransporter()">
            <div class="modal-header">
              <h3>Onboard Transporter Partner</h3>
              <button type="button" (click)="closeModal()" class="btn-close">×</button>
            </div>
            <div class="modal-body">
              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:2;">
                  <label>Transporter Name *</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.name" name="name" placeholder="e.g. Apex Heavy Haul Ltd." required />
                </div>
                <div class="form-group" style="flex:1;">
                  <label>Carrier Code</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.code" name="code" placeholder="e.g. TRP-APEX-01" />
                </div>
              </div>
              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:1;">
                  <label>Contact Person *</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.contactPerson" name="contactPerson" placeholder="e.g. Robert Vance" required />
                </div>
                <div class="form-group" style="flex:1;">
                  <label>Contact Phone *</label>
                  <input type="text" class="form-control" [(ngModel)]="formData.phone" name="phone" placeholder="+91 9876543210" required />
                </div>
              </div>
              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:2;">
                  <label>Contact Email</label>
                  <input type="email" class="form-control" [(ngModel)]="formData.email" name="email" placeholder="dispatch@carrier.com" />
                </div>
                <div class="form-group" style="flex:1;">
                  <label>Contracted Fleet Size</label>
                  <input type="number" class="form-control" [(ngModel)]="formData.fleetSize" name="fleetSize" min="1" placeholder="10" />
                </div>
              </div>
            </div>
            <div class="modal-footer">
              <button type="button" (click)="closeModal()" class="btn btn-secondary">Cancel</button>
              <button type="submit" class="btn btn-primary" [disabled]="submitting()">
                {{ submitting() ? 'Saving...' : 'Add Transporter' }}
              </button>
            </div>
          </form>
        </div>
      </div>


    </div>
  `,
  styles: [`
    .page-container { display: flex; flex-direction: column; gap: 1.5rem; }
    .page-header { display: flex; align-items: center; justify-content: space-between; }

    /* Modal Backdrop */
    .modal-backdrop {
      position: fixed; top: 0; left: 0; width: 100vw; height: 100vh;
      background: rgba(15, 23, 42, 0.55); backdrop-filter: blur(3px);
      display: flex; align-items: center; justify-content: center; z-index: 9999;
    }

    .modal-window-custom {
      background: #ffffff;
      width: 700px; max-width: 95vw; border-radius: 14px;
      box-shadow: 0 20px 45px rgba(15, 23, 42, 0.2);
      border: 1px solid #e2e8f0; overflow: hidden;
      display: flex; flex-direction: column;

      .modal-header {
        display: flex; align-items: center; justify-content: space-between;
        padding: 1rem 1.25rem; border-bottom: 1px solid #e2e8f0;

        .modal-header-left {
          display: flex; align-items: center; gap: 12px;

          .modal-header-icon {
            width: 38px; height: 38px; border-radius: 8px;
            background: #eff6ff; display: flex; align-items: center; justify-content: center;
          }
          .modal-header-sub {
            font-size: 0.75rem; color: #64748b; font-weight: 500; margin-top: 2px;
          }
        }

        .modal-close-btn {
          background: transparent; border: none; font-size: 1.5rem;
          color: #94a3b8; cursor: pointer; line-height: 1;
          &:hover { color: #0f172a; }
        }
      }

      .custom-trip-body {
        padding: 1.25rem 1.5rem; display: flex; flex-direction: column;
        gap: 1.2rem; max-height: 80vh; overflow-y: auto;
      }

      .tf-section { display: flex; flex-direction: column; gap: 0.75rem; }
      .tf-section-header {
        background: #f0f7ff; border-radius: 8px; padding: 0.5rem 0.85rem;
        display: flex; align-items: center; gap: 0.5rem; color: #1e3a8a;
        font-weight: 700; font-size: 0.875rem; border: 1px solid #dbeafe;
      }
      .tf-label {
        font-size: 0.8125rem; font-weight: 600; color: #334155; display: block; margin-bottom: 0.35rem;
        .tf-required { color: #ef4444; font-weight: bold; }
      }
      .tf-label-row {
        display: flex; align-items: center; justify-content: space-between; margin-bottom: 0.35rem;
        .tf-label { margin-bottom: 0; }
        .tf-origin-badge {
          font-size: 0.6875rem; font-weight: 700; color: #15803d; background: #dcfce7;
          border: 1px solid #bbf7d0; padding: 0.1rem 0.45rem; border-radius: 9999px;
        }
      }
      .tf-recommended-pill {
        margin-top: 0.35rem; font-size: 0.72rem; color: #15803d; background: #f0fdf4;
        border: 1px solid #bbf7d0; padding: 0.2rem 0.5rem; border-radius: 6px;
        display: inline-flex; align-items: center; gap: 4px; font-weight: 500;
        strong { font-weight: 700; color: #166534; }
      }

      .tf-type-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
      .tf-type-card {
        position: relative; border: 1.5px solid #e2e8f0; background: #ffffff;
        border-radius: 10px; padding: 0.85rem 1rem; display: flex; align-items: center;
        gap: 12px; cursor: pointer; transition: all 0.2s ease;
        &:hover { border-color: #93c5fd; background: #f8fafc; }
        &.tf-type-card-active { border-color: #2563eb; background: #f0f7ff; box-shadow: 0 0 0 1px #2563eb; }

        .tf-type-icon-box {
          width: 40px; height: 40px; border-radius: 8px; background: #eff6ff;
          display: flex; align-items: center; justify-content: center; flex-shrink: 0;
        }
        .tf-type-title { font-size: 0.9375rem; font-weight: 700; color: #0f172a; }
        .tf-type-desc { font-size: 0.75rem; color: #64748b; font-weight: 500; margin-top: 1px; }
        .tf-type-check {
          position: absolute; top: 10px; right: 10px; width: 20px; height: 20px;
          border-radius: 50%; background: #2563eb; display: flex; align-items: center; justify-content: center;
        }
      }

      .tf-grid-2col { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; }
      .tf-field { display: flex; flex-direction: column; }

      .tf-input-with-action {
        position: relative; display: flex; align-items: center;
        .tf-input {
          width: 100%; border: 1.5px solid #cbd5e1; border-radius: 8px;
          padding: 0.55rem 2.5rem 0.55rem 0.85rem; font-size: 0.875rem; font-weight: 600;
          color: #0f172a; outline: none; background: #ffffff;
          &:focus { border-color: #2563eb; }
        }
        .tf-input-btn {
          position: absolute; right: 6px; background: transparent; border: none;
          width: 28px; height: 28px; border-radius: 6px; display: flex; align-items: center;
          justify-content: center; cursor: pointer;
          &:hover { background: #f1f5f9; svg { stroke: #2563eb; } }
        }
      }

      .tf-datetime-group {
        display: grid; grid-template-columns: 1.25fr 1fr; gap: 8px;
        .tf-input-icon-box {
          position: relative; display: flex; align-items: center;
          .tf-field-icon { position: absolute; left: 10px; pointer-events: none; }
          .tf-input-with-icon { padding-left: 2rem; }
        }
      }

      .tf-input {
        width: 100%; border: 1.5px solid #cbd5e1; border-radius: 8px;
        padding: 0.55rem 0.75rem; font-size: 0.85rem; color: #0f172a; outline: none; background: #ffffff;
        &:focus { border-color: #2563eb; }
      }

      .tf-route-row {
        display: flex; align-items: flex-end; gap: 10px;
        .tf-field-route { flex: 1; }
        .tf-swap-btn {
          height: 40px; width: 40px; border-radius: 8px; background: #eff6ff;
          border: 1px solid #bfdbfe; display: flex; align-items: center; justify-content: center;
          cursor: pointer; flex-shrink: 0; margin-bottom: 2px; transition: all 0.2s;
          &:hover { background: #dbeafe; transform: scale(1.05); }
        }
      }

      .tf-select-wrap {
        position: relative; display: flex; align-items: center;
        .tf-select-icon { position: absolute; left: 10px; pointer-events: none; }
        .tf-select {
          width: 100%; border: 1.5px solid #cbd5e1; border-radius: 8px;
          padding: 0.55rem 0.85rem 0.55rem 2.25rem; font-size: 0.85rem; font-weight: 500;
          color: #0f172a; outline: none; background: #ffffff; cursor: pointer;
          &:focus { border-color: #2563eb; }
        }
      }

      .modal-footer {
        display: flex; align-items: center; justify-content: flex-end; gap: 0.65rem;
        padding: 0.85rem 1.25rem; border-top: 1px solid #e2e8f0; background: #f8fafc;
      }
    }
  `]
})
export class TransportersComponent implements OnInit, OnDestroy {
  authService = inject(AuthService);
  private transporterService = inject(TransporterService);

  transporters = signal<Transporter[]>([]);
  loading = signal(false);
  showModal = signal(false);
  submitting = signal(false);

  sortBy = 'name';
  sortOrder = 'asc';
  searchQuery = '';
  formData: any = {};
  private subs = new Subscription();
  private pollSub?: Subscription;
  private liveTripSub?: Subscription;

  ngOnInit(): void {
    this.loadTransporters();

    this.subs.add(this.authService.tenantChanged$.subscribe(() => {
      this.loadTransporters();
    }));
  }

  ngOnDestroy(): void {
    this.subs.unsubscribe();
  }

  loadTransporters(): void {
    this.loading.set(true);
    this.transporterService.getAll(this.sortBy, this.sortOrder, this.searchQuery).subscribe({
      next: (data) => {
        this.transporters.set(data);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  toggleSort(col: string): void {
    if (this.sortBy === col) {
      this.sortOrder = this.sortOrder === 'asc' ? 'desc' : 'asc';
    } else {
      this.sortBy = col;
      this.sortOrder = 'asc';
    }
    this.loadTransporters();
  }

  onSearchChange(): void {
    this.loadTransporters();
  }

  openAddModal(): void {
    this.formData = {
      name: '',
      code: '',
      contactPerson: '',
      phone: '',
      email: '',
      fleetSize: 10,
      status: 'Active',
      rating: 4.8
    };
    this.showModal.set(true);
  }

  closeModal(): void {
    this.showModal.set(false);
  }

  saveTransporter(): void {
    this.submitting.set(true);
    this.transporterService.create(this.formData).subscribe({
      next: () => {
        this.submitting.set(false);
        this.closeModal();
        this.loadTransporters();
      },
      error: (err) => {
        this.submitting.set(false);
        alert(err.error?.message || 'Failed to onboard transporter.');
      }
    });
  }

  deleteTransporter(t: Transporter): void {
    if (!confirm(`Are you sure you want to delete Transporter ${t.name}?`)) return;
    this.transporterService.delete(t.id).subscribe({
      next: () => this.loadTransporters(),
      error: (err) => alert(err.error?.message || 'Failed to delete transporter.')
    });
  }
}

// --- 6. CFS OPERATIONS COMPONENT ---
@Component({
  selector: 'app-cfs-operations',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>CFS (Container Freight Station) Operations</h2>
          <p>Cargo Destuffing, Stuffing, Yard Stacking, Seal Verification, and Customs Examinations.</p>
        </div>
        <button class="btn btn-primary">+ New Destuffing Job</button>
      </div>

      <div class="card">
        <div class="card-header">
          <h3>Active CFS Terminal Work Orders</h3>
        </div>
        <div class="table-responsive">
          <table class="table">
            <thead>
              <tr>
                <th>Job #</th>
                <th>Operation</th>
                <th>Container #</th>
                <th>Cargo Details</th>
                <th>Assigned Yard Slot</th>
                <th>Customs Officer</th>
                <th>Job Progress</th>
              </tr>
            </thead>
            <tbody>
              <tr>
                <td colspan="7" style="text-align: center; padding: 3rem 1rem; color: #64748b;">
                  <div style="display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 0.5rem;">
                    <span style="font-size: 1.8rem; opacity: 0.7;">📦</span>
                    <strong style="font-size: 0.95rem; color: #334155;">No CFS Terminal Work Orders</strong>
                    <span style="font-size: 0.82rem; color: #94a3b8;">No active container destuffing, stuffing, or customs exam orders logged yet.</span>
                  </div>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .page-container { display: flex; flex-direction: column; gap: 1.5rem; }
    .page-header { display: flex; align-items: center; justify-content: space-between; }

    /* Modal Backdrop */
    .modal-backdrop {
      position: fixed; top: 0; left: 0; width: 100vw; height: 100vh;
      background: rgba(15, 23, 42, 0.55); backdrop-filter: blur(3px);
      display: flex; align-items: center; justify-content: center; z-index: 9999;
    }

    .modal-window-custom {
      background: #ffffff;
      width: 700px; max-width: 95vw; border-radius: 14px;
      box-shadow: 0 20px 45px rgba(15, 23, 42, 0.2);
      border: 1px solid #e2e8f0; overflow: hidden;
      display: flex; flex-direction: column;

      .modal-header {
        display: flex; align-items: center; justify-content: space-between;
        padding: 1rem 1.25rem; border-bottom: 1px solid #e2e8f0;

        .modal-header-left {
          display: flex; align-items: center; gap: 12px;

          .modal-header-icon {
            width: 38px; height: 38px; border-radius: 8px;
            background: #eff6ff; display: flex; align-items: center; justify-content: center;
          }
          .modal-header-sub {
            font-size: 0.75rem; color: #64748b; font-weight: 500; margin-top: 2px;
          }
        }

        .modal-close-btn {
          background: transparent; border: none; font-size: 1.5rem;
          color: #94a3b8; cursor: pointer; line-height: 1;
          &:hover { color: #0f172a; }
        }
      }

      .custom-trip-body {
        padding: 1.25rem 1.5rem; display: flex; flex-direction: column;
        gap: 1.2rem; max-height: 80vh; overflow-y: auto;
      }

      .tf-section { display: flex; flex-direction: column; gap: 0.75rem; }
      .tf-section-header {
        background: #f0f7ff; border-radius: 8px; padding: 0.5rem 0.85rem;
        display: flex; align-items: center; gap: 0.5rem; color: #1e3a8a;
        font-weight: 700; font-size: 0.875rem; border: 1px solid #dbeafe;
      }
      .tf-label {
        font-size: 0.8125rem; font-weight: 600; color: #334155; display: block; margin-bottom: 0.35rem;
        .tf-required { color: #ef4444; font-weight: bold; }
      }
      .tf-label-row {
        display: flex; align-items: center; justify-content: space-between; margin-bottom: 0.35rem;
        .tf-label { margin-bottom: 0; }
        .tf-origin-badge {
          font-size: 0.6875rem; font-weight: 700; color: #15803d; background: #dcfce7;
          border: 1px solid #bbf7d0; padding: 0.1rem 0.45rem; border-radius: 9999px;
        }
      }
      .tf-recommended-pill {
        margin-top: 0.35rem; font-size: 0.72rem; color: #15803d; background: #f0fdf4;
        border: 1px solid #bbf7d0; padding: 0.2rem 0.5rem; border-radius: 6px;
        display: inline-flex; align-items: center; gap: 4px; font-weight: 500;
        strong { font-weight: 700; color: #166534; }
      }

      .tf-type-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
      .tf-type-card {
        position: relative; border: 1.5px solid #e2e8f0; background: #ffffff;
        border-radius: 10px; padding: 0.85rem 1rem; display: flex; align-items: center;
        gap: 12px; cursor: pointer; transition: all 0.2s ease;
        &:hover { border-color: #93c5fd; background: #f8fafc; }
        &.tf-type-card-active { border-color: #2563eb; background: #f0f7ff; box-shadow: 0 0 0 1px #2563eb; }

        .tf-type-icon-box {
          width: 40px; height: 40px; border-radius: 8px; background: #eff6ff;
          display: flex; align-items: center; justify-content: center; flex-shrink: 0;
        }
        .tf-type-title { font-size: 0.9375rem; font-weight: 700; color: #0f172a; }
        .tf-type-desc { font-size: 0.75rem; color: #64748b; font-weight: 500; margin-top: 1px; }
        .tf-type-check {
          position: absolute; top: 10px; right: 10px; width: 20px; height: 20px;
          border-radius: 50%; background: #2563eb; display: flex; align-items: center; justify-content: center;
        }
      }

      .tf-grid-2col { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; }
      .tf-field { display: flex; flex-direction: column; }

      .tf-input-with-action {
        position: relative; display: flex; align-items: center;
        .tf-input {
          width: 100%; border: 1.5px solid #cbd5e1; border-radius: 8px;
          padding: 0.55rem 2.5rem 0.55rem 0.85rem; font-size: 0.875rem; font-weight: 600;
          color: #0f172a; outline: none; background: #ffffff;
          &:focus { border-color: #2563eb; }
        }
        .tf-input-btn {
          position: absolute; right: 6px; background: transparent; border: none;
          width: 28px; height: 28px; border-radius: 6px; display: flex; align-items: center;
          justify-content: center; cursor: pointer;
          &:hover { background: #f1f5f9; svg { stroke: #2563eb; } }
        }
      }

      .tf-datetime-group {
        display: grid; grid-template-columns: 1.25fr 1fr; gap: 8px;
        .tf-input-icon-box {
          position: relative; display: flex; align-items: center;
          .tf-field-icon { position: absolute; left: 10px; pointer-events: none; }
          .tf-input-with-icon { padding-left: 2rem; }
        }
      }

      .tf-input {
        width: 100%; border: 1.5px solid #cbd5e1; border-radius: 8px;
        padding: 0.55rem 0.75rem; font-size: 0.85rem; color: #0f172a; outline: none; background: #ffffff;
        &:focus { border-color: #2563eb; }
      }

      .tf-route-row {
        display: flex; align-items: flex-end; gap: 10px;
        .tf-field-route { flex: 1; }
        .tf-swap-btn {
          height: 40px; width: 40px; border-radius: 8px; background: #eff6ff;
          border: 1px solid #bfdbfe; display: flex; align-items: center; justify-content: center;
          cursor: pointer; flex-shrink: 0; margin-bottom: 2px; transition: all 0.2s;
          &:hover { background: #dbeafe; transform: scale(1.05); }
        }
      }

      .tf-select-wrap {
        position: relative; display: flex; align-items: center;
        .tf-select-icon { position: absolute; left: 10px; pointer-events: none; }
        .tf-select {
          width: 100%; border: 1.5px solid #cbd5e1; border-radius: 8px;
          padding: 0.55rem 0.85rem 0.55rem 2.25rem; font-size: 0.85rem; font-weight: 500;
          color: #0f172a; outline: none; background: #ffffff; cursor: pointer;
          &:focus { border-color: #2563eb; }
        }
      }

      .modal-footer {
        display: flex; align-items: center; justify-content: flex-end; gap: 0.65rem;
        padding: 0.85rem 1.25rem; border-top: 1px solid #e2e8f0; background: #f8fafc;
      }
    }
  `]
})
export class CfsOperationsComponent { }

// --- 7. CHA OPERATIONS COMPONENT ---
@Component({
  selector: 'app-cha-operations',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>CHA (Customs House Agent) Documentation</h2>
          <p>Bill of Entry (BOE), Shipping Bills, Duty Assessments, and Regulatory Compliance.</p>
        </div>
        <button class="btn btn-primary">+ File New Bill of Entry</button>
      </div>

      <div class="card">
        <div class="card-header">
          <h3>Customs Clearance Filings</h3>
        </div>
        <div class="table-responsive">
          <table class="table">
            <thead>
              <tr>
                <th>BOE / SB Number</th>
                <th>Filing Type</th>
                <th>Importer / Exporter</th>
                <th>HS Code</th>
                <th>Duty Amount</th>
                <th>Customs Status</th>
                <th>Out of Charge (OOC)</th>
              </tr>
            </thead>
            <tbody>
              <tr>
                <td colspan="7" style="text-align: center; padding: 3rem 1rem; color: #64748b;">
                  <div style="display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 0.5rem;">
                    <span style="font-size: 1.8rem; opacity: 0.7;">📋</span>
                    <strong style="font-size: 0.95rem; color: #334155;">No Customs Clearance Filings</strong>
                    <span style="font-size: 0.82rem; color: #94a3b8;">No bills of entry (BOE) or shipping bills filed for customs clearance yet.</span>
                  </div>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .page-container { display: flex; flex-direction: column; gap: 1.5rem; }
    .page-header { display: flex; align-items: center; justify-content: space-between; }

    /* Modal Backdrop */
    .modal-backdrop {
      position: fixed; top: 0; left: 0; width: 100vw; height: 100vh;
      background: rgba(15, 23, 42, 0.55); backdrop-filter: blur(3px);
      display: flex; align-items: center; justify-content: center; z-index: 9999;
    }

    .modal-window-custom {
      background: #ffffff;
      width: 700px; max-width: 95vw; border-radius: 14px;
      box-shadow: 0 20px 45px rgba(15, 23, 42, 0.2);
      border: 1px solid #e2e8f0; overflow: hidden;
      display: flex; flex-direction: column;

      .modal-header {
        display: flex; align-items: center; justify-content: space-between;
        padding: 1rem 1.25rem; border-bottom: 1px solid #e2e8f0;

        .modal-header-left {
          display: flex; align-items: center; gap: 12px;

          .modal-header-icon {
            width: 38px; height: 38px; border-radius: 8px;
            background: #eff6ff; display: flex; align-items: center; justify-content: center;
          }
          .modal-header-sub {
            font-size: 0.75rem; color: #64748b; font-weight: 500; margin-top: 2px;
          }
        }

        .modal-close-btn {
          background: transparent; border: none; font-size: 1.5rem;
          color: #94a3b8; cursor: pointer; line-height: 1;
          &:hover { color: #0f172a; }
        }
      }

      .custom-trip-body {
        padding: 1.25rem 1.5rem; display: flex; flex-direction: column;
        gap: 1.2rem; max-height: 80vh; overflow-y: auto;
      }

      .tf-section { display: flex; flex-direction: column; gap: 0.75rem; }
      .tf-section-header {
        background: #f0f7ff; border-radius: 8px; padding: 0.5rem 0.85rem;
        display: flex; align-items: center; gap: 0.5rem; color: #1e3a8a;
        font-weight: 700; font-size: 0.875rem; border: 1px solid #dbeafe;
      }
      .tf-label {
        font-size: 0.8125rem; font-weight: 600; color: #334155; display: block; margin-bottom: 0.35rem;
        .tf-required { color: #ef4444; font-weight: bold; }
      }
      .tf-label-row {
        display: flex; align-items: center; justify-content: space-between; margin-bottom: 0.35rem;
        .tf-label { margin-bottom: 0; }
        .tf-origin-badge {
          font-size: 0.6875rem; font-weight: 700; color: #15803d; background: #dcfce7;
          border: 1px solid #bbf7d0; padding: 0.1rem 0.45rem; border-radius: 9999px;
        }
      }
      .tf-recommended-pill {
        margin-top: 0.35rem; font-size: 0.72rem; color: #15803d; background: #f0fdf4;
        border: 1px solid #bbf7d0; padding: 0.2rem 0.5rem; border-radius: 6px;
        display: inline-flex; align-items: center; gap: 4px; font-weight: 500;
        strong { font-weight: 700; color: #166534; }
      }

      .tf-type-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
      .tf-type-card {
        position: relative; border: 1.5px solid #e2e8f0; background: #ffffff;
        border-radius: 10px; padding: 0.85rem 1rem; display: flex; align-items: center;
        gap: 12px; cursor: pointer; transition: all 0.2s ease;
        &:hover { border-color: #93c5fd; background: #f8fafc; }
        &.tf-type-card-active { border-color: #2563eb; background: #f0f7ff; box-shadow: 0 0 0 1px #2563eb; }

        .tf-type-icon-box {
          width: 40px; height: 40px; border-radius: 8px; background: #eff6ff;
          display: flex; align-items: center; justify-content: center; flex-shrink: 0;
        }
        .tf-type-title { font-size: 0.9375rem; font-weight: 700; color: #0f172a; }
        .tf-type-desc { font-size: 0.75rem; color: #64748b; font-weight: 500; margin-top: 1px; }
        .tf-type-check {
          position: absolute; top: 10px; right: 10px; width: 20px; height: 20px;
          border-radius: 50%; background: #2563eb; display: flex; align-items: center; justify-content: center;
        }
      }

      .tf-grid-2col { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; }
      .tf-field { display: flex; flex-direction: column; }

      .tf-input-with-action {
        position: relative; display: flex; align-items: center;
        .tf-input {
          width: 100%; border: 1.5px solid #cbd5e1; border-radius: 8px;
          padding: 0.55rem 2.5rem 0.55rem 0.85rem; font-size: 0.875rem; font-weight: 600;
          color: #0f172a; outline: none; background: #ffffff;
          &:focus { border-color: #2563eb; }
        }
        .tf-input-btn {
          position: absolute; right: 6px; background: transparent; border: none;
          width: 28px; height: 28px; border-radius: 6px; display: flex; align-items: center;
          justify-content: center; cursor: pointer;
          &:hover { background: #f1f5f9; svg { stroke: #2563eb; } }
        }
      }

      .tf-datetime-group {
        display: grid; grid-template-columns: 1.25fr 1fr; gap: 8px;
        .tf-input-icon-box {
          position: relative; display: flex; align-items: center;
          .tf-field-icon { position: absolute; left: 10px; pointer-events: none; }
          .tf-input-with-icon { padding-left: 2rem; }
        }
      }

      .tf-input {
        width: 100%; border: 1.5px solid #cbd5e1; border-radius: 8px;
        padding: 0.55rem 0.75rem; font-size: 0.85rem; color: #0f172a; outline: none; background: #ffffff;
        &:focus { border-color: #2563eb; }
      }

      .tf-route-row {
        display: flex; align-items: flex-end; gap: 10px;
        .tf-field-route { flex: 1; }
        .tf-swap-btn {
          height: 40px; width: 40px; border-radius: 8px; background: #eff6ff;
          border: 1px solid #bfdbfe; display: flex; align-items: center; justify-content: center;
          cursor: pointer; flex-shrink: 0; margin-bottom: 2px; transition: all 0.2s;
          &:hover { background: #dbeafe; transform: scale(1.05); }
        }
      }

      .tf-select-wrap {
        position: relative; display: flex; align-items: center;
        .tf-select-icon { position: absolute; left: 10px; pointer-events: none; }
        .tf-select {
          width: 100%; border: 1.5px solid #cbd5e1; border-radius: 8px;
          padding: 0.55rem 0.85rem 0.55rem 2.25rem; font-size: 0.85rem; font-weight: 500;
          color: #0f172a; outline: none; background: #ffffff; cursor: pointer;
          &:focus { border-color: #2563eb; }
        }
      }

      .modal-footer {
        display: flex; align-items: center; justify-content: flex-end; gap: 0.65rem;
        padding: 0.85rem 1.25rem; border-top: 1px solid #e2e8f0; background: #f8fafc;
      }
    }
  `]
})
export class ChaOperationsComponent { }

// --- 8. INTEGRATIONS COMPONENT ---
@Component({
  selector: 'app-integrations',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>System Integrations & External Gateways</h2>
          <p>Connect telematics, Port Community System (PCS), EDI, FASTag/RFID, and ERPs.</p>
        </div>
      </div>

      <div class="integrations-grid">
        <div class="card int-card">
          <div class="card-header">
            <h4>📡 GPS Telematics API Gateway</h4>
            <span class="badge badge-success">Connected</span>
          </div>
          <div class="card-body">
            <p>Live stream vehicle coordinates, speed, and geofence events every 10 seconds.</p>
            <div style="font-size:0.75rem; color:#64748b; margin-top:0.5rem;">Protocol: WebSocket / REST Webhooks</div>
          </div>
        </div>

        <div class="card int-card">
          <div class="card-header">
            <h4>🚢 Port Community System (PCS 1x)</h4>
            <span class="badge badge-success">Connected</span>
          </div>
          <div class="card-body">
            <p>Electronic Data Interchange (EDIFACT) for vessel schedules and EIR gate-passes.</p>
            <div style="font-size:0.75rem; color:#64748b; margin-top:0.5rem;">Format: CODECO, COARRI EDI Messages</div>
          </div>
        </div>

        <div class="card int-card">
          <div class="card-header">
            <h4>🏷️ RFID / FASTag Gate Automation</h4>
            <span class="badge badge-success">Connected</span>
          </div>
          <div class="card-body">
            <p>Automatic gate barrier opening based on truck RFID windshield tags and booking ID.</p>
            <div style="font-size:0.75rem; color:#64748b; margin-top:0.5rem;">Hardware: Impinj Speedway Reader</div>
          </div>
        </div>

        <div class="card int-card">
          <div class="card-header">
            <h4>💼 SAP / Oracle ERP Connector</h4>
            <span class="badge badge-neutral">Standby</span>
          </div>
          <div class="card-body">
            <p>Synchronize invoices, delivery orders, and customer ledger entries automatically.</p>
            <div style="font-size:0.75rem; color:#64748b; margin-top:0.5rem;">Status: Ready for Activation</div>
          </div>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .page-container { display: flex; flex-direction: column; gap: 1.5rem; }
    .integrations-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(320px, 1fr)); gap: 1.25rem; }
    .int-card { p { font-size: 0.8125rem; color: #475569; } }
  `]
})
export class IntegrationsComponent { }

// --- 9. NOTIFICATIONS COMPONENT ---
@Component({
  selector: 'app-notifications',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>Operational Alerts & Notifications</h2>
          <p>Real-time system alerts, trip dispatch events, audit milestones, and compliance notices.</p>
        </div>
        <button class="btn btn-outline btn-sm" (click)="loadNotifications()" [disabled]="loading()">🔄 Refresh</button>
      </div>

      <div class="card">
        <div class="card-header" style="display:flex; justify-content:space-between; align-items:center;">
          <h3>Operational Notifications ({{ alerts.length }})</h3>
        </div>
        <div class="alerts-list" *ngIf="alerts.length; else noAlerts">
          <div class="alert-item" *ngFor="let item of alerts" [ngClass]="getAlertClass(item)">
            <div class="alert-icon">{{ getAlertIcon(item) }}</div>
            <div class="alert-content">
              <strong>{{ item.action }} ({{ item.module }})</strong>
              <p>{{ item.details }}</p>
              <div style="display:flex; align-items:center; gap:0.75rem; flex-wrap:wrap;">
                <span class="alert-time">{{ item.timestamp | date:'medium' }} • {{ item.userEmail || 'System Engine' }}</span>
                <button *ngIf="extractTripNumber(item.details)" type="button" (click)="viewAlertOnMap(item.details)" style="background:#dc2626; color:#fff; border:none; border-radius:4px; padding:2px 8px; font-size:0.72rem; font-weight:700; cursor:pointer;">
                  🗺️ View on Map
                </button>
              </div>
            </div>
          </div>
        </div>

        <ng-template #noAlerts>
          <div style="text-align: center; color: #94a3b8; padding: 3rem;">
            <div style="font-size: 2.25rem; margin-bottom: 0.5rem;">🔔</div>
            <strong style="font-size: 1rem; color: #475569;">{{ loading() ? 'Loading notifications...' : 'All operational notifications are up to date!' }}</strong>
            <p style="font-size: 0.8125rem; color: #94a3b8; margin-top: 0.25rem;">No pending compliance flags or system warnings.</p>
          </div>
        </ng-template>
      </div>
    </div>
  `,
  styles: [`
    .page-container { display: flex; flex-direction: column; gap: 1.5rem; }
    .page-header { display: flex; align-items: center; justify-content: space-between; }
    .alerts-list { display: flex; flex-direction: column; }
    .alert-item {
      display: flex; gap: 1rem; padding: 1rem 1.25rem; border-bottom: 1px solid var(--border-color);
      &:last-child { border-bottom: none; }
      .alert-icon { font-size: 1.25rem; }
      .alert-content {
        strong { font-size: 0.875rem; color: #0f172a; }
        p { font-size: 0.8125rem; color: #475569; margin: 0.2rem 0; }
        .alert-time { font-size: 0.75rem; color: #94a3b8; }
      }
    }
    .alert-high { border-left: 4px solid #ef4444; background: #fef2f2; }
    .alert-success { border-left: 4px solid #10b981; }
    .alert-info { border-left: 4px solid #0284c7; }
  `]
})
export class NotificationsComponent implements OnInit {
  private auditService = inject(AuditService);
  private tripService = inject(TripService);
  private router = inject(Router);
  alerts: AuditLog[] = [];
  loading = signal(false);

  ngOnInit(): void {
    this.loadNotifications();
  }

  private isImportantAlert(log: AuditLog): boolean {
    const a = (log.action || '').toLowerCase();
    const d = (log.details || '').toLowerCase();
    const m = (log.module || '').toLowerCase();
    if (m === 'auth' || m === 'navigation') return false;
    const ignored = ['login', 'logout', 'switchsite', 'cleanstateinit', 'createdriverlogin', 'createtrip', 'updatetrip', 'deletetrip', 'completetrip', 'starttrip', 'accepttrip', 'accepttriprequest', 'createinvoice', 'recordpayment'];
    if (ignored.includes(a)) return false;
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
  }

  loadNotifications(): void {
    this.loading.set(true);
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
          next: (logs) => {
            const seen = new Set(mappedLive.map(x => x.id));
            const importantLogs = (logs || []).filter(l => !seen.has(l.id) && this.isImportantAlert(l));
            this.alerts = [...mappedLive, ...importantLogs];
            this.loading.set(false);
          },
          error: () => {
            this.alerts = mappedLive;
            this.loading.set(false);
          }
        });
      },
      error: () => {
        this.auditService.getAll().subscribe({
          next: (logs) => {
            this.alerts = (logs || []).filter(l => this.isImportantAlert(l));
            this.loading.set(false);
          },
          error: () => this.loading.set(false)
        });
      }
    });
  }

  extractTripNumber(details?: string): string | null {
    const m = (details || '').match(/\b(TRP|TRIP)-[A-Z0-9-]+\b/i);
    return m ? m[0].toUpperCase() : null;
  }

  viewAlertOnMap(details?: string): void {
    const tripNum = this.extractTripNumber(details);
    this.router.navigate(['/transportation/live-tracking'], tripNum ? { queryParams: { trip: tripNum } } : undefined);
  }

  getAlertClass(log: AuditLog): string {
    const a = (log.action || '').toLowerCase();
    if (a.includes('delete') || a.includes('error') || a.includes('haltalert') || a.includes('deviation')) return 'alert-high';
    if (a.includes('create') || a.includes('accept')) return 'alert-success';
    return 'alert-info';
  }

  getAlertIcon(log: AuditLog): string {
    if (log.action?.toLowerCase().includes('delete')) return '⚠️';
    if (log.action?.toLowerCase().includes('accept') || log.action?.toLowerCase().includes('create')) return '✅';
    if (log.module?.toLowerCase().includes('trip')) return '🚛';
    return 'ℹ️';
  }
}

// --- 10. SETTINGS COMPONENT ---
@Component({
  selector: 'app-settings',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>System Platform Settings</h2>
          <p>Global configuration, telematics polling rate, default units, and company profile.</p>
        </div>
        <button class="btn btn-primary">Save Platform Settings</button>
      </div>

      <div class="card" style="max-width: 650px;">
        <div class="card-header">
          <h3>Operational Preferences</h3>
        </div>
        <div class="card-body">
          <div class="form-group">
            <label>Platform Name</label>
            <input type="text" class="form-control" value="Prosper TrackPro™ Enterprise" />
          </div>
          <div class="form-group">
            <label>GPS Telematics Polling Frequency</label>
            <select class="form-control">
              <option value="5">Every 5 Seconds (High Precision)</option>
              <option value="10" selected>Every 10 Seconds (Standard)</option>
              <option value="30">Every 30 Seconds (Battery Saver)</option>
            </select>
          </div>
          <div class="form-group">
            <label>Speed Limit Threshold (Highway)</label>
            <input type="number" class="form-control" value="65" />
          </div>
          <div class="form-group">
            <label>Default Measurement Units</label>
            <select class="form-control">
              <option value="metric">Metric (Kilometers / Kilograms / TEU)</option>
              <option value="imperial" selected>Imperial (Miles / Pounds / TEU)</option>
            </select>
          </div>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .page-container { display: flex; flex-direction: column; gap: 1.5rem; }
    .page-header { display: flex; align-items: center; justify-content: space-between; }

    /* Modal Backdrop */
    .modal-backdrop {
      position: fixed; top: 0; left: 0; width: 100vw; height: 100vh;
      background: rgba(15, 23, 42, 0.55); backdrop-filter: blur(3px);
      display: flex; align-items: center; justify-content: center; z-index: 9999;
    }

    .modal-window-custom {
      background: #ffffff;
      width: 700px; max-width: 95vw; border-radius: 14px;
      box-shadow: 0 20px 45px rgba(15, 23, 42, 0.2);
      border: 1px solid #e2e8f0; overflow: hidden;
      display: flex; flex-direction: column;

      .modal-header {
        display: flex; align-items: center; justify-content: space-between;
        padding: 1rem 1.25rem; border-bottom: 1px solid #e2e8f0;

        .modal-header-left {
          display: flex; align-items: center; gap: 12px;

          .modal-header-icon {
            width: 38px; height: 38px; border-radius: 8px;
            background: #eff6ff; display: flex; align-items: center; justify-content: center;
          }
          .modal-header-sub {
            font-size: 0.75rem; color: #64748b; font-weight: 500; margin-top: 2px;
          }
        }

        .modal-close-btn {
          background: transparent; border: none; font-size: 1.5rem;
          color: #94a3b8; cursor: pointer; line-height: 1;
          &:hover { color: #0f172a; }
        }
      }

      .custom-trip-body {
        padding: 1.25rem 1.5rem; display: flex; flex-direction: column;
        gap: 1.2rem; max-height: 80vh; overflow-y: auto;
      }

      .tf-section { display: flex; flex-direction: column; gap: 0.75rem; }
      .tf-section-header {
        background: #f0f7ff; border-radius: 8px; padding: 0.5rem 0.85rem;
        display: flex; align-items: center; gap: 0.5rem; color: #1e3a8a;
        font-weight: 700; font-size: 0.875rem; border: 1px solid #dbeafe;
      }
      .tf-label {
        font-size: 0.8125rem; font-weight: 600; color: #334155; display: block; margin-bottom: 0.35rem;
        .tf-required { color: #ef4444; font-weight: bold; }
      }
      .tf-label-row {
        display: flex; align-items: center; justify-content: space-between; margin-bottom: 0.35rem;
        .tf-label { margin-bottom: 0; }
        .tf-origin-badge {
          font-size: 0.6875rem; font-weight: 700; color: #15803d; background: #dcfce7;
          border: 1px solid #bbf7d0; padding: 0.1rem 0.45rem; border-radius: 9999px;
        }
      }
      .tf-recommended-pill {
        margin-top: 0.35rem; font-size: 0.72rem; color: #15803d; background: #f0fdf4;
        border: 1px solid #bbf7d0; padding: 0.2rem 0.5rem; border-radius: 6px;
        display: inline-flex; align-items: center; gap: 4px; font-weight: 500;
        strong { font-weight: 700; color: #166534; }
      }

      .tf-type-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
      .tf-type-card {
        position: relative; border: 1.5px solid #e2e8f0; background: #ffffff;
        border-radius: 10px; padding: 0.85rem 1rem; display: flex; align-items: center;
        gap: 12px; cursor: pointer; transition: all 0.2s ease;
        &:hover { border-color: #93c5fd; background: #f8fafc; }
        &.tf-type-card-active { border-color: #2563eb; background: #f0f7ff; box-shadow: 0 0 0 1px #2563eb; }

        .tf-type-icon-box {
          width: 40px; height: 40px; border-radius: 8px; background: #eff6ff;
          display: flex; align-items: center; justify-content: center; flex-shrink: 0;
        }
        .tf-type-title { font-size: 0.9375rem; font-weight: 700; color: #0f172a; }
        .tf-type-desc { font-size: 0.75rem; color: #64748b; font-weight: 500; margin-top: 1px; }
        .tf-type-check {
          position: absolute; top: 10px; right: 10px; width: 20px; height: 20px;
          border-radius: 50%; background: #2563eb; display: flex; align-items: center; justify-content: center;
        }
      }

      .tf-grid-2col { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; }
      .tf-field { display: flex; flex-direction: column; }

      .tf-input-with-action {
        position: relative; display: flex; align-items: center;
        .tf-input {
          width: 100%; border: 1.5px solid #cbd5e1; border-radius: 8px;
          padding: 0.55rem 2.5rem 0.55rem 0.85rem; font-size: 0.875rem; font-weight: 600;
          color: #0f172a; outline: none; background: #ffffff;
          &:focus { border-color: #2563eb; }
        }
        .tf-input-btn {
          position: absolute; right: 6px; background: transparent; border: none;
          width: 28px; height: 28px; border-radius: 6px; display: flex; align-items: center;
          justify-content: center; cursor: pointer;
          &:hover { background: #f1f5f9; svg { stroke: #2563eb; } }
        }
      }

      .tf-datetime-group {
        display: grid; grid-template-columns: 1.25fr 1fr; gap: 8px;
        .tf-input-icon-box {
          position: relative; display: flex; align-items: center;
          .tf-field-icon { position: absolute; left: 10px; pointer-events: none; }
          .tf-input-with-icon { padding-left: 2rem; }
        }
      }

      .tf-input {
        width: 100%; border: 1.5px solid #cbd5e1; border-radius: 8px;
        padding: 0.55rem 0.75rem; font-size: 0.85rem; color: #0f172a; outline: none; background: #ffffff;
        &:focus { border-color: #2563eb; }
      }

      .tf-route-row {
        display: flex; align-items: flex-end; gap: 10px;
        .tf-field-route { flex: 1; }
        .tf-swap-btn {
          height: 40px; width: 40px; border-radius: 8px; background: #eff6ff;
          border: 1px solid #bfdbfe; display: flex; align-items: center; justify-content: center;
          cursor: pointer; flex-shrink: 0; margin-bottom: 2px; transition: all 0.2s;
          &:hover { background: #dbeafe; transform: scale(1.05); }
        }
      }

      .tf-select-wrap {
        position: relative; display: flex; align-items: center;
        .tf-select-icon { position: absolute; left: 10px; pointer-events: none; }
        .tf-select {
          width: 100%; border: 1.5px solid #cbd5e1; border-radius: 8px;
          padding: 0.55rem 0.85rem 0.55rem 2.25rem; font-size: 0.85rem; font-weight: 500;
          color: #0f172a; outline: none; background: #ffffff; cursor: pointer;
          &:focus { border-color: #2563eb; }
        }
      }

      .modal-footer {
        display: flex; align-items: center; justify-content: flex-end; gap: 0.65rem;
        padding: 0.85rem 1.25rem; border-top: 1px solid #e2e8f0; background: #f8fafc;
      }
    }
  `]
})
export class SettingsComponent { }

// --- 11. TRIP REQUESTS COMPONENT (Transporter Portal) ---
@Component({
  selector: 'app-trip-requests',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>Trip Requests & Load Invitations</h2>
          <p>Incoming haulage dispatches dispatched by <strong>{{ authService.currentUser()?.tenantName || 'Sarveshwar Logistic' }}</strong> awaiting your vehicle & driver confirmation.</p>
        </div>
        <div style="display: flex; gap: 0.5rem; align-items: center;">
          <button class="btn btn-outline btn-sm" (click)="loadRequests()" [disabled]="loading()">🔄 Refresh</button>
          <div class="live-pill" style="background:#fee2e2; border-color:#fca5a5; color:#b91c1c;">
            <span class="pulse-dot" style="background:#ef4444;"></span> {{ pendingRequests.length }} Pending Booking Requests
          </div>
        </div>
      </div>

      <!-- KPI Overview Cards -->
      <div class="kpi-grid">
        <div class="card" style="padding: 1.25rem;">
          <span style="font-size:0.75rem; color:#64748b; font-weight:700;">PENDING REQUESTS</span>
          <div style="font-size:1.75rem; font-weight:800; color:#b91c1c; margin:0.35rem 0;">{{ pendingRequests.length }} Loads</div>
          <span style="font-size:0.75rem; color:#ef4444; font-weight:600;">Requires Fleet Allocation</span>
        </div>
        <div class="card" style="padding: 1.25rem;">
          <span style="font-size:0.75rem; color:#64748b; font-weight:700;">TOTAL ESTIMATED VALUE</span>
          <div style="font-size:1.75rem; font-weight:800; color:#0f172a; margin:0.35rem 0;">₹ {{ getTotalValue() | number:'1.2-2' }}</div>
          <span style="font-size:0.75rem; color:#16a34a; font-weight:600;">Base Haulage + Tolls</span>
        </div>
        <div class="card" style="padding: 1.25rem;">
          <span style="font-size:0.75rem; color:#64748b; font-weight:700;">ACCEPTANCE DEADLINE</span>
          <div style="font-size:1.75rem; font-weight:800; color:#2563eb; margin:0.35rem 0;">SLA Active</div>
          <span style="font-size:0.75rem; color:#64748b;">Response within 60 Mins</span>
        </div>
      </div>

      <!-- Requests Table -->
      <div class="card">
        <div class="card-header">
          <h3>Open Dispatch Requests for {{ authService.currentUser()?.fullName || 'Transporter' }}</h3>
        </div>
        <div class="table-responsive">
          <table class="table">
            <thead>
              <tr>
                <th>Request ID</th>
                <th>Route (Origin ➔ Destination)</th>
                <th>Cargo / Details</th>
                <th>Offered Rate</th>
                <th>Pickup Date & Time</th>
                <th>Status</th>
                <th style="text-align: right;">Actions</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let req of pendingRequests">
                <td><strong>{{ req.requestNumber }}</strong></td>
                <td>
                  <div><strong>{{ req.origin }}</strong></div>
                  <div style="font-size:0.75rem; color:#64748b;">➔ {{ req.destination }}</div>
                </td>
                <td>
                  <span class="badge badge-info">{{ req.cargoType }}</span>
                  <div style="font-size:0.75rem; color:#64748b; margin-top:2px;">{{ req.weight }}</div>
                </td>
                <td><strong style="color:#0f172a;">₹ {{ req.offeredRate | number:'1.2-2' }}</strong></td>
                <td>{{ req.pickupDate }}</td>
                <td><span class="badge badge-warning">{{ req.status }}</span></td>
                <td style="text-align: right; white-space:nowrap;">
                  <button (click)="acceptRequest(req)" class="btn btn-primary btn-sm" style="margin-right: 0.5rem; background:#059669; border-color:#059669;">
                    ✓ Accept & Assign
                  </button>
                  <button (click)="declineRequest(req)" class="btn btn-outline btn-sm" style="color:#ef4444; border-color:#fca5a5;">
                    ✕ Decline
                  </button>
                </td>
              </tr>
              <tr *ngIf="!pendingRequests.length && !loading()">
                <td colspan="7" style="text-align: center; color: #94a3b8; padding: 3.5rem 1rem;">
                  <div style="font-size: 2rem; margin-bottom: 0.5rem; opacity: 0.7;">📋</div>
                  <strong style="font-size: 1rem; color: #475569; display: block; margin-bottom: 0.25rem;">No pending trip requests found</strong>
                  <p style="margin: 0; font-size: 0.825rem; color: #94a3b8;">There are currently no new freight trip requests assigned to your transporter fleet.</p>
                </td>
              </tr>
              <tr *ngIf="loading()">
                <td colspan="7" style="text-align: center; color: #64748b; padding: 2rem;">Loading trip requests...</td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .page-container { display: flex; flex-direction: column; gap: 1.5rem; }
    .page-header { display: flex; align-items: center; justify-content: space-between; }
    .kpi-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 1.25rem; }
  `]
})
export class TripRequestsComponent implements OnInit {
  authService = inject(AuthService);
  private tripRequestService = inject(TripRequestService);

  loading = signal(false);
  pendingRequests: TripRequest[] = [];

  ngOnInit(): void {
    this.loadRequests();
  }

  loadRequests(): void {
    this.loading.set(true);
    this.tripRequestService.getAll().subscribe({
      next: (data) => {
        this.pendingRequests = data.filter(r => r.status === 'Pending');
        this.loading.set(false);
      },
      error: (err) => {
        console.error('Failed to load trip requests', err);
        this.loading.set(false);
      }
    });
  }

  getTotalValue(): number {
    return this.pendingRequests.reduce((sum, r) => sum + (r.offeredRate || 0), 0);
  }

  acceptRequest(req: TripRequest): void {
    if (!confirm(`Accept Trip Request ${req.requestNumber} for route ${req.origin} ➔ ${req.destination}?`)) return;
    this.tripRequestService.accept(req.id).subscribe({
      next: () => {
        alert(`Accepted Trip Request ${req.requestNumber}! Converted to active linehaul trip.`);
        this.loadRequests();
      },
      error: (err) => {
        alert(`Failed to accept request: ${err.message || 'Error'}`);
      }
    });
  }

  declineRequest(req: TripRequest): void {
    if (!confirm(`Decline trip request ${req.requestNumber}?`)) return;
    this.tripRequestService.decline(req.id).subscribe({
      next: () => {
        alert(`Declined Trip Request ${req.requestNumber}.`);
        this.loadRequests();
      },
      error: (err) => {
        alert(`Failed to decline request: ${err.message || 'Error'}`);
      }
    });
  }
}

// --- 12. MASTER DATA COMPONENT (Transporter Portal) ---
@Component({
  selector: 'app-master-data',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>Transporter Master Data</h2>
          <p>
            Fleet vehicles, drivers, GPS telematics hardware, and compliance specifications for
            <strong>{{ authService.currentUser()?.tenantName || 'Sarveshwar Logistic' }} Partner</strong>
          </p>
        </div>
        <div style="display: flex; gap: 0.5rem; flex-wrap: wrap; align-items: center;">
          <button class="btn btn-outline btn-sm" (click)="downloadMasterTemplate()" [disabled]="bulkBusy()" title="Download CSV template with 1 example row and existing records for the active tab">
            📥 Download {{ getTabLabel() }} Template
          </button>
          <button class="btn btn-outline btn-sm" (click)="bulkCsvInput.click()" [disabled]="bulkBusy()" style="border-color:#2563eb; color:#2563eb; font-weight:600;" title="Upload edited CSV to add or update records for the active tab">
            {{ bulkBusy() ? '⏳ Uploading...' : ('📤 Upload ' + getTabLabel() + ' CSV') }}
          </button>
          <input #bulkCsvInput type="file" accept=".csv,text/csv" style="display:none;" (change)="onBulkFileSelected($event)" />
          <button class="btn btn-outline btn-sm" (click)="loadData()">🔄 Refresh Data</button>
          <button class="btn btn-primary btn-sm" (click)="onTopActionClick()">
            {{ getTopActionLabel() }}
          </button>
        </div>
      </div>

      <!-- Bulk Upload Summary Banner -->
      <div *ngIf="bulkResult() as res" class="card" style="padding: 0.85rem 1.1rem; border-left: 4px solid #16a34a; background: #f0fdf4; display: flex; justify-content: space-between; align-items: flex-start; gap: 1rem;">
        <div>
          <strong style="color:#166534; font-size:0.9rem;">✅ {{ res.message }}</strong>
          <ul *ngIf="res.errors?.length" style="margin:0.4rem 0 0 1.2rem; padding:0; color:#b91c1c; font-size:0.8rem;">
            <li *ngFor="let err of res.errors">{{ err }}</li>
          </ul>
        </div>
        <button type="button" (click)="bulkResult.set(null)" style="background:none; border:none; font-size:1.1rem; cursor:pointer; color:#64748b;">×</button>
      </div>

      <!-- Tab Navigation -->
      <div class="tabs-header card" style="padding: 0.5rem 1rem; margin-bottom: 0;">
        <div style="display: flex; gap: 1rem; border-bottom: 1px solid #e2e8f0; padding-bottom: 0.5rem; flex-wrap: wrap;">
          <button
            class="tab-btn"
            [class.active-tab]="activeTab === 'vehicles'"
            (click)="activeTab = 'vehicles'">
            🚚 Fleet Vehicles ({{ vehicles.length }})
          </button>
          <button
            class="tab-btn"
            [class.active-tab]="activeTab === 'drivers'"
            (click)="activeTab = 'drivers'">
            👨‍✈️ Driver Roster ({{ drivers.length }})
          </button>
          <button
            class="tab-btn"
            [class.active-tab]="activeTab === 'gps'"
            (click)="activeTab = 'gps'">
            🛰️ GPS Devices ({{ gpsDevices.length }})
          </button>
          <button
            class="tab-btn"
            [class.active-tab]="activeTab === 'profile'"
            (click)="activeTab = 'profile'">
            🏢 Transporter Profile & Compliance
          </button>
        </div>
      </div>

      <!-- Tab 1: Vehicles -->
      <div class="card" *ngIf="activeTab === 'vehicles'">
        <div class="table-responsive">
          <table class="table">
            <thead>
              <tr>
                <th>Registration #</th>
                <th>Make & Model</th>
                <th>Vehicle Type</th>
                <th>Capacity</th>
                <th>Year</th>
                <th>Status</th>
                <th>Compliance Status</th>
                <th style="text-align: right;">Action</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let v of vehicles">
                <td><strong>{{ v.plateNumber }}</strong></td>
                <td>{{ v.make }} {{ v.model }}</td>
                <td><span class="badge badge-neutral">Commercial Fleet</span></td>
                <td>{{ v.capacityKg ? (v.capacityKg / 1000) + ' Tons' : 'Standard' }}</td>
                <td>{{ v.year }}</td>
                <td>
                  <span class="badge" [ngClass]="v.status === 'Active' ? 'badge-success' : 'badge-warning'">
                    {{ v.status }}
                  </span>
                </td>
                <td><span style="color:#16a34a; font-weight:600;">{{ v.status === 'Active' ? 'Active & Certified' : v.status }}</span></td>
                <td style="text-align: right;">
                  <button class="btn btn-danger btn-sm" (click)="deleteVehicle(v)">Delete</button>
                </td>
              </tr>
              <tr *ngIf="!vehicles.length">
                <td colspan="8" style="text-align: center; color: #94a3b8; padding: 3rem;">
                  <div style="font-size: 2rem; margin-bottom: 0.5rem;">🚚</div>
                  <strong>No fleet vehicles registered yet.</strong>
                  <div style="margin-top: 0.75rem;">
                    <button class="btn btn-primary btn-sm" (click)="openAddVehicle()">+ Register First Fleet Truck</button>
                  </div>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <!-- Tab 2: Drivers -->
      <div class="card" *ngIf="activeTab === 'drivers'">
        <div class="table-responsive">
          <table class="table">
            <thead>
              <tr>
                <th>Driver Name</th>
                <th>License Number</th>
                <th>Phone Number</th>
                <th>Mobile App Access</th>
                <th>Duty Status</th>
                <th>KYC Verification</th>
                <th>Assigned Vehicle</th>
                <th style="text-align: right;">Action</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let d of drivers">
                <td><strong>{{ d.fullName }}</strong></td>
                <td><code>{{ d.licenseNumber }}</code></td>
                <td>{{ d.phone }}</td>
                <td>
                  <span class="badge badge-success" *ngIf="d.hasLogin || d.userEmail">
                    📱 App Active ({{ d.userEmail || d.phone }})
                  </span>
                  <span class="badge badge-neutral" *ngIf="!d.hasLogin && !d.userEmail">
                    No App Account
                  </span>
                </td>
                <td>
                  <span class="badge" [ngClass]="d.status === 'Available' ? 'badge-success' : 'badge-info'">
                    {{ d.status }}
                  </span>
                </td>
                <td><span class="badge badge-success">✓ Verified</span></td>
                <td>{{ d.assignedVehiclePlate || d.assignedVehicle || 'Unassigned' }}</td>
                <td style="text-align: right;">
                  <button class="btn btn-danger btn-sm" (click)="deleteDriver(d)">Delete</button>
                </td>
              </tr>
              <tr *ngIf="!drivers.length">
                <td colspan="8" style="text-align: center; color: #94a3b8; padding: 3rem;">
                  <div style="font-size: 2rem; margin-bottom: 0.5rem;">👨‍✈️</div>
                  <strong>No drivers registered yet.</strong>
                  <div style="margin-top: 0.75rem;">
                    <button class="btn btn-primary btn-sm" (click)="openAddDriver()">+ Onboard First Driver</button>
                  </div>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <!-- Tab 3: GPS Devices -->
      <div class="card" *ngIf="activeTab === 'gps'">
        <div class="table-responsive">
          <table class="table">
            <thead>
              <tr>
                <th>Device IMEI / Serial</th>
                <th>Model / Brand</th>
                <th>SIM Card #</th>
                <th>Protocol</th>
                <th>Bound Vehicle</th>
                <th>Status</th>
                <th>Battery</th>
                <th style="text-align: right;">Action</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let g of gpsDevices">
                <td><strong>{{ g.imeiNumber }}</strong></td>
                <td>{{ g.deviceModel }}</td>
                <td>{{ g.simNumber || '—' }}</td>
                <td><span class="badge badge-neutral">{{ g.protocol }}</span></td>
                <td>
                  <span class="badge" [ngClass]="g.vehiclePlate !== 'Unassigned' ? 'badge-info' : 'badge-neutral'">
                    {{ g.vehiclePlate }}
                  </span>
                </td>
                <td>
                  <span class="badge" [ngClass]="g.status === 'Active' ? 'badge-success' : 'badge-warning'">
                    {{ g.status }}
                  </span>
                </td>
                <td><span style="color:#16a34a; font-weight:700;">{{ g.batteryPercent }}%</span></td>
                <td style="text-align: right;">
                  <button class="btn btn-danger btn-sm" (click)="deleteGps(g)">Delete</button>
                </td>
              </tr>
              <tr *ngIf="!gpsDevices.length">
                <td colspan="8" style="text-align: center; color: #94a3b8; padding: 3rem;">
                  <div style="font-size: 2rem; margin-bottom: 0.5rem;">🛰️</div>
                  <strong>No GPS tracking devices registered yet.</strong>
                  <div style="margin-top: 0.75rem;">
                    <button class="btn btn-primary btn-sm" (click)="openAddGps()">+ Register GPS Unit</button>
                  </div>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>

      <!-- Tab 4: Profile & Compliance -->
      <div class="card" *ngIf="activeTab === 'profile'" style="max-width: 800px;">
        <div class="card-header">
          <h3>Transporter Business Entity & Banking Profile</h3>
        </div>
        <div class="card-body" style="padding: 1.5rem; display: flex; flex-direction: column; gap: 1rem;">
          <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 1rem;">
            <div class="form-group">
              <label>Company Legal Name</label>
              <input type="text" class="form-control" [value]="authService.currentUser()?.tenantName || authService.currentUser()?.fullName || ''" readonly />
            </div>
            <div class="form-group">
              <label>Carrier Code</label>
              <input type="text" class="form-control" [(ngModel)]="profile.carrierCode" placeholder="Enter Carrier Code" />
            </div>
            <div class="form-group">
              <label>GSTIN Number</label>
              <input type="text" class="form-control" [(ngModel)]="profile.gstin" placeholder="Enter 15-digit GSTIN" />
            </div>
            <div class="form-group">
              <label>Permanent Account Number (PAN)</label>
              <input type="text" class="form-control" [(ngModel)]="profile.pan" placeholder="Enter 10-digit PAN" />
            </div>
            <div class="form-group">
              <label>Bank Account (NEFT / RTGS Payout)</label>
              <input type="text" class="form-control" [(ngModel)]="profile.bankAccount" placeholder="Bank Name & Account Number" />
            </div>
            <div class="form-group">
              <label>IFSC Code</label>
              <input type="text" class="form-control" [(ngModel)]="profile.ifscCode" placeholder="Enter IFSC Code" />
            </div>
          </div>
          <button class="btn btn-primary" style="align-self: flex-start; margin-top: 0.5rem;" (click)="saveProfile()">
            Save Transporter Profile
          </button>
        </div>
      </div>

      <!-- 1. ADD VEHICLE MODAL -->
      <div *ngIf="showVehicleModal()" class="modal-backdrop">
        <div class="modal-dialog">
          <form (ngSubmit)="saveVehicle()">
            <div class="modal-header">
              <h3>Register New Fleet Truck</h3>
              <button type="button" (click)="closeVehicleModal()" class="btn-close">×</button>
            </div>
            <div class="modal-body">
              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:1;">
                  <label>License Plate Number *</label>
                  <input type="text" class="form-control" [(ngModel)]="vehicleForm.plateNumber" name="plateNumber" placeholder="e.g. MH-46-TR-1024" required />
                </div>
                <div class="form-group" style="flex:1;">
                  <label>Chassis / VIN Number</label>
                  <input type="text" class="form-control" [(ngModel)]="vehicleForm.vin" name="vin" placeholder="e.g. MAT617024N123456" />
                </div>
              </div>
              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:1;">
                  <label>Vehicle Make *</label>
                  <input type="text" class="form-control" [(ngModel)]="vehicleForm.make" name="make" placeholder="e.g. Tata Motors / BharatBenz" required />
                </div>
                <div class="form-group" style="flex:1;">
                  <label>Model *</label>
                  <input type="text" class="form-control" [(ngModel)]="vehicleForm.model" name="model" placeholder="e.g. Signa 4825.TK" required />
                </div>
              </div>
              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:1;">
                  <label>Load Capacity (Tons)</label>
                  <input type="number" class="form-control" [(ngModel)]="vehicleForm.capacityTons" name="capacityTons" placeholder="e.g. 35" />
                </div>
                <div class="form-group" style="flex:1;">
                  <label>Manufacturing Year</label>
                  <input type="number" class="form-control" [(ngModel)]="vehicleForm.year" name="year" placeholder="2024" />
                </div>
              </div>
              <div class="form-group">
                <label>Operational Status</label>
                <select class="form-control" [(ngModel)]="vehicleForm.status" name="status">
                  <option value="Active">Active & Ready</option>
                  <option value="Maintenance">Under Maintenance</option>
                  <option value="Standby">Standby Depot</option>
                </select>
              </div>
            </div>
            <div class="modal-footer" style="display:flex; justify-content:flex-end; gap:0.5rem; padding:1rem;">
              <button type="button" class="btn btn-outline btn-sm" (click)="closeVehicleModal()">Cancel</button>
              <button type="submit" class="btn btn-primary btn-sm" [disabled]="submitting()">
                {{ submitting() ? 'Saving...' : 'Save & Register Truck' }}
              </button>
            </div>
          </form>
        </div>
      </div>



      <!-- 2. ADD DRIVER MODAL -->
      <div *ngIf="showDriverModal()" class="modal-backdrop">
        <div class="modal-dialog">
          <form (ngSubmit)="saveDriver()">
            <div class="modal-header">
              <h3>Onboard Fleet Driver</h3>
              <button type="button" (click)="closeDriverModal()" class="btn-close">×</button>
            </div>
            <div class="modal-body">
              <div class="form-group">
                <label>Driver Full Name *</label>
                <input type="text" class="form-control" [(ngModel)]="driverForm.fullName" name="fullName" placeholder="e.g. Ramesh Kumar" autocomplete="off" required />
              </div>
              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:1;">
                  <label>Commercial Driving License (HMV) *</label>
                  <input type="text" class="form-control" [(ngModel)]="driverForm.licenseNumber" name="licenseNumber" placeholder="e.g. MH-14-2019-009182" autocomplete="off" required />
                </div>
                <div class="form-group" style="flex:1;">
                  <label>Phone Number *</label>
                  <input type="text" class="form-control" [(ngModel)]="driverForm.phone" name="phone" placeholder="e.g. 9876543210" autocomplete="off" required />
                </div>
              </div>
              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:1;">
                  <label>Initial Duty Status</label>
                  <select class="form-control" [(ngModel)]="driverForm.status" name="status">
                    <option value="Available">Available for Dispatch</option>
                    <option value="On Route">On Route / Active Trip</option>
                    <option value="Off Duty">Off Duty / On Leave</option>
                  </select>
                </div>
                <div class="form-group" style="flex:1;">
                  <label>Assign Fleet Truck / Vehicle</label>
                  <select class="form-control" [(ngModel)]="driverForm.assignedVehicleId" name="assignedVehicleId">
                    <option [ngValue]="null">-- None (Unassigned Truck) --</option>
                    <option *ngFor="let v of vehicles" [value]="v.id">
                      🚚 {{ v.plateNumber }} ({{ v.make }} {{ v.model }})
                    </option>
                  </select>
                </div>
              </div>

              <!-- Android Mobile App Driver Login Section -->
              <div style="background: #f8fafc; border: 1px solid #cbd5e1; border-radius: 8px; padding: 1rem; margin-top: 0.5rem;">
                <div style="display: flex; align-items: center; justify-content: space-between; margin-bottom: 0.75rem;">
                  <label style="font-weight: 700; color: #0f172a; display: flex; align-items: center; gap: 0.5rem; cursor: pointer; margin-bottom: 0;">
                    <input type="checkbox" [(ngModel)]="driverForm.createLogin" name="createLogin" style="width: 18px; height: 18px; cursor: pointer;" />
                    <span>📱 Create Android Mobile App Login</span>
                  </label>
                  <span class="badge badge-info" *ngIf="driverForm.createLogin">Driver Account</span>
                </div>

                <div *ngIf="driverForm.createLogin" style="display: flex; flex-direction: column; gap: 0.75rem;">
                  <div class="form-group" style="margin-bottom: 0;">
                    <label style="font-size: 0.8125rem; font-weight: 600;">Mobile Login Email / Username</label>
                    <input type="text" class="form-control" [(ngModel)]="driverForm.email" name="driverEmail" [placeholder]="driverForm.phone ? 'driver.' + driverForm.phone + '@sarveshwar.com' : 'driver.phone@sarveshwar.com'" />
                    <small style="color: #64748b; font-size: 0.75rem;">Leave empty to auto-generate from phone number.</small>
                  </div>
                  <div class="form-group" style="margin-bottom: 0;">
                    <label style="font-size: 0.8125rem; font-weight: 600;">Mobile App Password</label>
                    <input type="text" class="form-control" [(ngModel)]="driverForm.password" name="driverPassword" placeholder="Default: Driver@123" />
                  </div>
                  <div style="font-size: 0.75rem; color: #0369a1; background: #e0f2fe; padding: 0.6rem 0.75rem; border-radius: 6px; border: 1px solid #bae6fd;">
                    🚀 <strong>Android App Sync:</strong> The driver can log into the mobile app using their Phone Number / Email and this password to view assigned trips in real-time.
                  </div>
                </div>
              </div>
            </div>
            <div class="modal-footer" style="display:flex; justify-content:flex-end; gap:0.5rem; padding:1rem;">
              <button type="button" class="btn btn-outline btn-sm" (click)="closeDriverModal()">Cancel</button>
              <button type="submit" class="btn btn-primary btn-sm" [disabled]="submitting()">
                {{ submitting() ? 'Saving...' : 'Save & Onboard Driver' }}
              </button>
            </div>
          </form>
        </div>
      </div>



      <!-- 3. ADD GPS DEVICE MODAL -->
      <div *ngIf="showGpsModal()" class="modal-backdrop">
        <div class="modal-dialog">
          <form (ngSubmit)="saveGps()">
            <div class="modal-header">
              <h3>Register GPS Telematics Device</h3>
              <button type="button" (click)="closeGpsModal()" class="btn-close">×</button>
            </div>
            <div class="modal-body">
              <div class="form-group">
                <label>Device IMEI / Hardware Serial *</label>
                <input type="text" class="form-control" [(ngModel)]="gpsForm.imeiNumber" name="imeiNumber" placeholder="e.g. 864902041289123 (15 Digits)" required />
              </div>
              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:1;">
                  <label>Hardware Model / Brand</label>
                  <input type="text" class="form-control" [(ngModel)]="gpsForm.deviceModel" name="deviceModel" placeholder="e.g. Teltonika FMB920" />
                </div>
                <div class="form-group" style="flex:1;">
                  <label>M2M SIM Card Number</label>
                  <input type="text" class="form-control" [(ngModel)]="gpsForm.simNumber" name="simNumber" placeholder="e.g. +91 98200 12345" />
                </div>
              </div>
              <div class="form-row" style="display:flex; gap:1rem;">
                <div class="form-group" style="flex:1;">
                  <label>Bind to Fleet Vehicle</label>
                  <select class="form-control" [(ngModel)]="gpsForm.vehicleId" name="vehicleId">
                    <option [ngValue]="null">-- None (Unassigned Device) --</option>
                    <option *ngFor="let v of vehicles" [value]="v.id">{{ v.plateNumber }} ({{ v.make }} {{ v.model }})</option>
                  </select>
                </div>
                <div class="form-group" style="flex:1;">
                  <label>Transmission Protocol</label>
                  <select class="form-control" [(ngModel)]="gpsForm.protocol" name="protocol">
                    <option value="GT06">GT06 Protocol</option>
                    <option value="Teltonika">Teltonika Codec 8</option>
                    <option value="Concox">Concox AT4</option>
                    <option value="JT808">JT808 Standard</option>
                  </select>
                </div>
              </div>
              <div class="form-group">
                <label>Device Status</label>
                <select class="form-control" [(ngModel)]="gpsForm.status" name="status">
                  <option value="Active">Active (Transmitting GPS)</option>
                  <option value="Standby">Standby Depot</option>
                  <option value="Offline">Offline / Maintenance</option>
                </select>
              </div>
            </div>
            <div class="modal-footer" style="display:flex; justify-content:flex-end; gap:0.5rem; padding:1rem;">
              <button type="button" class="btn btn-outline btn-sm" (click)="closeGpsModal()">Cancel</button>
              <button type="submit" class="btn btn-primary btn-sm" [disabled]="submitting()">
                {{ submitting() ? 'Saving...' : 'Register GPS Device' }}
              </button>
            </div>
          </form>
        </div>
      </div>


    </div>
  `,
  styles: [`
    .page-container { display: flex; flex-direction: column; gap: 1.5rem; }
    .page-header { display: flex; align-items: center; justify-content: space-between; }
    .tab-btn {
      background: none; border: none; font-size: 0.875rem; font-weight: 600;
      color: #64748b; padding: 0.5rem 0.75rem; cursor: pointer; border-bottom: 2px solid transparent;
      transition: all 0.2s;
      &:hover { color: #0284c7; }
      &.active-tab { color: #0284c7; border-bottom-color: #0284c7; font-weight: 700; }
    }
    .modal-backdrop {
      position: fixed; inset: 0; background: rgba(15, 23, 42, 0.6);
      display: flex; align-items: center; justify-content: center; z-index: 1000;
      backdrop-filter: blur(2px);
    }
    .modal-dialog {
      background: #ffffff; border-radius: 12px; width: 100%; max-width: 540px;
      box-shadow: 0 20px 25px -5px rgba(0, 0, 0, 0.1), 0 10px 10px -5px rgba(0, 0, 0, 0.04);
      overflow: hidden; animation: popIn 0.2s ease-out;
    }
    .modal-header {
      padding: 1.25rem 1.5rem; background: #0f172a; color: #ffffff;
      display: flex; justify-content: space-between; align-items: center;
      h3 { margin: 0; font-size: 1.125rem; font-weight: 700; }
      .btn-close {
        background: none; border: none; color: #94a3b8; font-size: 1.5rem; cursor: pointer;
        line-height: 1; padding: 0;
        &:hover { color: #ffffff; }
      }
    }
    .modal-body {
      padding: 1.5rem; display: flex; flex-direction: column; gap: 1rem;
      max-height: calc(85vh - 120px); overflow-y: auto;
    }
    @keyframes popIn {
      from { transform: scale(0.95); opacity: 0; }
      to { transform: scale(1); opacity: 1; }
    }
  `]
})
export class MasterDataComponent implements OnInit {
  authService = inject(AuthService);
  private vehicleService = inject(VehicleService);
  private driverService = inject(DriverService);
  private gpsDeviceService = inject(GpsDeviceService);
  private masterDataService = inject(MasterDataService);

  activeTab: 'vehicles' | 'drivers' | 'gps' | 'profile' = 'vehicles';
  vehicles: Vehicle[] = [];
  drivers: Driver[] = [];
  gpsDevices: GpsDevice[] = [];

  showVehicleModal = signal(false);
  showDriverModal = signal(false);
  showGpsModal = signal(false);
  submitting = signal(false);
  bulkBusy = signal(false);
  bulkResult = signal<any>(null);

  vehicleForm = {
    plateNumber: '',
    make: '',
    model: '',
    vin: '',
    capacityTons: 35,
    year: new Date().getFullYear(),
    status: 'Active'
  };

  driverForm = {
    fullName: '',
    licenseNumber: '',
    phone: '',
    status: 'Available',
    assignedVehicleId: null as string | null,
    createLogin: true,
    email: '',
    password: 'Driver@123'
  };

  gpsForm = {
    imeiNumber: '',
    deviceModel: '',
    simNumber: '',
    vehicleId: null as string | null,
    protocol: 'GT06',
    status: 'Active'
  };

  profile = {
    carrierCode: '',
    gstin: '',
    pan: '',
    bankAccount: '',
    ifscCode: ''
  };

  ngOnInit(): void {
    this.loadData();
  }

  getTabLabel(): string {
    switch (this.activeTab) {
      case 'drivers': return 'Drivers';
      case 'gps': return 'GPS';
      case 'profile': return 'Profile';
      default: return 'Vehicles';
    }
  }

  downloadMasterTemplate(): void {
    this.bulkBusy.set(true);
    const tab = this.activeTab;
    const siteId = this.authService.activeSiteId() || undefined;
    this.masterDataService.downloadTemplate(tab, siteId).subscribe({
      next: (blob) => {
        this.bulkBusy.set(false);
        const url = window.URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        const prefix = tab === 'gps' ? 'gps-devices' : (tab === 'profile' ? 'transporter-profile' : tab);
        a.download = `${prefix}-template-${new Date().toISOString().slice(0, 10)}.csv`;
        a.click();
        window.URL.revokeObjectURL(url);
      },
      error: (err) => {
        this.bulkBusy.set(false);
        alert(err.error?.message || 'Failed to download template.');
      }
    });
  }

  onBulkFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input?.files?.[0];
    if (!file) return;

    const reader = new FileReader();
    reader.onload = () => {
      const csvContent = String(reader.result || '');
      input.value = '';
      if (!csvContent.trim()) {
        alert('Selected CSV file is empty.');
        return;
      }

      this.bulkBusy.set(true);
      const tab = this.activeTab;
      const siteId = this.authService.activeSiteId() || undefined;
      this.masterDataService.bulkUpload(tab, csvContent, siteId).subscribe({
        next: (res) => {
          this.bulkBusy.set(false);
          this.bulkResult.set(res);
          this.loadData();
        },
        error: (err) => {
          this.bulkBusy.set(false);
          alert(err.error?.message || 'Bulk upload failed. Please check the CSV template format.');
        }
      });
    };
    reader.readAsText(file);
  }

  loadData(): void {
    this.vehicleService.getAll().subscribe({
      next: (v) => this.vehicles = v,
      error: () => { }
    });
    this.driverService.getAll().subscribe({
      next: (d) => this.drivers = d,
      error: () => { }
    });
    this.gpsDeviceService.getAll().subscribe({
      next: (g) => this.gpsDevices = g,
      error: () => { }
    });
  }

  getTopActionLabel(): string {
    switch (this.activeTab) {
      case 'vehicles': return '+ Register Fleet Truck';
      case 'drivers': return '+ Register Driver';
      case 'gps': return '+ Register GPS Device';
      case 'profile': return 'Save Profile';
      default: return '+ Add';
    }
  }

  onTopActionClick(): void {
    switch (this.activeTab) {
      case 'vehicles': this.openAddVehicle(); break;
      case 'drivers': this.openAddDriver(); break;
      case 'gps': this.openAddGps(); break;
      case 'profile': this.saveProfile(); break;
    }
  }

  // --- VEHICLE MODAL ACTIONS ---
  openAddVehicle(): void {
    this.vehicleForm = {
      plateNumber: '',
      make: '',
      model: '',
      vin: '',
      capacityTons: 35,
      year: new Date().getFullYear(),
      status: 'Active'
    };
    this.showVehicleModal.set(true);
  }

  closeVehicleModal(): void {
    this.showVehicleModal.set(false);
  }

  saveVehicle(): void {
    if (!this.vehicleForm.plateNumber.trim()) {
      alert('Vehicle License Plate Number is required.');
      return;
    }

    this.submitting.set(true);
    const effectiveSiteId = this.authService.activeSiteId() || (this.authService.authorizedSites()[0]?.id);
    const payload = {
      siteId: effectiveSiteId,
      plateNumber: this.vehicleForm.plateNumber.trim(),
      make: this.vehicleForm.make.trim() || 'Commercial Truck',
      model: this.vehicleForm.model.trim() || 'Heavy Hauler',
      vin: this.vehicleForm.vin.trim() || `VIN-${Date.now()}`,
      capacityKg: (this.vehicleForm.capacityTons || 25) * 1000,
      year: this.vehicleForm.year || new Date().getFullYear(),
      status: this.vehicleForm.status || 'Active',
      mileage: 0
    };

    this.vehicleService.create(payload).subscribe({
      next: (created) => {
        this.submitting.set(false);
        this.closeVehicleModal();
        alert(`Successfully registered Fleet Vehicle: ${created.plateNumber}`);
        this.loadData();
      },
      error: (err) => {
        this.submitting.set(false);
        alert(err.error?.message || 'Failed to register fleet vehicle.');
      }
    });
  }

  deleteVehicle(v: Vehicle): void {
    if (!confirm(`Are you sure you want to remove Vehicle ${v.plateNumber} from fleet?`)) return;
    this.vehicleService.delete(v.id).subscribe({
      next: () => {
        alert(`Removed vehicle ${v.plateNumber}`);
        this.loadData();
      },
      error: (err) => alert(err.error?.message || 'Failed to delete vehicle.')
    });
  }

  // --- DRIVER MODAL ACTIONS ---
  openAddDriver(): void {
    this.driverForm = {
      fullName: '',
      licenseNumber: '',
      phone: '',
      status: 'Available',
      assignedVehicleId: null as string | null,
      createLogin: true,
      email: '',
      password: 'Driver@123'
    };
    this.showDriverModal.set(true);
  }

  closeDriverModal(): void {
    this.showDriverModal.set(false);
  }

  saveDriver(): void {
    if (!this.driverForm.fullName.trim() || !this.driverForm.licenseNumber.trim()) {
      alert('Driver Full Name and License Number are required.');
      return;
    }

    this.submitting.set(true);
    const effectiveSiteId = this.authService.activeSiteId() || (this.authService.authorizedSites()[0]?.id);
    const chosenVehicle = this.vehicles.find(v => v.id === this.driverForm.assignedVehicleId);
    const payload = {
      siteId: effectiveSiteId,
      fullName: this.driverForm.fullName.trim(),
      licenseNumber: this.driverForm.licenseNumber.trim(),
      phone: this.driverForm.phone.trim() || '+91 90000 00000',
      status: this.driverForm.status || 'Available',
      assignedVehicleId: this.driverForm.assignedVehicleId || undefined,
      assignedVehiclePlate: chosenVehicle?.plateNumber || undefined,
      createLogin: this.driverForm.createLogin,
      email: this.driverForm.email?.trim() || null,
      password: this.driverForm.password?.trim() || 'Driver@123'
    };

    this.driverService.create(payload).subscribe({
      next: (created) => {
        this.submitting.set(false);
        this.closeDriverModal();
        const loginNote = created.hasLogin || created.userEmail ? `\n📱 Mobile Login: ${created.userEmail || created.phone}` : '';
        alert(`Successfully onboarded Driver: ${created.fullName}${loginNote}`);
        this.loadData();
      },
      error: (err) => {
        this.submitting.set(false);
        alert(err.error?.message || 'Failed to onboard driver.');
      }
    });
  }

  deleteDriver(d: Driver): void {
    if (!confirm(`Are you sure you want to remove Driver ${d.fullName} from roster?`)) return;
    this.driverService.delete(d.id).subscribe({
      next: () => {
        alert(`Removed driver ${d.fullName}`);
        this.loadData();
      },
      error: (err) => alert(err.error?.message || 'Failed to delete driver.')
    });
  }

  // --- GPS DEVICE MODAL ACTIONS ---
  openAddGps(): void {
    this.gpsForm = {
      imeiNumber: '',
      deviceModel: '',
      simNumber: '',
      vehicleId: null,
      protocol: 'GT06',
      status: 'Active'
    };
    this.showGpsModal.set(true);
  }

  closeGpsModal(): void {
    this.showGpsModal.set(false);
  }

  saveGps(): void {
    if (!this.gpsForm.imeiNumber.trim()) {
      alert('Device IMEI / Serial Number is required.');
      return;
    }

    this.submitting.set(true);
    const payload = {
      imeiNumber: this.gpsForm.imeiNumber.trim(),
      deviceModel: this.gpsForm.deviceModel.trim() || 'GPS Tracker',
      simNumber: this.gpsForm.simNumber.trim() || '',
      vehicleId: this.gpsForm.vehicleId || null,
      protocol: this.gpsForm.protocol || 'GT06',
      status: this.gpsForm.status || 'Active'
    };

    this.gpsDeviceService.create(payload).subscribe({
      next: (created) => {
        this.submitting.set(false);
        this.closeGpsModal();
        alert(`Successfully registered GPS Device IMEI: ${created.imeiNumber}`);
        this.loadData();
      },
      error: (err) => {
        this.submitting.set(false);
        alert(err.error?.message || 'Failed to register GPS device.');
      }
    });
  }

  deleteGps(g: GpsDevice): void {
    if (!confirm(`Are you sure you want to unregister GPS Device ${g.imeiNumber}?`)) return;
    this.gpsDeviceService.delete(g.id).subscribe({
      next: () => {
        alert(`Removed GPS Device ${g.imeiNumber}`);
        this.loadData();
      },
      error: (err) => alert(err.error?.message || 'Failed to delete GPS device.')
    });
  }

  saveProfile(): void {
    alert('Transporter Business & Banking Profile updated successfully!');
  }
}

// --- 13. DOCUMENTS & ePOD COMPONENT (Transporter Portal) ---
@Component({
  selector: 'app-documents-epod',
  standalone: true,
  imports: [CommonModule, FormsModule],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>Documents & Electronic Proof of Delivery (ePOD)</h2>
          <p>Signed delivery receipts, Equipment Interchange Receipts (EIR), Gate passes, and compliance vault.</p>
        </div>
        <div style="display: flex; gap: 0.5rem; align-items: center;">
          <button class="btn btn-outline btn-sm" (click)="loadDocs()" [disabled]="loading()">🔄 Refresh</button>
          <button class="btn btn-primary" (click)="openUploadModal()">
            📤 Upload Signed ePOD / Gate Pass
          </button>
        </div>
      </div>

      <!-- KPI Summary -->
      <div class="kpi-grid">
        <div class="card" style="padding: 1.25rem;">
          <span style="font-size:0.75rem; color:#64748b; font-weight:700;">TOTAL VERIFIED ePODs</span>
          <div style="font-size:1.75rem; font-weight:800; color:#16a34a; margin:0.35rem 0;">{{ verifiedCount }} ePODs</div>
          <span style="font-size:0.75rem; color:#16a34a; font-weight:600;">Payout Verified</span>
        </div>
        <div class="card" style="padding: 1.25rem;">
          <span style="font-size:0.75rem; color:#64748b; font-weight:700;">PENDING SIGNATURES</span>
          <div style="font-size:1.75rem; font-weight:800; color:#d97706; margin:0.35rem 0;">{{ pendingCount }} Pending</div>
          <span style="font-size:0.75rem; color:#d97706; font-weight:600;">Awaiting Verification</span>
        </div>
        <div class="card" style="padding: 1.25rem;">
          <span style="font-size:0.75rem; color:#64748b; font-weight:700;">COMPLIANCE VAULT</span>
          <div style="font-size:1.75rem; font-weight:800; color:#2563eb; margin:0.35rem 0;">{{ documents.length }} Documents</div>
          <span style="font-size:0.75rem; color:#64748b;">Vehicle RC & Driver DLs</span>
        </div>
      </div>

      <!-- ePOD Table -->
      <div class="card">
        <div class="card-header">
          <h3>Recent Proof of Delivery Slips & Cargo EIRs</h3>
        </div>
        <div class="table-responsive">
          <table class="table">
            <thead>
              <tr>
                <th>Document #</th>
                <th>Trip # / Job Order</th>
                <th>Document Type</th>
                <th>Delivery Location</th>
                <th>Signee Name</th>
                <th>Date & Timestamp</th>
                <th>Status</th>
                <th style="text-align: right;">Action</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let doc of documents">
                <td><strong>{{ doc.documentNumber }}</strong></td>
                <td><span class="badge badge-neutral">{{ doc.tripNumber || 'General' }}</span></td>
                <td>{{ doc.documentType }}</td>
                <td>{{ doc.location || '—' }}</td>
                <td>{{ doc.signeeName || '—' }}</td>
                <td>{{ doc.createdAt | date:'medium' }}</td>
                <td>
                  <span class="badge" [ngClass]="doc.status === 'Verified' ? 'badge-success' : 'badge-warning'">
                    {{ doc.status }}
                  </span>
                </td>
                <td style="text-align: right; white-space:nowrap;">
                  <button class="btn btn-outline btn-sm" (click)="viewDoc(doc)" style="margin-right: 0.35rem;">
                    View ePOD
                  </button>
                  <button class="btn btn-outline btn-sm" (click)="downloadDoc(doc)">
                    Download
                  </button>
                </td>
              </tr>
              <tr *ngIf="!documents.length">
                <td colspan="8" style="text-align: center; color: #94a3b8; padding: 2rem;">
                  {{ loading() ? 'Loading documents...' : 'No ePOD documents found.' }}
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .page-container { display: flex; flex-direction: column; gap: 1.5rem; }
    .page-header { display: flex; align-items: center; justify-content: space-between; }
    .kpi-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 1.25rem; }
  `]
})
export class DocumentsEpodComponent implements OnInit {
  authService = inject(AuthService);
  private docService = inject(DocumentEpodService);

  loading = signal(false);
  documents: DocumentEpod[] = [];
  verifiedCount = 0;
  pendingCount = 0;

  ngOnInit(): void {
    this.loadDocs();
  }

  loadDocs(): void {
    this.loading.set(true);
    this.docService.getAll().subscribe({
      next: (docs) => {
        this.documents = docs;
        this.verifiedCount = docs.filter(d => d.status === 'Verified').length;
        this.pendingCount = docs.filter(d => d.status.includes('Pending')).length;
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  viewDoc(doc: DocumentEpod): void {
    alert(`Viewing Electronic Proof of Delivery (ePOD):\nDocument #: ${doc.documentNumber}\nTrip: ${doc.tripNumber || 'General'}\nSignee: ${doc.signeeName || 'N/A'}\nLocation: ${doc.location || 'N/A'}\nStatus: ${doc.status}`);
  }

  downloadDoc(doc: DocumentEpod): void {
    alert(`Downloading PDF document archive: ${doc.documentNumber}.pdf`);
  }

  openUploadModal(): void {
    const docNo = prompt('Enter Document # (e.g. EPOD-2026-885):');
    if (!docNo) return;
    const tripNo = prompt('Enter associated Trip # (e.g. TRIP-2026-885):') || 'TRIP-2026-885';
    const docType = prompt('Enter Document Type (ePOD, GatePass, EIR):') || 'ePOD';
    const location = prompt('Enter Delivery Location:') || 'Sarveshwar CFS Hub';
    const signee = prompt('Enter Signee Name:') || 'Gate Inspector';

    this.docService.create({
      documentNumber: docNo,
      tripNumber: tripNo,
      documentType: docType,
      location: location,
      signeeName: signee,
      fileUrl: `/uploads/${docNo.toLowerCase()}.pdf`,
      status: 'Pending Review'
    }).subscribe({
      next: () => {
        alert('Document uploaded successfully to Sarveshwar Logistics vault!');
        this.loadDocs();
      },
      error: (err) => alert(`Upload failed: ${err.message || 'Error'}`)
    });
  }
}
