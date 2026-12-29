import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { EMPTY, catchError, debounce, finalize, switchMap, tap, timer } from 'rxjs';
import { LocalizationService } from 'app/core/services/localization.service';
import { LiveRefreshService } from 'core/services/live-refresh.service';
import { TaskApi, TaskQuery, statusOut } from 'app/features/tasks/task-api';
import { PRIORITIES, TStatus, Task, apiError, typeName } from 'app/features/tasks/task-store';
import { slotLabel } from 'app/features/yard-map/yard-map.service';
import { DateRangePickerComponent } from 'shared/components/molecules/date-picker/date-range-picker.component';
import { PaginationComponent } from 'shared/components/molecules/pagination/pagination.component';
import { downloadCsv, downloadExcel } from 'shared/components/organisms/rp/rp-export';
import { RpExportFormat, RpPageComponent } from 'shared/components/organisms/rp/rp-page.component';
import { TranslatePipe } from 'shared/pipes';
import { isoWindow, whenText } from './report-range';
import { ReportTabsComponent } from './report-tabs.component';

type TaskTab = 'overdue' | 'hold' | 'failed';
const TABS: { id: TaskTab; label: string; icon: string }[] = [
  { id: 'overdue', label: 'TASKS.SLA_OVERDUE', icon: 'timer_off' },
  { id: 'hold', label: 'TASKS.STATUS_ON_HOLD', icon: 'pause_circle' },
  { id: 'failed', label: 'TASKS.STATUS_FAILED', icon: 'error_outline' },
];
/** Not finished: a task in one of these past its due time is overdue. */
const OPEN: TStatus[] = ['Unassigned', 'Assigned', 'In Progress', 'Arrived at Pickup', 'Pickup Done', 'Waiting', 'On Hold', 'Review'];
const HEADERS = [
  'TASKS.COL_TASK_ID', 'COMMON.STATUS', 'COMMON.CONTAINER_NO', 'COMMON.TYPE', 'TASKS.PRIORITY', 'TASKS.SOURCE', 'TASKS.DESTINATION', 'TASKS.EQUIPMENT', 'TABLE.OPERATOR', 'TASKS.DUE_TIME', 'COMMON.CREATED',
];
const TONE: Partial<Record<TStatus, string>> = { Unassigned: 'gray', Waiting: 'gray', 'On Hold': 'red', Failed: 'red', Assigned: 'blue', 'Pickup Done': 'blue', Review: 'blue' };

/** What a tab asks GET /tasks for. Overdue goes by the due time: the server's own `sla` is only worked out when a task is saved. */
export function tabQuery(tab: TaskTab, now = new Date()): TaskQuery {
  if (tab === 'overdue') return { statuses: OPEN.map(statusOut).join(','), dueTo: now.toISOString() };
  return { status: statusOut(tab === 'hold' ? 'On Hold' : 'Failed') };
}

/** Exceptions & Alerts > Task Exceptions: the tasks that are overdue, on hold or failed, one page at a time (GET /tasks). */
@Component({
  selector: 'app-report-task-exceptions',
  standalone: true,
  imports: [ReportTabsComponent, RpPageComponent, DateRangePickerComponent, PaginationComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <rp-page class="rp-title-row" [title]="'REPORTS.TAB_TASK_EXCEPTIONS' | translate" [exportable]="true" [exportFormats]="true" (exported)="export('csv')" (exportedFormat)="export($event)">
      <app-report-tabs headTabs [tabs]="tabs()" [active]="tab()" [label]="'REPORTS.TAB_TASK_EXCEPTIONS' | translate" (picked)="open($event)" />
      <ng-container filters>
        <div class="w-56"><app-date-range-picker [placeholder]="'REPORTS.CREATED_DATES' | translate" [from]="from()" [to]="to()" (fromChange)="put(from, $event)" (toChange)="put(to, $event)" /></div>
        <input class="rp-input" type="search" data-tx-search [value]="q()" (input)="set(q, $event)" [placeholder]="'OPERATOR.SEARCH_TASKS_PLACEHOLDER' | translate" [attr.aria-label]="'OPERATOR.SEARCH_TASKS_ARIA' | translate" />
        <select class="rp-select" data-tx-priority (change)="set(priority, $event)" [attr.aria-label]="'TASKS.PRIORITY' | translate">
          <option value="" [selected]="!priority()">{{ 'TASKS.PRIORITY' | translate }}: {{ 'COMMON.ALL' | translate }}</option>@for (p of priorities; track p) {<option [value]="p" [selected]="priority() === p">{{ priorityKey(p) | translate }}</option>}
        </select>
        @if (q() || priority() || from() || to()) {<button type="button" class="rp-btn" (click)="clear()">✕ {{ 'COMMON.CLEAR' | translate }}</button>}
        <button type="button" class="rp-btn" (click)="refresh()"><span class="material-icons text-base" [class.animate-spin]="loading()">refresh</span> {{ 'COMMON.REFRESH' | translate }}</button>
      </ng-container>

      @if (exporting()) {<p role="status" class="text-sm font-semibold text-slate-600 dark:text-slate-300">{{ 'REPORTS.EXPORTING' | translate }}</p>}
      @if (exportError()) {<p role="alert" class="text-sm font-semibold text-red-600">{{ exportError() }}</p>}

      <section class="rp-card" style="padding: 0; overflow: hidden">
        @if (error()) {<p role="alert" class="px-4 py-3 text-sm font-semibold text-red-600" data-tx-error>{{ error() }}</p>}
        <div class="rp-table-wrap">
          <table class="rp-table">
            <thead><tr>@for (h of headers; track h) {<th>{{ h | translate }}</th>}</tr></thead>
            <tbody>
              @for (t of rows(); track t.id) {
                <tr data-tx-row>
                  <td class="whitespace-nowrap font-bold">{{ t.id }}</td>
                  <td><span [class]="'rp-pill ' + (tone[t.status] ?? 'amber')">{{ statusKey(t.status) | translate }}</span></td>
                  <td class="font-mono font-bold">{{ t.container || '—' }}</td>
                  <td>{{ typeName(t.type) }}</td>
                  <td>{{ priorityKey(t.priority) | translate }}</td>
                  <td>{{ slot(t.source, t.containerSize) || '—' }}</td>
                  <td>{{ slot(t.dest, t.containerSize) || '—' }}</td>
                  <td>{{ t.equipment || '—' }}</td>
                  <td>{{ t.operator }}</td>
                  <td class="whitespace-nowrap" [style.color]="tab() === 'overdue' ? '#b3261e' : null">{{ when(t.due) }}</td>
                  <td class="whitespace-nowrap">{{ when(t.created) }}</td>
                </tr>
              } @empty {
                @if (!error()) {<tr><td [attr.colspan]="headers.length" class="text-center" style="padding: 40px 12px; color: var(--rp-muted)">{{ (loading() ? 'REPORTS.LOADING_TASKS' : 'REPORTS.TX_NONE') | translate }}</td></tr>}
              }
            </tbody>
          </table>
        </div>
        <app-pagination [totalItems]="total()" [currentPage]="page()" [pageSize]="pageSize()" [pageSizeOptions]="[25, 50, 100]" [itemLabel]="'TASKS.ITEMS_LABEL' | translate" (pageChange)="page.set($event)" (pageSizeChange)="pageSize.set($event); page.set(1)" />
      </section>
    </rp-page>
  `,
})
export class TaskExceptionsReportComponent {
  private readonly api = inject(TaskApi);
  private readonly i18n = inject(LocalizationService);
  private readonly destroyRef = inject(DestroyRef);
  readonly headers = HEADERS;
  readonly priorities = PRIORITIES;
  readonly tone = TONE;
  readonly typeName = typeName;
  readonly slot = slotLabel;
  readonly when = whenText;
  readonly tabs = computed(() => TABS.map((t) => ({ ...t, label: this.i18n.translate(t.label) })));

  readonly tab = signal<TaskTab>('overdue');
  /** Created dates, '' = any. */
  readonly from = signal('');
  readonly to = signal('');
  readonly q = signal('');
  readonly priority = signal('');
  readonly page = signal(1);
  readonly pageSize = signal(25);

  readonly rows = signal<Task[]>([]);
  readonly total = signal(0);
  readonly loading = signal(true);
  readonly error = signal('');
  readonly exporting = signal(false);
  readonly exportError = signal('');
  /** Bumped by Refresh. */
  private readonly tick = signal(0);

  private readonly filters = computed<TaskQuery>(() => {
    const w = isoWindow(this.from(), this.to());
    return { view: 'latest', q: this.q().trim() || undefined, priority: this.priority().toUpperCase() || undefined, createdFrom: w.from, createdTo: w.to };
  });
  private readonly request = computed(() => ({ tab: this.tab(), filters: this.filters(), page: this.page(), pageSize: this.pageSize(), tick: this.tick() }));

  constructor() {
    let typed = '';
    toObservable(this.request)
      .pipe(
        tap(() => this.loading.set(true)),
        // Typing waits a moment; every other filter loads at once.
        debounce((r) => {
          const wait = (r.filters.q ?? '') !== typed ? 350 : 0;
          typed = r.filters.q ?? '';
          return timer(wait);
        }),
        switchMap((r) =>
          this.api.listPage({ ...r.filters, ...tabQuery(r.tab), sort: '-updatedAt', page: r.page, pageSize: r.pageSize }).pipe(
            tap((p) => this.show(p.items, p.total, '')),
            catchError((e) => (this.show([], 0, apiError(e, this.i18n.translate('REPORTS.TASKS_LOAD_ERROR'))), EMPTY)),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe();
    inject(LiveRefreshService)
      .watch()
      .subscribe((t) => {
        if (!t.yardOnly) this.refresh();
      });
  }

  private show(items: Task[], total: number, error: string): void {
    this.rows.set(items);
    this.total.set(total);
    this.error.set(error);
    this.loading.set(false);
  }

  open(tab: string): void {
    if (tab === this.tab()) return;
    this.tab.set(tab as TaskTab);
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
    for (const b of [this.q, this.priority, this.from, this.to]) b.set('');
    this.page.set(1);
  }
  refresh(): void {
    this.tick.update((n) => n + 1);
  }
  statusKey(s: string): string {
    return `TASKS.STATUS_${s === 'Arrived at Pickup' ? 'ARRIVED_PICKUP' : s.toUpperCase().replace(/ /g, '_')}`;
  }
  priorityKey(p: string): string {
    return `TASKS.PRIORITY_${p.toUpperCase()}`;
  }

  /** Reads every page of the open tab with the filters applied, then saves it as the table shows it. */
  export(format: RpExportFormat): void {
    if (this.exporting()) return;
    this.exporting.set(true);
    this.exportError.set('');
    const tab = this.tab();
    this.api
      .listTasks({ ...this.filters(), ...tabQuery(tab), sort: '-createdAt' }) // a created time never changes, so no row moves between pages
      .pipe(finalize(() => this.exporting.set(false)), takeUntilDestroyed(this.destroyRef))
      .subscribe({ next: (l) => this.save(format, tab, l), error: (e) => this.exportError.set(apiError(e, this.i18n.translate('REPORTS.EXPORT_FAILED'))) });
  }
  private save(format: RpExportFormat, tab: TaskTab, tasks: Task[]): void {
    const tr = (k: string) => this.i18n.translate(k);
    const period = this.from() || this.to() ? `${this.from() || '…'} - ${this.to() || '…'}` : tr('REPORTS.ALL_DATES');
    const picked = [period, this.q().trim() && `"${this.q().trim()}"`, this.priority() && tr(this.priorityKey(this.priority()))].filter(Boolean).join(' · ');
    const rows = tasks.map((t) => [
      t.id, tr(this.statusKey(t.status)), t.container || '—', typeName(t.type), tr(this.priorityKey(t.priority)), slotLabel(t.source, t.containerSize) || '—', slotLabel(t.dest, t.containerSize) || '—',
      t.equipment || '—', t.operator, whenText(t.due), whenText(t.created),
    ]);
    const title = `${tr('REPORTS.TAB_TASK_EXCEPTIONS')} - ${tr(TABS.find((t) => t.id === tab)!.label)}`;
    (format === 'excel' ? downloadExcel : downloadCsv)(`task-exceptions-${tab}`, title, picked, [{ title: `${title} (${tasks.length})`, head: HEADERS.map(tr), rows }]);
  }
}
