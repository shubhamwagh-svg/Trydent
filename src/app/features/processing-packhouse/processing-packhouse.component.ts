import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { GpAuditDrawerComponent } from '../grower-procurement/components/audit-drawer/audit-drawer.component';
import { GpQrModalComponent } from '../grower-procurement/components/qr-modal/qr-modal.component';
import { GpStatusModalComponent } from '../grower-procurement/components/status-modal/status-modal.component';
import { GpPackingComponent } from '../grower-procurement/pages/packing/packing.component';
import { GpStoreService } from '../grower-procurement/services/gp-store.service';

@Component({
  selector: 'app-processing-packhouse',
  standalone: true,
  imports: [
    GpPackingComponent,
    GpStatusModalComponent,
    GpAuditDrawerComponent,
    GpQrModalComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-gp-packing />

    <app-gp-status-modal />
    <app-gp-audit-drawer />
    <app-gp-qr-modal />

    @if (store.toasts().length) {
      <div style="position:fixed; right:18px; bottom:18px; z-index:80; display:flex; flex-direction:column; gap:8px;">
        @for (t of store.toasts(); track t.id) {
          <div
            (click)="store.dismissToast(t.id)"
            style="padding:10px 14px; border-radius:10px; font-size:12.5px; font-weight:600; color:#fff; cursor:pointer; box-shadow:0 8px 20px rgba(11,31,58,.25);"
            [style.background]="t.kind === 'error' ? '#be123c' : (t.kind === 'warning' ? '#b45309' : '#047857')"
          >
            {{ t.text }}
          </div>
        }
      </div>
    }
  `,
})
export class ProcessingPackhouseComponent {
  readonly store = inject(GpStoreService);
}
