import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { EMPTY, Observable, catchError, debounce, expand, finalize, map, reduce, switchMap, tap, timer } from 'rxjs';
import { LocalizationService } from 'app/core/services/localization.service';
import { LiveRefreshService } from 'core/services/live-refresh.service';
import { ALERT_LEVELS, ALERT_STATES, Alert, AlertLevel, AlertQuery, AlertState, AlertsApi, moduleName } from 'app/features/alerts/alerts.api';
import { LEVEL_KEY, STATE_KEY } from 'app/features/alerts/pages/alerts-grid/alerts-grid.component';
import { DateRangePickerComponent } from 'shared/components/molecules/date-picker/date-range-picker.component';
import { PaginationComponent } from 'shared/components/molecules/pagination/pagination.component';
import { downloadCsv, downloadExcel } from 'shared/components/organisms/rp/rp-export';
import { RpExportFormat, RpPageComponent } from 'shared/components/organisms/rp/rp-page.component';
import { TranslatePipe } from 'shared/pipes';
import { isoWindow, lastDaysRange, whenText } from './report-range';

const HEADERS = [
  'ALERTS.COL_ALERT_ID', 'ALERTS.RAISED_AT', 'ALERTS.COL_MODULE', 'ALERTS.COL_ALERT_TYPE', 'ALERTS.COL_LEVEL', 'COMMON.STATUS', 'COMMON.CONTAINER_NO', 'REPORTS.AR_LOCATION',
  'ALERTS.COL_OWNER', 'ALERTS.COL_DUE', 'ALERTS.ACTION_TAKEN', 'ALERTS.CLOSED_BY', 'REPORTS.AR_CLOSED_AT',
];
const LEVEL_TONE: Record<AlertLevel, string> = { CRITICAL: 'red', HIGH: 'amber', MEDIUM: 'blue', LOW: 'gray' };
const STATE_TONE: Record<AlertState, string> = { OPEN: 'red', ACKNOWLEDGED: 'blue', IN_PROGRESS: 'amber', RESOLVED: 'green' };
/** The alerts service's page limit (export). */
const MAX_PAGE = 200;

/**
 * Exceptions & Alerts > Alerts (every module), and Yard, Operator, Hold, Inventory, Device and Security Exceptions (the same
 * list for one module, given by the route: reports.routes.ts): the alerts raised in the date range, from GET /alerts, one
 * page at a time, filtered on the server. Export saves the whole list.
 */
@Component({
  selector: 'app-report-alerts',
  standalone: true,
  imports: [RpPageComponent, DateRangePickerComponent, PaginationComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <rp-page class="rp-title-row" [title]="titleKey | translate" [exportable]="true" [exportFormats]="true" (exported)="export('csv')" (exportedFormat)="export($event)">
      <ng-container filters>
        <div class="w-56"><app-date-range-picker [placeholder]="'REPORTS.AR_RAISED_DATES' | translate" [from]="from()" [to]="to()" (fromChange)="put(from, $event)" (toChange)="put(to, $event)" /></div>
        <input class="rp-input" type="search" data-ar-search [value]="q()" (input)="set(q, $event)" [placeholder]="'REPORTS.AR_SEARCH' | translate" [attr.aria-label]="'REPORTS.AR_SEARCH' | translate" />
        <select class="rp-select" data-ar-level (change)="set(level, $event)" [attr.aria-label]="'ALERTS.COL_LEVEL' | translate">
          <option value="" [selected]="!level()">{{ 'REPORTS.AR_ALL_LEVELS' | translate }}</option>@for (l of levels; track l) {<option [value]="l" [selected]="level() === l">{{ levelKey[l] | translate }}</option>}
        </select>
        <select class="rp-select" data-ar-status (change)="set(status, $event)" [attr.aria-label]="'COMMON.STATUS' | translate">
          <option value="" [selected]="!status()">{{ 'ALERTS.OPT_ALL_STATUSES' | translate }}</option>@for (s of states; track s) {<option [value]="s" [selected]="status() === s">{{ stateKey[s] | translate }}</option>}
        </select>
        @if (filtered()) {<button type="button" class="rp-btn" data-ar-clear (click)="clear()">✕ {{ 'COMMON.CLEAR' | translate }}</button>}
        <button type="button" class="rp-btn" (click)="refresh()"><span class="material-icons text-base" [class.animate-spin]="loading()">refresh</span> {{ 'COMMON.REFRESH' | translate }}</button>
      </ng-container>

      @if (exporting()) {<p role="status" class="text-sm font-semibold text-slate-600 dark:text-slate-300">{{ 'REPORTS.EXPORTING' | translate }}</p>}
      @if (exportError()) {<p role="alert" class="text-sm font-semibold text-red-600">{{ exportError() }}</p>}

      <section class="rp-card" style="padding: 0; overflow: hidden">
        @if (error()) {<p role="alert" class="px-4 py-3 text-sm font-semibold text-red-600" data-ar-error>{{ error() }}</p>}
        <div class="rp-table-wrap">
          <table class="rp-table" data-ar-table>
            <thead><tr>@for (h of headers; track h) {<th>{{ h | translate }}</th>}</tr></thead>
            <tbody>
              @for (a of rows(); track a.internalId || a.id) {
                <tr data-ar-row>
                  <td class="whitespace-nowrap font-bold">{{ a.id }}</td>
                  <td class="whitespace-nowrap">{{ when(a.raisedAt) }}</td>
                  @if (!module) {<td class="whitespace-nowrap">{{ moduleName(a.module) }}</td>}
                  <td class="font-semibold">{{ a.title || a.code }}</td>
                  <td><span [class]="'rp-pill ' + levelTone[a.level]">{{ levelKey[a.level] | translate }}</span></td>
                  <td><span [class]="'rp-pill ' + stateTone[a.status]">{{ stateKey[a.status] | translate }}</span></td>
                  <td class="font-mono">{{ a.containerNo || '—' }}</td>
                  <td>{{ a.location || '—' }}</td>
                  <td>{{ owner(a) }}</td>
                  <td class="whitespace-nowrap" [style.color]="overdue(a) ? '#b3261e' : null">{{ when(a.dueAt) }}</td>
                  <td>{{ a.actionTaken || '—' }}</td>
                  <td>{{ a.closedBy || '—' }}</td>
                  <td class="whitespace-nowrap">{{ when(a.closedAt) }}</td>
                </tr>
              } @empty {
                @if (!error()) {<tr><td [attr.colspan]="headers.length" class="text-center" style="padding: 40px 12px; color: var(--rp-muted)">{{ (loading() ? 'ALERTS.LOADING_ALERTS' : 'REPORTS.AR_NONE') | translate }}</td></tr>}
              }
            </tbody>
          </table>
        </div>
        <app-pagination [totalItems]="total()" [currentPage]="page()" [pageSize]="pageSize()" [pageSizeOptions]="[25, 50, 100]" [itemLabel]="'ALERTS.ALERTS_WORD' | translate" (pageChange)="page.set($event)" (pageSizeChange)="pageSize.set($event); page.set(1)" />
      </section>
    </rp-page>
  `,
})
export class AlertsReportComponent {
  private readonly api = inject(AlertsApi);
  private readonly i18n = inject(LocalizationService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly data = inject(ActivatedRoute, { optional: true })?.snapshot?.data;
  /** The report's module, '' = all (then the list has a Module column). */
  readonly module: string = this.data?.['module'] ?? '';
  readonly titleKey = `REPORTS.TAB_${this.module ? String(this.data?.['title']).toUpperCase().replace(/-/g, '_') : 'ALERTS'}`;
  readonly headers = HEADERS.filter((h) => !this.module || h !== 'ALERTS.COL_MODULE');
  readonly levels = ALERT_LEVELS;
  readonly states = ALERT_STATES;
  readonly levelKey = LEVEL_KEY;
  readonly stateKey = STATE_KEY;
  readonly levelTone = LEVEL_TONE;
  readonly stateTone = STATE_TONE;
  readonly moduleName = moduleName;
  readonly when = whenText;

  private readonly start = lastDaysRange(7);
  readonly from = signal(this.start.from);
  readonly to = signal(this.start.to);
  readonly q = signal('');
  readonly level = signal('');
  readonly status = signal('');
  readonly page = signal(1);
  readonly pageSize = signal(25);
  readonly filtered = computed(() => !!(this.q() || this.level() || this.status()) || this.from() !== this.start.from || this.to() !== this.start.to);

  readonly rows = signal<Alert[]>([]);
  readonly total = signal(0);
  readonly loading = signal(true);
  readonly error = signal('');
  readonly exporting = signal(false);
  readonly exportError = signal('');
  /** Bumped by Refresh. */
  private readonly tick = signal(0);

  private readonly filters = computed<AlertQuery>(() => ({ q: this.q().trim(), module: this.module, level: this.level(), status: this.status(), ...isoWindow(this.from(), this.to()) }));
  private readonly listRequest = computed(() => ({ query: { ...this.filters(), page: this.page(), pageSize: this.pageSize() } as AlertQuery, tick: this.tick() }));

  constructor() {
    let typed = '';
    toObservable(this.listRequest)
      .pipe(
        tap(() => this.loading.set(true)),
        // Typing waits a moment; every other filter loads at once.
        debounce((r) => {
          const wait = (r.query.q ?? '') !== typed ? 350 : 0;
          typed = r.query.q ?? '';
          return timer(wait);
        }),
        switchMap((r) =>
          this.api.list(r.query).pipe(
            tap((p) => this.show(p.items, p.total, '')),
            catchError((e) => (this.show([], 0, this.errorText(e)), EMPTY)),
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

  private show(items: Alert[], total: number, error: string): void {
    this.rows.set(items);
    this.total.set(total);
    this.error.set(error);
    this.loading.set(false);
  }
  private errorText(e: any): string {
    if (e?.status === 401 || e?.status === 403) return this.i18n.translate('ALERTS.ERR_NO_ACCESS');
    return this.i18n.translate(e?.status === 0 ? 'ALERTS.ERR_OFFLINE' : 'ALERTS.ERR_LOAD');
  }

  owner(a: Alert): string {
    return a.assignedTo || a.acknowledgedBy || '—';
  }
  overdue(a: Alert): boolean {
    return a.status !== 'RESOLVED' && Date.parse(a.dueAt) < Date.now();
  }
  set(box: { set(v: string): void }, e: Event): void {
    this.put(box, (e.target as HTMLInputElement).value);
  }
  put(box: { set(v: string): void }, v: string): void {
    box.set(v);
    this.page.set(1);
  }
  clear(): void {
    for (const b of [this.q, this.level, this.status]) b.set('');
    this.from.set(this.start.from);
    this.to.set(this.start.to);
    this.page.set(1);
  }
  refresh(): void {
    this.tick.update((n) => n + 1);
  }

  /** Reads every page of the filtered list, then saves it. The end time is fixed first, so new alerts do not shift the pages. */
  export(format: RpExportFormat): void {
    if (this.exporting()) return;
    this.exporting.set(true);
    this.exportError.set('');
    const query: AlertQuery = { ...this.filters(), pageSize: MAX_PAGE };
    const now = new Date().toISOString();
    if (!query.to || query.to > now) query.to = now;
    const read = (page: number): Observable<{ items: Alert[]; total: number; page: number }> => this.api.list({ ...query, page }).pipe(map((r) => ({ ...r, page })));
    read(1)
      .pipe(
        expand((r) => (r.items.length && r.page * MAX_PAGE < r.total ? read(r.page + 1) : EMPTY)),
        reduce((all, r) => all.concat(r.items), [] as Alert[]),
        finalize(() => this.exporting.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({ next: (l) => this.save(format, l), error: (e) => this.exportError.set(this.errorText(e)) });
  }
  private save(format: RpExportFormat, alerts: Alert[]): void {
    const tr = (k: string) => this.i18n.translate(k);
    const period = this.from() || this.to() ? `${this.from() || '…'} - ${this.to() || '…'}` : tr('REPORTS.ALL_DATES');
    const picked = [
      period, this.q().trim() && `"${this.q().trim()}"`,
      this.level() && tr(LEVEL_KEY[this.level() as AlertLevel]), this.status() && tr(STATE_KEY[this.status() as AlertState]),
    ].filter(Boolean).join(' · ');
    const rows = alerts.map((a) => [
      a.id, whenText(a.raisedAt), ...(this.module ? [] : [moduleName(a.module)]), a.title || a.code, tr(LEVEL_KEY[a.level]), tr(STATE_KEY[a.status]), a.containerNo || '—', a.location || '—',
      this.owner(a), whenText(a.dueAt), a.actionTaken || '—', a.closedBy || '—', whenText(a.closedAt),
    ]);
    const title = tr(this.titleKey);
    (format === 'excel' ? downloadExcel : downloadCsv)(`alerts-${(this.module || 'all').toLowerCase().replace(/_/g, '-')}`, title, picked, [
      { title: `${title} (${alerts.length})`, head: this.headers.map(tr), rows },
    ]);
  }
}
