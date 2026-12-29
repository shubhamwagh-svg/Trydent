import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal, untracked } from '@angular/core';
import { Subscription } from 'rxjs';
import { RouterLink } from '@angular/router';
import { LocalizationService } from 'core/services/localization.service';
import { TranslatePipe } from 'shared/pipes';
import { InventoryApiService, pick, realValue, rowsOf } from 'shared/services/inventory-api.service';
import { PaginationComponent } from 'shared/components/molecules/pagination/pagination.component';
import { RpPageComponent } from 'shared/components/organisms/rp/rp-page.component';
import { RP_UI, RpKpiData } from 'shared/components/organisms/rp/rp-widgets';
import { DwellTier, InventoryDwellService } from '../inventory-dwell.service';
import { DWELL_BUCKETS } from 'shared/utility/dwell-tiers';
import { auditTime, filter, merge } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TaskRealtimeEvents } from 'app/features/tasks/task-realtime-events';

const TIER_ICONS = ['schedule', 'warning_amber', 'hourglass_top', 'event_busy', 'crisis_alert'] as const;
const TIER_TONES = ['green', 'green', 'amber', 'orange', 'red'] as const;

/** Dwell tiers until the summary API answers (then its own labels and day ranges are used). */
const FALLBACK_TIERS: DwellTier[] = DWELL_BUCKETS.map((b) => ({ label: b.label, min: b.min, max: b.max, count: 0, previous: null }));

/** Sort orders GET /inventory/containers takes (sort=). */
export const DWELL_SORTS = [
  { value: 'dwellDesc', label: 'Longest in yard' },
  { value: 'dwellAsc', label: 'Shortest in yard' },
  { value: 'gateInDesc', label: 'Latest gate-in' },
] as const;
type DwellSort = (typeof DWELL_SORTS)[number]['value'];

/** "+95" / "-12" / "" against the previous period. */
const deltaOf = (now: number | undefined, prev: number | null | undefined): string => (now == null || prev == null || now === prev ? '' : `${now > prev ? '+' : ''}${n(now - prev)} vs prev.`);

const n = (v: number): string => v.toLocaleString('en-US');

/** A container is overstaying once it has been in the yard more than this many days (same rule as the Inventory list). */
const OVERSTAY_DAYS = 7;

/** Gated out: a gate-out time, or yardStatus Gate Out. */
const isOut = (x: any) => !!x.gateOutAt || /gate.?out/i.test(String(x.yardStatus ?? ''));
/** GET /inventory/containers rows -> the list rows, as the API sends them (gated-out ones marked `out`). */
const slotOf = (x: any): string => {
  const slot = x.yardSlot ?? x.slot ?? x;
  const code = [realValue(slot?.block), realValue(slot?.row), realValue(slot?.bay), realValue(slot?.tier)].filter(Boolean).join('-');
  return realValue(x.currentLocation ?? x.location) || code || '—';
};
const listRows = (rows: any[]) =>
  rows
    .map((x: any) => ({
      no: realValue(x.containerNo ?? x.containerNumber),
      iso: realValue(x.isoCode),
      location: slotOf(x),
      days: Number(x.daysInYard ?? x.dwellDays ?? 0) || 0,
      size: realValue(x.sizeType),
      status: realValue(x.yardStatus) || realValue(x.status),
      gateIn: String(x.gateInAt ?? ''),
      out: isOut(x),
    }));
/**
 * Screen 07: Dwell Monitoring & Aging Analysis: containers per dwell tier (GET /inventory/dwell/summary, else the gate
 * visits); the change arrows compare with the yard a week ago.
 */
@Component({
  selector: 'app-dwell-monitoring',
  standalone: true,
  imports: [RpPageComponent, RouterLink, PaginationComponent, TranslatePipe, ...RP_UI],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    `
      .dwell-list th, .dwell-list td { text-align: center !important; padding: 10px 14px; white-space: nowrap; }
      .dwell-list th:first-child, .dwell-list td:first-child:not(.ctr) { text-align: left !important; width: 1%; padding-right: 24px; }
      .dwell-list td:first-child:not(.ctr) a, .dwell-list td.loc { font-family: ui-monospace, SFMono-Regular, Menlo, Monaco, Consolas, monospace; }
      .dwell-list td.loc { font-weight: 700; }
    `,
  ],
  template: `
    <rp-page [title]="'INVENTORY.DWELL_MONITORING_TITLE' | translate" [heading]="true">
      <rp-kpis [items]="kpis()" />

      <!-- Containers in the yard (GET /inventory/containers, gated-out stays hidden), 10 per page -->
      <section class="rp-card mt-4 !p-0 overflow-hidden">
        <div class="rp-card-head flex flex-wrap items-center justify-between gap-3 px-4 pt-4">
          <h3 class="rp-card-title">{{ 'INVENTORY.CONTAINERS_IN_YARD' | translate }}</h3>
          <div class="flex flex-wrap items-center gap-2">
            <!-- Search: container no. (sent to the API as search) -->
            <div class="relative flex w-64 items-center">
              <span class="material-icons-outlined pointer-events-none absolute left-3 text-base text-slate-400">search</span>
              <input type="text" [value]="q()" (input)="onSearch($any($event.target).value)" [placeholder]="'INVENTORY.SEARCH_CONTAINER_NO' | translate" [attr.aria-label]="'INVENTORY.SEARCH_CONTAINERS' | translate"
                class="h-9 w-full rounded-xl border border-slate-200 bg-slate-50/70 pl-9 pr-8 text-xs font-medium text-slate-800 outline-none focus:border-brand focus:bg-white focus:ring-2 focus:ring-brand/20 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200" />
              @if (q()) {<button type="button" class="absolute right-2.5 cursor-pointer text-xs text-slate-400 hover:text-slate-600" (click)="onSearch('')" [attr.aria-label]="'INVENTORY.CLEAR_SEARCH' | translate">✕</button>}
            </div>
            <!-- Filter: Dwell (Days): applied to the days in yard of the whole list -->
            <label class="flex items-center gap-1.5 text-xs font-bold" style="color: var(--rp-muted)">{{ 'INVENTORY.DWELL_DAYS' | translate }}
              <select class="h-9 cursor-pointer rounded-xl border px-3 text-xs font-semibold outline-none" [value]="dwellRange()" (change)="setDwell($any($event.target).value)"
                [class]="dwellRange() ? 'border-brand bg-brand/10 text-brand' : 'border-slate-200 bg-white text-slate-700 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200'">
                <option value="">{{ 'COMMON.ALL' | translate }}</option>
                @for (t of tiers(); track t.label) {<option [value]="t.label">{{ 'INVENTORY.N_DAYS_RANGE' | translate:{ range: t.label } }}</option>}
              </select>
            </label>
            <!-- Filter: Status = In Yard (every container in the list) / Overstay (in the yard more than 7 days) -->
            <label class="flex items-center gap-1.5 text-xs font-bold" style="color: var(--rp-muted)">{{ 'COMMON.STATUS' | translate }}
              <select class="h-9 cursor-pointer rounded-xl border px-3 text-xs font-semibold outline-none" [value]="status()" (change)="setStatus($any($event.target).value)"
                [class]="status() ? 'border-brand bg-brand/10 text-brand' : 'border-slate-200 bg-white text-slate-700 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200'">
                <option value="">{{ 'COMMON.ALL' | translate }}</option><option value="In Yard">{{ 'STATUS.IN_YARD' | translate }}</option><option value="Overstay">{{ 'INVENTORY.OVERSTAY_GT_7' | translate }}</option>
              </select>
            </label>
            <!-- Sort, done by the server before paging -->
            <label class="flex items-center gap-1.5 text-xs font-bold" style="color: var(--rp-muted)">{{ 'INVENTORY.SORT' | translate }}
              <select data-dwell-sort class="h-9 cursor-pointer rounded-xl border border-slate-200 bg-white px-3 text-xs font-semibold text-slate-700 outline-none dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200" [value]="sort()" (change)="setSort($any($event.target).value)">
                @for (o of sorts(); track o.value) {<option [value]="o.value">{{ o.label }}</option>}
              </select>
            </label>
            @if (q() || dwellRange() || status()) {
              <button type="button" (click)="onSearch(''); setDwell(''); setStatus('')" class="flex h-9 cursor-pointer items-center gap-1 rounded-xl border border-rose-200 bg-rose-50 px-3 text-xs font-semibold text-rose-700 hover:bg-rose-100">✕ {{ 'COMMON.CLEAR' | translate }}</button>
            }
          </div>
        </div>
        <div class="rp-table-wrap">
          <table class="rp-table dwell-list">
            <thead><tr><th>{{ 'TABLE.CONTAINER_NO' | translate }}</th><th>{{ 'GATE_EVENTS.ISO_CODE' | translate }}</th><th>{{ 'INVENTORY.DWELL_TIME' | translate }}</th><th>{{ 'INVENTORY.CONTAINER_SIZE' | translate }}</th><th>{{ 'TABLE.CURRENT_LOCATION' | translate }}</th><th>{{ 'COMMON.STATUS' | translate }}</th><th>{{ 'TABLE.GATE_IN' | translate }}</th></tr></thead>
            <tbody>
              @for (c of rows(); track c.no + c.gateIn) {
                <tr>
                  <td>@if (c.no) {<a [routerLink]="['/inventory/container', c.no]">{{ c.no }}</a>} @else {—}</td>
                  <td>{{ c.iso || '—' }}</td>
                  <td>{{ c.days }} {{ (c.days === 1 ? 'INVENTORY.DAY' : 'INVENTORY.DAYS') | translate }}</td>
                  <td>{{ c.size ? c.size + ' ft' : '—' }}</td>
                  <td class="loc">{{ c.location }}</td>
                  <td>@if (c.days > overstayDays) {<span class="rp-pill red">{{ 'INVENTORY.OVERSTAY' | translate }}</span>} @else {<span class="rp-pill green">{{ c.status || ('STATUS.IN_YARD' | translate) }}</span>}</td>
                  <td>{{ fmt(c.gateIn) }}</td>
                </tr>
              } @empty {
                <tr><td colspan="7" class="ctr">{{ listLoading() ? ('INVENTORY.LOADING_CONTAINERS' | translate) : listError() || ((q() || dwellRange() || status() ? 'INVENTORY.NO_MATCH_FILTER' : 'INVENTORY.NO_CONTAINERS_IN_YARD') | translate) }}</td></tr>
              }
            </tbody>
          </table>
        </div>
        <app-pagination [totalItems]="total()" [currentPage]="page()" [pageSize]="pageSize()" [pageSizeOptions]="[10, 30, 50, 100]"
          [itemLabel]="'COMMON.CONTAINERS' | translate" (pageChange)="page.set($event)" (pageSizeChange)="pageSize.set($event); page.set(1)" />
      </section>
    </rp-page>
  `,
})
export class DwellMonitoringComponent {
  private readonly dwell = inject(InventoryDwellService);
  private readonly api = inject(InventoryApiService);
  private readonly i18n = inject(LocalizationService);

  // ---- Containers In Yard list: GET /inventory/containers?page=&pageSize= (+ search); with a Dwell / Overstay filter every page, filtered here.
  public readonly page = signal(1);
  public readonly pageSize = signal(10);
  /** Search text (container no.) and the Dwell (Days) range ('' = all); both go to the API. */
  public readonly q = signal('');
  private readonly query = signal(''); // q, debounced
  public readonly dwellRange = signal('');
  /** The summary API's tiers (labels and day ranges), so a card count equals the list filtered by that tier. */
  public readonly tiers = computed<DwellTier[]>(() => this.dwell.apiTiers()?.tiers ?? FALLBACK_TIERS);
  public readonly sorts = computed(() => [
    { value: 'dwellDesc' as const, label: this.i18n.translate('INVENTORY.SORT_LONGEST_IN_YARD') },
    { value: 'dwellAsc' as const, label: this.i18n.translate('INVENTORY.SORT_SHORTEST_IN_YARD') },
    { value: 'gateInDesc' as const, label: this.i18n.translate('INVENTORY.SORT_LATEST_GATE_IN') },
  ]);
  public readonly sort = signal<DwellSort>('dwellDesc');
  public setSort(v: string): void {
    this.sort.set(DWELL_SORTS.some((o) => o.value === v) ? (v as DwellSort) : 'dwellDesc');
    this.page.set(1);
  }
  private searchTimer?: ReturnType<typeof setTimeout>;
  public onSearch(v: string): void {
    this.q.set(v);
    clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => { this.query.set(v.trim()); this.page.set(1); }, v ? 300 : 0);
  }
  /** Status filter: '' = all, 'In Yard', 'Overstay' (in the yard more than OVERSTAY_DAYS). */
  public readonly status = signal<'' | 'In Yard' | 'Overstay'>('');
  public readonly overstayDays = OVERSTAY_DAYS;
  public setStatus(v: string): void {
    this.status.set(v === 'In Yard' || v === 'Overstay' ? v : '');
    this.page.set(1);
  }
  public setDwell(v: string): void {
    this.dwellRange.set(this.tiers().some((t) => t.label === v) ? v : '');
    this.page.set(1);
  }
  public readonly rows = signal<ReturnType<typeof listRows>>([]);
  public readonly total = signal(0);
  public readonly listLoading = signal(false);
  public readonly listError = signal('');
  private readonly liveTick = signal(0);
  private lastLive = 0;
  private listSub?: Subscription;
  public readonly fmt = (iso: string) => {
    const d = new Date(iso);
    return iso && !isNaN(d.getTime()) ? d.toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', hour12: false }).replace(',', '') : '—';
  };

  constructor() {
    this.dwell.connect();
    const liveEvents = inject(TaskRealtimeEvents);
    merge(liveEvents.gateEvents$, liveEvents.invalidations$)
      .pipe(
        auditTime(250),
        filter((e) => liveEvents.isCurrent(e)),
        takeUntilDestroyed(),
      )
      .subscribe(() => this.liveTick.update((n) => n + 1));
    effect(() => {
      const page = this.page();
      const pageSize = this.pageSize();
      const search = this.query();
      const query = this.listQuery();
      const liveTick = this.liveTick();
      untracked(() => {
        const quiet = liveTick !== this.lastLive;
        this.lastLive = liveTick;
        this.listSub?.unsubscribe();
        if (!quiet) {
          this.listLoading.set(true);
          this.listError.set('');
        }
        const fail = () => {
          if (!quiet) {
            this.rows.set([]);
            this.listError.set(this.i18n.translate('INVENTORY.LOAD_ERROR'));
          }
          this.listLoading.set(false);
        };
        // One call per page: GET /inventory/containers?page=N&pageSize=10 with search, yardStatus (In Yard + Overstay, or
        // Overstay only), dwellMin / dwellMax and sort, all applied by the server before paging, so total is the filtered
        // count and every page is full.
        this.listSub = this.api.containers({ page, pageSize, ...(search ? { search } : {}), ...query }).subscribe({
          next: (r) => {
            const items = listRows(rowsOf(r)).filter((c) => !c.out); // in the yard only
            this.rows.set(items);
            this.total.set(Number(pick(r, 'total', 'totalCount') ?? items.length) || 0);
            this.listLoading.set(false);
          },
          error: fail,
        });
      });
    });
    inject(DestroyRef).onDestroy(() => this.listSub?.unsubscribe());
  }

  /**
   * Dwell cards: GET /inventory/dwell/summary (one call). The gate visits are not loaded here any more (that was every
   * visit page, 200 at a time, only for a fallback count and the "vs last week" arrows).
   */
  public readonly kpis = computed<RpKpiData[]>(() => {
    const api = this.dwell.apiTiers();
    const v = (x: number | undefined) => (api && x != null ? n(x) : '—');
    // More containers in the long tiers is bad; in the short ones it is just traffic.
    const tone = (i: number, now?: number, prev?: number | null): RpKpiData['deltaTone'] => (now == null || prev == null || now === prev || i < 2 ? 'flat' : now > prev ? 'bad' : 'good');
    return [
      { label: this.i18n.translate('INVENTORY.TOTAL_CONTAINERS'), value: v(api?.total), icon: 'inventory_2', tone: 'blue', delta: api?.avgDays != null ? this.i18n.translate('INVENTORY.AVG_DAYS_IN_YARD', { days: api.avgDays }) : deltaOf(api?.total, api?.previousTotal), deltaTone: 'flat' },
      ...this.tiers().map((t, i) => ({ label: this.i18n.translate('INVENTORY.N_DAYS_RANGE', { range: t.label }), value: v(api?.counts[i]), icon: TIER_ICONS[i], tone: TIER_TONES[i], delta: deltaOf(api?.counts[i], t.previous), deltaTone: tone(i, api?.counts[i], t.previous) }) satisfies RpKpiData),
    ];
  });

  /** The list filters as GET /inventory/containers takes them. */
  public readonly listQuery = computed(() => {
    const tier = this.tiers().find((t) => t.label === this.dwellRange());
    return {
      yardStatus: this.status() === 'Overstay' ? 'Overstay' : ['In Yard', 'Overstay'],
      ...(tier ? { dwellMin: tier.min, ...(Number.isFinite(tier.max) ? { dwellMax: tier.max } : {}) } : {}),
      sort: this.sort(),
    };
  });
}
