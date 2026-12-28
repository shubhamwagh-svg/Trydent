import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { EMPTY, Observable, catchError, debounceTime, expand, map, reduce, switchMap, tap } from 'rxjs';
import { environment } from 'environment/environment';
import { ApiUrlService } from 'core/services/api.url.service';
import { LocalizationService } from 'app/core/services/localization.service';
import { DateRangePickerComponent } from 'shared/components/molecules/date-picker/date-range-picker.component';
import { PaginationComponent } from 'shared/components/molecules/pagination/pagination.component';
import { downloadCsv, downloadExcel } from 'shared/components/organisms/rp/rp-export';
import { RpExportFormat, RpPageComponent } from 'shared/components/organisms/rp/rp-page.component';
import { TranslatePipe } from 'shared/pipes';
import { isoWindow, lastDaysRange, whenText } from './report-range';

/** The System & Audit reports: every log the system keeps, one tab each. */
export type AuditKind =
  | 'user-activity' | 'user-role-changes' | 'gate-edits' | 'task-audit'
  | 'alert-actions' | 'alert-emails' | 'alert-settings-changes' | 'device-status';

/** One log line as the table and the export show it: the cells in column order. */
export interface AuditRow {
  id: string;
  at: string;
  cells: string[];
}

interface KindDef {
  title: string;
  /** The module the log comes from (label key) and the service that keeps it. */
  module: string;
  source: string;
  headers: string[];
  /** Kept for compatibility; null = bound to a live backend endpoint. */
  needs: string | null;
}

const KINDS: Record<AuditKind, KindDef> = {
  'user-activity': {
    title: 'REPORTS.TAB_USER_ACTIVITY',
    module: 'REPORTS.AU_MOD_USERS',
    source: 'Admin',
    headers: ['REPORTS.AU_TIME', 'REPORTS.AU_USER', 'REPORTS.AU_ACTION', 'REPORTS.AU_DEVICE', 'REPORTS.AU_DETAIL'],
    needs: null,
  },
  'user-role-changes': {
    title: 'REPORTS.TAB_USER_ROLE_CHANGES',
    module: 'REPORTS.AU_MOD_USERS',
    source: 'Admin',
    headers: ['REPORTS.AU_TIME', 'REPORTS.AU_CHANGED_BY', 'REPORTS.AU_ACTION', 'REPORTS.AU_ITEM', 'REPORTS.AU_DETAIL'],
    needs: null,
  },
  'gate-edits': {
    title: 'REPORTS.TAB_GATE_EDITS',
    module: 'REPORTS.AU_MOD_GATE',
    source: 'Gate',
    headers: ['REPORTS.AU_TIME', 'COMMON.CONTAINER_NO', 'REPORTS.AU_GATE', 'REPORTS.AU_FIELD', 'REPORTS.AU_OLD', 'REPORTS.AU_NEW', 'REPORTS.AU_CHANGED_BY'],
    needs: null,
  },
  'task-audit': {
    title: 'REPORTS.TAB_TASK_AUDIT',
    module: 'REPORTS.AU_MOD_TASKS',
    source: 'YardOps',
    headers: ['REPORTS.AU_TIME', 'TASKS.COL_TASK_ID', 'REPORTS.AU_ACTION', 'REPORTS.AU_BY', 'REPORTS.AU_DETAIL'],
    needs: null,
  },
  'alert-actions': {
    title: 'REPORTS.TAB_ALERT_ACTIONS',
    module: 'REPORTS.AU_MOD_ALERTS',
    source: 'Alerts',
    headers: ['REPORTS.AU_TIME', 'REPORTS.AU_ALERT_NO', 'REPORTS.AU_ACTION', 'REPORTS.AU_STATUS_CHANGE', 'REPORTS.AU_BY', 'REPORTS.AU_DETAIL'],
    needs: null,
  },
  'alert-emails': {
    title: 'REPORTS.TAB_ALERT_EMAILS',
    module: 'REPORTS.AU_MOD_ALERTS',
    source: 'Alerts',
    headers: ['REPORTS.AU_TIME', 'REPORTS.AU_ALERT_NO', 'REPORTS.AU_CHANNEL', 'REPORTS.AU_RECIPIENT', 'REPORTS.AU_SUBJECT', 'COMMON.STATUS', 'REPORTS.AU_ERROR'],
    needs: null,
  },
  'alert-settings-changes': {
    title: 'REPORTS.TAB_ALERT_SETTINGS_CHANGES',
    module: 'REPORTS.AU_MOD_SETTINGS',
    source: 'Alerts',
    headers: ['REPORTS.AU_TIME', 'REPORTS.AU_MODULE', 'REPORTS.AU_ALERT', 'REPORTS.AU_CHANGED_BY', 'REPORTS.AU_CHANGES'],
    needs: null,
  },
  'device-status': {
    title: 'REPORTS.TAB_DEVICE_STATUS',
    module: 'REPORTS.AU_MOD_DEVICES',
    source: 'Alerts',
    headers: ['REPORTS.AU_TIME', 'REPORTS.AU_DEVICE_NAME', 'COMMON.TYPE', 'COMMON.STATUS', 'REPORTS.AU_PREVIOUS', 'REPORTS.AU_DETAIL'],
    needs: null,
  },
};

const str = (v: unknown): string => (v === null || v === undefined ? '' : String(v).trim());
const pick = (o: any, ...keys: string[]): unknown => {
  for (const k of keys) {
    const v = o?.[k] ?? o?.[k[0].toUpperCase() + k.slice(1)];
    if (v !== undefined && v !== null && v !== '') return v;
  }
  return undefined;
};
const itemsOf = (r: any): any[] => (Array.isArray(r) ? r : (r?.items ?? r?.Items ?? r?.data ?? r?.Data ?? []));
const totalOf = (r: any, fallback: number): number => {
  const n = Number(r?.totalCount ?? r?.TotalCount ?? r?.total ?? r?.Total ?? fallback);
  return Number.isFinite(n) && n >= 0 ? n : fallback;
};

/** TASK_CREATED -> Task Created, StatusChanged -> Status Changed. */
export const actionWords = (v: string): string =>
  v ? v.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/[_.]+/g, ' ').toLowerCase().replace(/\b\w/g, (c) => c.toUpperCase()) : '—';

/** One line of GET {yardops}/audit (AuditLogDto: id, taskId, entity, action, details, performedBy, performedAt). */
export function taskAuditRow(a: any, i = 0): AuditRow {
  const at = str(pick(a, 'performedAt', 'timestamp', 'createdAt'));
  return {
    id: str(pick(a, 'id')) || `${at}-${i}`,
    at,
    cells: [whenText(at), str(pick(a, 'taskId')) || '—', actionWords(str(pick(a, 'action'))), str(pick(a, 'performedBy')) || '—', str(pick(a, 'details', 'detail')) || '—'],
  };
}

/** One line of GET {admin}/audit-logs?category=login. */
export function loginActivityRow(a: any, i = 0): AuditRow {
  const at = str(pick(a, 'createdAt', 'timestamp', 'performedAt', 'at', 'occurredAt'));
  return {
    id: str(pick(a, 'id')) || `${at}-${i}`,
    at,
    cells: [
      whenText(at),
      str(pick(a, 'userName', 'actorName', 'email', 'performedBy', 'user', 'userId')) || '—',
      actionWords(str(pick(a, 'action', 'event', 'eventType'))),
      str(pick(a, 'device', 'userAgent', 'browser', 'platform')) || '—',
      str(pick(a, 'details', 'detail', 'description', 'message', 'reason')) || '—',
    ],
  };
}

/** One line of GET {admin}/audit-logs?category=users-roles. */
export function userRoleChangeRow(a: any, i = 0): AuditRow {
  const at = str(pick(a, 'createdAt', 'timestamp', 'performedAt', 'at', 'occurredAt'));
  const item = [str(pick(a, 'entityType', 'targetType', 'module')), str(pick(a, 'entityName', 'targetName', 'target', 'entityId', 'item'))].filter(Boolean).join(': ');
  return {
    id: str(pick(a, 'id')) || `${at}-${i}`,
    at,
    cells: [
      whenText(at),
      str(pick(a, 'performedBy', 'userName', 'actorName', 'changedBy', 'actor', 'userId')) || '—',
      actionWords(str(pick(a, 'action', 'event', 'eventType'))),
      item || '—',
      str(pick(a, 'details', 'detail', 'changes', 'description', 'summary')) || '—',
    ],
  };
}

/** Expands a GET {gate}/gate/visits/audits record into one or more table rows. */
export function gateEditRows(a: any, i = 0): AuditRow[] {
  const at = str(pick(a, 'updatedAt', 'createdAt', 'timestamp', 'performedAt', 'at'));
  const baseId = str(pick(a, 'id', 'auditId')) || `${at}-${i}`;
  const container = str(pick(a, 'containerNumber', 'containerNo', 'container')) || '—';
  const gate = str(pick(a, 'gate', 'gateName', 'direction', 'eventType', 'visitId')) || '—';
  const by = str(pick(a, 'userName', 'updatedBy', 'performedBy', 'changedBy', 'actor')) || '—';

  const rawField = str(pick(a, 'field', 'fieldName'));
  const rawOld = str(pick(a, 'oldValue', 'previousValue', 'previousStatus'));
  const rawNew = str(pick(a, 'newValue', 'newStatus'));
  const changesRaw = pick(a, 'changes');

  if (rawField) {
    return [{ id: baseId, at, cells: [whenText(at), container, gate, actionWords(rawField), rawOld || '—', rawNew || '—', by] }];
  }

  let parsed: any = changesRaw;
  if (typeof changesRaw === 'string') {
    try { parsed = JSON.parse(changesRaw); } catch { parsed = null; }
  }
  if (Array.isArray(parsed) && parsed.length) {
    return parsed.map((c, k) => ({
      id: `${baseId}-${k}`,
      at,
      cells: [
        whenText(at),
        container,
        gate,
        actionWords(str(pick(c, 'field', 'Field'))),
        str(pick(c, 'oldValue', 'OldValue', 'old')) || '—',
        str(pick(c, 'newValue', 'NewValue', 'new')) || '—',
        by,
      ],
    }));
  }
  if (parsed && typeof parsed === 'object' && !Array.isArray(parsed) && Object.keys(parsed).length) {
    return Object.entries(parsed).map(([k, v]: [string, any], idx) => ({
      id: `${baseId}-${idx}`,
      at,
      cells: [
        whenText(at),
        container,
        gate,
        actionWords(k),
        str(v?.old ?? v?.Old ?? v?.oldValue) || '—',
        str(v?.new ?? v?.New ?? v?.newValue) || '—',
        by,
      ],
    }));
  }

  return [{
    id: baseId,
    at,
    cells: [whenText(at), container, gate, actionWords(str(pick(a, 'action'))), rawOld || '—', rawNew || str(pick(a, 'notes', 'details')) || '—', by],
  }];
}

/** One line of GET {alerts}/alerts/history. */
export function alertActionRow(a: any, i = 0): AuditRow {
  const at = str(pick(a, 'performedAt', 'createdAt', 'timestamp', 'at'));
  const fromSt = str(pick(a, 'fromStatus', 'oldStatus', 'previousStatus'));
  const toSt = str(pick(a, 'toStatus', 'newStatus'));
  const statusChange = fromSt || toSt ? `${fromSt || '—'} → ${toSt || '—'}` : '—';
  const detail = [str(pick(a, 'details', 'detail', 'note', 'reason')), str(pick(a, 'oldValue')) || str(pick(a, 'newValue')) ? `${str(pick(a, 'oldValue')) || '—'} → ${str(pick(a, 'newValue')) || '—'}` : ''].filter(Boolean).join(' · ');
  return {
    id: str(pick(a, 'id')) || `${at}-${i}`,
    at,
    cells: [
      whenText(at),
      str(pick(a, 'alertId', 'alertCode', 'alertNo', 'code', 'referenceId')) || '—',
      actionWords(str(pick(a, 'action', 'eventType'))),
      statusChange,
      str(pick(a, 'performedBy', 'userName', 'actor', 'by')) || '—',
      detail || '—',
    ],
  };
}

/** One line of GET {alerts}/alerts/notifications/log. */
export function alertEmailRow(a: any, i = 0): AuditRow {
  const at = str(pick(a, 'sentAt', 'createdAt', 'attemptedAt', 'timestamp', 'at'));
  return {
    id: str(pick(a, 'id')) || `${at}-${i}`,
    at,
    cells: [
      whenText(at),
      str(pick(a, 'alertId', 'alertCode', 'alertNo', 'code')) || '—',
      str(pick(a, 'channel', 'type')).toUpperCase() || '—',
      str(pick(a, 'recipient', 'to', 'destination', 'email', 'phone')) || '—',
      str(pick(a, 'subject', 'title', 'template', 'message')) || '—',
      actionWords(str(pick(a, 'status', 'deliveryStatus'))),
      str(pick(a, 'error', 'errorMessage', 'failureReason', 'lastError')) || '—',
    ],
  };
}

/** One line of GET {alerts}/alerts/rules/history. */
export function alertSettingsChangeRow(a: any, i = 0): AuditRow {
  const at = str(pick(a, 'at', 'changedAt', 'updatedAt', 'performedAt', 'createdAt'));
  const rawChanges = pick(a, 'changes', 'details', 'diff');
  let changesText = '—';
  if (Array.isArray(rawChanges)) {
    changesText = rawChanges.map((x) => (typeof x === 'string' ? x : `${pick(x, 'field') ?? ''}: ${pick(x, 'oldValue', 'old') ?? '—'} → ${pick(x, 'newValue', 'new') ?? '—'}`)).filter(Boolean).join(', ') || '—';
  } else if (typeof rawChanges === 'string' && rawChanges.trim()) {
    changesText = rawChanges.trim();
  }
  const mod = str(pick(a, 'module'));
  return {
    id: str(pick(a, 'id')) || `${at}-${i}`,
    at,
    cells: [
      whenText(at),
      mod === '*' ? 'All modules' : actionWords(mod),
      str(pick(a, 'title', 'code', 'ruleCode', 'alertCode')) || '—',
      str(pick(a, 'by', 'changedBy', 'updatedBy', 'performedBy', 'userName')) || '—',
      changesText,
    ],
  };
}

/** One line of GET {alerts}/devices/status-history. */
export function deviceStatusRow(a: any, i = 0): AuditRow {
  const at = str(pick(a, 'changedAt', 'occurredAt', 'createdAt', 'timestamp', 'at'));
  return {
    id: str(pick(a, 'id')) || `${at}-${i}`,
    at,
    cells: [
      whenText(at),
      str(pick(a, 'deviceName', 'name', 'deviceId', 'cameraId')) || '—',
      actionWords(str(pick(a, 'deviceType', 'type', 'kind'))),
      actionWords(str(pick(a, 'status', 'newStatus', 'state'))),
      actionWords(str(pick(a, 'previousStatus', 'oldStatus', 'fromStatus'))),
      str(pick(a, 'details', 'detail', 'reason', 'message', 'location')) || '—',
    ],
  };
}

/**
 * System & Audit: every log the system keeps, one tab each, all backed by live paginated APIs:
 * - Admin:  GET /api/audit-logs?category=login|users-roles
 * - Gate:   GET /api/v1/gate/visits/audits
 * - YardOps: GET /audit?entity=task
 * - Alerts: GET /api/alerts/history, /alerts/notifications/log, /alerts/rules/history, /devices/status-history
 */
@Component({
  selector: 'app-report-audit-log',
  standalone: true,
  imports: [RpPageComponent, DateRangePickerComponent, PaginationComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <rp-page class="rp-head-top" [title]="def.title | translate" [exportable]="true" [exportFormats]="true" (exported)="export('csv')" (exportedFormat)="export($event)">
      <ng-container filters>
        <div class="w-56"><app-date-range-picker [placeholder]="'REPORTS.AU_DATES' | translate" [from]="from()" [to]="to()" (fromChange)="setFrom($event)" (toChange)="setTo($event)" /></div>
        @if (kind === 'alert-emails') {
          <select class="rp-select" data-au-channel [value]="channel()" (change)="channel.set($any($event.target).value); page.set(1)" aria-label="Channel">
            <option value="">All Channels</option>
            <option value="EMAIL">Email</option>
            <option value="SMS">SMS</option>
          </select>
          <select class="rp-select" data-au-status [value]="status()" (change)="status.set($any($event.target).value); page.set(1)" aria-label="Status">
            <option value="">All Statuses</option>
            <option value="SENT">Sent</option>
            <option value="FAILED">Failed</option>
            <option value="PENDING">Pending</option>
          </select>
        }
        @if (kind === 'alert-actions') {
          <input class="rp-input w-40" type="text" data-au-action [value]="actionFilter()" (input)="actionFilter.set($any($event.target).value); page.set(1)" placeholder="Action filter…" aria-label="Action filter" />
        }
        @if (kind === 'device-status') {
          <input class="rp-input w-40" type="text" data-au-device [value]="deviceId()" (input)="deviceId.set($any($event.target).value); page.set(1)" placeholder="Device ID…" aria-label="Device ID" />
        }
        <input class="rp-input" type="search" data-au-search [value]="q()" (input)="q.set($any($event.target).value); page.set(1)" [placeholder]="'REPORTS.AU_SEARCH' | translate" [attr.aria-label]="'REPORTS.AU_SEARCH' | translate" />
        <button type="button" class="rp-btn" (click)="refresh()"><span class="material-icons text-base" [class.animate-spin]="loading()">refresh</span> {{ 'COMMON.REFRESH' | translate }}</button>
      </ng-container>

      @if (exportError()) {<p role="alert" class="text-sm font-semibold text-red-600">{{ exportError() }}</p>}

      <section class="rp-card" style="padding: 0; overflow: hidden">
        @if (error()) {<p role="alert" class="px-4 py-3 text-sm font-semibold text-red-600" data-au-error>{{ error() }}</p>}
        <div class="rp-table-wrap">
          <table class="rp-table">
            <thead><tr>@for (h of def.headers; track h) {<th>{{ h | translate }}</th>}</tr></thead>
            <tbody>
              @for (r of shown(); track r.id) {
                <tr data-au-row>@for (c of r.cells; track $index) {<td [class.whitespace-nowrap]="$index < 3">{{ c }}</td>}</tr>
              } @empty {
                @if (!error()) {
                  <tr><td [attr.colspan]="def.headers.length" class="text-center" style="padding: 40px 12px; color: var(--rp-muted)" data-au-empty>
                    {{ (loading() ? 'REPORTS.AU_LOADING' : 'REPORTS.AU_NONE') | translate }}
                  </td></tr>
                }
              }
            </tbody>
          </table>
        </div>
        <app-pagination [totalItems]="total()" [currentPage]="page()" [pageSize]="pageSize()" [pageSizeOptions]="[25, 50, 100]" [itemLabel]="'REPORTS.AU_ITEMS' | translate"
          (pageChange)="page.set($event)" (pageSizeChange)="pageSize.set($event); page.set(1)" />
      </section>
    </rp-page>
  `,
})
export class AuditLogReportComponent {
  private readonly http = inject(HttpClient);
  private readonly i18n = inject(LocalizationService);
  private readonly urls = inject(ApiUrlService);
  private readonly alertsBase = ((environment as { alertsApiBaseUrl?: string }).alertsApiBaseUrl ?? 'https://api.smartyard.prosperinfotech.com/alerts/api').replace(/\/+$/, '');

  /** The tab, from the route: /reports/audit/<kind>. */
  public readonly kind = (inject(ActivatedRoute).snapshot.routeConfig?.path ?? 'task-audit') as AuditKind;
  public readonly def = KINDS[this.kind] ?? KINDS['task-audit'];

  /** Last 7 days to start with. */
  public readonly from = signal(lastDaysRange(7).from);
  public readonly to = signal(lastDaysRange(7).to);
  public readonly q = signal('');
  public readonly channel = signal('');
  public readonly status = signal('');
  public readonly actionFilter = signal('');
  public readonly deviceId = signal('');
  public readonly page = signal(1);
  public readonly pageSize = signal(this.kind === 'alert-settings-changes' ? 50 : 25);
  public readonly rows = signal<AuditRow[]>([]);
  public readonly total = signal(0);
  public readonly loading = signal(false);
  public readonly error = signal('');
  public readonly exportError = signal('');
  private readonly tick = signal(0);

  /** For Task Audit (no server `q`), filter locally on the page; server-backed tabs already filter via `q`. */
  public readonly shown = computed(() => {
    if (this.kind !== 'task-audit') return this.rows();
    const q = this.q().trim().toLowerCase();
    return q ? this.rows().filter((r) => r.cells.some((c) => c.toLowerCase().includes(q))) : this.rows();
  });

  constructor() {
    toObservable(
      computed(() => ({
        from: this.from(),
        to: this.to(),
        q: this.q().trim(),
        channel: this.channel(),
        status: this.status(),
        action: this.actionFilter().trim(),
        deviceId: this.deviceId().trim(),
        page: this.page(),
        pageSize: this.pageSize(),
        tick: this.tick(),
      })),
    )
      .pipe(
        debounceTime(this.kind === 'task-audit' ? 0 : 150),
        tap(() => {
          this.loading.set(true);
          this.error.set('');
        }),
        switchMap((r) =>
          this.fetchPage(r.page, r.pageSize, r).pipe(
            catchError((e) => {
              const status = e?.status ? ` (HTTP ${e.status})` : '';
              this.show([], 0, `${this.i18n.translate('REPORTS.AU_LOAD_ERROR')}${status}.`);
              return EMPTY;
            }),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((p) => this.show(p.rows, p.total, ''));
  }

  public setFrom(v: string): void {
    this.from.set(v);
    this.page.set(1);
  }
  public setTo(v: string): void {
    this.to.set(v);
    this.page.set(1);
  }
  public refresh(): void {
    this.tick.update((n) => n + 1);
  }

  private fetchPage(
    page: number,
    pageSize: number,
    f: { from: string; to: string; q?: string; channel?: string; status?: string; action?: string; deviceId?: string },
  ): Observable<{ rows: AuditRow[]; total: number }> {
    const w = isoWindow(f.from, f.to);
    const withRange = (p: HttpParams): HttpParams => {
      if (w.from) p = p.set('from', w.from);
      if (w.to) p = p.set('to', w.to);
      return p;
    };
    const withQuery = (p: HttpParams): HttpParams => (f.q ? p.set('q', f.q) : p);

    switch (this.kind) {
      case 'user-activity':
      case 'user-role-changes': {
        const category = this.kind === 'user-activity' ? 'login' : 'users-roles';
        const params = withQuery(withRange(new HttpParams().set('category', category).set('page', page).set('pageSize', pageSize)));
        const mapper = this.kind === 'user-activity' ? loginActivityRow : userRoleChangeRow;
        return this.http.get<any>(`${this.urls.apiUrl}/audit-logs`, { params }).pipe(
          map((r) => {
            const items = itemsOf(r);
            return { rows: items.map(mapper), total: totalOf(r, items.length) };
          }),
        );
      }
      case 'gate-edits': {
        const params = withQuery(withRange(new HttpParams().set('page', page).set('pageSize', pageSize)));
        return this.http.get<any>(`${this.urls.gateApiUrl}/gate/visits/audits`, { params }).pipe(
          map((r) => {
            const items = itemsOf(r);
            return { rows: items.flatMap((x, idx) => gateEditRows(x, idx)), total: totalOf(r, items.length) };
          }),
        );
      }
      case 'alert-actions': {
        let params = withQuery(withRange(new HttpParams().set('page', page).set('pageSize', pageSize)));
        if (f.action) params = params.set('action', f.action);
        return this.http.get<any>(`${this.alertsBase}/alerts/history`, { params }).pipe(
          map((r) => {
            const items = itemsOf(r);
            return { rows: items.map(alertActionRow), total: totalOf(r, items.length) };
          }),
        );
      }
      case 'alert-emails': {
        let params = withQuery(withRange(new HttpParams().set('page', page).set('pageSize', pageSize)));
        if (f.channel) params = params.set('channel', f.channel);
        if (f.status) params = params.set('status', f.status);
        return this.http.get<any>(`${this.alertsBase}/alerts/notifications/log`, { params }).pipe(
          map((r) => {
            const items = itemsOf(r);
            return { rows: items.map(alertEmailRow), total: totalOf(r, items.length) };
          }),
        );
      }
      case 'alert-settings-changes': {
        const params = withQuery(withRange(new HttpParams().set('page', page).set('pageSize', pageSize)));
        return this.http.get<any>(`${this.alertsBase}/alerts/rules/history`, { params }).pipe(
          map((r) => {
            const items = itemsOf(r);
            return { rows: items.map(alertSettingsChangeRow), total: totalOf(r, items.length) };
          }),
        );
      }
      case 'device-status': {
        let params = withQuery(withRange(new HttpParams().set('page', page).set('pageSize', pageSize)));
        if (f.deviceId) params = params.set('deviceId', f.deviceId);
        return this.http.get<any>(`${this.alertsBase}/devices/status-history`, { params }).pipe(
          map((r) => {
            const items = itemsOf(r);
            return { rows: items.map(deviceStatusRow), total: totalOf(r, items.length) };
          }),
        );
      }
      case 'task-audit':
      default: {
        const params = withRange(new HttpParams().set('entity', 'task').set('Page', page).set('PageSize', pageSize));
        return this.http.get<any>(`${this.urls.yardOpsApiUrl}/audit`, { params }).pipe(
          map((r) => {
            const items = itemsOf(r);
            return { rows: items.map(taskAuditRow), total: totalOf(r, items.length) };
          }),
        );
      }
    }
  }

  private show(rows: AuditRow[], total: number, error: string): void {
    this.rows.set(rows);
    this.total.set(total);
    this.error.set(error);
    this.loading.set(false);
  }

  /** Every line matching the active filters (all pages, 100 at a time, up to 5,000). */
  public export(format: RpExportFormat): void {
    this.exportError.set('');
    const size = 100;
    const filters = {
      from: this.from(),
      to: this.to(),
      q: this.q().trim(),
      channel: this.channel(),
      status: this.status(),
      action: this.actionFilter().trim(),
      deviceId: this.deviceId().trim(),
    };
    this.fetchPage(1, size, filters)
      .pipe(
        expand((p, i) => (p.rows.length === size && (i + 2) * size <= 5000 ? this.fetchPage(i + 2, size, filters) : EMPTY)),
        reduce((all, p) => all.concat(p.rows), [] as AuditRow[]),
      )
      .subscribe({
        next: (all) => this.save(format, all),
        error: () => this.exportError.set(this.i18n.translate('REPORTS.AU_EXPORT_ERROR')),
      });
  }

  private save(format: RpExportFormat, all: AuditRow[]): void {
    const q = this.q().trim().toLowerCase();
    const list = this.kind === 'task-audit' && q ? all.filter((r) => r.cells.some((c) => c.toLowerCase().includes(q))) : all;
    const title = this.i18n.translate(this.def.title);
    const period = [this.from() || '…', this.to() || '…'].join(' – ') + (q ? ` · "${this.q().trim()}"` : '');
    const head = this.def.headers.map((h) => this.i18n.translate(h));
    (format === 'excel' ? downloadExcel : downloadCsv)(this.kind, title, period, [{ title: `${title} (${list.length})`, head, rows: list.map((r) => r.cells) }]);
  }
}
