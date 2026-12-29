import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { EMPTY, Observable, catchError, concatMap, debounce, defer, expand, filter, finalize, forkJoin, map, merge, of, reduce, shareReplay, switchMap, tap, timer } from 'rxjs';
import { LiveRefreshService } from 'app/core/services/live-refresh.service';
import type { OpTab } from 'app/features/operator/operator.store';
import { TaskApi, TaskQuery, statusIn, statusOut } from 'app/features/tasks/task-api';
import { PRIORITIES, TStatus, Task, apiError, taskLines, typeName } from 'app/features/tasks/task-store';
import { slotLabel } from 'app/features/yard-map/yard-map.service';
import { LocalizationService } from 'app/core/services/localization.service';
import { DateRangePickerComponent } from 'shared/components/molecules/date-picker/date-range-picker.component';
import { TimeRangePickerComponent, filterWindow } from 'shared/components/molecules/date-picker/time-range-picker.component';
import { PaginationComponent } from 'shared/components/molecules/pagination/pagination.component';
import { downloadCsv, downloadExcel } from 'shared/components/organisms/rp/rp-export';
import { RpExportFormat, RpPageComponent } from 'shared/components/organisms/rp/rp-page.component';
import { TranslatePipe } from 'shared/pipes';

const TABS: { key: OpTab; label: string; icon: string }[] = [
  { key: 'all', label: 'TASKS.ALL_TASKS', icon: 'format_list_numbered' },
  { key: 'unassigned', label: 'TASKS.STATUS_UNASSIGNED', icon: 'assignment_late' },
  { key: 'assigned', label: 'TASKS.STATUS_IN_PROGRESS', icon: 'pending_actions' }, // the operator's Assigned tab: every open task past Unassigned
  { key: 'review', label: 'TASKS.STATUS_REVIEW', icon: 'rate_review' },
  { key: 'completed', label: 'TASKS.STATUS_COMPLETED', icon: 'task_alt' },
];
/** Statuses of each tab (the operator's rule: Assigned = every open status past Unassigned); All = no status. */
const TAB_STATUSES: Record<Exclude<OpTab, 'all'>, TStatus[]> = {
  unassigned: ['Unassigned'],
  assigned: ['In Progress', 'Arrived at Pickup', 'Pickup Done', 'Waiting', 'On Hold', 'Assigned', 'Failed'],
  review: ['Review'],
  completed: ['Completed'],
};
const statusesOf = (tab: OpTab): TStatus[] => (tab === 'all' ? [] : TAB_STATUSES[tab]);
const TYPES = ['Drop', 'Pickup', 'Rehandle', 'Empty'];
/** The server's page limit (export and date range reads). */
const MAX_PAGE = 100;
type Counts = Partial<Record<TStatus, number>>;
const sum = (c: Counts, statuses: TStatus[]): number => statuses.reduce((n, s) => n + (c[s] ?? 0), 0);
const countOf = (c: Counts, tab: OpTab): number => (tab === 'all' ? Object.values(c).reduce((a, b) => a + b, 0) : sum(c, statusesOf(tab)));
/** Last changed first. */
const byUpdated = (a: Task, b: Task): number => (b.updated ?? 0) - (a.updated ?? 0);
const inTab = (t: Task, tab: OpTab): boolean => tab === 'all' || statusesOf(tab).includes(t.status);
const HEADERS = [
  'TASKS.COL_TASK_ID', 'COMMON.STATUS', 'TASKS.CASCADING', 'COMMON.CONTAINER_NO', 'COMMON.TYPE', 'TASKS.PRIORITY', 'TASKS.SOURCE', 'TASKS.DESTINATION',
  'TASKS.EQUIPMENT', 'TABLE.OPERATOR', 'TASKS.DUE_TIME', 'TASKS.SLA', 'COMMON.CREATED', 'REPORTS.COMPLETED_ON',
];
const STATUS_TONE: Record<string, string> = { Unassigned: 'gray', Assigned: 'blue', 'Arrived at Pickup': 'amber', 'In Progress': 'amber', 'Pickup Done': 'blue', Waiting: 'gray', 'On Hold': 'red', Review: 'blue', Completed: 'green', Failed: 'red' };
const fmt = (ms?: number): string =>
  ms ? new Date(ms).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', hour12: false }).replace(',', '') : '—';

type Line = ReturnType<typeof taskLines>[number];

/**
 * Task Operations > Task List: every operator's tasks in the Stacker Operator's tabs, one row per container's latest task,
 * a cascading task's Sub tasks under its Main. Only the page on screen is read (GET /tasks?view=latest&page&pageSize, with
 * the tab's status); the tab counts come from GET /tasks/summary.
 *
 * ponytail: three gaps in the API are bridged here; drop each when GET /tasks gets it.
 * - one `status` per call: an In Progress page is put together from its statuses (`joined`);
 * - no created date filter: with a date / time range the newest tasks are read back to its start (`created`);
 * - GET /tasks/export stops at 100 tasks: Export reads every page of the open tab and builds the file here.
 */
@Component({
  selector: 'app-report-task-operations',
  standalone: true,
  imports: [RpPageComponent, DateRangePickerComponent, TimeRangePickerComponent, PaginationComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    `
      .tabs { display: flex; flex-wrap: wrap; gap: 8px; }
      .tabs button { display: inline-flex; align-items: center; gap: 6px; height: 38px; padding: 0 14px; border: 1px solid #cbd5e1; border-radius: 10px; background: #fff; color: #334155; font-size: 13px; font-weight: 700; cursor: pointer; }
      .tabs button.on { border-color: #1d4ed8; background: #1d4ed8; color: #fff; }
      .tabs .material-icons { font-size: 18px; }
      :host-context(.dark) .tabs button:not(.on) { border-color: #334155; background: #111a2e; color: #e2e8f0; }
      th, td { border: 1px solid #e2e8f0; padding: 9px 12px; white-space: nowrap; }
      :host-context(.dark) th, :host-context(.dark) td { border-color: #334155; }
    `,
  ],
  template: `
    <rp-page [title]="'REPORTS.TAB_TASK_LIST' | translate" [exportable]="true" [exportFormats]="true" (exported)="export('csv')" (exportedFormat)="export($event)">
      <ng-container filters>
        <div class="w-56"><app-date-range-picker [placeholder]="'REPORTS.CREATED_DATES' | translate" [from]="from()" [to]="to()" (fromChange)="put(from, $event)" (toChange)="put(to, $event)" /></div>
        <div class="w-48"><app-time-range-picker [placeholder]="'REPORTS.CREATED_TIMES' | translate" [from]="timeFrom()" [to]="timeTo()" (fromChange)="put(timeFrom, $event)" (toChange)="put(timeTo, $event)" /></div>
        <input type="search" class="rp-input" [value]="q()" (input)="set(q, $event)" [placeholder]="'OPERATOR.SEARCH_TASKS_PLACEHOLDER' | translate" [attr.aria-label]="'OPERATOR.SEARCH_TASKS_ARIA' | translate" />
        <select class="rp-select" [value]="type()" (change)="set(type, $event)" [attr.aria-label]="'TASKS.TASK_TYPE' | translate">
          <option value="">{{ 'TASKS.TASK_TYPE' | translate }}: {{ 'COMMON.ALL' | translate }}</option>@for (t of types; track t) {<option [value]="t">{{ typeName(t) }}</option>}
        </select>
        <select class="rp-select" [value]="priority()" (change)="set(priority, $event)" [attr.aria-label]="'TASKS.PRIORITY' | translate">
          <option value="">{{ 'TASKS.PRIORITY' | translate }}: {{ 'COMMON.ALL' | translate }}</option>@for (p of priorities; track p) {<option [value]="p">{{ priorityKey(p) | translate }}</option>}
        </select>
        @if (q() || type() || priority() || from() || timeFrom() || timeTo()) {<button type="button" class="rp-btn" (click)="clear()">✕ {{ 'COMMON.CLEAR' | translate }}</button>}
        <button type="button" class="rp-btn" (click)="refresh()"><span class="material-icons text-base" [class.animate-spin]="loading()">refresh</span> {{ 'COMMON.REFRESH' | translate }}</button>
      </ng-container>

      @if (exporting()) {<p role="status" class="text-sm font-semibold text-slate-600 dark:text-slate-300">{{ 'REPORTS.EXPORTING' | translate }}</p>}
      @if (exportError()) {<p role="alert" class="text-sm font-semibold text-red-600">{{ exportError() }}</p>}

      <div class="tabs" role="tablist">
        @for (b of tabs; track b.key) {
          <button type="button" role="tab" [class.on]="tab() === b.key" [attr.aria-selected]="tab() === b.key" (click)="open(b.key)">
            <span class="material-icons">{{ b.icon }}</span>{{ b.label | translate }} ({{ count(b.key) }})
          </button>
        }
      </div>

      <section class="rp-card" style="padding: 0; overflow: hidden">
        @if (error()) {<p role="alert" class="px-4 py-3 text-sm font-semibold text-red-600">{{ error() }}</p>}
        <div class="overflow-x-auto">
          <table class="w-full text-left text-[13px] text-slate-800 dark:text-slate-200">
            <thead class="bg-slate-100 font-bold text-[#0f2851] dark:bg-slate-800/60 dark:text-slate-100">
              <tr>@for (h of headers; track h) {<th>{{ h | translate }}</th>}</tr>
            </thead>
            <tbody>
              @for (l of lines(); track l.t.id) {
                @let t = l.t;
                <tr>
                  <td class="font-bold text-blue-700 dark:text-sky-400">{{ t.id }}</td>
                  <td><span [class]="'rp-pill ' + tone[t.status]">{{ statusKey(t.status) | translate }}</span></td>
                  <td class="font-semibold">{{ l.role || '—' }}</td>
                  <td class="font-mono font-bold">{{ t.container || '—' }}</td>
                  <td>{{ typeName(t.type) }}</td>
                  <td>{{ priorityKey(t.priority) | translate }}</td>
                  <td>{{ slot(t.source, t.containerSize) || '—' }}</td>
                  <td>{{ slot(t.dest, t.containerSize) || '—' }}</td>
                  <td>{{ t.equipment || '—' }}</td>
                  <td>{{ t.operator }}</td>
                  <td>{{ fmt(t.due) }}</td>
                  <td class="font-semibold" [class]="t.sla === 'Overdue' ? 'text-red-600' : t.sla === 'At Risk' ? 'text-amber-700' : 'text-emerald-600'">{{ slaKey(t.sla) | translate }}</td>
                  <td>{{ fmt(t.created) }}</td>
                  <td>{{ fmt(t.completedAt) }}</td>
                </tr>
              } @empty {
                <tr><td [attr.colspan]="headers.length" class="text-center text-slate-500" style="padding: 48px 12px">{{ (loading() ? 'REPORTS.LOADING_TASKS' : 'OPERATOR.NO_TASKS_MATCH') | translate }}</td></tr>
              }
            </tbody>
          </table>
        </div>
        <app-pagination [totalItems]="total()" [currentPage]="page()" [pageSize]="pageSize()" [pageSizeOptions]="[10, 30, 50, 100]"
          [itemLabel]="'TASKS.ITEMS_LABEL' | translate" (pageChange)="page.set($event)" (pageSizeChange)="pageSize.set($event); page.set(1)" />
      </section>
    </rp-page>
  `,
})
export class TaskOperationsComponent {
  private readonly api = inject(TaskApi);
  private readonly destroyRef = inject(DestroyRef);
  private readonly i18n = inject(LocalizationService);
  readonly tabs = TABS;
  readonly types = TYPES;
  readonly priorities = PRIORITIES;
  readonly headers = HEADERS;
  readonly tone = STATUS_TONE;
  readonly typeName = typeName;
  readonly slot = slotLabel;
  readonly fmt = fmt;

  readonly tab = signal<OpTab>('all');
  readonly q = signal('');
  readonly type = signal('');
  readonly priority = signal('');
  /** Created date range (yyyy-mm-dd) and time range (HH:mm), '' = any. From time on the first day, To time on the last. */
  readonly from = signal('');
  readonly to = signal('');
  readonly timeFrom = signal('');
  readonly timeTo = signal('');
  readonly exporting = signal(false);
  readonly exportError = signal('');
  readonly page = signal(1);
  readonly pageSize = signal(30);

  readonly loading = signal(true);
  readonly error = signal('');
  /** The tasks of the page on screen, and how many the open tab has. */
  readonly rows = signal<Task[]>([]);
  readonly total = signal(0);
  /** Tasks per status for the filters (null while unknown). */
  readonly counts = signal<Counts | null>(null);
  readonly lines = computed<Line[]>(() => taskLines(this.rows()));
  /** Bumped by Refresh and by live task events. */
  private readonly tick = signal(0);

  private readonly window = computed(() => filterWindow({ rangeFrom: this.from(), rangeTo: this.to(), timeFrom: this.timeFrom(), timeTo: this.timeTo() }));
  private readonly query = computed<TaskQuery>(() => ({
    view: 'latest', sort: '-updatedAt', // last changed first, as the Task List: a task just completed is on top
    q: this.q().trim() || undefined, type: this.type().toUpperCase() || undefined, priority: this.priority().toUpperCase() || undefined,
  }));
  private readonly request = computed(() => ({ tab: this.tab(), page: this.page(), size: this.pageSize(), query: this.query(), window: this.window(), tick: this.tick() }));

  constructor() {
    let q = '';
    let at = '';
    toObservable(this.request)
      .pipe(
        tap(() => this.loading.set(true)),
        // Typing and picking a range wait a moment; a tab or page click loads at once.
        debounce((r) => {
          const now = JSON.stringify(r.window);
          const typed = (r.query.q ?? '') !== q || now !== at;
          [q, at] = [r.query.q ?? '', now];
          return timer(typed ? 300 : 0);
        }),
        switchMap((r) => this.load(r)),
        takeUntilDestroyed(),
      )
      .subscribe();
    // New and changed tasks show without Refresh; the 30 s timer and yard-only events do not reload (as on the Task List).
    inject(LiveRefreshService)
      .watch()
      .pipe(filter((t) => !t.timer && !t.yardOnly))
      .subscribe(() => this.refresh());
  }

  refresh(): void {
    this.tick.update((n) => n + 1);
  }
  /** A tab's count, '…' while loading, '—' when the server did not give it. */
  count(tab: OpTab): string | number {
    const c = this.counts();
    return c ? countOf(c, tab) : this.loading() ? '…' : '—';
  }

  /** The page on screen and the tab counts. Paging and switching tabs reuse the counts / the date range already read. */
  private load(r: ReturnType<typeof this.request>): Observable<unknown> {
    const dated = r.window.start != null || r.window.end != null;
    const key = JSON.stringify([r.query, r.window, r.tick]);
    const start = (r.page - 1) * r.size;
    let page$: Observable<{ items: Task[]; total: number }>;
    let counts$: Observable<Counts>;
    if (dated) {
      const list = this.cached('created', key, () => this.created(r.query, r.window));
      counts$ = list.pipe(map((l) => l.reduce<Counts>((c, t) => ({ ...c, [t.status]: (c[t.status] ?? 0) + 1 }), {})));
      page$ = list.pipe(map((l) => l.filter((t) => inTab(t, r.tab))), map((l) => ({ items: l.slice(start, start + r.size), total: l.length })));
    } else {
      counts$ = this.cached('counts', key, () => this.countAll(r.query));
      const statuses = statusesOf(r.tab);
      page$ =
        statuses.length > 1
          ? counts$.pipe(switchMap((c) => this.joined(r.query, statuses, c, start, r.size)))
          : this.api.listPage({ ...r.query, status: statuses[0] && statusOut(statuses[0]), page: r.page, pageSize: r.size });
    }
    return merge(
      counts$.pipe(tap((c) => this.counts.set(c)), catchError(() => (this.counts.set(null), EMPTY))),
      page$.pipe(
        tap(({ items, total }) => {
          this.rows.set(items);
          this.total.set(total);
          this.error.set('');
          this.loading.set(false);
          // The last page emptied meanwhile (its tasks moved to another tab): show the page that is last now.
          if (!items.length && total && r.page > 1) this.page.set(Math.max(1, Math.min(r.page - 1, Math.ceil(total / r.size))));
        }),
        catchError((e) => {
          this.error.set(apiError(e, this.i18n.translate('REPORTS.TASKS_LOAD_ERROR')));
          this.loading.set(false);
          return EMPTY;
        }),
      ),
    );
  }

  private readonly cache: Record<string, { key: string; value: Observable<unknown> }> = {};
  /** The last answer of `slot` while `key` (filters, range, refresh) is the same. */
  private cached<T>(slot: string, key: string, read: () => Observable<T>): Observable<T> {
    if (this.cache[slot]?.key !== key) this.cache[slot] = { key, value: defer(read).pipe(tap({ error: () => delete this.cache[slot] }), shareReplay({ bufferSize: 1, refCount: false })) };
    return this.cache[slot].value as Observable<T>;
  }

  /** Tasks per status: GET /tasks/summary. It has no search, so with one each status in use is asked for its total (1 row). */
  private countAll(query: TaskQuery): Observable<Counts> {
    return this.api.summary('latest', { type: query.type, priority: query.priority }).pipe(
      map((s) => {
        const by = (s?.byStatus ?? s?.ByStatus) as Record<string, number> | undefined;
        if (!by) throw new Error('no byStatus');
        return Object.fromEntries(Object.entries(by).map(([k, n]) => [statusIn(k), Number(n) || 0])) as Counts;
      }),
      switchMap((c) => {
        const used = (Object.keys(c) as TStatus[]).filter((s) => c[s]);
        if (!query.q || !used.length) return of(c);
        return forkJoin(used.map((s) => this.api.listPage({ ...query, status: statusOut(s), page: 1, pageSize: 1 }).pipe(map((r) => [s, r.total] as const)))).pipe(map((l) => Object.fromEntries(l) as Counts));
      }),
    );
  }

  /** One page of several statuses listed one after the other: only the server pages that hold its rows are read. */
  private joined(query: TaskQuery, statuses: TStatus[], counts: Counts, start: number, size: number): Observable<{ items: Task[]; total: number }> {
    const parts: Observable<Task[]>[] = [];
    let offset = 0;
    for (const s of statuses) {
      const n = counts[s] ?? 0;
      const lo = Math.max(0, start - offset);
      const hi = Math.min(n, start + size - offset);
      offset += n;
      if (lo >= hi) continue;
      const first = Math.floor(lo / size);
      const pages = Array.from({ length: Math.floor((hi - 1) / size) - first + 1 }, (_, i) => first + i);
      parts.push(
        forkJoin(pages.map((p) => this.api.listPage({ ...query, status: statusOut(s), page: p + 1, pageSize: size }))).pipe(map((l) => l.flatMap((r) => r.items).slice(lo - first * size, hi - first * size))),
      );
    }
    const total = sum(counts, statuses);
    return parts.length ? forkJoin(parts).pipe(map((l) => ({ items: l.flat(), total }))) : of({ items: [], total });
  }

  /** The tasks created in the window, newest first: reads pages from the newest until one is older than its start. Last changed first. */
  private created(query: TaskQuery, { start, end }: { start?: number; end?: number }): Observable<Task[]> {
    const read = (page: number) => this.api.listPage({ ...query, sort: '-createdAt', page, pageSize: MAX_PAGE }).pipe(map((r) => ({ ...r, page })));
    return read(1).pipe(
      expand((r) => (r.items.length && r.page * MAX_PAGE < r.total && (r.items.at(-1)!.created ?? 0) >= (start ?? -Infinity) ? read(r.page + 1) : EMPTY)),
      reduce<{ items: Task[] }, Task[]>((all, r) => [...all, ...r.items], []),
      map((l) => l.filter((t) => t.created != null && t.created >= (start ?? -Infinity) && t.created <= (end ?? Infinity)).sort(byUpdated)),
    );
  }

  open(tab: OpTab): void {
    if (tab === this.tab()) return;
    this.tab.set(tab);
    this.page.set(1);
    this.rows.set([]); // not the other tab's tasks while this one loads
  }
  set(box: { set(v: string): void }, e: Event): void {
    this.put(box, (e.target as HTMLInputElement).value);
  }
  put(box: { set(v: string): void }, v: string): void {
    box.set(v);
    this.page.set(1);
  }
  clear(): void {
    for (const s of [this.q, this.type, this.priority, this.from, this.to, this.timeFrom, this.timeTo]) s.set('');
    this.page.set(1);
  }
  /** The picked dates and times for the file's header, '' when none. */
  private period(): string {
    const { start, end } = this.window();
    return start == null && end == null ? '' : `${fmt(start)} - ${fmt(end)}`;
  }
  statusKey(s: string): string {
    return `TASKS.STATUS_${s === 'Arrived at Pickup' ? 'ARRIVED_PICKUP' : s.toUpperCase().replace(/ /g, '_')}`;
  }
  priorityKey(p: string): string {
    return `TASKS.PRIORITY_${p.toUpperCase()}`;
  }
  slaKey(s: string): string {
    return `TASKS.SLA_${s.toUpperCase().replace(/ /g, '_')}`;
  }

  /** Reads every page of the open tab with the filters applied, then saves it as the table shows it. */
  export(format: RpExportFormat): void {
    if (this.exporting()) return;
    this.exporting.set(true);
    this.exportError.set('');
    const tab = this.tab();
    // Read by created date (the server breaks its ties, so no row is lost between pages), saved last changed first.
    const query: TaskQuery = { ...this.query(), sort: '-createdAt' };
    const { start, end } = this.window();
    const all =
      start != null || end != null
        ? this.created(query, { start, end }).pipe(map((l) => l.filter((t) => inTab(t, tab))))
        : tab === 'all'
          ? this.api.listTasks(query)
          : of(...statusesOf(tab)).pipe(concatMap((s) => this.api.listTasks({ ...query, status: statusOut(s) })), reduce((a, l) => [...a, ...l], [] as Task[]));
    all.pipe(finalize(() => this.exporting.set(false)), takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (tasks) => this.save(format, tab, [...tasks].sort(byUpdated)),
      error: (e) => this.exportError.set(apiError(e, this.i18n.translate('REPORTS.EXPORT_FAILED'))),
    });
  }
  private save(format: RpExportFormat, key: OpTab, tasks: Task[]): void {
    const tr = (k: string) => this.i18n.translate(k);
    const tab = tr(TABS.find((b) => b.key === key)!.label);
    const rows = taskLines(tasks).map(({ t, role }) => [
      t.id, tr(this.statusKey(t.status)), role || '—', t.container || '—', typeName(t.type), tr(this.priorityKey(t.priority)), slotLabel(t.source, t.containerSize) || '—', slotLabel(t.dest, t.containerSize) || '—',
      t.equipment || '—', t.operator, fmt(t.due), tr(this.slaKey(t.sla)), fmt(t.created), fmt(t.completedAt),
    ]);
    const filters = [this.period() || tr('REPORTS.ALL_DATES'), this.q().trim() && `"${this.q().trim()}"`, this.type() && typeName(this.type()), this.priority() && tr(this.priorityKey(this.priority()))].filter(Boolean).join(' · ');
    (format === 'excel' ? downloadExcel : downloadCsv)('task-operations', tr('REPORTS.DOM_TASKS_TITLE'), filters, [{ title: `${tab} (${tasks.length})`, head: HEADERS.map(tr), rows }]);
  }
}
