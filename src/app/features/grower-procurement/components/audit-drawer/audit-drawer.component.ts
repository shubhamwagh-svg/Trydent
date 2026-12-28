import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { GpStoreService } from '../../services/gp-store.service';
import { statusBadgeClass } from '../../utils/format.util';

@Component({
  selector: 'app-gp-audit-drawer',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (batch(); as b) {
      <div class="gp-modal-bg" style="justify-content:flex-end;padding:0;" (click)="close()">
        <aside
          class="gp-modal"
          style="height:100vh;max-height:100vh;width:min(480px,100%);border-radius:0;"
          (click)="$event.stopPropagation()"
        >
          <div class="gp-modal-hd">
            <div>
              <div class="gp-muted">End-to-End Trace & Audit Trail</div>
              <h3>{{ b.id }}</h3>
            </div>
            <button type="button" class="gp-btn ghost sm" (click)="close()">Close</button>
          </div>

          <div class="gp-modal-bd">
            <div class="gp-calc-box" style="display:flex;justify-content:space-between;align-items:center;">
              <span>{{ b.crop }} &middot; {{ b.variety }} ({{ b.netMt.toFixed(2) }} MT)</span>
              <span class="gp-badge" [class]="badge(b.status)">{{ b.status }}</span>
            </div>

            @if (grower(); as g) {
              <div class="gp-card">
                <div class="gp-card-hd"><h3>Grower & Farm Plot</h3></div>
                <div class="gp-card-bd" style="font-size:12.5px;display:grid;grid-template-columns:1fr 1fr;gap:6px;">
                  <div><div class="gp-muted">Grower</div><strong>{{ g.name }}</strong></div>
                  <div><div class="gp-muted">District / Taluka</div><strong>{{ g.district }}, {{ g.taluka }}</strong></div>
                  <div><div class="gp-muted">Plot ID</div><strong>{{ b.plotId }}</strong></div>
                  <div><div class="gp-muted">APEDA ({{ b.scheme }})</div><strong>{{ b.apedaId }}</strong></div>
                </div>
              </div>
            }

            <div class="gp-card">
              <div class="gp-card-hd"><h3>Linked Chain Records</h3></div>
              <div class="gp-card-bd" style="font-size:12px;display:flex;flex-direction:column;gap:5px;">
                <div><strong>Harvest Plan:</strong> {{ b.harvestPlanId ?? 'Walk-in (Direct)' }}</div>
                <div><strong>GRN / Vehicle:</strong> {{ b.grnNo }} &middot; {{ b.vehicleNo }} ({{ b.driverName }})</div>
                <div><strong>QC Inspections:</strong> {{ linkedQc().length }} recorded</div>
                <div><strong>Settlement:</strong> {{ linkedSettlement()?.settlementStatus ?? 'Pending' }}</div>
                <div><strong>Pallets Built:</strong> {{ linkedPallets().length }} ({{ packedKg() }} kg packed)</div>
              </div>
            </div>

            <div class="gp-card">
              <div class="gp-card-hd"><h3>Status & Remarks Audit Trail ({{ logs().length }})</h3></div>
              <div class="gp-card-bd" style="display:flex;flex-direction:column;gap:10px;">
                @if (logs().length === 0) {
                  <div class="gp-muted">No status changes recorded yet.</div>
                } @else {
                  @for (log of logs(); track log.id) {
                    <div style="border-left:3px solid #1d63dc;padding-left:10px;font-size:12px;">
                      <div style="display:flex;justify-content:space-between;gap:8px;">
                        <strong>{{ log.fromStatus }} → {{ log.toStatus }}</strong>
                        <span class="gp-muted">{{ log.timestamp }}</span>
                      </div>
                      @if (log.reason) {
                        <div style="margin:3px 0;">
                          <span class="gp-badge b-rose">{{ log.reason }}</span>
                        </div>
                      }
                      <div style="color:#334155;">{{ log.remarks }}</div>
                      <div class="gp-muted">By {{ log.changedBy }} &middot; {{ log.sourceModule }}</div>
                    </div>
                  }
                }
              </div>
            </div>
          </div>

          <div class="gp-modal-ft">
            <button type="button" class="gp-btn outline" (click)="openQr()">Print QR Label</button>
            <button type="button" class="gp-btn primary" (click)="openStatus()">Change Status</button>
          </div>
        </aside>
      </div>
    }
  `,
})
export class GpAuditDrawerComponent {
  private readonly store = inject(GpStoreService);

  readonly batch = computed(() => {
    const id = this.store.traceDrawerBatchId();
    return id ? this.store.getBatch(id) ?? null : null;
  });
  readonly grower = computed(() => {
    const b = this.batch();
    return b ? this.store.getGrower(b.growerId) ?? null : null;
  });
  readonly logs = computed(() => {
    const b = this.batch();
    return b ? this.store.auditLogs().filter((l) => l.batchId === b.id) : [];
  });
  readonly linkedQc = computed(() => {
    const b = this.batch();
    return b ? this.store.qcInspections().filter((q) => q.batchId === b.id) : [];
  });
  readonly linkedSettlement = computed(() => {
    const b = this.batch();
    return b ? this.store.settlements().find((s) => s.batchId === b.id) ?? null : null;
  });
  readonly linkedPallets = computed(() => {
    const b = this.batch();
    return b ? this.store.pallets().filter((p) => p.batchId === b.id) : [];
  });
  readonly packedKg = computed(() =>
    this.linkedPallets().reduce((sum, p) => sum + p.totalPackedKg, 0),
  );

  badge(status: string): string {
    return statusBadgeClass(status);
  }

  close(): void {
    this.store.traceDrawerBatchId.set(null);
  }

  openStatus(): void {
    const b = this.batch();
    if (b) this.store.statusModalBatchId.set(b.id);
  }

  openQr(): void {
    const b = this.batch();
    const g = this.grower();
    if (!b) return;
    this.store.qrModalPayload.set({
      title: `Batch QR Tag · ${b.id}`,
      subtitle: `${b.crop} (${b.variety})`,
      code: `${b.id}|${b.plotId}|${b.apedaId}|${b.netMt}MT`,
      fields: [
        { label: 'GRN No', value: b.grnNo },
        { label: 'Grower', value: g?.name ?? b.growerId },
        { label: 'Plot / District', value: `${b.plotId} (${g?.district ?? ''})` },
        { label: 'APEDA ID', value: `${b.scheme}: ${b.apedaId}` },
        { label: 'Net Weight', value: `${b.netMt.toFixed(2)} MT (${b.cratesCount} crates)` },
        { label: 'Status', value: b.status },
      ],
    });
  }
}
