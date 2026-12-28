import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { GpStoreService } from '../../services/gp-store.service';
import { buildQrCells } from '../../utils/qr.util';

@Component({
  selector: 'app-gp-qr-modal',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (payload(); as p) {
      <div class="gp-modal-bg" (click)="close()">
        <div class="gp-modal narrow" (click)="$event.stopPropagation()" role="dialog" aria-modal="true">
          <div class="gp-modal-hd no-print">
            <h3>{{ p.title }}</h3>
            <button type="button" class="gp-btn ghost sm" (click)="close()">Close</button>
          </div>
          <div class="gp-modal-bd" style="align-items:center;text-align:center;">
            <div style="font-size:11px;text-transform:uppercase;letter-spacing:0.08em;color:#64748b;font-weight:700;">
              Trident One &middot; Trident Fruits Traceability Label
            </div>
            <h3 style="margin:2px 0;color:#0b1f3a;">{{ p.title }}</h3>
            <div class="gp-muted">{{ p.subtitle }}</div>

            <div style="padding:12px;border:2px solid #0b1f3a;border-radius:10px;background:#fff;">
              <svg width="156" height="156" viewBox="0 0 21 21" role="img" aria-label="QR Code">
                <rect width="21" height="21" fill="#ffffff" />
                @for (cell of cells(); track $index) {
                  <rect [attr.x]="cell.x" [attr.y]="cell.y" width="1" height="1" fill="#0b1f3a" />
                }
              </svg>
            </div>

            <div style="width:100%;display:grid;grid-template-columns:1fr 1fr;gap:8px;text-align:left;font-size:12px;background:#f8fafc;border:1px solid #e2e8f0;border-radius:8px;padding:10px;">
              @for (f of p.fields; track f.label) {
                <div>
                  <div class="gp-muted">{{ f.label }}</div>
                  <strong>{{ f.value }}</strong>
                </div>
              }
            </div>
          </div>
          <div class="gp-modal-ft no-print">
            <button type="button" class="gp-btn outline" (click)="close()">Close</button>
            <button type="button" class="gp-btn navy" (click)="print()">Print Label</button>
          </div>
        </div>
      </div>
    }
  `,
})
export class GpQrModalComponent {
  private readonly store = inject(GpStoreService);
  readonly payload = this.store.qrModalPayload;
  readonly cells = computed(() => {
    const p = this.payload();
    return p ? buildQrCells(p.code, 21) : [];
  });

  print(): void {
    window.print();
  }

  close(): void {
    this.store.qrModalPayload.set(null);
  }
}
