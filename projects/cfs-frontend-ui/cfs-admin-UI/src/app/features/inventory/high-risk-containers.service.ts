import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, computed, effect, inject, signal, untracked } from '@angular/core';
import { Observable, catchError, map, of, tap, throwError } from 'rxjs';
import { AuthService } from 'core/services/auth/auth.service';
import { NotificationsFeedService } from 'core/services/notifications-feed.service';
import { environment } from 'environment/environment';

export type HighRiskCategory = 'Expensive Material' | 'Specific Customer' | 'Fragile / Sensitive' | 'Other';

export const HIGH_RISK_CATEGORIES: HighRiskCategory[] = [
  'Expensive Material',
  'Specific Customer',
  'Fragile / Sensitive',
  'Other',
];

export type HighRiskLogAction = 'Added to High Risk' | 'Updated' | 'Removed from High Risk' | 'Alert Triggered';

export interface HighRiskLog {
  id: string;
  at: string;
  action: HighRiskLogAction;
  by: string;
  eventType?: string | null;
  details: string;
  mailSent?: boolean | null;
  errorMessage?: string | null;
}

export interface HighRiskContainer {
  id: string;
  containerNo: string;
  category: HighRiskCategory;
  /** Expensive material description or specific customer name. */
  subject: string;
  /** Email addresses notified whenever movement or events happen on this container. */
  emails: string[];
  notes: string;
  isActive?: boolean;
  createdBy: string;
  createdAt: string;
  updatedAt: string;
  logs: HighRiskLog[];
}

export interface HighRiskDraft {
  containerNo: string;
  category: HighRiskCategory;
  subject: string;
  emails: string[];
  notes: string;
}

export interface HighRiskQuery {
  q?: string;
  category?: string;
  from?: string;
  to?: string;
  includeInactive?: boolean;
  page?: number;
  pageSize?: number;
}

export interface HighRiskCounts {
  total: number;
  expensive: number;
  customer: number;
  recipients: number;
}

export interface HighRiskListResponse {
  items: HighRiskContainer[];
  page: number;
  pageSize: number;
  totalCount: number;
  counts: HighRiskCounts;
}

export interface HighRiskLookupItem {
  containerNo: string;
  category: HighRiskCategory;
}

export interface HighRiskAlertDeliveryRecipient {
  email: string;
  status: 'SENT' | 'PARTIAL' | 'FAILED' | 'PENDING' | string;
  sentAt?: string | null;
  errorMessage?: string | null;
}

export interface HighRiskAlertDeliveryLog {
  logId: string;
  containerNo: string;
  eventType: string;
  eventAt: string;
  status: 'SENT' | 'PARTIAL' | 'FAILED' | 'PENDING' | string;
  mailSent: boolean;
  recipients: HighRiskAlertDeliveryRecipient[];
  errorMessage?: string | null;
}

const EMAIL_RE = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;
export const isValidEmail = (email: string): boolean => EMAIL_RE.test(email.trim());

const normNo = (no: unknown): string => String(no ?? '').toUpperCase().replace(/\s+/g, '');

const pick = (r: any, key: string): any => r?.[key] ?? r?.[key.charAt(0).toUpperCase() + key.slice(1)];

const listOf = (r: any): any[] => {
  if (Array.isArray(r)) return r;
  const items = pick(r, 'items') ?? pick(r, 'data') ?? pick(r, 'results');
  return Array.isArray(items) ? items : [];
};

export function mapHighRiskLog(l: any): HighRiskLog {
  const rawAction = String(pick(l, 'action') ?? 'Alert Triggered');
  const action: HighRiskLogAction =
    rawAction === 'Added to High Risk' ||
    rawAction === 'Updated' ||
    rawAction === 'Removed from High Risk' ||
    rawAction === 'Alert Triggered'
      ? rawAction
      : 'Alert Triggered';
  return {
    id: String(pick(l, 'id') ?? ''),
    at: String(pick(l, 'at') ?? pick(l, 'createdAt') ?? ''),
    action,
    by: String(pick(l, 'by') ?? pick(l, 'performedBy') ?? 'system'),
    eventType: pick(l, 'eventType') ?? null,
    details: String(pick(l, 'details') ?? ''),
    mailSent: typeof pick(l, 'mailSent') === 'boolean' ? pick(l, 'mailSent') : null,
    errorMessage: pick(l, 'errorMessage') ?? null,
  };
}

export function mapHighRiskContainer(d: any): HighRiskContainer {
  const rawCat = String(pick(d, 'category') ?? 'Other');
  const category: HighRiskCategory = (HIGH_RISK_CATEGORIES as string[]).includes(rawCat)
    ? (rawCat as HighRiskCategory)
    : 'Other';
  const rawEmails = pick(d, 'emails');
  const emails = Array.isArray(rawEmails) ? rawEmails.map((e: unknown) => String(e).trim()).filter(Boolean) : [];
  const rawLogs = pick(d, 'logs');
  return {
    id: String(pick(d, 'id') ?? ''),
    containerNo: normNo(pick(d, 'containerNo')),
    category,
    subject: String(pick(d, 'subject') ?? ''),
    emails,
    notes: String(pick(d, 'notes') ?? ''),
    isActive: typeof pick(d, 'isActive') === 'boolean' ? pick(d, 'isActive') : true,
    createdBy: String(pick(d, 'createdBy') ?? ''),
    createdAt: String(pick(d, 'createdAt') ?? ''),
    updatedAt: String(pick(d, 'updatedAt') ?? pick(d, 'createdAt') ?? ''),
    logs: Array.isArray(rawLogs) ? rawLogs.map(mapHighRiskLog) : [],
  };
}

export function highRiskApiError(err: unknown): string {
  const e = err as HttpErrorResponse;
  const body = e?.error;
  const msg = typeof body === 'string' ? body : body?.message || body?.title || body?.error;
  if (typeof msg === 'string' && msg.trim() && msg.length < 300) return msg.trim();
  if (e?.status === 0) return 'Cannot reach the server. Check your connection and try again.';
  if (e?.status === 401) return 'Your session has expired. Please sign in again.';
  if (e?.status === 403) return 'You do not have permission to manage High Risk containers.';
  if (e?.status === 404) return 'High Risk container record was not found.';
  if (e?.status === 409) return 'This container is already flagged as High Risk.';
  return 'Could not save High Risk container. Please try again.';
}

/**
 * Manages High Risk containers (expensive materials / specific customers), audit & movement logs,
 * and email delivery status via `/api/v1/inventory/high-risk`.
 * Auth & tenant headers (`X-Site-Id`, `X-Client-Id`) are attached automatically by `apiInterceptor`.
 */
@Injectable({ providedIn: 'root' })
export class HighRiskContainersService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService, { optional: true });
  private readonly notifications = inject(NotificationsFeedService, { optional: true });

  private readonly base = `${String(
    (environment as { inventoryApiBaseUrl?: string }).inventoryApiBaseUrl ||
      'https://api.smartyard.prosperinfotech.com/gate/api/v1',
  ).replace(/\/+$/, '')}/inventory/high-risk`;

  private readonly _items = signal<HighRiskContainer[]>([]);
  public readonly items = this._items.asReadonly();

  private readonly _lookup = signal<Map<string, HighRiskLookupItem>>(new Map());
  private readonly _counts = signal<HighRiskCounts | null>(null);

  public readonly loading = signal(false);
  public readonly loaded = signal(false);
  public readonly loadError = signal('');
  public readonly totalCount = signal(0);

  private lookupRequested = false;

  public readonly indexByContainer = computed(() => {
    const map = new Map<string, HighRiskContainer>();
    for (const item of this._items()) {
      map.set(normNo(item.containerNo), item);
    }
    return map;
  });

  public readonly counts = computed<HighRiskCounts>(() => {
    const server = this._counts();
    if (server) return server;
    const list = this._items();
    const emails = new Set<string>();
    let expensive = 0;
    let customer = 0;
    for (const x of list) {
      if (x.category === 'Expensive Material') expensive++;
      if (x.category === 'Specific Customer') customer++;
      for (const e of x.emails) emails.add(e.toLowerCase());
    }
    return { total: list.length, expensive, customer, recipients: emails.size };
  });

  constructor() {
    let first = true;
    effect(() => {
      this.auth?.selectedSiteId?.();
      this.auth?.selectedClientId?.();
      if (first) return void (first = false);
      untracked(() => {
        this._items.set([]);
        this._lookup.set(new Map());
        this._counts.set(null);
        this.totalCount.set(0);
        this.loaded.set(false);
        this.lookupRequested = false;
      });
    });
  }

  private params(q: Record<string, unknown> = {}): HttpParams {
    let p = new HttpParams();
    for (const [k, v] of Object.entries(q)) {
      if (v !== undefined && v !== null && v !== '') p = p.set(k, String(v));
    }
    return p;
  }

  private computeCounts(list: HighRiskContainer[]): HighRiskCounts {
    const emails = new Set<string>();
    let expensive = 0;
    let customer = 0;
    for (const x of list) {
      if (x.category === 'Expensive Material') expensive++;
      if (x.category === 'Specific Customer') customer++;
      for (const e of x.emails) emails.add(e.toLowerCase());
    }
    return { total: list.length, expensive, customer, recipients: emails.size };
  }

  /** Fast synchronous check for Inventory list `!` icon and Yes/No filter. */
  public isHighRisk(containerNo: string): boolean {
    const no = normNo(containerNo);
    return this.indexByContainer().has(no) || this._lookup().has(no);
  }

  public get(containerNo: string): HighRiskContainer | undefined {
    return this.indexByContainer().get(normNo(containerNo));
  }

  public categoryOf(containerNo: string): HighRiskCategory | undefined {
    const no = normNo(containerNo);
    return this.indexByContainer().get(no)?.category ?? this._lookup().get(no)?.category;
  }

  /** 1. GET /inventory/high-risk — paginated, filtered list. */
  public list(q: HighRiskQuery = {}): Observable<HighRiskListResponse> {
    const page = q.page ?? 1;
    const pageSize = q.pageSize ?? 10;
    return this.http
      .get<any>(this.base, {
        params: this.params({
          q: q.q?.trim(),
          category: q.category,
          from: q.from,
          to: q.to,
          includeInactive: q.includeInactive,
          page,
          pageSize,
        }),
      })
      .pipe(
        map((res) => {
          const items = listOf(res).map(mapHighRiskContainer);
          const rawCounts = pick(res, 'counts');
          const counts: HighRiskCounts = rawCounts
            ? {
                total: Number(pick(rawCounts, 'total') ?? items.length) || 0,
                expensive: Number(pick(rawCounts, 'expensive') ?? 0) || 0,
                customer: Number(pick(rawCounts, 'customer') ?? 0) || 0,
                recipients: Number(pick(rawCounts, 'recipients') ?? 0) || 0,
              }
            : this.computeCounts(items);
          return {
            items,
            page: Number(pick(res, 'page') ?? page) || page,
            pageSize: Number(pick(res, 'pageSize') ?? pageSize) || pageSize,
            totalCount: Number(pick(res, 'totalCount') ?? items.length) || items.length,
            counts,
          };
        }),
      );
  }

  /** Loads the list into service signals for the High Risk tab. */
  public load(q: HighRiskQuery = { page: 1, pageSize: 10 }): Observable<HighRiskListResponse> {
    this.loading.set(true);
    this.loadError.set('');
    return this.list(q).pipe(
      tap((res) => {
        this._items.set(res.items);
        this._counts.set(res.counts);
        this.totalCount.set(res.totalCount);
        const nextLookup = new Map(this._lookup());
        for (const item of res.items) {
          if (item.isActive !== false) {
            nextLookup.set(normNo(item.containerNo), {
              containerNo: normNo(item.containerNo),
              category: item.category,
            });
          }
        }
        this._lookup.set(nextLookup);
        this.loaded.set(true);
        this.loading.set(false);
      }),
      catchError((err) => {
        this.loading.set(false);
        this.loadError.set(highRiskApiError(err));
        return throwError(() => err);
      }),
    );
  }

  /** 2. GET /inventory/high-risk/{containerNo} — full record with logs. */
  public fetchOne(containerNo: string, includeInactive = false): Observable<HighRiskContainer> {
    const no = normNo(containerNo);
    return this.http
      .get<any>(`${this.base}/${encodeURIComponent(no)}`, {
        params: this.params({ includeInactive: includeInactive || undefined }),
      })
      .pipe(
        map(mapHighRiskContainer),
        tap((item) => {
          this._items.update((list) => {
            const idx = list.findIndex((x) => normNo(x.containerNo) === no);
            if (idx >= 0) return list.map((x, i) => (i === idx ? item : x));
            return item.isActive !== false ? [item, ...list] : list;
          });
        }),
      );
  }

  /** 3. GET /inventory/high-risk/lookup — fast active container numbers for Inventory list badges. */
  public lookup(): Observable<HighRiskLookupItem[]> {
    return this.http.get<any>(`${this.base}/lookup`).pipe(
      map((res) =>
        listOf(res).map((x) => ({
          containerNo: normNo(pick(x, 'containerNo')),
          category: ((HIGH_RISK_CATEGORIES as string[]).includes(String(pick(x, 'category') ?? ''))
            ? String(pick(x, 'category'))
            : 'Other') as HighRiskCategory,
        })),
      ),
      tap((items) => {
        const next = new Map<string, HighRiskLookupItem>();
        for (const item of items) {
          if (item.containerNo) next.set(item.containerNo, item);
        }
        this._lookup.set(next);
      }),
    );
  }

  /** Fetches lookup once per site/session for Inventory list `!` icons. Never throws. */
  public ensureLookup(): void {
    if (this.lookupRequested) return;
    this.lookupRequested = true;
    this.lookup()
      .pipe(catchError(() => of([])))
      .subscribe();
  }

  /** 4. POST /inventory/high-risk — create / flag a container as High Risk. */
  public create(draft: HighRiskDraft): Observable<HighRiskContainer> {
    const no = normNo(draft.containerNo);
    const emails = Array.from(new Set(draft.emails.map((e) => e.trim()).filter(Boolean)));
    const body = {
      containerNo: no,
      category: draft.category,
      subject: draft.subject.trim(),
      emails,
      notes: draft.notes.trim(),
    };
    return this.http.post<any>(this.base, body).pipe(
      map(mapHighRiskContainer),
      tap((created) => {
        this._items.update((list) => [created, ...list.filter((x) => normNo(x.containerNo) !== created.containerNo)]);
        this._lookup.update((m) => {
          const next = new Map(m);
          next.set(created.containerNo, { containerNo: created.containerNo, category: created.category });
          return next;
        });
        this._counts.set(null);
        this.notifications?.addActivity(
          'High Risk container added',
          `${created.containerNo} flagged (${created.category}) · alerts to ${created.emails.join(', ')}`,
          { module: 'High Risk', severity: 'critical', route: '/inventory/high-risk' },
        );
      }),
    );
  }

  /** 5. PUT /inventory/high-risk/{containerNo} — update an existing High Risk container. */
  public update(containerNo: string, draft: Omit<HighRiskDraft, 'containerNo'>): Observable<HighRiskContainer> {
    const no = normNo(containerNo);
    const emails = Array.from(new Set(draft.emails.map((e) => e.trim()).filter(Boolean)));
    const body = {
      category: draft.category,
      subject: draft.subject.trim(),
      emails,
      notes: draft.notes.trim(),
    };
    return this.http.put<any>(`${this.base}/${encodeURIComponent(no)}`, body).pipe(
      map(mapHighRiskContainer),
      tap((updated) => {
        this._items.update((list) => {
          const exists = list.some((x) => normNo(x.containerNo) === no);
          return exists ? list.map((x) => (normNo(x.containerNo) === no ? updated : x)) : [updated, ...list];
        });
        this._lookup.update((m) => {
          const next = new Map(m);
          next.set(updated.containerNo, { containerNo: updated.containerNo, category: updated.category });
          return next;
        });
        this._counts.set(null);
        this.notifications?.addActivity(
          'High Risk updated',
          `${updated.containerNo} (${updated.category}) · alerts to ${updated.emails.join(', ')}`,
          { module: 'High Risk', severity: 'high', route: '/inventory/high-risk' },
        );
      }),
    );
  }

  /** Saves via PUT when already flagged, or POST when newly added. */
  public save(draft: HighRiskDraft): Observable<HighRiskContainer> {
    const no = normNo(draft.containerNo);
    if (this.isHighRisk(no)) {
      return this.update(no, {
        category: draft.category,
        subject: draft.subject,
        emails: draft.emails,
        notes: draft.notes,
      });
    }
    return this.create(draft);
  }

  /** 6. DELETE /inventory/high-risk/{containerNo} — soft-delete while preserving server logs. */
  public remove(containerNo: string): Observable<void> {
    const no = normNo(containerNo);
    return this.http.delete(`${this.base}/${encodeURIComponent(no)}`).pipe(
      map(() => undefined),
      tap(() => {
        this._items.update((list) => list.filter((x) => normNo(x.containerNo) !== no));
        this._lookup.update((m) => {
          const next = new Map(m);
          next.delete(no);
          return next;
        });
        this._counts.set(null);
        this.notifications?.addActivity('High Risk removed', `${no} removed from High Risk list`, {
          module: 'High Risk',
          severity: 'info',
          route: '/inventory/high-risk',
        });
      }),
    );
  }

  /** 7. GET /inventory/high-risk/{containerNo}/logs — paginated logs for a container. */
  public getLogs(containerNo: string, page = 1, pageSize = 25): Observable<{ items: HighRiskLog[]; page: number; pageSize: number; totalCount: number }> {
    const no = normNo(containerNo);
    return this.http
      .get<any>(`${this.base}/${encodeURIComponent(no)}/logs`, {
        params: this.params({ page, pageSize }),
      })
      .pipe(
        map((res) => {
          const items = listOf(res).map(mapHighRiskLog);
          return {
            items,
            page: Number(pick(res, 'page') ?? page) || page,
            pageSize: Number(pick(res, 'pageSize') ?? pageSize) || pageSize,
            totalCount: Number(pick(res, 'totalCount') ?? items.length) || items.length,
          };
        }),
      );
  }

  /** 8. GET /inventory/high-risk/alerts/logs — email delivery status logs. */
  public getAlertDeliveryLogs(q: {
    containerNo?: string;
    status?: string;
    from?: string;
    to?: string;
    page?: number;
    pageSize?: number;
  } = {}): Observable<{ items: HighRiskAlertDeliveryLog[]; page: number; pageSize: number; totalCount: number }> {
    const page = q.page ?? 1;
    const pageSize = q.pageSize ?? 25;
    return this.http
      .get<any>(`${this.base}/alerts/logs`, {
        params: this.params({
          containerNo: q.containerNo ? normNo(q.containerNo) : undefined,
          status: q.status,
          from: q.from,
          to: q.to,
          page,
          pageSize,
        }),
      })
      .pipe(
        map((res) => {
          const items: HighRiskAlertDeliveryLog[] = listOf(res).map((d) => ({
            logId: String(pick(d, 'logId') ?? pick(d, 'id') ?? ''),
            containerNo: normNo(pick(d, 'containerNo')),
            eventType: String(pick(d, 'eventType') ?? ''),
            eventAt: String(pick(d, 'eventAt') ?? pick(d, 'createdAt') ?? ''),
            status: String(pick(d, 'status') ?? 'PENDING'),
            mailSent: !!pick(d, 'mailSent'),
            recipients: Array.isArray(pick(d, 'recipients'))
              ? pick(d, 'recipients').map((r: any) => ({
                  email: String(pick(r, 'email') ?? ''),
                  status: String(pick(r, 'status') ?? 'PENDING'),
                  sentAt: pick(r, 'sentAt') ?? null,
                  errorMessage: pick(r, 'errorMessage') ?? null,
                }))
              : [],
            errorMessage: pick(d, 'errorMessage') ?? null,
          }));
          return {
            items,
            page: Number(pick(res, 'page') ?? page) || page,
            pageSize: Number(pick(res, 'pageSize') ?? pageSize) || pageSize,
            totalCount: Number(pick(res, 'totalCount') ?? items.length) || items.length,
          };
        }),
      );
  }
}
