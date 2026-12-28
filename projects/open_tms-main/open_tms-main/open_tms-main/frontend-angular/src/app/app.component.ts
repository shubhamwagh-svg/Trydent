import { Component } from '@angular/core';
import { Router } from '@angular/router';

@Component({
  selector: 'app-root',
  template: `
    <!-- Login Route Container (No Sidebar) -->
    <ng-container *ngIf="isLoginPage()">
      <router-outlet></router-outlet>
    </ng-container>

    <!-- Full Application Layout (Sidebar & Main Stage) -->
    <div *ngIf="!isLoginPage()" class="app-shell">
      <!-- Minimalist Streamlined Sidebar Navigation -->
      <aside class="sidebar">
        <div class="brand">
          <span class="material-icons" style="color: var(--primary);">local_shipping</span>
          Enterprise TMS & ERP
        </div>

        <nav class="nav-stream">
          <!-- 1. Central Executive Hub -->
          <div class="section-title">Core Intelligence</div>
          <a routerLink="/dashboard" routerLinkActive="active" class="nav-item">
            <span class="material-icons">space_dashboard</span>
            Executive Dashboard
          </a>
          <a routerLink="/indian-workflow" routerLinkActive="active" class="nav-item">
            <span class="material-icons">account_tree</span>
            Live TMS Simulator
            <span class="badge">LIVE</span>
          </a>

          <!-- 2. Indian Bilty & Transport Operations -->
          <div class="section-title">Transport Operations (TMS)</div>
          <a routerLink="/bilty-management" routerLinkActive="active" class="nav-item">
            <span class="material-icons">receipt_long</span>
            Indian Bilty (LR) Hub
            <span class="badge" style="background: #DCFCE7; color: #15803D;">GST RCM</span>
          </a>
          <a routerLink="/orders" routerLinkActive="active" class="nav-item">
            <span class="material-icons">inventory</span>
            Orders & Commodities
          </a>
          <a routerLink="/shipments" routerLinkActive="active" class="nav-item">
            <span class="material-icons">local_shipping</span>
            Shipments & FASTag
          </a>
          <a routerLink="/challans" routerLinkActive="active" class="nav-item">
            <span class="material-icons">description</span>
            Delivery Challans (Rule 55)
          </a>
          <a routerLink="/carrier-bidding" routerLinkActive="active" class="nav-item">
            <span class="material-icons">gavel</span>
            Transporter Bidding
          </a>

          <!-- 3. Telematics, Fleet & Drivers -->
          <div class="section-title">Fleet & Telematics</div>
          <a routerLink="/live-tracking" routerLinkActive="active" class="nav-item">
            <span class="material-icons">satellite_alt</span>
            Live GPS & Geofencing
            <span class="badge" style="background: #FEE2E2; color: #DC2626;">GPS</span>
          </a>
          <a routerLink="/fleet-assets" routerLinkActive="active" class="nav-item">
            <span class="material-icons">precision_manufacturing</span>
            Fleet & Asset Register
          </a>
          <a routerLink="/drivers" routerLinkActive="active" class="nav-item">
            <span class="material-icons">badge</span>
            Driver & Safety Roster
          </a>

          <!-- 4. Warehouse & Yard Logistics -->
          <div class="section-title">WMS & Yard Logistics</div>
          <a routerLink="/wms/gate-entry" routerLinkActive="active" class="nav-item">
            <span class="material-icons">door_sliding</span>
            Gate Security & Weigh
          </a>
          <a routerLink="/wms/receiving" routerLinkActive="active" class="nav-item">
            <span class="material-icons">inventory_2</span>
            Goods Receiving (GRN)
          </a>
          <a routerLink="/wms/loading" routerLinkActive="active" class="nav-item">
            <span class="material-icons">local_post_office</span>
            Outbound & Exit Pass
          </a>

          <!-- 5. Finance & Administration -->
          <div class="section-title">Finance & Admin</div>
          <a routerLink="/finance/invoices" routerLinkActive="active" class="nav-item">
            <span class="material-icons">receipt</span>
            Invoices & GST Audit
          </a>
          <a routerLink="/finance/carrier-invoices" routerLinkActive="active" class="nav-item">
            <span class="material-icons">subtitles</span>
            Transporter Bills (RCM)
          </a>
          <a routerLink="/locations" routerLinkActive="active" class="nav-item">
            <span class="material-icons">place</span>
            Enterprise Locations
          </a>
          <a routerLink="/settings" routerLinkActive="active" class="nav-item">
            <span class="material-icons">settings</span>
            Settings
          </a>
        </nav>
      </aside>

      <!-- Main Shell with Topbar -->
      <div style="flex: 1; display: flex; flex-direction: column;">
        <!-- Top Bar -->
        <header class="topbar">
          <div style="font-size: 13px; color: var(--text-secondary); font-weight: 600;">
            GSTIN: <strong style="color: var(--text-primary);">29AAACR9012F1ZB</strong> | National Logistics Node: <strong style="color: var(--primary);">Bengaluru Central Gateway</strong> | Status: <strong style="color: #059669;">Operational (All Industries)</strong>
          </div>
          <div class="user-profile">
            <div class="user-avatar">
              {{ getUserInitial() }}
            </div>
            <div style="font-size: 13px;">
              <strong style="display: block; color: var(--text-primary);">{{ getUserRole() }}</strong>
              <span style="font-size: 11px; color: var(--text-muted);">{{ getUserEmail() }}</span>
            </div>
            <button (click)="logout()" class="btn" style="padding: 6px 12px; font-size: 12px; background: #F1F5F9; color: #475569; margin-left: 12px; box-shadow: none;">
              <span class="material-icons" style="font-size: 16px;">logout</span> Logout
            </button>
          </div>
        </header>

        <!-- Main Content Stage -->
        <main class="main-content">
          <router-outlet></router-outlet>
        </main>
      </div>
    </div>
  `
})
export class AppComponent {
  constructor(private router: Router) {}

  isLoginPage(): boolean {
    return this.router.url === '/login' || this.router.url === '/';
  }

  getUserRole(): string {
    return localStorage.getItem('auth_user_role') || 'Logistics Director';
  }

  getUserEmail(): string {
    return localStorage.getItem('auth_user_email') || 'admin@opentms.in';
  }

  getUserInitial(): string {
    const role = this.getUserRole();
    return role.charAt(0).toUpperCase();
  }

  logout(): void {
    localStorage.removeItem('auth_user_role');
    localStorage.removeItem('auth_user_email');
    this.router.navigate(['/login']);
  }
}
