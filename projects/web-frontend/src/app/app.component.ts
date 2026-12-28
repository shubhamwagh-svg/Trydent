import { Component, OnInit } from '@angular/core';
import { TridentApiService } from './services/trident-api.service';

@Component({
  selector: 'app-root',
  template: `
    <div class="trident-shell">
      <!-- LEFT DARK NAVY SIDEBAR (matching Prosper CFS Template) -->
      <aside class="trident-sidebar" [class.collapsed]="collapsed">
        <div class="sidebar-brand">
          <div class="brand-mark">
            <i class="fa-solid fa-snowflake"></i>
          </div>
          <div class="brand-titles" *ngIf="!collapsed">
            <h1>TRIDENT ONE</h1>
            <span>Unified Operations Platform</span>
          </div>
        </div>

        <nav class="sidebar-nav">
          <button class="nav-item" [class.active]="activeMenu === 'dashboard'" (click)="setMenu('dashboard')" title="Dashboard">
            <i class="fa-solid fa-house"></i>
            <span *ngIf="!collapsed">Dashboard</span>
          </button>

          <div class="nav-group-label" *ngIf="!collapsed">Operations</div>
          <button class="nav-item" [class.active]="activeMenu === 'processing'" (click)="setMenu('processing')" title="Processing & Packhouse">
            <i class="fa-solid fa-industry"></i>
            <span *ngIf="!collapsed">Processing &amp; Packhouse</span>
          </button>
          <button class="nav-item" [class.active]="activeMenu === 'quality'" (click)="setMenu('quality')" title="Quality & Laboratory">
            <i class="fa-solid fa-flask-vial"></i>
            <span *ngIf="!collapsed">Quality &amp; Lab</span>
          </button>
          <button class="nav-item" [class.active]="activeMenu === 'cold-chain'" (click)="setMenu('cold-chain')" title="Cold Chain & IoT">
            <i class="fa-solid fa-temperature-low"></i>
            <span *ngIf="!collapsed">Cold Chain &amp; IoT</span>
          </button>
          <button class="nav-item" [class.active]="activeMenu === 'vision-ai'" (click)="setMenu('vision-ai')" title="Vision AI & Forklift">
            <i class="fa-solid fa-camera"></i>
            <span *ngIf="!collapsed">Vision AI &amp; Forklift</span>
          </button>

          <div class="nav-group-label" *ngIf="!collapsed">Cold Chain WMS</div>
          <button class="nav-item" [class.active]="activeMenu === 'asn'" (click)="setMenu('asn')" title="Inbound (ASN)">
            <i class="fa-solid fa-truck-ramp-box"></i>
            <span *ngIf="!collapsed">Inbound (ASN)</span>
          </button>
          <button class="nav-item" [class.active]="activeMenu === 'dn'" (click)="setMenu('dn')" title="Outbound (DN)">
            <i class="fa-solid fa-truck-fast"></i>
            <span *ngIf="!collapsed">Outbound (DN)</span>
          </button>
          <button class="nav-item" [class.active]="activeMenu === 'inventory'" (click)="setMenu('inventory')" title="Inventory & FEFO">
            <i class="fa-solid fa-boxes-stacked"></i>
            <span *ngIf="!collapsed">Inventory &amp; FEFO</span>
          </button>
          <button class="nav-item" [class.active]="activeMenu === 'bins'" (click)="setMenu('bins')" title="Chambers & Bins">
            <i class="fa-solid fa-warehouse"></i>
            <span *ngIf="!collapsed">Chambers &amp; Bins</span>
          </button>
          <button class="nav-item" [class.active]="activeMenu === 'ops'" (click)="setMenu('ops')" title="Cycle Count & Returns">
            <i class="fa-solid fa-clipboard-check"></i>
            <span *ngIf="!collapsed">Cycle Count &amp; Returns</span>
          </button>
          <button class="nav-item" [class.active]="activeMenu === 'invoices'" (click)="setMenu('invoices')" title="ERP Invoices & Traceability">
            <i class="fa-solid fa-file-invoice-dollar"></i>
            <span *ngIf="!collapsed">Invoices &amp; Barcodes</span>
          </button>

          <div class="nav-group-label" *ngIf="!collapsed">Admin</div>
          <button class="nav-item" [class.active]="activeMenu === 'masters'" (click)="setMenu('masters')" title="Master Data">
            <i class="fa-solid fa-database"></i>
            <span *ngIf="!collapsed">Master Data</span>
          </button>
          <button class="nav-item" [class.active]="activeMenu === 'reports'" (click)="setMenu('reports')" title="Reports & Alerts">
            <i class="fa-solid fa-chart-column"></i>
            <span *ngIf="!collapsed">Reports &amp; Alerts</span>
            <span class="nav-badge" *ngIf="!collapsed && alertCount > 0">{{ alertCount }}</span>
          </button>
        </nav>

        <button class="sidebar-collapse" (click)="collapsed = !collapsed">
          <i class="fa-solid" [ngClass]="collapsed ? 'fa-chevron-right' : 'fa-chevron-left'"></i>
          <span *ngIf="!collapsed">Collapse</span>
        </button>
      </aside>

      <!-- MAIN AREA -->
      <div class="trident-main">
        <!-- TOP WHITE HEADER BAR -->
        <header class="trident-topbar">
          <div class="topbar-left">
            <div class="site-pin"><i class="fa-solid fa-location-dot"></i></div>
            <div class="context-picker">
              <label>Client</label>
              <select [(ngModel)]="selectedClient">
                <option>Trident Fruits</option>
                <option>ColdTrace Agro</option>
              </select>
            </div>
            <div class="context-picker">
              <label>Terminal / Facility Site</label>
              <select [(ngModel)]="selectedSite">
                <option>Nashik Packhouse &amp; Cold Store</option>
                <option>JNPA Export CFS Hub</option>
                <option>Pune Chilled Distribution</option>
              </select>
            </div>
          </div>

          <div class="topbar-right">
            <div class="live-pill" [class.offline]="!apiOnline">
              <span class="live-dot"></span>
              {{ apiOnline ? 'Live .NET API' : 'API Offline' }}
            </div>
            <button class="icon-btn" title="Refresh Dashboard" (click)="checkHealth()">
              <i class="fa-solid fa-rotate"></i>
            </button>
            <button class="icon-btn" title="Alerts" (click)="setMenu('reports')">
              <i class="fa-regular fa-bell"></i>
              <span class="dot-badge" *ngIf="alertCount > 0">{{ alertCount }}</span>
            </button>
            <button class="icon-btn" title="Master Data" (click)="setMenu('masters')">
              <i class="fa-solid fa-gear"></i>
            </button>
            <div class="avatar-circle" title="Trident Operations Admin">PK</div>
          </div>
        </header>

        <!-- PAGE CONTENT -->
        <main class="trident-content">
          <app-dashboard *ngIf="activeMenu === 'dashboard'" (navigate)="setMenu($event)"></app-dashboard>
          <app-processing *ngIf="activeMenu === 'processing'"></app-processing>
          <app-quality *ngIf="activeMenu === 'quality'"></app-quality>
          <app-cold-chain *ngIf="activeMenu === 'cold-chain'"></app-cold-chain>
          <app-vision-ai *ngIf="activeMenu === 'vision-ai'"></app-vision-ai>
          <app-wms-asn *ngIf="activeMenu === 'asn'"></app-wms-asn>
          <app-wms-dn *ngIf="activeMenu === 'dn'"></app-wms-dn>
          <app-wms-stock *ngIf="activeMenu === 'inventory'"></app-wms-stock>
          <app-wms-bins *ngIf="activeMenu === 'bins'"></app-wms-bins>
          <app-wms-ops *ngIf="activeMenu === 'ops'"></app-wms-ops>
          <app-wms-invoices *ngIf="activeMenu === 'invoices'"></app-wms-invoices>
          <app-wms-masters *ngIf="activeMenu === 'masters'"></app-wms-masters>
          <app-reports *ngIf="activeMenu === 'reports'"></app-reports>
        </main>

        <!-- FOOTER -->
        <footer class="trident-footer">
          <span>&copy; 2026 Trident One &bull; Powered by Prosper Infotech</span>
          <span class="footer-tagline">PEOPLE &nbsp;|&nbsp; PRODUCE &nbsp;|&nbsp; POSSIBILITIES</span>
          <span>v2.0.0</span>
        </footer>
      </div>
    </div>
  `
})
export class AppComponent implements OnInit {
  activeMenu = 'dashboard';
  collapsed = false;
  selectedClient = 'Trident Fruits';
  selectedSite = 'Nashik Packhouse & Cold Store';
  alertCount = 0;
  apiOnline = false;

  constructor(private api: TridentApiService) {}

  ngOnInit(): void {
    this.checkHealth();
  }

  setMenu(menu: string): void {
    this.activeMenu = menu;
    this.checkHealth();
  }

  checkHealth(): void {
    this.api.getAlerts().subscribe({
      next: (alerts) => {
        this.apiOnline = true;
        this.alertCount = alerts.filter(a => !a.isResolved).length;
      },
      error: () => {
        this.apiOnline = false;
      }
    });
  }
}
