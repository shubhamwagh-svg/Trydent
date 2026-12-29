import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { EMPTY, Observable, debounce, expand, finalize, map, of, reduce, switchMap, tap, timer } from 'rxjs';
import { LocalizationService } from 'app/core/services/localization.service';
import { LiveRefreshService } from 'core/services/live-refresh.service';
import { GateIssue, serverIssues } from 'app/features/gate-events/gate-exceptions';
import { DateRangePickerComponent } from 'shared/components/molecules/date-picker/date-range-picker.component';
import { StatusBadgeComponent } from 'shared/components/atoms/status-badge/status-badge.component';
import { PaginationComponent } from 'shared/components/molecules/pagination/pagination.component';
import { downloadCsv, downloadExcel } from 'shared/components/organisms/rp/rp-export';
import { RpExportFormat, RpPageComponent } from 'shared/components/organisms/rp/rp-page.component';
import { TranslatePipe } from 'shared/pipes';
import { GateEventService, VisitTabCounts, visitEventType } from 'shared/services/gate-event.service';
import { GATE_STATUS_OPTIONS, GateStatusLabel, gateStatusLabel, statusQuery } from 'shared/utility/gate-status';
import { isoWindow, lastDaysRange, whenText } from './report-range';
import { ReportTabsComponent } from './report-tabs.component';

type ExType = keyof VisitTabCounts['exceptions'];
type Gate = 'GATE_IN' | 'GATE_OUT';
const TABS: { id: Gate; label: string; icon: string }[] = [
  { id: 'GATE_IN', label: 'NAV.GATE_IN', icon: 'login' },
  { id: 'GATE_OUT', label: 'NAV.GATE_OUT', icon: 'logout' },
];
/** Exception types the gate service gives; `only`: on that gate alone. */
const TYPES: { id: ExType; label: string; only?: Gate }[] = [
  { id: 'any', label: 'REPORTS.GX_ALL_TYPES' },
  { id: 'unmatchedOcr', label: 'GATE_EVENTS.EXC_UNMATCHED_OCR' },
  { id: 'lowConfidence', label: 'GATE_EVENTS.EXC_LOW_CONFIDENCE' },
  { id: 'damaged', label: 'GATE_EVENTS.EXC_DAMAGED_CONTAINER' },
  { id: 'noGatePass', label: 'GATE_EVENTS.EXC_NO_GATE_PASS', only: 'GATE_IN' },
  { id: 'wrongContainer', label: 'GATE_EVENTS.EXC_WRONG_CONTAINER', only: 'GATE_OUT' },
  { id: 'documentMismatch', label: 'GATE_EVENTS.EXC_DOC_MISMATCH', only: 'GATE_OUT' },
];
const HEADERS = [
  'TABLE.TIME', 'COMMON.CONTAINER_NO', 'TABLE.TRUCK_NO', 'TABLE.CONFIDENCE', 'REPORTS.GX_EXCEPTIONS', 'REPORTS.GX_DETAILS', 'COMMON.STATUS',
  'REPORTS.GX_REVIEWED_BY', 'REPORTS.GX_REVIEWED_AT',
];
/** The gate service's page limit (export). */
const MAX_PAGE = 200;
/** With no start date: every event. Event times (eventFrom / eventTo) make each gate-in and gate-out its own row. */
const EVERY_EVENT = '2000-01-01T00:00:00.000Z';

export interface ExceptionRow {
  at: string;
  container: string;
  truck: string;
  confidence: number | null;
  issues: GateIssue[];
  status: GateStatusLabel;
  reviewedBy: string;
  reviewedAt: string;
}

/** One gate event of GET /gate/visits (paged by event time, an item carries only its own event). */
export function exceptionRow(v: any): ExceptionRow {
  const ev = v?.events?.[0] ?? v?.Events?.[0] ?? {};
  const c = v?.containerConfidence ?? ev.detectedContainerConfidence;
  const out = visitEventType(ev.eventType ?? ev.EventType ?? v?.gateType) === 'Gate_Out';
  return {
    at: ev.capturedAt ?? ev.CapturedAt ?? v?.createdAt ?? '',
    container: v?.containerNumber || ev.detectedContainerNumber || '',
    truck: v?.truckNumber || ev.detectedTruckNumber || '',
    confidence: c == null ? null : Math.round(Number(c) <= 1 ? Number(c) * 100 : Number(c)),
    issues: serverIssues(v) ?? [],
    status: gateStatusLabel(v, /^pending$/i.test(String(v?.gateStatus ?? '')), out ? 'OUT' : 'IN'),
    reviewedBy: v?.reviewedByUserName ?? '',
    reviewedAt: v?.reviewedAt ?? '',
  };
}

/**
 * Exceptions & Alerts > Gate Exceptions: the gate events with an exception, Gate In and Gate Out as tabs, as the gate
 * service works them out (GET /gate/visits?exceptionType), one page at a time. /reports/.../gate-exceptions?tab=out opens Gate Out.
 */
@Component({
  selector: 'app-report-gate-exceptions',
  standalone: true,
  imports: [StatusBadgeComponent, ReportTabsComponent, RpPageComponent, DateRangePickerComponent, PaginationComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <rp-page class="rp-title-row" [title]="'REPORTS.TAB_GATE_EXCEPTIONS' | translate" [exportable]="true" [exportFormats]="true" (exported)="export('csv')" (exportedFormat)="export($event)">
      <app-report-tabs headTabs [tabs]="tabs()" [active]="dir()" [label]="'GATE_EVENTS.FILTER_DIRECTION' | translate" (picked)="open($event)" />
      <ng-container filters>
        <div class="w-56"><app-date-range-picker [placeholder]="'REPORTS.GX_EVENT_DATES' | translate" [from]="from()" [to]="to()" (fromChange)="put(from, $event)" (toChange)="put(to, $event)" /></div>
        <input class="rp-input" type="search" data-gx-search [value]="q()" (input)="set(q, $event)" [placeholder]="'REPORTS.GX_SEARCH' | translate" [attr.aria-label]="'REPORTS.GX_SEARCH' | translate" />
        <select class="rp-select" data-gx-type (change)="set(type, $event)" [attr.aria-label]="'ALERTS.EXCEPTION_TYPE' | translate">
          @for (t of types(); track t.id) {<option [value]="t.id" [selected]="type() === t.id">{{ t.label | translate }}</option>}
        </select>
        <select class="rp-select" data-gx-status (change)="set(status, $event)" [attr.aria-label]="'COMMON.STATUS' | translate">
          <option value="" [selected]="!status()">{{ 'ALERTS.OPT_ALL_STATUSES' | translate }}</option>
          @for (s of statuses; track s.value) {<option [value]="s.value" [selected]="status() === s.value">{{ s.label | translate }}</option>}
        </select>
        @if (filtered()) {<button type="button" class="rp-btn" data-gx-clear (click)="clear()">✕ {{ 'COMMON.CLEAR' | translate }}</button>}
        <button type="button" class="rp-btn" (click)="refresh()"><span class="material-icons text-base" [class.animate-spin]="loading()">refresh</span> {{ 'COMMON.REFRESH' | translate }}</button>
      </ng-container>

      @if (exporting()) {<p role="status" class="text-sm font-semibold text-slate-600 dark:text-slate-300">{{ 'REPORTS.EXPORTING' | translate }}</p>}
      @if (exportError()) {<p role="alert" class="text-sm font-semibold text-red-600" data-gx-export-error>{{ exportError() }}</p>}

      <section class="rp-card" style="padding: 0; overflow: hidden">
        @if (error()) {<p role="alert" class="px-4 py-3 text-sm font-semibold text-red-600" data-gx-error>{{ error() }}</p>}
        <div class="rp-table-wrap">
          <table class="rp-table" data-gx-table>
            <thead><tr>@for (h of headers; track h) {<th>{{ h | translate }}</th>}</tr></thead>
            <tbody>
              @for (r of rows(); track $index) {
                <tr data-gx-row>
                  <td class="whitespace-nowrap">{{ when(r.at) }}</td>
                  <td class="font-mono font-bold">{{ r.container || '—' }}</td>
                  <td class="font-mono">{{ r.truck || '—' }}</td>
                  <td>{{ r.confidence === null ? '—' : r.confidence + '%' }}</td>
                  <td><span class="flex flex-wrap gap-1">@for (i of r.issues; track $index) {<span [class]="'rp-pill ' + (i.status === 'Stop' ? 'red' : 'amber')">{{ i.type }}</span>}</span></td>
                  <td>@for (i of r.issues; track $index) {<div>{{ i.detail }}</div>}</td>
                  <td><app-status-badge [status]="r.status" /></td>
                  <td>{{ r.reviewedBy || '—' }}</td>
                  <td class="whitespace-nowrap">{{ when(r.reviewedAt) }}</td>
                </tr>
              } @empty {
                @if (!error()) {<tr><td [attr.colspan]="headers.length" class="text-center" style="padding: 40px 12px; color: var(--rp-muted)">{{ (loading() ? 'REPORTS.GX_LOADING' : 'REPORTS.GX_NONE') | translate }}</td></tr>}
              }
            </tbody>
          </table>
        </div>
        <app-pagination [totalItems]="total()" [currentPage]="page()" [pageSize]="pageSize()" [pageSizeOptions]="[25, 50, 100]" [itemLabel]="'REPORTS.GX_ITEMS' | translate" (pageChange)="page.set($event)" (pageSizeChange)="pageSize.set($event); page.set(1)" />
      </section>
    </rp-page>
  `,
})
export class GateExceptionsReportComponent {
  private readonly api = inject(GateEventService);
  private readonly i18n = inject(LocalizationService);
  private readonly destroyRef = inject(DestroyRef);
  readonly headers = HEADERS;
  readonly tabs = computed(() => TABS.map((t) => ({ ...t, label: this.i18n.translate(t.label) })));
  readonly types = computed(() => TYPES.filter((t) => !t.only || t.only === this.dir()));
  readonly statuses = GATE_STATUS_OPTIONS;
  readonly when = whenText;

  private readonly start = lastDaysRange(7);
  readonly from = signal(this.start.from);
  readonly to = signal(this.start.to);
  readonly q = signal('');
  readonly type = signal('any');
  /** The open tab. */
  readonly dir = signal<Gate>(inject(ActivatedRoute, { optional: true })?.snapshot?.queryParamMap?.get('tab') === 'out' ? 'GATE_OUT' : 'GATE_IN');
  readonly status = signal('');
  readonly page = signal(1);
  readonly pageSize = signal(25);
  readonly filtered = computed(() => !!(this.q() || this.status()) || this.type() !== 'any' || this.from() !== this.start.from || this.to() !== this.start.to);

  readonly rows = signal<ExceptionRow[]>([]);
  readonly total = signal(0);
  readonly loading = signal(true);
  readonly error = signal('');
  readonly exporting = signal(false);
  readonly exportError = signal('');
  /** Bumped by Refresh. */
  private readonly tick = signal(0);

  /** The filters GET /gate/visits/counts takes too (see checked). */
  private readonly base = computed(() => {
    const w = isoWindow(this.from(), this.to());
    return { eventFrom: w.from ?? EVERY_EVENT, eventTo: w.to, search: this.q().trim() || undefined, eventType: this.dir() };
  });
  private readonly listQuery = computed(() => ({ ...this.base(), exceptionType: this.type(), ...statusQuery(this.status()), includeImages: false }));
  private readonly request = computed(() => ({ query: this.listQuery(), page: this.page(), pageSize: this.pageSize(), status: this.status(), counts: this.base(), tick: this.tick() }));

  constructor() {
    let typed = '';
    toObservable(this.request)
      .pipe(
        tap(() => this.loading.set(true)),
        // Typing waits a moment; every other filter loads at once.
        debounce((r) => {
          const wait = (r.counts.search ?? '') !== typed ? 350 : 0;
          typed = r.counts.search ?? '';
          return timer(wait);
        }),
        switchMap((r) => this.pageOf(r).pipe(switchMap((list) => this.checked(r, list)))),
        takeUntilDestroyed(),
      )
      .subscribe(({ items, total, failed }) => {
        this.rows.set(items);
        this.total.set(total);
        this.error.set(failed ? this.i18n.translate('REPORTS.GX_ERROR') : '');
        this.loading.set(false);
      });
    inject(LiveRefreshService)
      .watch()
      .subscribe((t) => {
        if (!t.yardOnly) this.refresh();
      });
  }

  /** One page, filtered by the server. Rows showing another status are left out (see statusQuery). */
  private pageOf(r: ReturnType<typeof this.request>): Observable<{ items: ExceptionRow[]; total: number }> {
    return this.api.getVisits({ ...r.query, page: r.page, pageSize: r.pageSize }).pipe(
      map((x) => ({ items: (x?.items ?? []).map(exceptionRow).filter((row) => !r.status || row.status === r.status), total: x?.totalCount ?? x?.items?.length ?? 0 })),
    );
  }

  /** The gate service answers a failed list as an empty page, so "none" is believed only when its counts agree. */
  private checked(r: ReturnType<typeof this.request>, list: { items: ExceptionRow[]; total: number }): Observable<{ items: ExceptionRow[]; total: number; failed: boolean }> {
    if (list.items.length || list.total) return of({ ...list, failed: false });
    return this.api.getVisitTabCounts(r.counts).pipe(map((c) => ({ ...list, failed: !c || (!r.status && c.exceptions[r.query.exceptionType as ExType] > 0) })));
  }

  open(tab: string): void {
    if (tab === this.dir()) return;
    this.dir.set(tab as Gate);
    if (!this.types().some((t) => t.id === this.type())) this.type.set('any'); // that type is only on the other gate
    this.page.set(1);
    this.rows.set([]); // not the other tab's events while this one loads
  }
  set(box: { set(v: string): void }, e: Event): void {
    this.put(box, (e.target as HTMLInputElement).value);
  }
  put(box: { set(v: string): void }, v: string): void {
    box.set(v);
    this.page.set(1);
  }
  clear(): void {
    for (const b of [this.q, this.status]) b.set('');
    this.type.set('any');
    this.from.set(this.start.from);
    this.to.set(this.start.to);
    this.page.set(1);
  }
  refresh(): void {
    this.tick.update((n) => n + 1);
  }

  /** Reads every page of the filtered list, then saves it. A page that failed comes back empty: then no file is made. */
  export(format: RpExportFormat): void {
    if (this.exporting()) return;
    this.exporting.set(true);
    this.exportError.set('');
    const query = { ...this.listQuery() };
    const now = new Date().toISOString();
    if (!query.eventTo || query.eventTo > now) query.eventTo = now; // new events do not shift the pages
    const read = (page: number) => this.api.getVisits({ ...query, page, pageSize: MAX_PAGE }).pipe(map((r) => ({ items: r?.items ?? [], total: r?.totalCount ?? 0, page })));
    read(1)
      .pipe(
        expand((r) => (r.items.length && r.page * MAX_PAGE < r.total ? read(r.page + 1) : EMPTY)),
        reduce((all, r) => ({ rows: all.rows.concat(r.items.map(exceptionRow)), total: Math.max(all.total, r.total) }), { rows: [] as ExceptionRow[], total: 0 }),
        finalize(() => this.exporting.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe(({ rows, total }) => {
        const incomplete = rows.length < total || (!rows.length && (this.total() > 0 || !!this.error()));
        if (incomplete) this.exportError.set(this.i18n.translate('REPORTS.GX_EXPORT_FAILED'));
        else this.save(format, rows.filter((r) => !this.status() || r.status === this.status()));
      });
  }
  private save(format: RpExportFormat, list: ExceptionRow[]): void {
    const tr = (k: string) => this.i18n.translate(k);
    const period = this.from() || this.to() ? `${this.from() || '…'} - ${this.to() || '…'}` : tr('REPORTS.ALL_DATES');
    const type = TYPES.find((t) => t.id === this.type() && t.id !== 'any');
    const picked = [
      period, this.q().trim() && `"${this.q().trim()}"`, type && tr(type.label), this.status(),
    ].filter(Boolean).join(' · ');
    const rows = list.map((r) => [
      whenText(r.at), r.container || '—', r.truck || '—', r.confidence === null ? '—' : `${r.confidence}%`,
      r.issues.map((i) => i.type).join('; '), r.issues.map((i) => i.detail).join('; '), r.status, r.reviewedBy || '—', whenText(r.reviewedAt),
    ]);
    const title = `${tr('REPORTS.TAB_GATE_EXCEPTIONS')} - ${tr(this.dir() === 'GATE_OUT' ? 'NAV.GATE_OUT' : 'NAV.GATE_IN')}`;
    (format === 'excel' ? downloadExcel : downloadCsv)(`gate-exceptions-${this.dir() === 'GATE_OUT' ? 'out' : 'in'}`, title, picked, [
      { title: `${title} (${list.length})`, head: HEADERS.map(tr), rows },
    ]);
  }
}
