import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { EMPTY, Observable, Subscription, catchError, expand, forkJoin, from as each, map, mergeMap, of, reduce, shareReplay, switchMap } from 'rxjs';
import { LiveRefreshService } from 'core/services/live-refresh.service';
import { TranslatePipe } from 'shared/pipes';
import { AlertTriggersApi, AlertRule, groupByModule, mergeWithCatalog } from '../../../admin/alert-triggers/alert-triggers.api';
import { Alert, AlertLevel, AlertPage, AlertsApi } from '../../alerts.api';
import { AlertsGridComponent, LEVEL_KEY } from '../alerts-grid/alerts-grid.component';

type Range = '24h' | '7d' | '30d' | 'all';
const RANGE_MS: Record<Range, number> = { '24h': 864e5, '7d': 7 * 864e5, '30d': 30 * 864e5, all: 0 };
/** Up to 5 pages of 200 the alerts are read and counted here; with more, the server gives each type its total. */
const PAGE = 200;
const MAX_PAGES = 5;

export interface TypeCount {
  total: number;
  open: number;
}

/** Counts per alert type (code) from a list of alerts; open = not resolved. */
export function countByType(alerts: Pick<Alert, 'code' | 'status'>[]): Record<string, TypeCount> {
  const out: Record<string, TypeCount> = {};
  for (const a of alerts) {
    const c = (out[a.code] ??= { total: 0, open: 0 });
    c.total++;
    if (a.status !== 'RESOLVED') c.open++;
  }
  return out;
}

const LEVEL_DOT: Record<string, string> = { CRITICAL: 'bg-rose-600', HIGH: 'bg-orange-500', MEDIUM: 'bg-amber-400', LOW: 'bg-sky-500' };

/**
 * Alerts > Alert Types: every alert type of the alerts doc (with the server's rules), by module, with how many alerts
 * of each were raised in the time range (and how many are still open). A type opens its alerts: the Alerts list
 * filtered by that code on the server, with the same detail and actions.
 */
@Component({
  selector: 'app-alert-types',
  standalone: true,
  imports: [TranslatePipe, AlertsGridComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="grid w-full gap-4 pt-1 lg:grid-cols-[320px_1fr]">
      <!-- Types by module -->
      <aside class="rounded-xl border border-slate-200 bg-white dark:border-slate-800 dark:bg-[#111a2e]" data-types>
        <div class="flex flex-wrap items-center gap-2 border-b border-slate-100 px-3 py-3 dark:border-slate-800">
          <input type="search" class="h-9 min-w-0 flex-1 rounded-xl border border-slate-200 bg-slate-50/70 px-3 text-xs dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200"
            [placeholder]="'ALERTS.SEARCH_TYPES' | translate" [attr.aria-label]="'ALERTS.SEARCH_TYPES' | translate" [value]="q()" (input)="q.set($any($event.target).value)" data-types-search />
          <select class="h-9 cursor-pointer rounded-xl border border-slate-200 bg-white px-2 text-xs dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200" [attr.aria-label]="'ALERTS.TIME_RANGE' | translate" [value]="range()" (change)="setRange($any($event.target).value)" data-types-range>
            @for (r of ranges; track r.id) {<option [value]="r.id" [selected]="r.id === range()">{{ r.label | translate }}</option>}
          </select>
          <label class="flex cursor-pointer items-center gap-1.5 text-[11px] font-semibold text-slate-500">
            <input type="checkbox" [checked]="onlyRaised()" (change)="onlyRaised.set($any($event.target).checked)" data-types-raised /> {{ 'ALERTS.ONLY_RAISED' | translate }}
          </label>
        </div>
        @if (countError()) {<p class="px-3 pt-2 text-[11px] font-semibold text-rose-600" data-types-error>{{ 'ALERTS.COUNTS_ERROR' | translate }}</p>}
        <div class="max-h-[calc(100vh-220px)] overflow-y-auto p-2">
          <button type="button" (click)="select('')" class="mb-1 flex w-full cursor-pointer items-center justify-between rounded-lg px-3 py-2 text-left text-xs font-bold"
            [class]="!selected() ? 'bg-brand/10 text-brand' : 'text-slate-700 hover:bg-slate-50 dark:text-slate-200 dark:hover:bg-slate-800'">
            <span>{{ 'ALERTS.ALL_TYPES' | translate }}</span><span>{{ counting() ? '…' : allTotal() }}</span>
          </button>
          @for (g of groups(); track g.module) {
            <div class="mt-2 px-3 pb-1 text-[10.5px] font-bold text-slate-400">{{ g.label }}</div>
            @for (t of g.rules; track t.code) {
              <button type="button" (click)="select(t.code)" [attr.aria-pressed]="selected() === t.code" data-type
                class="flex w-full cursor-pointer items-center gap-2 rounded-lg px-3 py-2 text-left text-xs"
                [class]="selected() === t.code ? 'bg-brand/10 text-brand' : 'text-slate-700 hover:bg-slate-50 dark:text-slate-200 dark:hover:bg-slate-800'">
                <span class="h-2 w-2 shrink-0 rounded-full" [class]="dot(t.level)" [title]="levelKey(t.level) | translate"></span>
                <span class="min-w-0 flex-1 truncate font-semibold" [title]="t.title">{{ t.title }}</span>
                @if (count(t.code).open) {<span class="rounded-full bg-rose-50 px-1.5 text-[10px] font-bold text-rose-600" [title]="'ALERTS.STATUS_OPEN' | translate">{{ count(t.code).open }}</span>}
                <span class="w-7 text-right font-bold" [class.text-slate-300]="!count(t.code).total">{{ counting() ? '…' : count(t.code).total }}</span>
              </button>
            }
          } @empty {
            <p class="px-3 py-6 text-center text-xs text-slate-400">{{ 'ALERTS.NO_TYPES' | translate }}</p>
          }
        </div>
      </aside>

      <!-- The open type's alerts -->
      <section class="min-w-0">
        <div class="mb-1 flex items-center gap-2">
          @if (selectedRule(); as r) {
            <span class="h-2.5 w-2.5 rounded-full" [class]="dot(r.level)"></span>
            <h2 class="text-lg font-extrabold text-[#0f2851] dark:text-white" data-type-title>{{ r.title }}</h2>
            <span class="font-mono text-[11px] text-slate-400">{{ r.code }}</span>
          } @else {
            <h2 class="text-lg font-extrabold text-[#0f2851] dark:text-white" data-type-title>{{ 'ALERTS.ALL_TYPES' | translate }}</h2>
          }
        </div>
        @if (selectedRule()?.raiseWhen) {<p class="mb-2 text-xs text-slate-500">{{ selectedRule()!.raiseWhen }}</p>}
        <app-alerts-grid [code]="selected()" [showCounts]="false" />
      </section>
    </div>
  `,
})
export class AlertTypesComponent {
  private readonly api = inject(AlertsApi);
  private readonly rulesApi = inject(AlertTriggersApi);

  public readonly ranges: { id: Range; label: string }[] = [
    { id: '24h', label: 'ALERTS.RANGE_24H' },
    { id: '7d', label: 'ALERTS.RANGE_7D' },
    { id: '30d', label: 'ALERTS.RANGE_30D' },
    { id: 'all', label: 'ALERTS.RANGE_ALL' },
  ];
  public readonly q = signal('');
  public readonly range = signal<Range>('7d');
  public readonly onlyRaised = signal(false);
  public readonly selected = signal('');

  /** Every type: the alerts doc's list with the server's rules on top (types not built yet left out). */
  private readonly rules = signal<AlertRule[]>(mergeWithCatalog([]));
  private readonly counts = signal<Record<string, TypeCount>>({});
  public readonly counting = signal(false);
  public readonly countError = signal(false);
  /** Every alert of the range. */
  public readonly allTotal = signal(0);
  private sub?: Subscription;
  private readonly rules$ = this.rulesApi.list().pipe(catchError(() => of([])), map((server) => mergeWithCatalog(server)), shareReplay(1));

  constructor() {
    this.rules$.subscribe((r) => this.rules.set(r));
    inject(DestroyRef).onDestroy(() => this.sub?.unsubscribe());
    this.loadCounts();
    inject(LiveRefreshService)
      .watch()
      .subscribe((t) => {
        if (!t.yardOnly) this.loadCounts();
      });
  }

  public setRange(r: Range): void {
    this.range.set(r);
    this.loadCounts();
  }

  /** Exact counts per type for the range via single aggregated endpoint, with page fallback for older backends. */
  public loadCounts(): void {
    this.sub?.unsubscribe();
    this.counting.set(true);
    this.countError.set(false);
    const ms = RANGE_MS[this.range()];
    const from = ms ? new Date(Date.now() - ms).toISOString() : undefined;
    const page = (p: number) => this.api.list({ page: p, pageSize: PAGE, from });
    const fallback$ = page(1).pipe(
      switchMap((first) => {
        const counts$ = first.total > PAGE * MAX_PAGES ? this.countOnServer(first.items, from) : this.countPages(first, page);
        return counts$.pipe(map((counts) => ({ counts, total: first.total })));
      }),
    );
    this.sub = this.api
      .byCode(from)
      .pipe(
        map((rows) => {
          const counts: Record<string, TypeCount> = {};
          let total = 0;
          for (const r of rows) {
            if (!r.code) continue;
            counts[r.code] = { total: r.total, open: r.open };
            total += r.total;
          }
          return { counts, total };
        }),
        catchError(() => fallback$),
      )
      .subscribe({
        next: ({ counts, total }) => {
          this.counts.set(counts);
          this.allTotal.set(total);
          this.counting.set(false);
        },
        error: () => {
          this.counts.set({});
          this.allTotal.set(0);
          this.countError.set(true);
          this.counting.set(false);
        },
      });
  }

  /** Reads the other pages and counts them. */
  private countPages(first: AlertPage, page: (p: number) => Observable<AlertPage>): Observable<Record<string, TypeCount>> {
    let p = 1;
    return of(first).pipe(
      expand((r) => (r.items.length && p * PAGE < first.total ? page(++p) : EMPTY)),
      reduce((all, r) => [...all, ...r.items], [] as Alert[]),
      map(countByType),
    );
  }

  /**
   * Each type's total and resolved total, 6 types at a time: no alerts are read, so it is exact for any number.
   * ponytail: two small calls per raised type; use a byCode of GET /alerts/summary when the server has one.
   */
  private countOnServer(newest: Alert[], from?: string): Observable<Record<string, TypeCount>> {
    return this.rules$.pipe(
      switchMap((rules) => each(new Set([...rules.map((r) => r.code), ...newest.map((a) => a.code)].filter(Boolean)))),
      mergeMap(
        (code) =>
          this.api.count({ code, from }).pipe(
            switchMap((total) => (total ? forkJoin({ total: of(total), resolved: this.api.count({ code, from, status: 'RESOLVED' }) }) : of({ total, resolved: 0 }))),
            map(({ total, resolved }) => ({ code, total, open: total - resolved })),
          ),
        6,
      ),
      reduce((all, c) => (c.total ? { ...all, [c.code]: { total: c.total, open: c.open } } : all), {} as Record<string, TypeCount>),
    );
  }

  public count(code: string): TypeCount {
    return this.counts()[code] ?? { total: 0, open: 0 };
  }

  /** Types by module; alert codes the server raised but no rule names are added as their own type. */
  public readonly groups = computed(() => {
    const q = this.q().trim().toLowerCase();
    const known = new Set(this.rules().map((r) => r.code));
    const extra: AlertRule[] = Object.keys(this.counts())
      .filter((c) => c && !known.has(c))
      .map((code) => ({ code, module: 'OTHER', title: code.replace(/_/g, ' ').toLowerCase().replace(/^\w/, (x) => x.toUpperCase()), raiseWhen: '', action: '', level: '', enabled: true, recipients: [], isFutureModule: false, notifyRoles: null, updatedBy: null, updatedAt: null }));
    const list = [...this.rules(), ...extra].filter(
      (r) => (!q || r.title.toLowerCase().includes(q) || r.code.toLowerCase().includes(q)) && (!this.onlyRaised() || this.count(r.code).total > 0),
    );
    return groupByModule(list);
  });

  public readonly selectedRule = computed(() => this.groups().flatMap((g) => g.rules).find((r) => r.code === this.selected()) ?? null);

  public select(code: string): void {
    this.selected.set(code);
  }
  public dot(level: string): string {
    return LEVEL_DOT[level?.toUpperCase()] ?? 'bg-slate-300';
  }
  public levelKey(level: string): string {
    return LEVEL_KEY[(level?.toUpperCase() || 'LOW') as AlertLevel] ?? 'ALERTS.SEVERITY_LOW';
  }
}
