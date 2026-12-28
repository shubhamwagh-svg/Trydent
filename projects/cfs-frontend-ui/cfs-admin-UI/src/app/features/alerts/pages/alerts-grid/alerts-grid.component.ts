import { CommonModule } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, HostListener, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Subject, Subscription, auditTime, debounceTime, filter } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { LocalizationService } from 'app/core/services/localization.service';
import { TaskRealtimeEvents } from 'app/features/tasks/task-realtime-events';
import { TranslatePipe } from 'shared/pipes';
import { PaginationComponent } from 'shared/components/molecules/pagination/pagination.component';
import { AlertDialogs } from '../../dialogs/alert-dialogs';
import { AlertModuleTabsComponent } from '../../components/module-tabs/module-tabs.component';
import {
  ALERT_LEVELS,
  ALERT_MODULES,
  ALERT_STATES,
  Alert,
  AlertDetail,
  AlertLevel,
  AlertQuery,
  AlertState,
  AlertSummary,
  AlertsApi,
  moduleName,
} from '../../alerts.api';

export type AlertAction = 'ack' | 'assign' | 'note' | 'resolve';
type Range = '24h' | '7d' | '30d' | 'all';

const RANGE_MS: Record<Range, number> = { '24h': 864e5, '7d': 7 * 864e5, '30d': 30 * 864e5, all: 0 };

export const LEVEL_KEY: Record<AlertLevel, string> = { CRITICAL: 'ALERTS.SEVERITY_CRITICAL', HIGH: 'ALERTS.SEVERITY_HIGH', MEDIUM: 'ALERTS.SEVERITY_MEDIUM', LOW: 'ALERTS.SEVERITY_LOW' };
export const STATE_KEY: Record<AlertState, string> = { OPEN: 'ALERTS.STATUS_OPEN', ACKNOWLEDGED: 'ALERTS.STATUS_ACKNOWLEDGED', IN_PROGRESS: 'ALERTS.STATUS_IN_PROGRESS', RESOLVED: 'ALERTS.STATUS_RESOLVED' };
const LEVEL_CLS: Record<AlertLevel, string> = {
  CRITICAL: 'bg-rose-100 text-rose-700 border-rose-200 dark:bg-rose-950/60 dark:text-rose-300 dark:border-rose-900',
  HIGH: 'bg-orange-100 text-orange-700 border-orange-200 dark:bg-orange-950/60 dark:text-orange-300 dark:border-orange-900',
  MEDIUM: 'bg-amber-100 text-amber-800 border-amber-200 dark:bg-amber-950/60 dark:text-amber-300 dark:border-amber-900',
  LOW: 'bg-sky-100 text-sky-700 border-sky-200 dark:bg-sky-950/60 dark:text-sky-300 dark:border-sky-900',
};
const STATE_CLS: Record<AlertState, string> = {
  OPEN: 'bg-rose-50 text-rose-600 border-rose-200 dark:bg-rose-950/40 dark:text-rose-300 dark:border-rose-900',
  ACKNOWLEDGED: 'bg-blue-50 text-blue-700 border-blue-200 dark:bg-blue-950/40 dark:text-blue-300 dark:border-blue-900',
  IN_PROGRESS: 'bg-amber-50 text-amber-700 border-amber-200 dark:bg-amber-950/40 dark:text-amber-300 dark:border-amber-900',
  RESOLVED: 'bg-emerald-50 text-emerald-700 border-emerald-200 dark:bg-emerald-950/40 dark:text-emerald-300 dark:border-emerald-900',
};

/** Which actions an alert in this status offers. */
export function actionsFor(a: Pick<Alert, 'status'>): AlertAction[] {
  if (a.status === 'RESOLVED') return [];
  return a.status === 'OPEN' ? ['ack', 'note', 'resolve'] : ['note', 'resolve'];
}

/**
 * Alerts list, live from the alerts service: GET /alerts one page at a time with the filters on the server, the counts
 * from GET /alerts/summary, the detail (notes, history) from GET /alerts/{id}, and the actions Acknowledge, Assign,
 * Add Note and Resolve. Export downloads GET /alerts/export with the same filters.
 */
@Component({
  selector: 'app-alerts-grid',
  standalone: true,
  imports: [CommonModule, FormsModule, TranslatePipe, PaginationComponent, AlertModuleTabsComponent],
  templateUrl: './alerts-grid.component.html',
  styleUrls: ['./alerts-grid.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AlertsGridComponent {
  private readonly api = inject(AlertsApi);
  private readonly dialogs = inject(AlertDialogs);
  private readonly i18n = inject(LocalizationService);

  /** Only this alert type (rule code), as Alert Types opens it: no count cards then. */
  public readonly code = input('');
  /** The module tabs and the status count cards (GET /alerts/summary); Alert Types shows its own counts instead. */
  public readonly showCounts = input(true);

  public readonly levels = ALERT_LEVELS;
  public readonly states = ALERT_STATES.filter((s) => s !== 'IN_PROGRESS');
  public readonly modules = ALERT_MODULES;
  public readonly ranges: { id: Range; label: string }[] = [
    { id: '24h', label: 'ALERTS.RANGE_24H' },
    { id: '7d', label: 'ALERTS.RANGE_7D' },
    { id: '30d', label: 'ALERTS.RANGE_30D' },
    { id: 'all', label: 'ALERTS.RANGE_ALL' },
  ];
  public readonly levelKey = LEVEL_KEY;
  public readonly stateKey = STATE_KEY;
  public readonly levelCls = LEVEL_CLS;
  public readonly stateCls = STATE_CLS;
  public readonly moduleName = moduleName;
  public readonly actionsFor = actionsFor;
  public readonly actionKey: Record<AlertAction, string> = { ack: 'ALERTS.ACKNOWLEDGE', assign: 'TASKS.ASSIGN', note: 'ALERTS.ADD_NOTE', resolve: 'ALERTS.RESOLVE' };

  /** Left accent stripe class per severity for instant visual triage. */
  public levelBar(level: AlertLevel): string {
    switch (level) {
      case 'CRITICAL': return 'border-l-4 border-l-rose-500';
      case 'HIGH': return 'border-l-4 border-l-orange-500';
      case 'MEDIUM': return 'border-l-4 border-l-amber-400';
      default: return 'border-l-4 border-l-sky-400';
    }
  }

  /** Primary one-click action shown directly in the row. */
  public quickAction(a: Alert): AlertAction | null {
    if (a.status === 'OPEN' && !a.assignedTo?.trim()) return 'ack';
    if (a.status !== 'RESOLVED') return 'resolve';
    return null;
  }

  /** Status badge label matching the simplified workflow: Open → Acknowledged → Resolved. */
  public displayStatusLabel(a: Pick<Alert, 'status'>): string {
    if (a.status === 'RESOLVED') return this.i18n.translate('ALERTS.STATUS_RESOLVED');
    if (a.status === 'ACKNOWLEDGED') return this.i18n.translate('ALERTS.STATUS_ACKNOWLEDGED');
    return this.i18n.translate('ALERTS.STATUS_OPEN');
  }

  /** Status badge styling matching displayStatusLabel. */
  public displayStatusClass(a: Pick<Alert, 'status'>): string {
    if (a.status === 'RESOLVED') return STATE_CLS.RESOLVED;
    if (a.status === 'ACKNOWLEDGED') return STATE_CLS.ACKNOWLEDGED;
    return STATE_CLS.OPEN;
  }

  public initials(name: string): string {
    const clean = (name || '').trim();
    if (!clean || clean === '—' || clean === 'Unassigned') return '';
    return clean.split(/\s+/).slice(0, 2).map((w) => w[0]?.toUpperCase() ?? '').join('');
  }

  // ---- filters (all sent to the server)
  public readonly search = signal('');
  public readonly level = signal('');
  public readonly status = signal('');
  public readonly module = signal('');
  public readonly range = signal<Range>('7d');
  public readonly page = signal(1);
  public readonly pageSize = signal(25);
  public readonly filtersOpen = signal(false);
  public readonly activeFilterCount = computed(() => [this.level(), this.status(), this.showCounts() ? '' : this.module()].filter(Boolean).length + (this.range() !== '7d' ? 1 : 0));

  // ---- data
  public readonly rows = signal<Alert[]>([]);
  public readonly total = signal(0);
  public readonly loading = signal(false);
  public readonly error = signal('');
  /** The counts of the time range over all modules (the tabs), and of the open module tab. */
  public readonly overall = signal<AlertSummary | null>(null);
  private readonly moduleSum = signal<AlertSummary | null>(null);
  public readonly summary = computed(() => (this.module() ? this.moduleSum() : this.overall()));

  private readonly search$ = new Subject<string>();
  private listSub?: Subscription;
  private sumSub?: Subscription;
  private modSub?: Subscription;

  constructor() {
    this.search$.pipe(debounceTime(350), takeUntilDestroyed()).subscribe((q) => {
      this.search.set(q);
      this.page.set(1);
      this.load();
    });
    inject(DestroyRef).onDestroy(() => {
      this.listSub?.unsubscribe();
      this.sumSub?.unsubscribe();
      this.modSub?.unsubscribe();
    });
    // First load, and again when another alert type is opened.
    effect(() => {
      this.code();
      untracked(() => {
        this.page.set(1);
        this.reload();
      });
    });
    const liveEvents = inject(TaskRealtimeEvents);
    liveEvents.alertEvents$
      .pipe(
        filter((e) => liveEvents.isCurrent(e)),
        auditTime(250),
        takeUntilDestroyed(),
      )
      .subscribe(() => {
        this.reload();
        if (this.module()) this.loadModuleSummary();
      });
  }

  /** The filters as GET /alerts takes them. */
  public query(): AlertQuery {
    const ms = RANGE_MS[this.range()];
    return {
      page: this.page(),
      pageSize: this.pageSize(),
      code: this.code(),
      level: this.level(),
      status: this.status(),
      module: this.module(),
      q: this.search().trim(),
      from: ms ? new Date(Date.now() - ms).toISOString() : undefined,
    };
  }

  public reload(): void {
    this.load();
    this.loadSummary();
  }

  public load(): void {
    this.listSub?.unsubscribe();
    this.loading.set(true);
    this.error.set('');
    this.listSub = this.api.list(this.query()).subscribe({
      next: (r) => {
        this.rows.set(r.items);
        this.total.set(r.total);
        this.loading.set(false);
      },
      error: (e) => {
        this.rows.set([]);
        this.total.set(0);
        this.error.set(this.errorText(e));
        this.loading.set(false);
      },
    });
  }

  public loadSummary(): void {
    this.sumSub?.unsubscribe();
    if (this.code() || !this.showCounts()) return; // the summary has no type filter: Alert Types shows its own counts
    this.sumSub = this.api.summary(this.query().from).subscribe({ next: (s) => this.overall.set(s), error: () => this.overall.set(null) });
    this.loadModuleSummary();
  }

  private loadModuleSummary(): void {
    this.modSub?.unsubscribe();
    const m = this.module();
    if (m) this.modSub = this.api.moduleSummary(m, this.query().from).subscribe({ next: (s) => this.moduleSum.set(s), error: () => this.moduleSum.set(null) });
  }

  /** A module tab: the list and count cards are that module's. */
  public pickModule(m: string): void {
    if (m === this.module()) return;
    this.moduleSum.set(null);
    this.setFilter('module', m);
    this.loadModuleSummary();
  }

  private errorText(e: any): string {
    const st = e?.status;
    if (st === 401 || st === 403) return this.i18n.translate('ALERTS.ERR_NO_ACCESS');
    if (st === 0) return this.i18n.translate('ALERTS.ERR_OFFLINE');
    return e?.error?.message || e?.error?.title || this.i18n.translate('ALERTS.ERR_LOAD');
  }

  public onSearch(q: string): void {
    this.search$.next(q);
  }
  public setFilter(f: 'level' | 'status' | 'module', v: string): void {
    this[f].set(v);
    this.page.set(1);
    this.load();
  }
  public setRange(r: Range): void {
    this.range.set(r);
    this.page.set(1);
    this.reload();
  }
  /** A count card filters the list by that status (again: shows all). */
  public pickStatus(s: AlertState): void {
    this.setFilter('status', this.status() === s ? '' : s);
  }
  public setPage(p: number): void {
    this.page.set(p);
    this.load();
  }
  public setPageSize(n: number): void {
    this.pageSize.set(n);
    this.page.set(1);
    this.load();
  }
  public resetFilters(): void {
    this.search.set('');
    this.level.set('');
    this.status.set('');
    if (!this.showCounts()) this.module.set(''); // the open module tab stays
    this.range.set('7d');
    this.page.set(1);
    this.reload();
  }

  public readonly cards = computed(() => {
    const s = this.summary();
    return [
      { id: 'OPEN' as AlertState, label: 'ALERTS.STATUS_OPEN', value: s?.open, tone: 'text-rose-600' },
      { id: 'ACKNOWLEDGED' as AlertState, label: 'ALERTS.STATUS_ACKNOWLEDGED', value: s?.acknowledged, tone: 'text-blue-600' },
      { id: 'RESOLVED' as AlertState, label: 'ALERTS.STATUS_RESOLVED', value: s?.resolved, tone: 'text-emerald-600' },
    ];
  });

  // ---- formatting
  public when(iso: string): string {
    const t = iso ? Date.parse(iso) : NaN;
    return Number.isNaN(t) ? '—' : new Date(t).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', hour12: false });
  }
  /** Past its response time and not resolved. */
  public overdue(a: Alert): boolean {
    const t = Date.parse(a.dueAt);
    return a.status !== 'RESOLVED' && !Number.isNaN(t) && t < Date.now();
  }
  public owner(a: Alert): string {
    return a.assignedTo || a.acknowledgedBy || '—';
  }

  // ---- row menu
  public readonly menuFor = signal<string | null>(null);
  public readonly menuPos = signal({ top: 0, left: 0 });
  @HostListener('document:click')
  public closeMenu(): void {
    this.menuFor.set(null);
  }
  public toggleMenu(id: string, e: Event): void {
    e.stopPropagation();
    const r = (e.currentTarget as HTMLElement).getBoundingClientRect();
    this.menuPos.set({ top: r.bottom + 180 > window.innerHeight ? r.top - 4 - 170 : r.bottom + 4, left: Math.max(8, r.right - 192) });
    this.menuFor.update((cur) => (cur === id ? null : id));
  }

  // ---- detail panel
  public readonly openId = signal<string | null>(null);
  public readonly detail = signal<AlertDetail | null>(null);
  public readonly detailLoading = signal(false);
  public readonly detailError = signal('');
  private detailSub?: Subscription;

  public openDetail(a: Alert): void {
    this.menuFor.set(null);
    this.openId.set(a.id);
    this.detail.set({ alert: a, notes: [], history: [] });
    this.loadDetail(a.id);
  }
  private loadDetail(id: string): void {
    this.detailSub?.unsubscribe();
    this.detailLoading.set(true);
    this.detailError.set('');
    this.detailSub = this.api.detail(id).subscribe({
      next: (d) => {
        if (this.openId() !== id) return;
        this.detail.set({ ...d, history: [...d.history].sort((x, y) => Date.parse(y.performedAt) - Date.parse(x.performedAt)) });
        this.detailLoading.set(false);
      },
      error: (e) => {
        this.detailError.set(this.errorText(e));
        this.detailLoading.set(false);
      },
    });
  }
  public closeDetail(): void {
    this.detailSub?.unsubscribe();
    this.openId.set(null);
    this.detail.set(null);
  }
  public historyLine(h: { action: string; fromStatus: string; toStatus: string; oldValue: string; newValue: string }): string {
    const parts = [moduleName(h.action)];
    if (h.fromStatus && h.toStatus && h.fromStatus !== h.toStatus) parts.push(`${moduleName(h.fromStatus)} → ${moduleName(h.toStatus)}`);
    else if (h.oldValue || h.newValue) parts.push(`${h.oldValue || '—'} → ${h.newValue || '—'}`);
    return parts.join(': ');
  }

  // ---- action popup (one form per action)
  public readonly action = signal<{ kind: AlertAction; alert: Alert } | null>(null);
  public readonly actionBusy = signal(false);
  public readonly actionError = signal('');
  public text = '';
  public reason = '';

  public startAction(a: Alert, kind: AlertAction): void {
    this.menuFor.set(null);
    this.text = kind === 'assign' ? a.assignedTo : '';
    this.reason = '';
    this.actionError.set('');
    this.action.set({ kind, alert: a });
  }
  public cancelAction(): void {
    if (!this.actionBusy()) this.action.set(null);
  }
  /** Assign needs an assignee, Add Note a note, Resolve the action taken; Acknowledge needs nothing. */
  public canSubmit(): boolean {
    const k = this.action()?.kind;
    return !this.actionBusy() && (k === 'ack' || !!this.text.trim());
  }
  public submitAction(): void {
    const cur = this.action();
    if (!cur || !this.canSubmit()) return;
    const { kind, alert } = cur;
    const id = alert.id || alert.internalId;
    const text = this.text.trim();
    const call =
      kind === 'ack' ? this.api.acknowledge(id, text) :
      kind === 'assign' ? this.api.assign(id, text) :
      kind === 'resolve' ? this.api.resolve(id, text, this.reason.trim()) :
      this.api.addNote(id, text);
    this.actionBusy.set(true);
    this.actionError.set('');
    (call as any).subscribe({
      next: (r: Alert | AlertDetail) => {
        const raw: Alert = 'alert' in r ? r.alert : r;
        const base: Alert = raw?.id ? { ...alert, ...raw, id: alert.id } : { ...alert };
        const updated: Alert =
          kind === 'ack' ? { ...base, status: 'ACKNOWLEDGED' } :
          kind === 'assign' ? { ...base, assignedTo: base.assignedTo || text } :
          kind === 'resolve' ? { ...base, status: 'RESOLVED' } :
          base;
        this.rows.update((l) => l.map((x) => (x.id === alert.id || (updated.internalId && x.internalId === updated.internalId) ? updated : x)));
        if (this.openId() === alert.id) {
          this.detail.update((d) => (d ? { ...d, alert: updated } : d));
        }
        this.actionBusy.set(false);
        this.action.set(null);
        this.dialogs.say(`${alert.id}: ${this.i18n.translate(DONE_KEY[kind])}`);
        this.loadSummary();
        // A status filter may no longer match the alert: read the page again.
        if (this.status()) this.load();
      },
      error: (e: any) => {
        this.actionBusy.set(false);
        this.actionError.set(this.errorText(e));
      },
    });
  }
}

const DONE_KEY: Record<AlertAction, string> = { ack: 'ALERTS.TOAST_ACKNOWLEDGED', assign: 'ALERTS.TOAST_ASSIGNED', note: 'ALERTS.TOAST_NOTE_ADDED', resolve: 'ALERTS.TOAST_RESOLVED' };
