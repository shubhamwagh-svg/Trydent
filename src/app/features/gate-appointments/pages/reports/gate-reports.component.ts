import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { downloadCsv, statusBadgeClass } from '../../../grower-procurement/utils/format.util';
import { GateStoreService } from '../../services/gate-store.service';

@Component({
  selector: 'app-gate-reports',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="gp-page">
      <div class="gp-head">
        <div><h2 class="gp-title">Gate & Weighbridge Reports</h2></div>
        <div class="gp-actions no-print">
          <button type="button" class="gp-btn outline" (click)="exportCsv()">Export CSV</button>
          <button type="button" class="gp-btn navy" (click)="print()">Print</button>
        </div>
      </div>

      <div class="gp-toolbar no-print">
        <button type="button" class="gp-btn sm" [class.primary]="tab() === 'gate'" [class.outline]="tab() !== 'gate'" (click)="tab.set('gate')">Daily Gate Register</button>
        <button type="button" class="gp-btn sm" [class.primary]="tab() === 'weigh'" [class.outline]="tab() !== 'weigh'" (click)="tab.set('weigh')">Weighbridge Register</button>
      </div>

      @if (tab() === 'gate') {
        <div class="gp-card">
          <div class="gp-table-wrap">
            <table class="gp-table">
              <thead><tr><th>Pass No</th><th>Vehicle</th><th>Purpose</th><th>Party</th><th>Driver</th><th>Entry</th><th>Exit</th><th>Status</th></tr></thead>
              <tbody>
                @for (p of store.passes(); track p.id) {
                  <tr>
                    <td><strong>{{ p.passNo }}</strong></td><td>{{ p.vehicleNo }}</td><td>{{ p.purpose }}</td>
                    <td>{{ p.partyName }}</td><td>{{ p.driverName }}</td><td class="gp-num">{{ p.entryTime }}</td>
                    <td class="gp-num">{{ p.exitTime ?? 'Inside' }}</td><td><span class="gp-badge" [class]="badge(p.status)">{{ p.status }}</span></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      } @else {
        <div class="gp-card">
          <div class="gp-table-wrap">
            <table class="gp-table">
              <thead><tr><th>Ticket</th><th>Vehicle</th><th>Lane</th><th>Gross MT</th><th>Tare MT</th><th>Net MT</th><th>Variance %</th><th>Status</th></tr></thead>
              <tbody>
                @for (t of store.tickets(); track t.id) {
                  <tr>
                    <td><strong>{{ t.id }}</strong></td><td>{{ t.vehicleNo }}</td><td>{{ t.lane }}</td>
                    <td class="gp-num">{{ t.grossMt.toFixed(2) }}</td><td class="gp-num">{{ t.tareMt.toFixed(2) }}</td>
                    <td class="gp-num"><strong>{{ t.netMt.toFixed(2) }}</strong></td>
                    <td class="gp-num">{{ t.netMt > 0 ? t.variancePct.toFixed(2) + '%' : '—' }}</td>
                    <td><span class="gp-badge" [class]="badge(t.status)">{{ t.status }}</span></td>
                  </tr>
                }
              </tbody>
              <tfoot>
                <tr>
                  <td colspan="3">Totals ({{ store.tickets().length }} tickets)</td>
                  <td class="gp-num">{{ totalGross().toFixed(2) }}</td>
                  <td class="gp-num">{{ totalTare().toFixed(2) }}</td>
                  <td class="gp-num">{{ totalNet().toFixed(2) }} MT</td>
                  <td colspan="2"></td>
                </tr>
              </tfoot>
            </table>
          </div>
        </div>
      }
    </div>
  `,
})
export class GateReportsComponent {
  readonly store = inject(GateStoreService);
  readonly tab = signal<'gate' | 'weigh'>('gate');

  readonly totalGross = computed(() => this.store.tickets().reduce((s, t) => s + t.grossMt, 0));
  readonly totalTare = computed(() => this.store.tickets().reduce((s, t) => s + t.tareMt, 0));
  readonly totalNet = computed(() => this.store.tickets().reduce((s, t) => s + t.netMt, 0));

  badge(s: string): string { return statusBadgeClass(s); }
  print(): void { window.print(); }
  exportCsv(): void {
    if (this.tab() === 'gate') {
      downloadCsv('daily-gate-register.csv', ['Pass', 'Vehicle', 'Purpose', 'Party', 'Driver', 'Entry', 'Exit', 'Status'], this.store.passes().map((p) => [p.passNo, p.vehicleNo, p.purpose, p.partyName, p.driverName, p.entryTime, p.exitTime, p.status]));
    } else {
      downloadCsv('weighbridge-totals.csv', ['Ticket', 'Vehicle', 'Lane', 'Gross MT', 'Tare MT', 'Net MT', 'Status'], this.store.tickets().map((t) => [t.id, t.vehicleNo, t.lane, t.grossMt, t.tareMt, t.netMt, t.status]));
    }
    this.store.notify('Report CSV exported.', 'info');
  }
}
