import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { OPERATORS } from '../../data/master-options';
import { GpStoreService } from '../../services/gp-store.service';
import { downloadJson } from '../../utils/format.util';
import { GpAuditDrawerComponent } from '../audit-drawer/audit-drawer.component';
import { GpQrModalComponent } from '../qr-modal/qr-modal.component';
import { GpStatusModalComponent } from '../status-modal/status-modal.component';

@Component({
  selector: 'app-gp-shell',
  standalone: true,
  imports: [
    FormsModule,
    RouterLink,
    RouterLinkActive,
    RouterOutlet,
    GpStatusModalComponent,
    GpAuditDrawerComponent,
    GpQrModalComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    .gp-wrap { display: flex; flex-direction: column; gap: 14px; }
    .gp-subnav {
      display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 8px;
      padding: 8px 12px; background: #fff; border: 1px solid #e2e8f0; border-radius: 12px;
      box-shadow: 0 1px 2px rgba(15, 23, 42, 0.04);
    }
    .gp-tabs { display: flex; flex-wrap: wrap; gap: 4px; }
    .gp-tab {
      display: inline-flex; align-items: center; gap: 6px; padding: 6px 11px;
      border-radius: 8px; font-size: 12px; font-weight: 600; color: #475569;
      text-decoration: none; white-space: nowrap; transition: background-color 140ms, color 140ms;
      &:hover { background: #f1f5f9; color: #071d36; }
      &.is-active { background: #071d36; color: #ffcf00; }
    }
    .hold-dot {
      display: inline-flex; align-items: center; justify-content: center;
      min-width: 18px; height: 18px; padding: 0 5px; border-radius: 999px;
      background: #e11d48; color: #fff; font-size: 10px; font-weight: 700;
    }
    .gp-util { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
    .gp-toast-stack {
      position: fixed; right: 18px; bottom: 18px; z-index: 80;
      display: flex; flex-direction: column; gap: 8px; max-width: 340px;
    }
    .gp-toast {
      padding: 10px 14px; border-radius: 10px; font-size: 12.5px; font-weight: 600;
      color: #fff; background: #0b1f3a; box-shadow: 0 8px 20px rgba(11, 31, 58, 0.25);
      cursor: pointer;
      &.success { background: #047857; }
      &.warning { background: #b45309; }
      &.error { background: #be123c; }
    }
  `,
  template: `
    <div class="gp-wrap">
      <router-outlet />

      <app-gp-status-modal />
      <app-gp-audit-drawer />
      <app-gp-qr-modal />

      <div class="gp-toast-stack" aria-live="polite">
        @for (t of store.toasts(); track t.id) {
          <div class="gp-toast" [class]="t.kind" (click)="store.dismissToast(t.id)">
            {{ t.text }}
          </div>
        }
      </div>
    </div>
  `,
})
export class GpShellComponent {
  readonly store = inject(GpStoreService);
  readonly operators = OPERATORS;

  exportJson(): void {
    downloadJson('trident-one-grower-procurement-backup.json', this.store.exportStateSnapshot());
    this.store.notify('Full JSON backup exported.', 'info');
  }

  resetData(): void {
    if (confirm('Reset all Grower & Procurement demo data to Maharashtra defaults?')) {
      this.store.resetDemoData();
    }
  }
}
