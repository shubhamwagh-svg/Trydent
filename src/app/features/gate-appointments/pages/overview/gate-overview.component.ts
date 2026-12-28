import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { statusBadgeClass } from '../../../grower-procurement/utils/format.util';
import { GateStoreService } from '../../services/gate-store.service';

@Component({
  selector: 'app-gate-overview',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    .gt-clean { display: flex; flex-direction: column; gap: 18px; }
    .clean-hd { display: flex; justify-content: space-between; align-items: center; flex-wrap: wrap; gap: 12px; }
    .clean-hd h2 { margin: 0; font-size: 20px; font-weight: 700; color: #0b1f3a; letter-spacing: -0.02em; }
    .kpi-row { display: grid; grid-template-columns: repeat(5, minmax(0, 1fr)); gap: 12px; }
    .flow-row { display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); gap: 10px; }
    .flow-card {
      padding: 12px 14px; background: #fff; border: 1px solid #e2e8f0; border-radius: 10px;
      text-decoration: none; color: #0f172a; display: flex; align-items: center; justify-content: space-between;
      &:hover { border-color: #1d63dc; }
    }
    .flow-lbl { font-size: 12.5px; font-weight: 600; color: #334155; }
    .flow-num { font-size: 15px; font-weight: 700; color: #0b1f3a; font-variant-numeric: tabular-nums; }
    @media (max-width: 1200px) { .kpi-row { grid-template-columns: repeat(3, 1fr); } }
    @media (max-width: 720px) { .kpi-row, .flow-row { grid-template-columns: repeat(2, 1fr); } }
  `,
  template: `
    <div class="gt-clean">
      <div class="clean-hd">
        <h2>Smart Gate & Weighbridge</h2>
        <div class="gp-actions">
          <a routerLink="../gate" class="gp-btn primary sm">+ New Gate Entry</a>
          <a routerLink="../weighbridge" class="gp-btn outline sm">+ Record Weight</a>
        </div>
      </div>

      <section class="kpi-row">
        <a routerLink="../gate" class="gp-kpi is-click" style="text-decoration:none;">
          <span class="gp-kpi-lbl">Vehicles Inside</span>
          <span class="gp-kpi-val">{{ store.vehiclesInsideCount() }}</span>
        </a>
        <a routerLink="../gate" class="gp-kpi t-navy is-click" style="text-decoration:none;">
          <span class="gp-kpi-lbl">Today's Entries</span>
          <span class="gp-kpi-val">{{ store.passes().length }}</span>
        </a>
        <a routerLink="../weighbridge" class="gp-kpi t-amber is-click" style="text-decoration:none;">
          <span class="gp-kpi-lbl">Pending Weighment</span>
          <span class="gp-kpi-val">{{ store.pendingWeighCount() }}</span>
        </a>
        <a routerLink="../gate" class="gp-kpi t-rose is-click" style="text-decoration:none;">
          <span class="gp-kpi-lbl">On Hold</span>
          <span class="gp-kpi-val" style="color:#be123c;">{{ store.holdsCount() }}</span>
        </a>
        <a routerLink="../gate" class="gp-kpi t-emerald is-click" style="text-decoration:none;">
          <span class="gp-kpi-lbl">Exited Today</span>
          <span class="gp-kpi-val">{{ exitedCount() }}</span>
        </a>
      </section>

      <section class="flow-row">
        <a routerLink="../gate" class="flow-card"><span class="flow-lbl">Checked In</span><span class="flow-num">{{ countBy('Checked In') }}</span></a>
        <a routerLink="../weighbridge" class="flow-card"><span class="flow-lbl">At Weighbridge</span><span class="flow-num">{{ countBy('At Weighbridge') }}</span></a>
        <a routerLink="../gate" class="flow-card"><span class="flow-lbl">At Dock</span><span class="flow-num">{{ countBy('At Dock') }}</span></a>
        <a routerLink="../gate" class="flow-card"><span class="flow-lbl">Ready for Exit</span><span class="flow-num">{{ countBy('Ready for Exit') }}</span></a>
      </section>

      <section class="gp-card">
        <div class="gp-card-hd">
          <h3>Active Vehicles & Recent Movements</h3>
          <a routerLink="../gate" class="gp-btn ghost sm">View All</a>
        </div>
        <div class="gp-table-wrap">
          <table class="gp-table">
            <thead>
              <tr>
                <th>Pass No</th>
                <th>Vehicle</th>
                <th>Party</th>
                <th>Purpose</th>
                <th>Entry / Exit</th>
                <th>Status</th>
                <th>Action</th>
              </tr>
            </thead>
            <tbody>
              @for (p of store.passes().slice(0, 6); track p.id) {
                <tr>
                  <td><button type="button" class="gp-id" (click)="store.printPass.set(p)">{{ p.passNo }}</button></td>
                  <td><strong>{{ p.vehicleNo }}</strong></td>
                  <td>{{ p.partyName }}</td>
                  <td>{{ p.purpose }}</td>
                  <td class="gp-num">{{ p.entryTime }} / {{ p.exitTime ?? 'Inside' }}</td>
                  <td><span class="gp-badge" [class]="badge(p.status)">{{ p.status }}</span></td>
                  <td><button type="button" class="gp-btn outline sm" (click)="store.printPass.set(p)">Pass</button></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </section>
    </div>
  `,
})
export class GateOverviewComponent {
  readonly store = inject(GateStoreService);
  readonly exitedCount = computed(() => this.store.passes().filter((p) => p.status === 'Exited').length);
  countBy(st: string): number { return this.store.passes().filter((p) => p.status === st).length; }
  badge(s: string): string { return statusBadgeClass(s); }
}
