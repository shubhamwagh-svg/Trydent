import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { buildQrCells } from '../../../grower-procurement/utils/qr.util';
import { GateStoreService } from '../../services/gate-store.service';

@Component({
  selector: 'app-gate-shell',
  standalone: true,
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    .gt-wrap { display: flex; flex-direction: column; gap: 14px; }
    .gp-subnav {
      display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 8px;
      padding: 8px 12px; background: #fff; border: 1px solid #e2e8f0; border-radius: 12px;
      box-shadow: 0 1px 2px rgba(15, 23, 42, 0.04);
    }
    .gp-tabs { display: flex; flex-wrap: wrap; gap: 4px; }
    .gp-tab {
      display: inline-flex; align-items: center; gap: 6px; padding: 6px 12px;
      border-radius: 8px; font-size: 12.5px; font-weight: 600; color: #475569;
      text-decoration: none; white-space: nowrap;
      &:hover { background: #f1f5f9; color: #0b1f3a; }
      &.is-active { background: #eff6ff; color: #1d63dc; }
    }
    .cnt-dot {
      display: inline-flex; align-items: center; justify-content: center;
      min-width: 18px; height: 18px; padding: 0 5px; border-radius: 999px;
      background: #e11d48; color: #fff; font-size: 10px; font-weight: 700;
    }
    .gp-toast-stack {
      position: fixed; right: 18px; bottom: 18px; z-index: 80;
      display: flex; flex-direction: column; gap: 8px;
    }
    .gp-toast {
      padding: 10px 14px; border-radius: 10px; font-size: 12.5px; font-weight: 600;
      color: #fff; background: #0b1f3a; box-shadow: 0 8px 20px rgba(11, 31, 58, 0.25);
      &.success { background: #047857; }
      &.warning { background: #b45309; }
    }
  `,
  template: `
    <div class="gt-wrap">
      <nav class="gp-subnav no-print" aria-label="Smart Gate & Weighbridge navigation">
        <div class="gp-tabs">
          <a routerLink="overview" routerLinkActive="is-active" class="gp-tab">Overview</a>
          <a routerLink="gate" routerLinkActive="is-active" class="gp-tab">
            Gate Entries
            @if (store.holdsCount() > 0) {
              <span class="cnt-dot">{{ store.holdsCount() }}</span>
            }
          </a>
          <a routerLink="weighbridge" routerLinkActive="is-active" class="gp-tab">Weighbridge</a>
          <a routerLink="reports" routerLinkActive="is-active" class="gp-tab">Reports</a>
        </div>
        <button type="button" class="gp-btn ghost sm" (click)="reset()">Reset Demo</button>
      </nav>

      <router-outlet />

      <!-- Printable Gate Pass Modal -->
      @if (store.printPass(); as p) {
        <div class="gp-modal-bg" (click)="store.printPass.set(null)">
          <div class="gp-modal narrow" (click)="$event.stopPropagation()">
            <div class="gp-modal-hd no-print">
              <h3>Gate Pass · {{ p.passNo }}</h3>
              <button type="button" class="gp-btn ghost sm" (click)="store.printPass.set(null)">Close</button>
            </div>
            <div class="gp-modal-bd" style="align-items:center;text-align:center;">
              <div class="gp-muted" style="text-transform:uppercase;letter-spacing:0.08em;font-weight:700;">
                Trident One · Vehicle Gate Pass
              </div>
              <h3 style="margin:0;color:#0b1f3a;">{{ p.passNo }} — {{ p.vehicleNo }}</h3>
              <div style="padding:10px;border:2px solid #0b1f3a;border-radius:10px;background:#fff;">
                <svg width="144" height="144" viewBox="0 0 21 21" aria-label="Gate Pass QR">
                  <rect width="21" height="21" fill="#fff" />
                  @for (c of qrCells(); track $index) {
                    <rect [attr.x]="c.x" [attr.y]="c.y" width="1" height="1" fill="#0b1f3a" />
                  }
                </svg>
              </div>
              <div style="width:100%;display:grid;grid-template-columns:1fr 1fr;gap:8px;text-align:left;font-size:12px;background:#f8fafc;border:1px solid #e2e8f0;border-radius:8px;padding:10px;">
                <div><div class="gp-muted">Purpose</div><strong>{{ p.purpose }}</strong></div>
                <div><div class="gp-muted">Status</div><strong>{{ p.status }}</strong></div>
                <div><div class="gp-muted">Party</div><strong>{{ p.partyName }}</strong></div>
                <div><div class="gp-muted">Driver</div><strong>{{ p.driverName }}</strong></div>
                <div><div class="gp-muted">Entry / Exit</div><strong>{{ p.entryTime }} / {{ p.exitTime ?? 'Inside' }}</strong></div>
                <div><div class="gp-muted">Dock / Bay</div><strong>{{ p.dockBay }}</strong></div>
              </div>
            </div>
            <div class="gp-modal-ft no-print">
              <button type="button" class="gp-btn outline" (click)="store.printPass.set(null)">Close</button>
              <button type="button" class="gp-btn navy" (click)="print()">Print Pass</button>
            </div>
          </div>
        </div>
      }

      <!-- Printable Weighment Slip Modal -->
      @if (store.printTicket(); as t) {
        <div class="gp-modal-bg" (click)="store.printTicket.set(null)">
          <div class="gp-modal narrow" (click)="$event.stopPropagation()">
            <div class="gp-modal-hd no-print">
              <h3>Weighment Slip · {{ t.id }}</h3>
              <button type="button" class="gp-btn ghost sm" (click)="store.printTicket.set(null)">Close</button>
            </div>
            <div class="gp-modal-bd" style="font-size:13px;">
              <div style="text-align:center;border-bottom:2px solid #0b1f3a;padding-bottom:8px;">
                <h3 style="margin:0;color:#0b1f3a;">TRIDENT ONE · WEIGHMENT SLIP</h3>
                <div class="gp-muted">{{ t.id }} &middot; {{ t.lane }} &middot; {{ t.weighedDate }} {{ t.weighedTime }}</div>
              </div>
              <div class="gp-form-grid">
                <div><span class="gp-muted">Vehicle No</span><div><strong>{{ t.vehicleNo }}</strong></div></div>
                <div><span class="gp-muted">Gate Pass</span><div><strong>{{ t.gatePassId }}</strong></div></div>
                <div><span class="gp-muted">Party</span><div><strong>{{ t.partyName }}</strong></div></div>
                <div><span class="gp-muted">Cargo</span><div><strong>{{ t.cropOrCargo }}</strong></div></div>
                <div><span class="gp-muted">Gross Weight</span><div><strong>{{ t.grossMt.toFixed(2) }} MT</strong></div></div>
                <div><span class="gp-muted">Tare Weight</span><div><strong>{{ t.tareMt.toFixed(2) }} MT</strong></div></div>
              </div>
              <div class="gp-calc-box" style="text-align:center;font-size:15px;">
                Net Weight: <strong>{{ t.netMt.toFixed(2) }} MT ({{ Math.round(t.netMt * 1000) }} kg)</strong>
              </div>
              <div class="gp-muted" style="text-align:center;">
                Status: <strong>{{ t.status }}</strong>
                @if (t.verifiedBy) { &middot; Verified by {{ t.verifiedBy }} }
              </div>
            </div>
            <div class="gp-modal-ft no-print">
              <button type="button" class="gp-btn outline" (click)="store.printTicket.set(null)">Close</button>
              <button type="button" class="gp-btn navy" (click)="print()">Print Slip</button>
            </div>
          </div>
        </div>
      }

      <div class="gp-toast-stack no-print" aria-live="polite">
        @for (t of store.toasts(); track t.id) {
          <div class="gp-toast" [class]="t.kind">{{ t.text }}</div>
        }
      </div>
    </div>
  `,
})
export class GateShellComponent {
  readonly store = inject(GateStoreService);
  readonly Math = Math;

  readonly qrCells = computed(() => {
    const p = this.store.printPass();
    return p ? buildQrCells(`${p.passNo}|${p.vehicleNo}|${p.driverName}|${p.entryTime}`, 21) : [];
  });

  print(): void { window.print(); }
  reset(): void {
    if (confirm('Reset Smart Gate & Weighbridge demo data?')) {
      this.store.resetDemoData();
    }
  }
}
