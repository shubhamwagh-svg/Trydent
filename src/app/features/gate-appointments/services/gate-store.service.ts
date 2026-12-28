import { Injectable, computed, signal } from '@angular/core';
import { createGateSeedState } from '../data/gate-seed.data';
import {
  GatePassRecord,
  PersistedGateState,
  VehicleStatus,
  WeighStatus,
  WeighTicketRecord,
} from '../models/gate.models';
import { nowTime, todayIso } from '../../grower-procurement/utils/format.util';

const STORAGE_KEY = 'trident_one_gate_wb_v1';

@Injectable({
  providedIn: 'root',
})
export class GateStoreService {
  private toastSeq = 1;
  private readonly state = signal<PersistedGateState>(this.loadInitial());

  readonly passes = computed(() => this.state().passes);
  readonly tickets = computed(() => this.state().tickets);
  readonly toasts = signal<{ id: number; text: string; kind: 'success' | 'warning' | 'info' }[]>([]);

  readonly printPass = signal<GatePassRecord | null>(null);
  readonly printTicket = signal<WeighTicketRecord | null>(null);

  readonly vehiclesInsideCount = computed(
    () => this.passes().filter((p) => p.status !== 'Expected' && p.status !== 'Exited').length,
  );
  readonly holdsCount = computed(
    () => this.passes().filter((p) => p.status === 'On Hold').length,
  );
  readonly pendingWeighCount = computed(
    () =>
      this.tickets().filter((t) => t.status === 'Pending' || t.status === 'Gross Recorded' || t.status === 'Discrepancy' || t.status === 'Re-weigh Required').length,
  );

  notify(text: string, kind: 'success' | 'warning' | 'info' = 'success'): void {
    const id = this.toastSeq++;
    this.toasts.update((l) => [...l, { id, text, kind }]);
    setTimeout(() => this.toasts.update((l) => l.filter((t) => t.id !== id)), 3000);
  }

  savePass(pass: GatePassRecord, isEdit: boolean): void {
    this.update((s) => ({
      ...s,
      passes: isEdit ? s.passes.map((p) => (p.id === pass.id ? pass : p)) : [pass, ...s.passes],
    }));
    this.notify(isEdit ? `Gate pass ${pass.passNo} updated.` : `Gate pass ${pass.passNo} issued.`);
  }

  updateVehicleStatus(id: string, status: VehicleStatus, reason?: string, remarks?: string): void {
    this.update((s) => ({
      ...s,
      passes: s.passes.map((p) => {
        if (p.id !== id) return p;
        const exitTime = status === 'Exited' ? p.exitTime || nowTime() : p.exitTime;
        return {
          ...p,
          status,
          exitTime,
          turnaroundMin: exitTime ? this.calcMinutes(p.entryTime, exitTime) : p.turnaroundMin,
          statusReason: status === 'On Hold' ? reason : undefined,
          remarks: remarks !== undefined ? remarks : p.remarks,
        };
      }),
    }));
    this.notify(`${id} updated to ${status}.`, status === 'On Hold' ? 'warning' : 'success');
  }

  saveTicket(ticket: WeighTicketRecord, isEdit: boolean): void {
    this.update((s) => ({
      ...s,
      tickets: isEdit
        ? s.tickets.map((t) => (t.id === ticket.id ? ticket : t))
        : [ticket, ...s.tickets],
    }));
    this.notify(isEdit ? `Weight ticket ${ticket.id} updated.` : `Weight ticket ${ticket.id} saved.`);
  }

  verifyTicket(id: string, status: WeighStatus, operator = 'Anushka Kulkarni'): void {
    this.update((s) => ({
      ...s,
      tickets: s.tickets.map((t) =>
        t.id === id
          ? {
              ...t,
              status,
              verifiedBy: status === 'Verified' ? operator : t.verifiedBy,
              verifiedAt: status === 'Verified' ? `${todayIso()} ${nowTime()}` : t.verifiedAt,
            }
          : t,
      ),
    }));
    this.notify(`Ticket ${id} marked ${status}.`, status === 'Discrepancy' ? 'warning' : 'success');
  }

  nextPassIds(): { id: string; passNo: string } {
    const max = this.passes().reduce((m, p) => Math.max(m, parseInt(p.id.split('-')[2] ?? '200', 10) || 200), 200);
    const seq = max + 1;
    return { id: `GP-2026-${seq}`, passNo: `PASS-2026-${seq}` };
  }

  nextTicketId(): string {
    const max = this.tickets().reduce((m, t) => Math.max(m, parseInt(t.id.split('-')[2] ?? '300', 10) || 300), 300);
    return `WB-2026-${max + 1}`;
  }

  resetDemoData(): void {
    const seed = createGateSeedState();
    this.state.set(seed);
    this.persist(seed);
    this.notify('Gate & Weighbridge demo data restored.', 'info');
  }

  private calcMinutes(start: string, end: string): number {
    const [sh, sm] = start.split(':').map(Number);
    const [eh, em] = end.split(':').map(Number);
    const diff = eh * 60 + em - (sh * 60 + sm);
    return diff > 0 ? diff : 0;
  }

  private update(fn: (s: PersistedGateState) => PersistedGateState): void {
    this.state.update((curr) => {
      const next = fn(curr);
      this.persist(next);
      return next;
    });
  }

  private loadInitial(): PersistedGateState {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      if (raw) {
        const parsed = JSON.parse(raw) as PersistedGateState;
        if (parsed && Array.isArray(parsed.passes) && Array.isArray(parsed.tickets)) return parsed;
      }
    } catch {
      // Ignore storage errors
    }
    return createGateSeedState();
  }

  private persist(data: PersistedGateState): void {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(data));
    } catch {
      // Ignore storage quota errors
    }
  }
}
