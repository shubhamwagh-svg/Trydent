import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, forkJoin, map } from 'rxjs';
import { environment } from 'environment/environment';

/** Alert level and status words as the alerts service sends them. */
export type AlertLevel = 'LOW' | 'MEDIUM' | 'HIGH' | 'CRITICAL';
export type AlertState = 'OPEN' | 'ACKNOWLEDGED' | 'IN_PROGRESS' | 'RESOLVED';

export const ALERT_LEVELS: AlertLevel[] = ['CRITICAL', 'HIGH', 'MEDIUM', 'LOW'];
export const ALERT_STATES: AlertState[] = ['OPEN', 'ACKNOWLEDGED', 'IN_PROGRESS', 'RESOLVED'];
export const ALERT_MODULES = ['GATE_IN', 'GATE_OUT', 'TASKS', 'YARD', 'OPERATOR', 'HOLDS', 'INVENTORY', 'DEVICES', 'SECURITY'];

/** GATE_IN → Gate In. */
export const moduleName = (m: string): string => m.replace(/_/g, ' ').toLowerCase().replace(/\b\w/g, (c) => c.toUpperCase());

/** One alert (AlertDto). Times are ISO strings; empty strings / null when not sent. */
export interface Alert {
  id: string;
  internalId: string;
  code: string;
  module: string;
  level: AlertLevel;
  status: AlertState;
  title: string;
  description: string;
  containerNo: string;
  taskId: string;
  visitId: string;
  deviceId: string;
  equipmentId: string;
  operatorId: string;
  location: string;
  expectedValue: string;
  actualValue: string;
  occurredAt: string;
  raisedAt: string;
  dueAt: string;
  images: string[];
  documents: string[];
  systemAction: string;
  basis: string;
  assignedTo: string;
  acknowledgedBy: string;
  acknowledgedAt: string;
  escalationLevel: number;
  escalatedTo: string;
  actionTaken: string;
  closureReason: string;
  closedBy: string;
  closedAt: string;
  occurrenceCount: number;
  lastOccurredAt: string;
}

export interface AlertNote {
  id: string;
  text: string;
  images: string[];
  documents: string[];
  createdBy: string;
  createdAt: string;
}

export interface AlertHistoryEntry {
  id: string;
  action: string;
  fromStatus: string;
  toStatus: string;
  oldValue: string;
  newValue: string;
  details: string;
  performedBy: string;
  performedAt: string;
}

export interface AlertDetail {
  alert: Alert;
  notes: AlertNote[];
  history: AlertHistoryEntry[];
}

export interface AlertSummary {
  open: number;
  acknowledged: number;
  inProgress: number;
  resolved: number;
  /** Null for one module: the server counts these only over all modules. */
  escalated: number | null;
  overdueSla: number | null;
  criticalOpen: number;
  byLevel: Record<string, number>;
  byModule: Record<string, number>;
}

export interface AlertPage {
  items: Alert[];
  total: number;
}

/** Filters of GET /alerts (and /alerts/export). Empty values are not sent. */
export interface AlertQuery {
  page?: number;
  pageSize?: number;
  /** One alert type (rule code). */
  code?: string;
  module?: string;
  /** Operator filter; pass `'me'` to resolve from the logged-in user's JWT claims. */
  operatorId?: string;
  level?: string;
  status?: string;
  q?: string;
  from?: string;
  to?: string;
  /** raised_asc | due_asc | level_desc; default newest first. */
  sort?: string;
}

/** Reads camel or Pascal case. */
const pick = (o: any, key: string): any => o?.[key] ?? o?.[key.charAt(0).toUpperCase() + key.slice(1)];
const s = (o: any, key: string): string => {
  const v = pick(o, key);
  return v == null ? '' : String(v);
};
const n = (o: any, key: string): number => Number(pick(o, key)) || 0;
const list = (o: any, key: string): string[] => (Array.isArray(pick(o, key)) ? pick(o, key).map(String) : []);
const arr = (r: any): any[] => (Array.isArray(r) ? r : Array.isArray(pick(r, 'items')) ? pick(r, 'items') : []);

export function mapAlert(a: any): Alert {
  return {
    id: s(a, 'id'), internalId: s(a, 'internalId'), code: s(a, 'code'), module: s(a, 'module'),
    level: (s(a, 'level').toUpperCase() || 'LOW') as AlertLevel, status: (s(a, 'status').toUpperCase() || 'OPEN') as AlertState,
    title: s(a, 'title'), description: s(a, 'description'), containerNo: s(a, 'containerNo'), taskId: s(a, 'taskId'), visitId: s(a, 'visitId'),
    deviceId: s(a, 'deviceId'), equipmentId: s(a, 'equipmentId'), operatorId: s(a, 'operatorId'), location: s(a, 'location'),
    expectedValue: s(a, 'expectedValue'), actualValue: s(a, 'actualValue'),
    occurredAt: s(a, 'occurredAt'), raisedAt: s(a, 'raisedAt'), dueAt: s(a, 'dueAt'),
    images: list(a, 'images'), documents: list(a, 'documents'), systemAction: s(a, 'systemAction'), basis: s(a, 'basis'),
    assignedTo: s(a, 'assignedTo') || s(a, 'assignee') || s(a, 'assignedToName') || s(a, 'assignedUser'),
    acknowledgedBy: s(a, 'acknowledgedBy'), acknowledgedAt: s(a, 'acknowledgedAt'),
    escalationLevel: n(a, 'escalationLevel'), escalatedTo: s(a, 'escalatedTo'),
    actionTaken: s(a, 'actionTaken'), closureReason: s(a, 'closureReason'), closedBy: s(a, 'closedBy'), closedAt: s(a, 'closedAt'),
    occurrenceCount: n(a, 'occurrenceCount'), lastOccurredAt: s(a, 'lastOccurredAt'),
  };
}

const mapNote = (x: any): AlertNote => ({ id: s(x, 'id'), text: s(x, 'text'), images: list(x, 'images'), documents: list(x, 'documents'), createdBy: s(x, 'createdBy'), createdAt: s(x, 'createdAt') });
export const mapHistory = (x: any): AlertHistoryEntry => ({
  id: s(x, 'id'), action: s(x, 'action'), fromStatus: s(x, 'fromStatus'), toStatus: s(x, 'toStatus'), oldValue: s(x, 'oldValue'), newValue: s(x, 'newValue'),
  details: s(x, 'details'), performedBy: s(x, 'performedBy'), performedAt: s(x, 'performedAt'),
});

export function mapSummary(r: any): AlertSummary {
  return {
    open: n(r, 'totalOpen'), acknowledged: n(r, 'totalAcknowledged'), inProgress: n(r, 'totalInProgress'), resolved: n(r, 'totalResolved'),
    escalated: n(r, 'totalEscalated'), overdueSla: n(r, 'totalOverdueSla'), criticalOpen: n(r, 'criticalOpen'),
    byLevel: pick(r, 'byLevel') ?? {}, byModule: pick(r, 'byModule') ?? {},
  };
}

function params(q: Record<string, unknown>): HttpParams {
  let p = new HttpParams();
  for (const [k, v] of Object.entries(q)) if (v !== undefined && v !== null && v !== '') p = p.set(k, String(v));
  return p;
}

/**
 * The alerts service (CFS.Alerts): list, counts, detail and history, export, and the alert actions (acknowledge,
 * assign, note, resolve). The site and client go in the X-Site-Id / X-Client-Id headers (api interceptor).
 */
@Injectable({ providedIn: 'root' })
export class AlertsApi {
  private readonly http = inject(HttpClient);
  private readonly base = (environment as { alertsApiBaseUrl?: string }).alertsApiBaseUrl ?? 'https://api.smartyard.prosperinfotech.com/alerts/api';
  private url(id: string, tail = ''): string {
    return `${this.base}/alerts/${encodeURIComponent(id)}${tail}`;
  }

  /** GET /alerts: one page. */
  list(q: AlertQuery): Observable<AlertPage> {
    return this.http.get<any>(`${this.base}/alerts`, { params: params({ ...q }) }).pipe(
      map((r) => ({ items: arr(r).map(mapAlert), total: n(r, 'totalCount') || arr(r).length })),
    );
  }

  /** GET /alerts/summary: counts by status, level and module. */
  summary(from?: string, to?: string): Observable<AlertSummary> {
    return this.http.get<any>(`${this.base}/alerts/summary`, { params: params({ from, to }) }).pipe(map(mapSummary));
  }

  /** How many alerts match: the list's total, without reading them. */
  count(q: AlertQuery): Observable<number> {
    return this.list({ ...q, page: 1, pageSize: 1 }).pipe(map((r) => r.total));
  }

  /** The summary of one module in a single request via GET /alerts/summary?module=... */
  moduleSummary(module: string, from?: string, to?: string): Observable<AlertSummary> {
    return this.http.get<any>(`${this.base}/alerts/summary`, { params: params({ module, from, to }) }).pipe(map(mapSummary));
  }

  /** Per-code counts from GET /alerts/counts/by-code (`open` = not resolved). */
  byCode(from?: string, to?: string): Observable<{ code: string; total: number; open: number }[]> {
    return this.http.get<any[]>(`${this.base}/alerts/counts/by-code`, { params: params({ from, to }) }).pipe(
      map((rows) =>
        (Array.isArray(rows) ? rows : []).map((r) => {
          const total = n(r, 'total');
          const resolved = n(r, 'resolved');
          const open = Math.max(0, total - resolved);
          return { code: String(pick(r, 'code') ?? ''), total, open };
        }),
      ),
    );
  }

  /** GET /alerts/{id}: the alert with its notes and history (id: ALT-000123 or the UUID). */
  detail(id: string): Observable<AlertDetail> {
    return this.http.get<any>(this.url(id)).pipe(
      map((r) => ({ alert: mapAlert(pick(r, 'alert') ?? r), notes: arr(pick(r, 'notes')).map(mapNote), history: arr(pick(r, 'history')).map(mapHistory) })),
    );
  }

  /** GET /alerts/{id}/history. */
  history(id: string): Observable<AlertHistoryEntry[]> {
    return this.http.get<any>(this.url(id, '/history')).pipe(map((r) => arr(r).map(mapHistory)));
  }

  /** GET /alerts/export?format=csv with the list's filters: the file. */
  export(q: AlertQuery, format: 'csv' | 'json' = 'csv'): Observable<Blob> {
    const { page: _p, pageSize: _s, sort: _o, q: _q, ...filters } = q;
    return this.http.get(`${this.base}/alerts/export`, { params: params({ format, ...filters }), responseType: 'blob' });
  }

  /** POST /alerts/{id}/acknowledge: OPEN → ACKNOWLEDGED. */
  acknowledge(id: string, note?: string): Observable<Alert> {
    return this.http.post<any>(this.url(id, '/acknowledge'), { note: note || null }).pipe(map(mapAlert));
  }

  /** POST /alerts/{id}/assign. */
  assign(id: string, assignee: string, note?: string): Observable<Alert> {
    return this.http.post<any>(this.url(id, '/assign'), { assignee, note: note || null }).pipe(map(mapAlert));
  }

  /** POST /alerts/{id}/notes: adds a note (the alert moves to IN_PROGRESS). Answers the whole detail. */
  addNote(id: string, text: string): Observable<AlertDetail> {
    return this.http.post<any>(this.url(id, '/notes'), { text, images: [], documents: [] }).pipe(
      map((r) => ({ alert: mapAlert(pick(r, 'alert') ?? r), notes: arr(pick(r, 'notes')).map(mapNote), history: arr(pick(r, 'history')).map(mapHistory) })),
    );
  }

  /** POST /alerts/{id}/resolve: actionTaken is required. */
  resolve(id: string, actionTaken: string, closureReason?: string): Observable<Alert> {
    return this.http.post<any>(this.url(id, '/resolve'), { actionTaken, closureReason: closureReason || null, images: [], documents: [] }).pipe(map(mapAlert));
  }
}
