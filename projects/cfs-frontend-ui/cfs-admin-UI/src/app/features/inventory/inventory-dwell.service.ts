import { computed, DestroyRef, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { auditTime, catchError, filter, map, merge, Observable, of, shareReplay, Subscription, tap } from 'rxjs';
import { AuthService } from 'core/services/auth/auth.service';
import { DashboardService } from '../dashboard/services/dashboard.service';
import { GateEventService } from 'shared/services/gate-event.service';
import { InventoryApiService, pick, rowsOf } from 'shared/services/inventory-api.service';
import { InventoryService } from 'shared/services/inventory.service';
import { parseAnyDate, uniqueVisits } from 'shared/utility/date-filter.util';
import { DWELL_BUCKETS } from 'shared/utility/dwell-tiers';
import { TaskRealtimeEvents } from 'app/features/tasks/task-realtime-events';
import { GateRow } from './movement-history';

const DAY_MS = 86_400_000;
const IN_EVENT = /IN|ENTER/;
const OUT_EVENT = /OUT|EXIT/;
const evType = (e: any): string => String(e?.eventType ?? e?.EventType ?? '').toUpperCase();
const evTime = (e: any): number | null => parseAnyDate(e?.capturedAt ?? e?.CapturedAt)?.getTime() ?? null;

export { DWELL_BUCKETS };

/**
 * Dwell time for the Inventory page, from the same gate visits as the Gate Events page: a container is in the yard when
 * its latest gate event is a Gate In, and its dwell is the time since that Gate In. The in-yard total comes from the
 * Dashboard's In Yard KPI logic, evaluated at the date picked on the Inventory page (now when none is picked).
 */
/** One dwell tier as the summary API names it, with its day range (max = Infinity for the last). */
export interface DwellTier {
  label: string;
  min: number;
  max: number;
  count: number;
  /** The count for the previous period, when the API sends it. */
  previous: number | null;
}

/** GET /inventory/dwell/summary, read. */
export interface DwellSummary {
  total: number;
  counts: number[];
  tiers: DwellTier[];
  /** Average days in yard, when sent. */
  avgDays: number | null;
  previousTotal: number | null;
}

const numOrNull = (v: unknown): number | null => (v === null || v === undefined || v === '' || isNaN(Number(v)) ? null : Number(v));

/** Reads the summary: the server's tier labels and ranges when it sends them, else the shared DWELL_BUCKETS. */
export function parseDwellTiers(s: any, counts: (v: any) => number[] | null): DwellSummary | null {
  const raw = pick(s, 'tiers', 'distribution', 'buckets');
  const c = counts(raw);
  if (!c) return null;
  const list: any[] = Array.isArray(raw) ? raw : [];
  const tiers = DWELL_BUCKETS.map((b, i): DwellTier => {
    const t = list[i] && typeof list[i] === 'object' ? list[i] : {};
    const min = numOrNull(pick(t, 'min', 'from'));
    const max = numOrNull(pick(t, 'max', 'to'));
    const label = String(pick(t, 'label', 'name') ?? '').trim();
    return {
      label: label ? label.replace(/^>\s*/, '> ') : b.label,
      min: min ?? b.min,
      max: max ?? (min != null && i === DWELL_BUCKETS.length - 1 ? Infinity : b.max),
      count: c[i],
      previous: numOrNull(pick(t, 'previousCount', 'previous')),
    };
  });
  return {
    total: Number(pick(s, 'inYard', 'total', 'totalContainers', 'totalInYard') ?? c.reduce((a, b) => a + b, 0)),
    counts: c,
    tiers,
    avgDays: numOrNull(pick(s, 'avgDwellDays', 'averageDwellDays')),
    previousTotal: numOrNull(pick(s, 'previousInYard')),
  };
}

@Injectable({ providedIn: 'root' })
export class InventoryDwellService {
  private readonly gate = inject(GateEventService);
  private readonly auth = inject(AuthService);
  private readonly dashboard = inject(DashboardService);
  private readonly inventory = inject(InventoryService);
  private readonly api = inject(InventoryApiService);

  /**
   * GET /inventory/dwell/summary: containers per dwell tier and the total. The server names each tier and gives its day
   * range (min / max, max null for the last), e.g. 0-3, 4-7, 8-15, 16-30, >30 for tierDays 3, 7, 15, 30; screens show
   * those labels and filter with those ranges so a card's count equals the list filtered by it. Null until (unless) the
   * API answers in that shape.
   */
  public readonly apiTiers = signal<DwellSummary | null>(null);

  private readonly visits = signal<any[]>([]);
  /** False until the gate visits have loaded (or failed), so a page can show a placeholder instead of zeros. */
  public readonly ready = signal(false);

  /** True once a screen asked for the gate visits (container history, dwell monitoring, a picked date). */
  private readonly wantVisits = signal(false);
  /** Loads every gate visit (once per site / client): call from screens that read visits. */
  public ensureVisits(): void {
    this.wantVisits.set(true);
  }
  /**
   * Gate visits of ONE container (GET /gate/visits?containerNumber=&page=1&pageSize=10), merged into the visits this
   * service holds, so its history and photos work without loading every visit page. Emits that container's visits.
   */
  public loadContainer(containerNo: string): Observable<any[]> {
    const no = containerNo.replace(/\s+/g, '').toUpperCase();
    return this.gate.getVisits({ containerNumber: no, page: 1, pageSize: 10 }).pipe(
      map((r: any) => (r?.items ?? r?.Items ?? []) as any[]),
      tap((items) => this.visits.update((v) => uniqueVisits([...v, ...items]))),
      map(() => this.visits().filter((v) => this.numbersOf(v).includes(no))),
      catchError(() => of([] as any[])),
      shareReplay({ bufferSize: 1, refCount: false }),
    );
  }
  private visitsSub?: Subscription;
  private trackedConsumers = 0;
  private activeConsumers = 0;
  private staleWhileIdle = false;

  /** Tracks an active UI consumer so root polling pauses when no inventory/dwell/dashboard view is mounted. */
  public connect(destroyRef: DestroyRef = inject(DestroyRef)): void {
    this.trackedConsumers++;
    this.activeConsumers++;
    if (this.staleWhileIdle && this.activeConsumers === 1) {
      this.staleWhileIdle = false;
      this.loadAnalytics();
      if (this.wantVisits()) {
        const site = this.auth.selectedSiteId() || undefined;
        const client = this.auth.selectedClientId() || undefined;
        this.load(site, client);
      }
    }
    destroyRef.onDestroy(() => {
      this.activeConsumers = Math.max(0, this.activeConsumers - 1);
      if (this.activeConsumers === 0 && !this.ready()) {
        this.visitsSub?.unsubscribe();
      }
    });
  }

  /** Stops an unfinished visit load (the Dashboard's aging widget calls it when left); the next ensureVisits() reloads. */
  public stopVisits(): void {
    if (this.ready() || !this.wantVisits()) return;
    this.visitsSub?.unsubscribe();
    this.wantVisits.set(false);
  }

  constructor() {
    const events = inject(TaskRealtimeEvents);
    merge(events.gateEvents$, events.invalidations$)
      .pipe(
        auditTime(250),
        filter((e) => events.isCurrent(e)),
      )
      .subscribe(() => {
        if (this.trackedConsumers > 0 && this.activeConsumers === 0) {
          this.staleWhileIdle = true;
          return;
        }
        this.loadAnalytics();
        if (this.wantVisits()) {
          const site = this.auth.selectedSiteId() || undefined;
          const client = this.auth.selectedClientId() || undefined;
          this.load(site, client);
        }
      });
    effect(() => {
      const site = this.auth.selectedSiteId() || undefined;
      const client = this.auth.selectedClientId() || undefined;
      if (this.trackedConsumers > 0 && this.activeConsumers === 0) {
        this.staleWhileIdle = true;
        return;
      }
      untracked(() => this.loadAnalytics());
      if (this.wantVisits()) untracked(() => this.load(site, client));
    });
    // A date picked on the Inventory page needs the visits only when a dwell consumer is actively mounted.
    effect(() => {
      if ((this.inventory.rangeTo() || this.inventory.dateFilter()) && this.activeConsumers > 0) {
        untracked(() => this.ensureVisits());
      }
    });
  }

  private loadAnalytics(): void {
    const counts = (v: any): number[] | null => {
      const arr = Array.isArray(v) ? v : [];
      const n = arr.map((x) => (typeof x === 'number' ? x : Number(pick(x, 'count', 'containers', 'total') ?? NaN)));
      return n.length === DWELL_BUCKETS.length && n.every((x) => !isNaN(x)) ? n : null;
    };
    this.api.dwellSummary().subscribe({
      next: (s) => this.apiTiers.set(parseDwellTiers(s, counts)),
      error: () => {},
    });
  }

  private load(siteId?: string, clientId?: string): void {
    const q = { siteId: siteId || this.auth.getActiveSiteId() || undefined, clientId: clientId || this.auth.getActiveClientId() || undefined, includeImages: false };
    this.visitsSub?.unsubscribe();
    this.visitsSub = this.gate
      .getAllVisits(q)
      .pipe(map((r) => r.items))
      .subscribe({
        next: (items) => { this.visits.set(uniqueVisits(items)); this.ready.set(true); },
        error: () => { this.visits.set([]); this.ready.set(true); },
      });
  }

  /** Container numbers on a visit, tidied; placeholders are dropped. */
  private numbersOf(v: any): string[] {
    const raw = v.containers ?? v.Containers;
    const nos: unknown[] = Array.isArray(raw) && raw.length ? raw.map((c: any) => c.containerNumber ?? c.ContainerNumber ?? v.containerNumber ?? v.ContainerNumber) : [v.containerNumber ?? v.ContainerNumber];
    return nos
      .map((n) => String(n ?? '').replace(/\s+/g, '').toUpperCase())
      .filter((no) => no && no !== '-' && no !== 'MSCU0000000' && !no.includes('PENDING') && !no.includes('UNKNOWN'));
  }

  /** Ids of the gate visits that include this container, for loading their photos on demand. */
  public visitIdsOf(containerNo: string): string[] {
    const target = containerNo.replace(/\s+/g, '').toUpperCase();
    return this.visits().filter((v) => this.numbersOf(v).includes(target)).map((v) => String(v.visitId ?? v.VisitId ?? '')).filter(Boolean);
  }

  /** Gate In / Gate Out events of one container, from its gate visits (with truck, driver and device). */
  public gateRows(containerNo: string): GateRow[] {
    const target = containerNo.replace(/\s+/g, '').toUpperCase();
    const rows: GateRow[] = [];
    for (const v of this.visits()) {
      if (!this.numbersOf(v).includes(target)) continue;
      let events: any[] = v.events ?? v.Events ?? [];
      if (!events.length) {
        events = [
          { eventType: 'GATE_IN', capturedAt: v.arrivedAt ?? v.ArrivedAt },
          { eventType: 'GATE_OUT', capturedAt: v.departedAt ?? v.DepartedAt },
        ].filter((e) => e.capturedAt);
      }
      for (const e of events) {
        const t = evTime(e);
        if (t === null) continue;
        const rawConf = e.detectedContainerConfidence ?? e.DetectedContainerConfidence ?? v.containerConfidence;
        rows.push({
          t,
          out: OUT_EVENT.test(evType(e)) && !IN_EVENT.test(evType(e)),
          conf: typeof rawConf === 'number' ? Math.round(rawConf <= 1 ? rawConf * 100 : rawConf) : null,
          device: e.deviceId ?? e.DeviceId,
          truck: e.detectedTruckNumber ?? e.DetectedTruckNumber ?? v.truckNumber ?? v.TruckNumber,
          driver: v.driverName ?? v.DriverName,
        });
      }
    }
    return rows;
  }

  /** Per container: its gate events in time order. */
  private readonly timelines = computed(() => {
    const map = new Map<string, { t: number; type: 'IN' | 'OUT' }[]>();
    const add = (no: string, t: number | null, type: 'IN' | 'OUT') => {
      if (t === null) return;
      const list = map.get(no) ?? [];
      list.push({ t, type });
      map.set(no, list);
    };
    for (const v of this.visits()) {
      const events: any[] = v.events ?? v.Events ?? [];
      const inAt = evTime(events.find((e) => IN_EVENT.test(evType(e)))) ?? (events.length ? null : parseAnyDate(v.arrivedAt ?? v.ArrivedAt)?.getTime() ?? null);
      const outAt = evTime(events.find((e) => OUT_EVENT.test(evType(e)))) ?? (events.length ? null : parseAnyDate(v.departedAt ?? v.DepartedAt)?.getTime() ?? null);
      for (const no of this.numbersOf(v)) {
        add(no, inAt, 'IN');
        add(no, outAt, 'OUT');
      }
    }
    for (const list of map.values()) list.sort((a, b) => a.t - b.t || (a.type === b.type ? 0 : a.type === 'IN' ? -1 : 1));
    return map;
  });

  /** Moment the yard is looked at: end of the date picked on the Inventory page, capped at now. */
  public readonly at = computed<number>(() => {
    const d = parseAnyDate(this.inventory.rangeTo()) ?? parseAnyDate(this.inventory.dateFilter());
    return d ? Math.min(new Date(d.getFullYear(), d.getMonth(), d.getDate(), 23, 59, 59, 999).getTime(), Date.now()) : Date.now();
  });

  /** Containers in the yard at `at` (latest gate event up to then is a Gate In) with whole days since that Gate In. */
  public yardAt(at: number): { containerNo: string; days: number }[] {
    const rows: { containerNo: string; days: number }[] = [];
    for (const [containerNo, events] of this.timelines()) {
      let last: (typeof events)[number] | undefined;
      for (const e of events) if (e.t <= at) last = e;
      if (last?.type === 'IN') rows.push({ containerNo, days: Math.floor((at - last.t) / DAY_MS) });
    }
    return rows;
  }

  /** In-yard total at `at`, by the Dashboard's In Yard KPI logic. */
  public totalAt(at: number): number {
    return this.dashboard.inYardAt(at);
  }

  /** In-yard total (Dashboard In Yard KPI logic) and the containers per dwell bucket. */
  public readonly dwell = computed(() => {
    // Now (no date picked): GET /inventory/dwell/summary, one call. A picked date: counted from the gate visits.
    const api = this.apiTiers();
    if (api && !this.inventory.rangeTo() && !this.inventory.dateFilter()) {
      const bars = DWELL_BUCKETS.map((b, i) => ({ ...b, label: api.tiers[i].label, min: api.tiers[i].min, max: api.tiers[i].max, count: api.counts[i], percent: api.total ? Math.min(100, +((api.counts[i] / api.total) * 100).toFixed(1)) : 0 }));
      return { total: api.total, bars };
    }
    const at = this.at();
    const total = this.totalAt(at);
    const counts: number[] = DWELL_BUCKETS.map(() => 0);
    for (const { days } of this.yardAt(at)) {
      const i = DWELL_BUCKETS.findIndex((b) => days >= b.min && days <= b.max);
      if (i >= 0) counts[i]++;
    }
    const bars = DWELL_BUCKETS.map((b, i) => ({ ...b, count: counts[i], percent: total ? Math.min(100, +((counts[i] / total) * 100).toFixed(1)) : 0 }));
    return { total, bars };
  });
}
