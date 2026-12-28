import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { EMPTY, Observable, catchError, expand, forkJoin, from, map, mergeMap, of, reduce, switchMap, toArray } from 'rxjs';
import { BaseApiService } from 'shared/services/base-api.service';
import { ServerStateClient, executeServerMutation } from 'shared/server-state';
import { environment } from 'environment/environment';
import {
  GateEventsResponse,
  GateEventDetailDto,
  GateEventCaptureRequest,
  GateEventCaptureResponse,
  VisitsPagedResponse,
  VisitListItemDto,
  GateCountsResponse,
  normalizeGateCounts,
  DEFAULT_FALLBACK_GATE_COUNTS,
} from 'shared/types/gate-event/gate-event.interface';

const DEFAULT_FALLBACK_SITE_ID = '01a07fd0-d69a-7998-bd0c-48b96d3b8a88';
const DEFAULT_FALLBACK_CLIENT_ID = '01a07fcf-041d-74be-8d8f-14e12d9e471b';

/** The EventType of GET /gate/visits/{id}: Gate_In or Gate_Out (from GATE_IN / IN / Inbound, GATE_OUT / OUT / Outbound). */
export function visitEventType(v?: string | null): 'Gate_In' | 'Gate_Out' | undefined {
  const t = String(v ?? '').toUpperCase().replace(/[\s-]/g, '_');
  if (/OUT/.test(t)) return 'Gate_Out';
  if (/(^|_)IN($|_|BOUND)/.test(t)) return 'Gate_In';
  return undefined;
}

/** Who changed a gate entry, when, and what (sent with Save Correction and Mark as Active). */
/** Filters GET /gate/visits applies on the server before paging (and, except gateStatus / exceptionType / sort, /counts). */
export interface VisitServerFilters {
  /** Active, Pending, Reviewed or Manual (Visit.GateStatus); several comma-separated. */
  gateStatus?: string;
  /** 20, 40 or 45. */
  size?: string;
  /** Whole percent, 0 to 100 (container OCR confidence). */
  minConfidence?: number;
  maxConfidence?: number;
  /** any, unmatchedOcr, lowConfidence, damaged, noGatePass, wrongContainer, documentMismatch. */
  exceptionType?: string;
  /** -eventAt (default), eventAt, containerNumber, -containerNumber, direction, size, gateStatus. */
  sort?: string;
}

export function withServerFilters(params: HttpParams, f?: VisitServerFilters): HttpParams {
  for (const k of ['gateStatus', 'size', 'minConfidence', 'maxConfidence', 'exceptionType', 'sort'] as const) {
    const v = f?.[k];
    if (v !== undefined && v !== null && v !== '') params = params.set(k, String(v));
  }
  return params;
}

/** GET /gate/visits/counts. */
export interface VisitTabCounts {
  all: number;
  active: number;
  pending: number;
  reviewed: number;
  manual: number;
  exceptions: { any: number; unmatchedOcr: number; lowConfidence: number; damaged: number; noGatePass: number; wrongContainer: number; documentMismatch: number };
}

export function toTabCounts(r: any): VisitTabCounts | null {
  if (!r || typeof r !== 'object') return null;
  const n = (o: any, k: string): number => Number(o?.[k] ?? o?.[k[0].toUpperCase() + k.slice(1)] ?? 0) || 0;
  const e = r.exceptions ?? r.Exceptions ?? {};
  return {
    all: n(r, 'all'), active: n(r, 'active'), pending: n(r, 'pending'), reviewed: n(r, 'reviewed'), manual: n(r, 'manual'),
    exceptions: { any: n(e, 'any'), unmatchedOcr: n(e, 'unmatchedOcr'), lowConfidence: n(e, 'lowConfidence'), damaged: n(e, 'damaged'), noGatePass: n(e, 'noGatePass'), wrongContainer: n(e, 'wrongContainer'), documentMismatch: n(e, 'documentMismatch') },
  };
}

export interface GateStatusRecord {
  Status?: 'Active' | 'Pending' | 'Reviewed' | 'Manual';
  PreviousStatus?: 'Active' | 'Pending' | 'Reviewed' | 'Manual';
  UpdatedBy?: string;
  UpdatedAt?: string;
  ContainerNumber?: string;
  Changes?: { Field: string; OldValue: string; NewValue: string }[];
}

@Injectable({ providedIn: 'root' })
export class GateEventService extends BaseApiService<GateEventsResponse, GateEventDetailDto, GateEventCaptureRequest> {
  private readonly gateBaseUrl: string;
  private readonly serverState = inject(ServerStateClient, { optional: true }) ?? new ServerStateClient();

  public static getResolvedGateBaseUrl(): string {
    let url = String((environment as any).gateApiBaseUrl || 'https://api.smartyard.prosperinfotech.com/gate/api/v1')
      .trim()
      .replace(/\/+$/, '');
    if (url.endsWith('/api')) {
      url = `${url}/v1`;
    }
    return url;
  }

  constructor(http: HttpClient) {
    const resolvedUrl = GateEventService.getResolvedGateBaseUrl();
    super(http, resolvedUrl);
    this.gateBaseUrl = resolvedUrl;
  }

  public override controllerName(): string {
    return 'gate/events';
  }

  public clearVisitsCache(): void {
    this.serverState.invalidate('gate:');
  }

  /**
   * Every visit matching the filters: page 1, then the other pages 4 at a time.
   * In-flight requests with identical queries are deduplicated and cached for 20 seconds
   * so dashboard widgets and sub-services do not trigger duplicate network storms.
   */
  public getAllVisits(q: Omit<NonNullable<Parameters<GateEventService['getVisits']>[0]>, 'page' | 'pageSize'> = {}): Observable<{ items: VisitListItemDto[]; totalCount: number }> {
    const key = `gate:allVisits:${JSON.stringify(q)}`;
    return this.serverState.query(
      key,
      () =>
        this.getVisits({ ...q, page: 1, pageSize: 200 }).pipe(
          switchMap((res) => {
            const first: VisitListItemDto[] = res?.items ?? (Array.isArray(res) ? (res as any) : []);
            const totalCount = typeof res?.totalCount === 'number' ? res.totalCount : first.length;
            if (!first.length || totalCount <= first.length) return of({ items: first, totalCount });
            const size = first.length; // the server may cap the page size
            const pages = Array.from({ length: Math.ceil(totalCount / size) - 1 }, (_, i) => i + 2);
            return from(pages).pipe(
              mergeMap((p) => this.getVisits({ ...q, page: p, pageSize: size }).pipe(map((r) => ({ p, items: r?.items ?? [] }))), 4),
              toArray(),
              map((rest) => ({ items: first.concat(...rest.sort((a, b) => a.p - b.p).map((r) => r.items)), totalCount })),
            );
          }),
        ),
      { ttlMs: 0 },
    );
  }

  /**
   * Fetches paginated gate visits from GET /api/v1/gate/visits
   * e.g. https://localhost:7248/api/v1/gate/visits?page=1&pageSize=25
   */
  public getVisits(options?: {
    page?: number;
    pageSize?: number;
    search?: string;
    visitNumber?: string;
    containerNumber?: string;
    truckNumber?: string;
    status?: string;
    from?: string;
    to?: string;
    siteId?: string;
    clientId?: string;
    createdByUserId?: string;
    userId?: string;
    eventType?: string;
    /**
     * Event-time range (ISO UTC): events whose capturedAt is inside it, whatever day the visit was created. With either
     * one, totalCount and paging count events, each visit carries only its events in the range, and a visit may come as
     * two items (one per event). from / to keep selecting visits by creation time.
     */
    eventFrom?: string;
    eventTo?: string;
    /** false: no image data in the list (the Dashboard shows none); the gateway still needs the parameter sent. */
    includeImages?: boolean;
  } & VisitServerFilters): Observable<VisitsPagedResponse> {
    const effectiveSiteId =
      options?.siteId ||
      (typeof sessionStorage !== 'undefined' ? sessionStorage.getItem('cfs_selected_site_id') : '') ||
      DEFAULT_FALLBACK_SITE_ID;

    const effectiveClientId =
      options?.clientId ||
      (typeof sessionStorage !== 'undefined' ? sessionStorage.getItem('cfs_selected_client_id') : '') ||
      DEFAULT_FALLBACK_CLIENT_ID;

    // includeImages is optional now (server default false): sent only when the images are wanted.
    let params = new HttpParams().set('page', options?.page ?? 1).set('pageSize', options?.pageSize ?? 25);
    if (options?.includeImages ?? true) params = params.set('IncludeImages', 'true');

    // GATE_IN / GATE_OUT: the API filters by direction before paging (full pages, totalCount per direction).
    if (options?.eventType) params = params.set('eventType', options.eventType);

    if (options?.search) {
      params = params.set('search', options.search);
    }
    if (options?.visitNumber) {
      params = params.set('visitNumber', options.visitNumber);
    }
    if (options?.containerNumber) {
      params = params.set('containerNumber', options.containerNumber);
    }
    if (options?.truckNumber) {
      params = params.set('truckNumber', options.truckNumber);
    }
    if (options?.status) {
      params = params.set('status', options.status);
    }
    params = withServerFilters(params, options);
    if (options?.from) {
      params = params.set('from', options.from);
      params = params.set('fromDate', options.from);
      params = params.set('startDate', options.from);
    }
    if (options?.eventFrom) params = params.set('eventFrom', options.eventFrom);
    if (options?.eventTo) params = params.set('eventTo', options.eventTo);
    if (options?.to) {
      params = params.set('to', options.to);
      params = params.set('toDate', options.to);
      params = params.set('endDate', options.to);
    }
    if (effectiveSiteId) {
      params = params.set('siteId', effectiveSiteId);
    }
    if (effectiveClientId) {
      params = params.set('clientId', effectiveClientId);
    }
    if (options?.createdByUserId) {
      params = params.set('createdByUserId', options.createdByUserId);
      params = params.set('userId', options.createdByUserId);
    } else if (options?.userId) {
      params = params.set('createdByUserId', options.userId);
      params = params.set('userId', options.userId);
    }

    let headers = new HttpHeaders()
      .set('X-Site-Id', effectiveSiteId);
    if (effectiveClientId) {
      headers = headers.set('X-Client-Id', effectiveClientId);
    }

    const url = `${this.gateBaseUrl}/gate/visits`;
    return this.http.get<VisitsPagedResponse>(url, { params, headers }).pipe(
      catchError((error) => {
        console.error('Failed to fetch gate visits from API:', url, error);
        return of({
          items: [],
          page: options?.page ?? 1,
          pageSize: options?.pageSize ?? 25,
          totalCount: 0,
          totalPages: 0,
        });
      }),
    );
  }

  /**
   * GET /gate/visits/counts: every tab count in one call (All, Active, Pending and each exception), with the list's
   * filters except paging, sort, gateStatus and exceptionType. Null when the call fails (the tabs then show "—").
   */
  public getVisitTabCounts(q: { siteId?: string; clientId?: string; eventType?: string; eventFrom?: string; eventTo?: string; containerNumber?: string; search?: string; size?: string; minConfidence?: number; maxConfidence?: number }): Observable<VisitTabCounts | null> {
    const siteId = q.siteId || (typeof sessionStorage !== 'undefined' ? sessionStorage.getItem('cfs_selected_site_id') : '') || DEFAULT_FALLBACK_SITE_ID;
    const clientId = q.clientId || (typeof sessionStorage !== 'undefined' ? sessionStorage.getItem('cfs_selected_client_id') : '') || DEFAULT_FALLBACK_CLIENT_ID;
    let params = new HttpParams();
    for (const [k, v] of Object.entries({ eventType: q.eventType, eventFrom: q.eventFrom, eventTo: q.eventTo, containerNumber: q.containerNumber, search: q.search, size: q.size, minConfidence: q.minConfidence, maxConfidence: q.maxConfidence })) {
      if (v !== undefined && v !== null && v !== '') params = params.set(k, String(v));
    }
    let headers = new HttpHeaders().set('X-Site-Id', siteId);
    if (clientId) headers = headers.set('X-Client-Id', clientId);
    return this.http.get<any>(`${this.gateBaseUrl}/gate/visits/counts`, { params, headers }).pipe(
      map(toTabCounts),
      catchError(() => of(null)),
    );
  }

  /**
   * GET /gate/visits/{visitId}?EventType=Gate_In|Gate_Out: the visit with that event's images (the backend returns
   * the camera images of the event asked for). `eventType` takes GATE_IN / GATE_OUT, IN / OUT, Inbound / Outbound;
   * none = no EventType (the backend's default).
   */
  public getVisitById(visitId: string, siteId?: string, eventType?: string | null): Observable<VisitListItemDto | null> {
    const effectiveSiteId =
      siteId ||
      (typeof sessionStorage !== 'undefined' ? sessionStorage.getItem('cfs_selected_site_id') : '') ||
      DEFAULT_FALLBACK_SITE_ID;

    const clientId = (typeof sessionStorage !== 'undefined' ? sessionStorage.getItem('cfs_selected_client_id') : '') || DEFAULT_FALLBACK_CLIENT_ID;
    // Same site + client headers as GET /gate/visits (the gateway scopes visits by both).
    const headers = new HttpHeaders().set('X-Site-Id', effectiveSiteId).set('X-Client-Id', clientId);

    const url = `${this.gateBaseUrl}/gate/visits/${encodeURIComponent(visitId)}`;
    const type = visitEventType(eventType);
    const params = type ? new HttpParams().set('EventType', type) : undefined;
    return this.serverState.query(
      `gate:visit:${effectiveSiteId}|${clientId}|${visitId}|${type ?? ''}`,
      () => this.http.get<VisitListItemDto>(url, { headers, params }).pipe(catchError(() => of(null as any))),
      { ttlMs: 0 },
    );
  }

  public getGateEvents(options?: {
    visitId?: string;
    eventType?: string;
    containerNumber?: string;
    truckNumber?: string;
    siteId?: string;
    page?: number;
    pageSize?: number;
  }): Observable<GateEventsResponse> {
    const effectiveSiteId =
      options?.siteId ||
      (typeof sessionStorage !== 'undefined' ? sessionStorage.getItem('cfs_selected_site_id') : '') ||
      DEFAULT_FALLBACK_SITE_ID;

    const headers = new HttpHeaders()
      .set('X-Site-Id', effectiveSiteId);

    let params = new HttpParams().set('Page', options?.page ?? 1).set('PageSize', options?.pageSize ?? 20);

    if (options?.visitId) {
      params = params.set('VisitId', options.visitId);
    }
    if (options?.eventType) {
      params = params.set('EventType', options.eventType);
    }
    if (options?.containerNumber) {
      params = params.set('ContainerNumber', options.containerNumber);
    }
    if (options?.truckNumber) {
      params = params.set('TruckNumber', options.truckNumber);
    }

    return this.get({ params, headers });
  }

  public getGateEventById(id: string): Observable<GateEventDetailDto> {
    return this.getById(id);
  }

  public getGateEventsByVisitId(visitId: string): Observable<GateEventDetailDto[]> {
    return this.http.get<GateEventDetailDto[]>(`${this.endpointUrl}/visit/${encodeURIComponent(visitId)}`);
  }

  public captureGateEvent(request: GateEventCaptureRequest): Observable<GateEventCaptureResponse> {
    return executeServerMutation(this.serverState, this.http.post<GateEventCaptureResponse>(this.endpointUrl, request), {
      invalidatePrefixes: ['gate:'],
    });
  }

  /** PATCH /gate/visits/{visitId}: edit a gate event's container, size, truck, seal and notes (OCR Review & Correction). */
/**
   * Mark as Active: POST /gate/visits/{visitId}/approve; answers the visit. Sends Status "Reviewed" (the server sets GateStatus Reviewed), who (UpdatedBy, the user name)
   * and when (UpdatedAt) for the server's record.
   */
  public approveVisit(visitId: string, record: GateStatusRecord = {}, notes?: string): Observable<unknown> {
    const ClientId =
      (typeof sessionStorage !== 'undefined' ? sessionStorage.getItem('cfs_selected_client_id') : '') || DEFAULT_FALLBACK_CLIENT_ID;
    return executeServerMutation(
      this.serverState,
      this.http.post(`${this.gateBaseUrl}/gate/visits/${encodeURIComponent(visitId)}/approve`, { ClientId, ...record, ...(notes ? { Notes: notes } : {}) }),
      { invalidatePrefixes: ['gate:'] },
    );
  }

  /**
   * Save Correction: PATCH /gate/visits/{visitId}. Besides the values, sends the status (Active / Pending), who (UpdatedBy, the user name),
   * when (UpdatedAt) and each changed field old → new (Changes) for the server's record.
   */
  public patchVisit(
    visitId: string,
    body: { ContainerNumber: string; Size: string; TruckNumber: string; SealNo?: string; Notes?: string } & GateStatusRecord,
  ): Observable<unknown> {
    const ClientId =
      (typeof sessionStorage !== 'undefined' ? sessionStorage.getItem('cfs_selected_client_id') : '') || DEFAULT_FALLBACK_CLIENT_ID;
    return executeServerMutation(
      this.serverState,
      this.http.patch(`${this.gateBaseUrl}/gate/visits/${encodeURIComponent(visitId)}`, { ClientId, ...body }),
      { invalidatePrefixes: ['gate:'] },
    );
  }

  /**
   * Manual Entry dropdowns: GET /gate/reference/movement-types and /gate/reference/container-types.
   * Each item may be a string or an object; `direction` (IN / OUT) is kept when the API gives it.
   */
  public getReferenceList(kind: 'movement-types' | 'container-types'): Observable<{ code: string; label: string; direction?: string }[]> {
    return this.serverState.query(
      `gate:ref:${kind}`,
      () =>
        this.http.get<any>(`${this.gateBaseUrl}/gate/reference/${kind}`).pipe(
          map((res) => {
            const r = res?.data ?? res?.result ?? res;
            const list: any[] = Array.isArray(r) ? r : Array.isArray(r?.items) ? r.items : [];
            return list
              .map((x) => {
                if (typeof x !== 'object' || x === null) return { code: String(x ?? ''), label: String(x ?? '') };
                const code = String(x.code ?? x.value ?? x.name ?? x.id ?? '');
                const dir = String(x.direction ?? x.eventType ?? '').toUpperCase();
                return { code, label: String(x.label ?? x.name ?? x.description ?? code), direction: dir === 'IN' || dir === 'OUT' ? dir : undefined };
              })
              .filter((x) => x.code);
          }),
        ),
      { ttlMs: 300_000 },
    );
  }

  /**
   * GET /gate-passes?page=&pageSize=: one page of gate passes. total is the API's count, or null when it sends none.
   */
  public getGatePasses(
    page = 1,
    pageSize = 30,
    options?: { search?: string; gateType?: string },
  ): Observable<{ items: any[]; total: number | null }> {
    const siteId = (typeof sessionStorage !== 'undefined' ? sessionStorage.getItem('cfs_selected_site_id') : '') || DEFAULT_FALLBACK_SITE_ID;
    const clientId = (typeof sessionStorage !== 'undefined' ? sessionStorage.getItem('cfs_selected_client_id') : '') || DEFAULT_FALLBACK_CLIENT_ID;
    const headers = new HttpHeaders().set('X-Site-Id', siteId).set('X-Client-Id', clientId);
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (options?.search?.trim()) params = params.set('search', options.search.trim());
    if (options?.gateType?.trim()) params = params.set('gateType', options.gateType.trim());
    return this.http.get<any>(`${this.gateBaseUrl}/gate-passes`, { params, headers }).pipe(
      map((r) => {
        const items: any[] = Array.isArray(r) ? r : (r?.items ?? r?.Items ?? r?.data ?? r?.results ?? []);
        const total = Array.isArray(r) ? NaN : Number(r?.totalCount ?? r?.TotalCount ?? r?.total ?? NaN);
        return { items, total: isNaN(total) ? null : total };
      }),
    );
  }

  /**
   * Every gate pass (raw items), page by page: the reports search and export the whole list. Pages of 100 (the most the
   * Gate Pass tab asks for); if page 1 is refused, pages of 30 (what that tab sends). A later page that fails ends the
   * list with what came so far. At most maxPages pages. Errors only when page 1 cannot be had at all.
   */
  public getAllGatePasses(maxPages = 100): Observable<any[]> {
    const all = (size: number) =>
      this.getGatePasses(1, size).pipe(
        expand((r, i) =>
          r.items.length >= size && i + 1 < maxPages
            ? this.getGatePasses(i + 2, size).pipe(catchError(() => of({ items: [] as any[], total: null })))
            : EMPTY,
        ),
        reduce((acc, r) => [...acc, ...r.items], [] as any[]),
      );
    return all(100).pipe(catchError(() => all(30)));
  }

  /**
   * Fetches gate activity counts from GET /gate/counts
   * Headers: X-Site-Id, X-Client-Id
   */
  /**
   * GET /gate/counts/series?from&to&bucket=hour|day: Gate In / Gate Out counts per hour or day, counted by the server.
   * Each point: its bucket start (ms) and the two counts.
   */
  public getCountsSeries(from: string, to: string, bucket: 'hour' | 'day', tz = 'Asia/Kolkata'): Observable<{ at: number; gateIn: number; gateOut: number; inYard: number | null }[]> {
    // tz: hour buckets start at :00 and day buckets at 00:00 in that zone (not UTC). Response: { bucket, items: [{ at, gateIn, gateOut, inYard }] }.
    return this.serverState.query(
      `gate:series:${bucket}|${tz}|${from}|${to}`,
      () =>
        this.http.get<any>(`${this.gateBaseUrl}/gate/counts/series`, { params: new HttpParams().set('from', from).set('to', to).set('bucket', bucket).set('tz', tz) }).pipe(
          map((r) => {
            const list: any[] = Array.isArray(r) ? r : (r?.items ?? r?.data ?? r?.series ?? r?.buckets ?? []);
            const num = (v: any) => Number(v ?? 0) || 0;
            return list
              .map((x) => ({
                at: new Date(x?.at ?? x?.bucket ?? x?.bucketStart ?? x?.time ?? x?.timestamp ?? x?.date ?? '').getTime(),
                gateIn: num(x?.gateIn ?? x?.in ?? x?.gateInCount ?? x?.totalGateIn),
                gateOut: num(x?.gateOut ?? x?.out ?? x?.gateOutCount ?? x?.totalGateOut),
                // Containers in the yard at the END of the bucket; null when the API does not send it.
                inYard: x?.inYard == null || isNaN(Number(x.inYard)) ? null : Number(x.inYard),
              }))
              .filter((p) => !isNaN(p.at));
          }),
        ),
      { ttlMs: 15_000 },
    );
  }

  /**
   * Gate In / Gate Out of the last 24 hours, the same on every page (Dashboard, Gate Events, Gate Operations report): the
   * gate events whose capturedAt is in [now - 24 h, now], counted by GET /gate/visits with eventFrom / eventTo and the
   * eventType (1 row, no images; its totalCount is the count). It is the list a "24 Hrs" card shows when clicked.
   * A count that fails is null, so the page can fall back.
   */
  public last24hGateCounts(siteId?: string, clientId?: string, now = Date.now()): Observable<{ gateIn: number | null; gateOut: number | null; from: number; to: number }> {
    const eventFrom = new Date(now - 86_400_000).toISOString();
    const eventTo = new Date(now).toISOString();
    const count = (eventType: 'GATE_IN' | 'GATE_OUT') =>
      this.getVisits({ siteId, clientId, eventFrom, eventTo, eventType, page: 1, pageSize: 1, includeImages: false }).pipe(
        map((r: any) => {
          const n = r?.totalCount ?? r?.TotalCount;
          return typeof n === 'number' ? n : null;
        }),
        catchError(() => of(null)),
      );
    return forkJoin([count('GATE_IN'), count('GATE_OUT')]).pipe(map(([gateIn, gateOut]) => ({ gateIn, gateOut, from: now - 86_400_000, to: now })));
  }

  public getGateCounts(siteId?: string, clientId?: string, from?: string, to?: string): Observable<GateCountsResponse> {
    const effectiveSiteId =
      siteId ||
      (typeof sessionStorage !== 'undefined' ? sessionStorage.getItem('cfs_selected_site_id') : '') ||
      DEFAULT_FALLBACK_SITE_ID;

    const effectiveClientId =
      clientId ||
      (typeof sessionStorage !== 'undefined' ? sessionStorage.getItem('cfs_selected_client_id') : '') ||
      DEFAULT_FALLBACK_CLIENT_ID;

    const headers = new HttpHeaders()
      .set('X-Site-Id', effectiveSiteId)
      .set('X-Client-Id', effectiveClientId);

    let params = new HttpParams();
    if (from) {
      params = params.set('from', from).set('fromDate', from).set('startDate', from);
    }
    if (to) {
      params = params.set('to', to).set('toDate', to).set('endDate', to);
    }

    const url = `${this.gateBaseUrl}/gate/counts`;
    const reqOptions = params.keys().length > 0 ? { headers, params } : { headers };
    return this.serverState.query(
      `gate:counts:${effectiveSiteId}|${effectiveClientId}|${from ?? ''}|${to ?? ''}`,
      () =>
        this.http.get<GateCountsResponse>(url, reqOptions).pipe(
          map((res) => normalizeGateCounts(res)),
          catchError((error) => {
            console.warn('Failed to fetch gate counts from API, falling back to cached counts:', url, error);
            return of(DEFAULT_FALLBACK_GATE_COUNTS);
          }),
        ),
      { ttlMs: 0 },
    );
  }
}
