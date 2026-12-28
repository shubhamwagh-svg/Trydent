import { Injectable, computed, signal } from '@angular/core';
import { createSeedState } from '../data/seed-data';
import {
  BatchGRN,
  BatchStatus,
  GradeSettlement,
  Grower,
  HarvestPlan,
  PackingPalletRecord,
  PersistedGpState,
  QcInspection,
  StatusAuditLog,
  ToastMessage,
} from '../models/gp.models';
import { nowTimestamp } from '../utils/format.util';

const STORAGE_KEY = 'trident_one_gp_v2';

@Injectable({
  providedIn: 'root',
})
export class GpStoreService {
  private toastSeq = 1;

  private readonly state = signal<PersistedGpState>(this.loadInitialState());

  readonly growers = computed(() => this.state().growers);
  readonly harvestPlans = computed(() => this.state().harvestPlans);
  readonly batches = computed(() => this.state().batches);
  readonly qcInspections = computed(() => this.state().qcInspections);
  readonly auditLogs = computed(() => this.state().auditLogs);
  readonly settlements = computed(() => this.state().settlements);
  readonly pallets = computed(() => this.state().pallets);

  readonly activeOperator = signal<string>('Anushka Kulkarni');
  readonly toasts = signal<ToastMessage[]>([]);
  readonly pendingHarvestToGrnId = signal<string | null>(null);
  readonly statusModalBatchId = signal<string | null>(null);
  readonly traceDrawerBatchId = signal<string | null>(null);
  readonly qrModalPayload = signal<{
    title: string;
    subtitle: string;
    code: string;
    fields: { label: string; value: string }[];
  } | null>(null);

  readonly activeHoldsCount = computed(
    () => this.batches().filter((b) => b.status === 'On Hold').length,
  );

  notify(text: string, kind: ToastMessage['kind'] = 'success'): void {
    const id = this.toastSeq++;
    this.toasts.update((list) => [...list, { id, text, kind }]);
    setTimeout(() => {
      this.toasts.update((list) => list.filter((t) => t.id !== id));
    }, 3200);
  }

  dismissToast(id: number): void {
    this.toasts.update((list) => list.filter((t) => t.id !== id));
  }

  getGrower(id: string): Grower | undefined {
    return this.growers().find((g) => g.id === id);
  }

  getBatch(id: string): BatchGRN | undefined {
    return this.batches().find((b) => b.id === id);
  }

  getPackedKgForBatch(batchId: string, excludePalletId?: string): number {
    return this.pallets()
      .filter((p) => p.batchId === batchId && p.id !== excludePalletId)
      .reduce((sum, p) => sum + p.totalPackedKg, 0);
  }

  getRemainingBatchKg(batchId: string, excludePalletId?: string): number {
    const b = this.getBatch(batchId);
    if (!b) return 0;
    return Math.max(0, Math.round(b.netMt * 1000 - this.getPackedKgForBatch(batchId, excludePalletId)));
  }

  // --- Growers CRUD ---
  saveGrower(grower: Grower, isEdit: boolean): void {
    this.update((s) => ({
      ...s,
      growers: isEdit
        ? s.growers.map((g) => (g.id === grower.id ? grower : g))
        : [grower, ...s.growers],
    }));
    this.notify(isEdit ? `Grower ${grower.id} updated.` : `Grower ${grower.name} onboarded.`);
  }

  nextGrowerId(): string {
    const max = this.growers().reduce((m, g) => Math.max(m, parseInt(g.id.replace(/\D/g, ''), 10) || 0), 0);
    return `GRW-${String(max + 1).padStart(3, '0')}`;
  }

  // --- Harvest Plans CRUD ---
  saveHarvestPlan(plan: HarvestPlan, isEdit: boolean): void {
    this.update((s) => ({
      ...s,
      harvestPlans: isEdit
        ? s.harvestPlans.map((p) => (p.id === plan.id ? plan : p))
        : [plan, ...s.harvestPlans],
    }));
    this.notify(isEdit ? `Harvest Plan ${plan.id} updated.` : `Harvest Plan ${plan.id} scheduled.`);
  }

  nextHarvestPlanId(): string {
    const max = this.harvestPlans().reduce((m, p) => {
      const parts = p.id.split('-');
      return Math.max(m, parseInt(parts[parts.length - 1], 10) || 0);
    }, 100);
    return `HP-2026-${max + 1}`;
  }

  // --- Batches / GRN CRUD ---
  saveBatch(batch: BatchGRN, isEdit: boolean): void {
    this.update((s) => {
      const batches = isEdit
        ? s.batches.map((b) => (b.id === batch.id ? batch : b))
        : [batch, ...s.batches];
      const harvestPlans =
        !isEdit && batch.harvestPlanId
          ? s.harvestPlans.map((p) =>
              p.id === batch.harvestPlanId
                ? { ...p, convertedBatchId: batch.id, status: 'Dispatched to Hub' as const }
                : p,
            )
          : s.harvestPlans;
      const auditLogs = isEdit
        ? s.auditLogs
        : [
            {
              id: `AUD-${Date.now()}`,
              batchId: batch.id,
              fromStatus: batch.status,
              toStatus: batch.status,
              remarks: `Inbound GRN ${batch.grnNo} created (${batch.netMt.toFixed(2)} MT net).`,
              changedBy: this.activeOperator(),
              timestamp: nowTimestamp(),
              sourceModule: 'GRN',
            },
            ...s.auditLogs,
          ];
      return { ...s, batches, harvestPlans, auditLogs };
    });
    this.notify(isEdit ? `GRN ${batch.id} updated.` : `Inbound GRN ${batch.id} logged.`);
  }

  nextBatchIds(cropCode: string): { id: string; grnNo: string } {
    const max = this.batches().reduce((m, b) => {
      const parts = b.grnNo.split('-');
      return Math.max(m, parseInt(parts[parts.length - 1], 10) || 0);
    }, 417);
    const seq = String(max + 1).padStart(4, '0');
    return {
      id: `TRD-2026-${cropCode}-${seq}`,
      grnNo: `GRN-2026-${seq}`,
    };
  }

  // --- Status Change + Audit Trail ---
  changeBatchStatus(params: {
    batchId: string;
    newStatus: BatchStatus;
    reason?: string;
    remarks: string;
    changedBy: string;
    sourceModule: string;
  }): void {
    const current = this.getBatch(params.batchId);
    if (!current) return;

    const clearHold =
      params.newStatus !== 'On Hold' && params.newStatus !== 'Rejected';

    const log: StatusAuditLog = {
      id: `AUD-${Date.now()}`,
      batchId: params.batchId,
      fromStatus: current.status,
      toStatus: params.newStatus,
      reason: params.reason,
      remarks: params.remarks.trim(),
      changedBy: params.changedBy,
      timestamp: nowTimestamp(),
      sourceModule: params.sourceModule,
    };

    this.update((s) => ({
      ...s,
      batches: s.batches.map((b) =>
        b.id === params.batchId
          ? {
              ...b,
              status: params.newStatus,
              currentHoldReason: clearHold ? undefined : params.reason ?? b.currentHoldReason,
              latestRemark: params.remarks.trim(),
            }
          : b,
      ),
      auditLogs: [log, ...s.auditLogs],
    }));

    const kind =
      params.newStatus === 'On Hold' || params.newStatus === 'Rejected'
        ? 'warning'
        : 'success';
    this.notify(`${params.batchId} updated to ${params.newStatus}.`, kind);
  }

  // --- QC Inspections CRUD ---
  saveQcInspection(qc: QcInspection, isEdit: boolean, updateBatchStatus: boolean): void {
    this.update((s) => ({
      ...s,
      qcInspections: isEdit
        ? s.qcInspections.map((q) => (q.id === qc.id ? qc : q))
        : [qc, ...s.qcInspections],
    }));

    if (updateBatchStatus) {
      const targetStatus: BatchStatus =
        qc.outcome === 'Cleared' || qc.outcome === 'Conditional Pass'
          ? 'Cleared'
          : qc.outcome;
      this.changeBatchStatus({
        batchId: qc.batchId,
        newStatus: targetStatus,
        reason: qc.reason,
        remarks: qc.remarks,
        changedBy: qc.inspectorName,
        sourceModule: 'QC',
      });
    } else {
      this.notify(isEdit ? `QC record ${qc.id} updated.` : `QC inspection ${qc.id} saved.`);
    }
  }

  nextQcId(): string {
    const max = this.qcInspections().reduce((m, q) => {
      const parts = q.id.split('-');
      return Math.max(m, parseInt(parts[parts.length - 1], 10) || 0);
    }, 0);
    return `QC-2026-${String(max + 1).padStart(3, '0')}`;
  }

  // --- Grading & Settlement CRUD ---
  saveSettlement(record: GradeSettlement, isEdit: boolean): void {
    this.update((s) => ({
      ...s,
      settlements: isEdit
        ? s.settlements.map((x) => (x.id === record.id ? record : x))
        : [record, ...s.settlements],
    }));
    this.notify(isEdit ? `Settlement ${record.voucherNo} updated.` : `Settlement ${record.voucherNo} created.`);
  }

  nextSettlementIds(): { id: string; voucherNo: string } {
    const max = this.settlements().reduce((m, x) => {
      const parts = x.id.split('-');
      return Math.max(m, parseInt(parts[parts.length - 1], 10) || 0);
    }, 0);
    const seq = String(max + 1).padStart(3, '0');
    return { id: `SET-2026-${seq}`, voucherNo: `VCH-2026-${seq}` };
  }

  // --- Packing & Palletization CRUD ---
  savePallet(pallet: PackingPalletRecord, isEdit: boolean): void {
    this.update((s) => ({
      ...s,
      pallets: isEdit
        ? s.pallets.map((p) => (p.id === pallet.id ? pallet : p))
        : [pallet, ...s.pallets],
    }));
    this.notify(isEdit ? `Pallet ${pallet.id} updated.` : `Pallet ${pallet.id} recorded.`);
  }

  nextPalletId(): string {
    const max = this.pallets().reduce((m, p) => {
      const parts = p.id.split('-');
      return Math.max(m, parseInt(parts[parts.length - 1], 10) || 0);
    }, 0);
    return `PLT-2026-${String(max + 1).padStart(3, '0')}`;
  }

  // --- Backup & Reset ---
  exportStateSnapshot(): PersistedGpState {
    return this.state();
  }

  resetDemoData(): void {
    const seed = createSeedState();
    this.state.set(seed);
    this.persist(seed);
    this.notify('Demo data restored to Maharashtra defaults.', 'info');
  }

  private update(mutator: (curr: PersistedGpState) => PersistedGpState): void {
    this.state.update((curr) => {
      const next = mutator(curr);
      this.persist(next);
      return next;
    });
  }

  private loadInitialState(): PersistedGpState {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      if (raw) {
        const parsed = JSON.parse(raw) as PersistedGpState;
        if (parsed && Array.isArray(parsed.growers) && Array.isArray(parsed.batches)) {
          return parsed;
        }
      }
    } catch {
      // Fall back to seed data
    }
    return createSeedState();
  }

  private persist(data: PersistedGpState): void {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(data));
    } catch {
      // Ignore storage quota errors
    }
  }
}
