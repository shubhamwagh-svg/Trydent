import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from 'environment/environment';
import { Chart, Field, Period, Row, Rule, SavedReport, SourceId } from './custom-report';
import { ScheduledReport } from './reports-demo.data';

export interface CustomReportPayload {
  name: string;
  description: string;
  source: SourceId;
  cols: string[];
  period: Period;
  rules: Rule[];
  groupBys: string[];
  chart: Chart;
  sortBy: string;
  asc: boolean;
  format: 'csv' | 'xlsx';
  schedule: '' | 'Daily' | 'Weekly' | 'Monthly';
  recipients: string[];
}

export interface CustomReportQueryRequest {
  source: SourceId;
  cols: string[];
  period: Period;
  dateFrom?: string | null;
  dateTo?: string | null;
  rules: Rule[];
  groupBys: string[];
  sortBy?: string;
  asc: boolean;
  page?: number;
  pageSize?: number;
}

export interface CustomReportQueryResponse {
  columns: Field[];
  items: Row[];
  groups: { label: string; count: number }[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface SchedulePayload {
  name: string;
  kind: 'Inbuilt' | 'Custom';
  report: string;
  frequency: ScheduledReport['frequency'];
  time: string;
  day: number;
  timezone: string;
  format: 'CSV' | 'Excel';
  recipients: string[];
}

export type DeliveryStatus = 'SENT' | 'PARTIAL' | 'FAILED' | 'PENDING' | 'SKIPPED';
export type DeliveryTrigger = 'SCHEDULED' | 'MANUAL' | 'RETRY';

export interface DeliveryRecipientLog {
  email: string;
  status: string;
  sentAt: string | null;
  providerMessageId?: string | null;
  errorMessage?: string | null;
}

export interface DeliveryLogItem {
  logId: string;
  scheduleId: string;
  scheduleName: string;
  kind: string;
  report: string;
  trigger: DeliveryTrigger;
  format: string;
  rowCount: number;
  fileName: string;
  fileSizeBytes: number;
  status: DeliveryStatus;
  mailSent: boolean;
  sentCount: number;
  failedCount: number;
  recipients: DeliveryRecipientLog[];
  startedAt: string;
  completedAt: string | null;
  durationMs: number;
  errorMessage: string | null;
  retryCount: number;
  triggeredBy: string;
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
}

const pick = (o: any, ...keys: string[]): any => {
  for (const k of keys) {
    const v = o?.[k] ?? o?.[k[0].toUpperCase() + k.slice(1)];
    if (v !== undefined && v !== null) return v;
  }
  return undefined;
};

const arrOf = (r: any): any[] => (Array.isArray(r) ? r : (pick(r, 'items', 'data') ?? []));

const mapSavedReport = (r: any): SavedReport => {
  const groupBysRaw = pick(r, 'groupBys');
  const groupBys = Array.isArray(groupBysRaw) ? groupBysRaw.map(String) : [];
  const groupBy = String(pick(r, 'groupBy') ?? groupBys[0] ?? '');
  const fmt = String(pick(r, 'format') ?? 'csv').toLowerCase() === 'xlsx' ? 'xlsx' : 'csv';
  const recRaw = pick(r, 'recipients');
  return {
    id: String(pick(r, 'id') ?? ''),
    name: String(pick(r, 'name') ?? ''),
    description: String(pick(r, 'description') ?? ''),
    source: (pick(r, 'source') ?? 'gate') as SourceId,
    cols: Array.isArray(pick(r, 'cols')) ? pick(r, 'cols').map(String) : [],
    rules: Array.isArray(pick(r, 'rules')) ? pick(r, 'rules') : [],
    period: (pick(r, 'period') ?? 'all') as Period,
    groupBy,
    groupBys: groupBys.length ? groupBys : groupBy ? [groupBy] : [],
    chart: (pick(r, 'chart') ?? 'bar') as Chart,
    sortBy: String(pick(r, 'sortBy') ?? ''),
    asc: pick(r, 'asc') !== false,
    format: fmt,
    schedule: (pick(r, 'schedule') ?? '') as SavedReport['schedule'],
    recipients: Array.isArray(recRaw) ? recRaw.map(String) : [],
    savedAt: Date.parse(String(pick(r, 'updatedAt', 'createdAt', 'savedAt') ?? '')) || Date.now(),
  };
};

const mapSchedule = (r: any): ScheduledReport => {
  const recRaw = pick(r, 'recipients');
  const recipients = Array.isArray(recRaw) ? recRaw.map(String).join(', ') : String(recRaw ?? '');
  const fmtRaw = String(pick(r, 'format') ?? 'CSV').toLowerCase();
  const fmt = fmtRaw === 'excel' || fmtRaw === 'xlsx' ? 'Excel' : 'CSV';
  const rawId = pick(r, 'id');
  return {
    id: typeof rawId === 'number' ? rawId : (Number(String(rawId ?? '').replace(/\D/g, '').slice(-12)) || Date.now()),
    serverId: rawId != null ? String(rawId) : undefined,
    name: String(pick(r, 'name') ?? ''),
    kind: String(pick(r, 'kind') ?? 'Inbuilt') === 'Custom' ? 'Custom' : 'Inbuilt',
    report: String(pick(r, 'report') ?? ''),
    frequency: (pick(r, 'frequency') ?? 'Daily') as ScheduledReport['frequency'],
    time: String(pick(r, 'time') ?? '08:00').slice(0, 5),
    day: Number(pick(r, 'day')) || 1,
    format: fmt,
    recipients,
    lastRun: String(pick(r, 'lastRunAt', 'lastRun') ?? '—'),
    nextRun: String(pick(r, 'nextRunAt', 'nextRun') ?? '—'),
    active: pick(r, 'active') !== false,
    lastRunStatus: pick(r, 'lastRunStatus') ? String(pick(r, 'lastRunStatus')) : undefined,
  } as ScheduledReport & { serverId?: string; lastRunStatus?: string };
};

const mapDeliveryLog = (r: any): DeliveryLogItem => ({
  logId: String(pick(r, 'logId', 'id') ?? ''),
  scheduleId: String(pick(r, 'scheduleId') ?? ''),
  scheduleName: String(pick(r, 'scheduleName') ?? '—'),
  kind: String(pick(r, 'kind') ?? 'Inbuilt'),
  report: String(pick(r, 'report') ?? ''),
  trigger: (String(pick(r, 'trigger') ?? 'SCHEDULED').toUpperCase() as DeliveryTrigger),
  format: String(pick(r, 'format') ?? 'CSV'),
  rowCount: Number(pick(r, 'rowCount')) || 0,
  fileName: String(pick(r, 'fileName') ?? ''),
  fileSizeBytes: Number(pick(r, 'fileSizeBytes')) || 0,
  status: (String(pick(r, 'status') ?? 'PENDING').toUpperCase() as DeliveryStatus),
  mailSent: Boolean(pick(r, 'mailSent')),
  sentCount: Number(pick(r, 'sentCount')) || 0,
  failedCount: Number(pick(r, 'failedCount')) || 0,
  recipients: Array.isArray(pick(r, 'recipients'))
    ? pick(r, 'recipients').map((x: any) => ({
        email: String(pick(x, 'email') ?? ''),
        status: String(pick(x, 'status') ?? 'PENDING').toUpperCase(),
        sentAt: pick(x, 'sentAt') ? String(pick(x, 'sentAt')) : null,
        providerMessageId: pick(x, 'providerMessageId') ?? null,
        errorMessage: pick(x, 'errorMessage') ?? null,
      }))
    : [],
  startedAt: String(pick(r, 'startedAt', 'createdAt') ?? ''),
  completedAt: pick(r, 'completedAt') ? String(pick(r, 'completedAt')) : null,
  durationMs: Number(pick(r, 'durationMs')) || 0,
  errorMessage: pick(r, 'errorMessage') ? String(pick(r, 'errorMessage')) : null,
  retryCount: Number(pick(r, 'retryCount')) || 0,
  triggeredBy: String(pick(r, 'triggeredBy') ?? 'system'),
});

function toParams(obj: Record<string, string | number | undefined | null>): HttpParams {
  let p = new HttpParams();
  for (const [k, v] of Object.entries(obj)) {
    if (v !== undefined && v !== null && v !== '') p = p.set(k, String(v));
  }
  return p;
}

/**
 * Backend API client for Custom Reports & Scheduled Reports
 * (implements all 17 endpoints in custom_and_scheduled_reports_api_spec.md).
 */
@Injectable({ providedIn: 'root' })
export class ReportsApiService {
  private readonly http = inject(HttpClient);
  private readonly base = (
    (environment as { reportsApiBaseUrl?: string; alertsApiBaseUrl?: string }).reportsApiBaseUrl ||
    environment.alertsApiBaseUrl ||
    'https://api.smartyard.prosperinfotech.com/alerts/api'
  ).replace(/\/+$/, '');

  // ---- Custom Reports CRUD ----
  listCustom(q?: { q?: string; source?: string; page?: number; pageSize?: number }): Observable<PagedResult<SavedReport>> {
    const params = toParams({ q: q?.q, source: q?.source, page: q?.page ?? 1, pageSize: q?.pageSize ?? 50 });
    return this.http.get<any>(`${this.base}/reports/custom`, { params }).pipe(
      map((r) => {
        const items = arrOf(r).map(mapSavedReport);
        return {
          items,
          page: Number(pick(r, 'page')) || 1,
          pageSize: Number(pick(r, 'pageSize')) || items.length,
          totalCount: Number(pick(r, 'totalCount')) || items.length,
        };
      }),
    );
  }

  getCustom(id: string): Observable<SavedReport> {
    return this.http.get<any>(`${this.base}/reports/custom/${encodeURIComponent(id)}`).pipe(map(mapSavedReport));
  }

  createCustom(body: CustomReportPayload): Observable<SavedReport> {
    return this.http.post<any>(`${this.base}/reports/custom`, body).pipe(map(mapSavedReport));
  }

  updateCustom(id: string, body: CustomReportPayload): Observable<SavedReport> {
    return this.http.put<any>(`${this.base}/reports/custom/${encodeURIComponent(id)}`, body).pipe(map(mapSavedReport));
  }

  deleteCustom(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/reports/custom/${encodeURIComponent(id)}`);
  }

  // ---- Server-side Query & Export ----
  queryCustom(body: CustomReportQueryRequest): Observable<CustomReportQueryResponse> {
    return this.http.post<any>(`${this.base}/reports/custom/query`, body).pipe(
      map((r) => {
        const items = arrOf(r);
        return {
          columns: Array.isArray(pick(r, 'columns')) ? pick(r, 'columns') : [],
          items,
          groups: Array.isArray(pick(r, 'groups')) ? pick(r, 'groups') : [],
          page: Number(pick(r, 'page')) || 1,
          pageSize: Number(pick(r, 'pageSize')) || 200,
          totalCount: Number(pick(r, 'totalCount')) || items.length,
        };
      }),
    );
  }

  exportCustom(body: CustomReportQueryRequest & { format: 'csv' | 'xlsx'; fileName: string }): Observable<Blob> {
    return this.http.post(`${this.base}/reports/custom/export`, body, { responseType: 'blob' });
  }

  // ---- Scheduled Reports CRUD & Dispatch ----
  listSchedules(q?: { q?: string; status?: string; kind?: string; page?: number; pageSize?: number }): Observable<PagedResult<ScheduledReport>> {
    const params = toParams({
      q: q?.q,
      status: q?.status ?? 'all',
      kind: q?.kind ?? 'all',
      page: q?.page ?? 1,
      pageSize: q?.pageSize ?? 10,
    });
    return this.http.get<any>(`${this.base}/reports/schedules`, { params }).pipe(
      map((r) => {
        const items = arrOf(r).map(mapSchedule);
        return {
          items,
          page: Number(pick(r, 'page')) || 1,
          pageSize: Number(pick(r, 'pageSize')) || items.length,
          totalCount: Number(pick(r, 'totalCount')) || items.length,
        };
      }),
    );
  }

  getSchedule(id: string): Observable<ScheduledReport> {
    return this.http.get<any>(`${this.base}/reports/schedules/${encodeURIComponent(id)}`).pipe(map(mapSchedule));
  }

  createSchedule(body: SchedulePayload): Observable<ScheduledReport> {
    return this.http.post<any>(`${this.base}/reports/schedules`, body).pipe(map(mapSchedule));
  }

  updateSchedule(id: string, body: SchedulePayload): Observable<ScheduledReport> {
    return this.http.put<any>(`${this.base}/reports/schedules/${encodeURIComponent(id)}`, body).pipe(map(mapSchedule));
  }

  setScheduleStatus(id: string, active: boolean): Observable<ScheduledReport> {
    return this.http
      .patch<any>(`${this.base}/reports/schedules/${encodeURIComponent(id)}/status`, { active })
      .pipe(map(mapSchedule));
  }

  deleteSchedule(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/reports/schedules/${encodeURIComponent(id)}`);
  }

  runScheduleNow(id: string): Observable<{ logId: string; scheduleId: string; status: string; queuedAt: string }> {
    return this.http.post<{ logId: string; scheduleId: string; status: string; queuedAt: string }>(
      `${this.base}/reports/schedules/${encodeURIComponent(id)}/run-now`,
      {},
    );
  }

  // ---- Email Delivery Logs & Retry ----
  scheduleLogs(
    id: string,
    q?: { status?: string; from?: string; to?: string; page?: number; pageSize?: number },
  ): Observable<PagedResult<DeliveryLogItem>> {
    const params = toParams({ status: q?.status, from: q?.from, to: q?.to, page: q?.page ?? 1, pageSize: q?.pageSize ?? 25 });
    return this.http.get<any>(`${this.base}/reports/schedules/${encodeURIComponent(id)}/logs`, { params }).pipe(
      map((r) => {
        const items = arrOf(r).map(mapDeliveryLog);
        return {
          items,
          page: Number(pick(r, 'page')) || 1,
          pageSize: Number(pick(r, 'pageSize')) || 25,
          totalCount: Number(pick(r, 'totalCount')) || items.length,
        };
      }),
    );
  }

  deliveryLogs(q?: {
    scheduleId?: string;
    status?: string;
    trigger?: string;
    recipient?: string;
    from?: string;
    to?: string;
    page?: number;
    pageSize?: number;
  }): Observable<PagedResult<DeliveryLogItem>> {
    const params = toParams({
      scheduleId: q?.scheduleId,
      status: q?.status,
      trigger: q?.trigger,
      recipient: q?.recipient,
      from: q?.from,
      to: q?.to,
      page: q?.page ?? 1,
      pageSize: q?.pageSize ?? 25,
    });
    return this.http.get<any>(`${this.base}/reports/delivery-logs`, { params }).pipe(
      map((r) => {
        const items = arrOf(r).map(mapDeliveryLog);
        return {
          items,
          page: Number(pick(r, 'page')) || 1,
          pageSize: Number(pick(r, 'pageSize')) || 25,
          totalCount: Number(pick(r, 'totalCount')) || items.length,
        };
      }),
    );
  }

  retryDeliveryLog(logId: string): Observable<{ logId: string; status: string }> {
    return this.http.post<{ logId: string; status: string }>(
      `${this.base}/reports/delivery-logs/${encodeURIComponent(logId)}/retry`,
      {},
    );
  }
}
