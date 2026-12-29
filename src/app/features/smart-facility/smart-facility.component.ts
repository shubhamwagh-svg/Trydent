import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';

type FacilityTab = 'visitors' | 'security' | 'cameras';

@Component({
  selector: 'app-smart-facility',
  standalone: true,
  imports: [CommonModule, FormsModule],
  styles: `
    .fac-wrap { display: flex; flex-direction: column; gap: 13px; }
    .fac-tabs {
      display: flex; flex-wrap: wrap; gap: 5px; padding: 8px 10px;
      background: #fff; border: 1px solid #e2e8f0; border-radius: 12px;
      box-shadow: 0 1px 2px rgba(15, 23, 42, .04);
    }
    .fac-tab {
      padding: 6px 12px; border-radius: 8px; border: none; background: transparent;
      font-size: 11.5px; font-weight: 600; color: #475569; cursor: pointer; white-space: nowrap;
    }
    .fac-tab:hover { background: #f1f5f9; color: #071d36; }
    .fac-tab.active { background: #071d36; color: #ffcf00; }
    .modal-backdrop {
      position: fixed; inset: 0; background: rgba(7, 29, 54, 0.45);
      display: flex; align-items: center; justify-content: center; z-index: 1000; padding: 16px;
    }
    .modal-card {
      background: #fff; border-radius: 14px; padding: 18px; width: 100%; max-width: 480px;
      box-shadow: 0 20px 50px rgba(15, 23, 42, .25); display: flex; flex-direction: column; gap: 12px;
    }
    .form-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
    .form-lbl { display: block; font-size: 11px; font-weight: 600; color: #475569; margin-bottom: 3px; }
    .form-inp {
      width: 100%; padding: 7px 10px; border: 1px solid #cbd5e1; border-radius: 7px;
      font-size: 12.5px; color: #0f172a; background: #fff;
    }
  `,
  template: `
    <div class="fac-wrap">
      <div class="tm-head">
        <div>
          <h2 class="tm-title">Smart Facility — Visitor, Safety &amp; Security</h2>
          <p class="tm-sub">Visitor QR passes &amp; host alerts, watchlist security monitoring &amp; multi-camera visibility</p>
        </div>
        <div class="tm-actions">
          <button class="tm-btn tm-btn-outline" (click)="loadAll()">Refresh</button>
          <button class="tm-btn tm-btn-amber" (click)="showVisitorModal = true">+ Pre-Register Visitor</button>
        </div>
      </div>

      <div class="tm-kpis">
        <div class="tm-kpi blue"><div class="tm-kpi-val">{{ overview?.checkedInVisitors ?? 0 }}</div><div class="tm-kpi-lbl">Visitors Checked In</div></div>
        <div class="tm-kpi yellow"><div class="tm-kpi-val">{{ overview?.preRegisteredVisitors ?? 0 }}</div><div class="tm-kpi-lbl">Pre-Registered Passes</div></div>
        <div class="tm-kpi red"><div class="tm-kpi-val">{{ overview?.openSecurityAlerts ?? 0 }}</div><div class="tm-kpi-lbl">Open Security Alerts</div></div>
        <div class="tm-kpi cyan"><div class="tm-kpi-val">{{ overview?.camerasOnline ?? 0 }} / {{ overview?.totalCameras ?? 0 }}</div><div class="tm-kpi-lbl">AI Cameras Online</div></div>
      </div>

      <nav class="fac-tabs">
        <button type="button" class="fac-tab" [class.active]="tab() === 'visitors'" (click)="tab.set('visitors')">1. Visitor Management &amp; QR ({{ visitors.length }})</button>
        <button type="button" class="fac-tab" [class.active]="tab() === 'security'" (click)="tab.set('security')">2. Security &amp; Watchlist Alerts ({{ alerts.length }})</button>
        <button type="button" class="fac-tab" [class.active]="tab() === 'cameras'" (click)="tab.set('cameras')">3. Multi-Camera Visibility ({{ cameras.length }})</button>
      </nav>

      @if (banner) { <div class="tm-banner">{{ banner }}</div> }

      @if (tab() === 'visitors') {
        <div class="tm-card" style="overflow-x:auto;">
          <table class="tm-table">
            <thead><tr><th>Pass / QR</th><th>Visitor &amp; Company</th><th>Purpose &amp; Host</th><th>Access Zone</th><th>Check-In</th><th>Status</th><th>Action</th></tr></thead>
            <tbody>
              @for (v of visitors; track v.id) {
                <tr>
                  <td><span class="tm-code">{{ v.passNo }}</span><br /><small>{{ v.qrBadgeCode }}</small></td>
                  <td><strong>{{ v.name }}</strong><br /><small>{{ v.company }}</small></td>
                  <td>{{ v.purpose }}<br /><small>Host: {{ v.hostName }} {{ v.hostNotified ? '(Notified)' : '' }}</small></td>
                  <td>{{ v.zoneAccess }}</td>
                  <td>{{ v.checkInTime }}</td>
                  <td><span class="tm-badge" [ngClass]="v.status === 'Checked In' ? 'success' : 'warn'">{{ v.status }}</span></td>
                  <td>
                    @if (v.status === 'Pre-Registered') {
                      <button class="tm-btn tm-btn-amber" (click)="checkInVisitor(v)">Issue QR &amp; Check In</button>
                    } @else {
                      <small style="color:#0f766e; font-weight:700;">Active Pass</small>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      @if (tab() === 'security') {
        <div class="tm-card" style="overflow-x:auto;">
          <table class="tm-table">
            <thead><tr><th>Code</th><th>Severity</th><th>Type &amp; Camera</th><th>Description</th><th>Time</th><th>Status</th><th>Action</th></tr></thead>
            <tbody>
              @for (a of alerts; track a.id) {
                <tr>
                  <td><span class="tm-code">{{ a.alertCode }}</span></td>
                  <td><span class="tm-badge" [ngClass]="a.severity === 'CRITICAL' ? 'danger' : (a.severity === 'WARNING' ? 'warn' : 'info')">{{ a.severity }}</span></td>
                  <td><strong>{{ a.alertType }}</strong><br /><small>{{ a.cameraZone }}</small></td>
                  <td>{{ a.description }}</td>
                  <td>{{ a.detectedAt }}</td>
                  <td><span class="tm-badge" [ngClass]="a.resolved ? 'success' : 'danger'">{{ a.resolved ? 'Resolved' : 'Open' }}</span></td>
                  <td>
                    @if (!a.resolved) {
                      <button class="tm-btn tm-btn-outline" (click)="resolveAlert(a)">Resolve</button>
                    } @else {
                      <small style="color:#64748b;">Closed</small>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      @if (tab() === 'cameras') {
        <div class="tm-grid-4">
          @for (c of cameras; track c.id) {
            <div class="tm-card" style="border-top:3px solid #0f766e;">
              <div style="display:flex; justify-content:space-between;">
                <span class="tm-code">{{ c.cameraId }}</span>
                <span class="tm-badge success">{{ c.status }}</span>
              </div>
              <div style="font-weight:700; margin-top:8px;">{{ c.zoneName }}</div>
              <div style="font-size:11.5px; color:#64748b; margin-top:2px;">{{ c.category }} • {{ c.aiMode }}</div>
            </div>
          }
        </div>
      }

      @if (showVisitorModal) {
        <div class="modal-backdrop" (click)="showVisitorModal = false">
          <div class="modal-card" (click)="$event.stopPropagation()">
            <h3 style="margin:0; font-size:16px;">Pre-Register Visitor</h3>
            <div class="form-grid">
              <div><label class="form-lbl">Visitor Name</label><input class="form-inp" [(ngModel)]="newVisitor.name" /></div>
              <div><label class="form-lbl">Company</label><input class="form-inp" [(ngModel)]="newVisitor.company" /></div>
              <div><label class="form-lbl">Purpose</label><input class="form-inp" [(ngModel)]="newVisitor.purpose" /></div>
              <div><label class="form-lbl">Host Name</label><input class="form-inp" [(ngModel)]="newVisitor.hostName" /></div>
            </div>
            <div><label class="form-lbl">Zone Access</label><input class="form-inp" [(ngModel)]="newVisitor.zoneAccess" /></div>
            <div style="display:flex; justify-content:flex-end; gap:8px;">
              <button class="tm-btn tm-btn-outline" (click)="showVisitorModal = false">Cancel</button>
              <button class="tm-btn tm-btn-amber" (click)="registerVisitor()">Register Visitor</button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
})
export class SmartFacilityComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly api = 'http://localhost:5000/api/trident/facility';

  tab = signal<FacilityTab>('visitors');
  banner = '';
  overview: any = null;
  visitors: any[] = [];
  alerts: any[] = [];
  cameras: any[] = [];

  showVisitorModal = false;
  newVisitor = { name: '', company: '', purpose: 'Facility Visit', hostName: 'Operations Desk', zoneAccess: 'Office & Lobby' };

  ngOnInit(): void { this.loadAll(); }

  loadAll(): void {
    this.http.get(`${this.api}/overview`).subscribe({ next: (d) => (this.overview = d), error: () => {} });
    this.http.get<any[]>(`${this.api}/visitors`).subscribe({ next: (d) => (this.visitors = d), error: () => {} });
    this.http.get<any[]>(`${this.api}/alerts`).subscribe({ next: (d) => (this.alerts = d), error: () => {} });
    this.http.get<any[]>(`${this.api}/cameras`).subscribe({ next: (d) => (this.cameras = d), error: () => {} });
  }

  registerVisitor(): void {
    if (!this.newVisitor.name) return;
    this.http.post<any>(`${this.api}/visitors`, this.newVisitor).subscribe({
      next: () => { this.showVisitorModal = false; this.banner = 'Visitor pre-registered with QR pass.'; this.newVisitor.name = ''; this.loadAll(); },
    });
  }

  checkInVisitor(v: any): void {
    this.http.post<any>(`${this.api}/visitors/${v.id}/checkin`, {}).subscribe({
      next: () => { this.banner = `QR Badge issued & host notified for ${v.name}.`; this.loadAll(); },
    });
  }

  resolveAlert(a: any): void {
    this.http.post<any>(`${this.api}/alerts/${a.id}/resolve`, {}).subscribe({
      next: () => { this.banner = `Security alert ${a.alertCode} resolved.`; this.loadAll(); },
    });
  }
}
