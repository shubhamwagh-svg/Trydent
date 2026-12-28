import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { GpStoreService } from '../grower-procurement/services/gp-store.service';
import { KpiCardComponent } from './components/kpi-card/kpi-card.component';
import { ModuleCardComponent } from './components/module-card/module-card.component';
import { DASHBOARD_KPIS, OPERATIONAL_MODULES } from './data/dashboard.data';

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [CommonModule, RouterLink, KpiCardComponent, ModuleCardComponent],
  templateUrl: './dashboard.component.html',
  styleUrl: './dashboard.component.scss',
  changeDetection: ChangeDetectionStrategy.Default,
})
export class DashboardComponent implements OnInit {
  private readonly http = inject(HttpClient);
  readonly store = inject(GpStoreService);

  readonly kpis = DASHBOARD_KPIS;
  readonly modules = OPERATIONAL_MODULES;

  readonly tmsLive = signal<any>(null);
  readonly comLive = signal<any>(null);
  readonly facLive = signal<any>(null);
  readonly wmsStockCount = signal<number>(0);
  readonly coldRoomCount = signal<number>(0);

  ngOnInit(): void {
    const base = 'http://localhost:5000/api/trident';
    this.http.get(`${base}/tms/overview`).subscribe({ next: (d) => this.tmsLive.set(d), error: () => {} });
    this.http.get(`${base}/commercial/overview`).subscribe({ next: (d) => this.comLive.set(d), error: () => {} });
    this.http.get(`${base}/facility/overview`).subscribe({ next: (d) => this.facLive.set(d), error: () => {} });
    this.http.get<any[]>(`${base}/wms/stock`).subscribe({ next: (d) => this.wmsStockCount.set(d.length), error: () => {} });
    this.http.get<any[]>(`${base}/cold-chain/rooms`).subscribe({ next: (d) => this.coldRoomCount.set(d.length), error: () => {} });
  }
}
