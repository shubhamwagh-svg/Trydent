import { Component, OnInit } from '@angular/core';
import { TridentApiService } from '../../services/trident-api.service';

@Component({
  selector: 'app-reports',
  template: `
    <div class="page-header-row">
      <div>
        <h2 class="page-title">Reports &amp; Alerts Center</h2>
        <p class="page-subtitle">1-click CSV/Excel exports for compliance audits and live cold-chain / QC exception resolution</p>
      </div>
      <button class="t-btn t-btn-outline t-btn-sm" (click)="load()"><i class="fa-solid fa-rotate"></i> Refresh</button>
    </div>

    <div class="kpi-strip-4">
      <div class="panel-card" style="display:flex; flex-direction:column; gap:8px;">
        <div style="font-weight:700;"><i class="fa-solid fa-boxes-stacked text-blue"></i> FEFO Stock Report</div>
        <div style="font-size:11px; color:#64748b;">All cold-room pallets sorted by expiry date with GreaterWMS buckets.</div>
        <button class="t-btn t-btn-success t-btn-sm" (click)="exportType('stock')"><i class="fa-solid fa-file-excel"></i> Export CSV</button>
      </div>
      <div class="panel-card" style="display:flex; flex-direction:column; gap:8px;">
        <div style="font-weight:700;"><i class="fa-solid fa-truck-ramp-box" style="color:#0b63ce;"></i> Inbound ASN Report</div>
        <div style="font-size:11px; color:#64748b;">Supplier receipts, arrival temps, bins and status audit.</div>
        <button class="t-btn t-btn-success t-btn-sm" (click)="exportType('asn')"><i class="fa-solid fa-file-excel"></i> Export CSV</button>
      </div>
      <div class="panel-card" style="display:flex; flex-direction:column; gap:8px;">
        <div style="font-weight:700;"><i class="fa-solid fa-truck-fast" style="color:#0891b2;"></i> Outbound DN Report</div>
        <div style="font-size:11px; color:#64748b;">FEFO-allocated deliveries, drivers, trucks &amp; POD statuses.</div>
        <button class="t-btn t-btn-success t-btn-sm" (click)="exportType('dn')"><i class="fa-solid fa-file-excel"></i> Export CSV</button>
      </div>
      <div class="panel-card" style="display:flex; flex-direction:column; gap:8px;">
        <div style="font-weight:700;"><i class="fa-solid fa-temperature-half" style="color:#dc2626;"></i> Cold-Chain Alerts Log</div>
        <div style="font-size:11px; color:#64748b;">Excursions, QC holds, FEFO warnings &amp; resolution trail.</div>
        <button class="t-btn t-btn-success t-btn-sm" (click)="exportType('alerts')"><i class="fa-solid fa-file-excel"></i> Export CSV</button>
      </div>
    </div>

    <div class="panel-card">
      <div class="panel-head">
        <h3><i class="fa-solid fa-bell" style="color:#dc2626;"></i> Active &amp; Historical Alerts</h3>
        <span class="t-badge danger">{{ openCount }} Open</span>
      </div>
      <div class="table-wrap">
        <table class="t-table">
          <thead><tr><th>Code</th><th>Category</th><th>Severity</th><th>Source</th><th>Message</th><th>Created</th><th>Status</th><th>Action</th></tr></thead>
          <tbody>
            <tr *ngFor="let a of alerts">
              <td><code class="code-pill">{{ a.alertCode }}</code></td>
              <td><strong>{{ a.category }}</strong></td>
              <td><span class="t-badge" [ngClass]="a.severity === 'Critical' ? 'danger' : (a.severity === 'Warning' ? 'warning' : 'info')">{{ a.severity }}</span></td>
              <td>{{ a.source }}</td>
              <td>{{ a.message }}</td>
              <td>{{ a.createdAt | date:'short' }}</td>
              <td><span class="t-badge" [ngClass]="a.isResolved ? 'success' : 'neutral'">{{ a.isResolved ? 'Resolved' : 'Open' }}</span></td>
              <td>
                <button class="t-btn t-btn-success t-btn-sm" *ngIf="!a.isResolved" (click)="resolve(a.id)">Resolve</button>
                <span *ngIf="a.isResolved" style="color:#10b981;font-weight:700;font-size:11px;">Done</span>
              </td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>
  `
})
export class ReportsComponent implements OnInit {
  alerts: any[] = [];
  get openCount(): number { return this.alerts.filter(a => !a.isResolved).length; }

  constructor(private api: TridentApiService) {}
  ngOnInit(): void { this.load(); }
  load(): void { this.api.getAlerts().subscribe(res => this.alerts = res); }
  resolve(id: number): void { this.api.resolveAlert(id).subscribe(() => this.load()); }

  exportType(type: 'stock' | 'asn' | 'dn' | 'alerts'): void {
    const download = (name: string, rows: any[]) => {
      if (!rows.length) return;
      const keys = Object.keys(rows[0]);
      const csv = [keys.join(','), ...rows.map(r => keys.map(k => `"${String(r[k] ?? '').replace(/"/g, '""')}"`).join(','))].join('\n');
      const a = document.createElement('a');
      a.href = URL.createObjectURL(new Blob([csv], { type: 'text/csv;charset=utf-8;' }));
      a.download = name;
      a.click();
    };
    if (type === 'stock') this.api.getStock().subscribe(r => download('trident-stock-fefo.csv', r));
    if (type === 'asn') this.api.getAsns().subscribe(r => download('trident-inbound-asn.csv', r));
    if (type === 'dn') this.api.getDns().subscribe(r => download('trident-outbound-dn.csv', r));
    if (type === 'alerts') download('trident-alerts.csv', this.alerts);
  }
}
