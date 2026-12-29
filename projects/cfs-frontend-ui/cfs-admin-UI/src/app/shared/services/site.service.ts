import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, catchError, map, of, switchMap, throwError } from 'rxjs';
import { BaseApiService } from 'shared/services/base-api.service';
import { ServerStateClient, executeServerMutation } from 'shared/server-state';
import { ApiUrlService } from 'core/services/api.url.service';
import { Site, SiteDetail, SiteFields, CreateSiteRequest, UpdateSiteRequest } from 'shared/types/site/site.interface';

/** Every field PUT /sites/{id} takes, apart from the Auto Task ones. */
const SITE_KEYS = [
  'ClientId', 'Name', 'Code', 'Type', 'Address', 'City', 'State', 'Region', 'Country', 'Latitude', 'Longitude', 'ContactEmail', 'ContactPhone', 'Status',
  'TimeZone', 'OperatingHours', 'DateFormat', 'DefaultContainerCapacity', 'GateOperationEnabled', 'NotificationsEnabled',
];
/** A field of an API answer, whatever the case of its name. */
const field = (o: object, name: string): unknown => Object.entries(o).find(([k]) => k.toLowerCase() === name.toLowerCase())?.[1];

/** Auto Task of a site: on / off, and who changed it last and when (both empty when no change was recorded). */
export interface AutoTaskState { on: boolean; site: string; by: string; at: string }

@Injectable({ providedIn: 'root' })
export class SiteService extends BaseApiService<Site[], Site, CreateSiteRequest | UpdateSiteRequest> {
  private readonly serverState = inject(ServerStateClient, { optional: true }) ?? new ServerStateClient();

  constructor(http: HttpClient) {
    super(http, inject(ApiUrlService).apiUrl);
  }

  public override controllerName(): string {
    return 'sites';
  }

  public listSites(clientId?: string): Observable<Site[]> {
    const trimmed = clientId?.trim() ?? '';
    return this.serverState.query(
      `sites:list:${trimmed}`,
      () => {
        if (trimmed.length > 0) {
          const params = new HttpParams().set('ClientId', trimmed);
          return this.get({ params }).pipe(catchError(() => this.get().pipe(catchError(() => of([])))));
        }
        return this.get().pipe(catchError(() => of([])));
      },
      { ttlMs: 30_000, tenantScoped: false },
    );
  }

  public createSite(request: CreateSiteRequest): Observable<Site> {
    const payload = {
      ClientId: request.ClientId ?? request.clientId,
      Name: request.Name ?? request.name,
      Code: (request.Code ?? request.code ?? '').toUpperCase(),
    };
    return executeServerMutation(this.serverState, this.http.post<Site>(this.endpointUrl, payload), {
      invalidatePrefixes: ['sites:', 'clients:details:'],
    });
  }

  public updateSite(id: string, request: UpdateSiteRequest): Observable<Site> {
    const payload = {
      ClientId: request.ClientId ?? request.clientId,
      Name: request.Name ?? request.name,
      Code: (request.Code ?? request.code ?? '').toUpperCase(),
    };
    return executeServerMutation(this.serverState, this.http.put<Site>(`${this.endpointUrl}/${id}`, payload), {
      invalidatePrefixes: ['sites:'],
    });
  }

  /** Paged list with full details, drawer counts and locations. */
  public listDetails(pageSize = 500): Observable<{ items: SiteDetail[]; total: number }> {
    return this.serverState.query(
      `sites:details:${pageSize}`,
      () => this.http.get<{ items: SiteDetail[]; total: number }>(this.endpointUrl, { params: { page: 1, pageSize } }),
      { ttlMs: 30_000, tenantScoped: false },
    );
  }

  public createDetailed(body: SiteFields): Observable<unknown> {
    return executeServerMutation(this.serverState, this.http.post<Site>(this.endpointUrl, body), {
      invalidatePrefixes: ['sites:', 'clients:details:'],
    });
  }

  public updateDetailed(id: string, body: SiteFields): Observable<unknown> {
    return executeServerMutation(this.serverState, this.http.put<void>(`${this.endpointUrl}/${id}`, body), {
      invalidatePrefixes: ['sites:'],
    });
  }

  /** The site as GET /sites has it now (never a cached copy), undefined when it is not in the list. */
  private currentSite(id: string): Observable<object | undefined> {
    return this.http.get<any>(this.endpointUrl, { params: { page: 1, pageSize: 500 } }).pipe(
      map((r) => ((Array.isArray(r) ? r : (r?.items ?? r?.data ?? [])) as object[]).find((s) => String(field(s, 'id') ?? field(s, 'siteId') ?? '').toLowerCase() === id.toLowerCase())),
    );
  }

  /** Auto Task of the site and its last change; null when the site is not in GET /sites. */
  public autoTask(id: string): Observable<AutoTaskState | null> {
    const text = (s: object, k: string) => String(field(s, k) ?? '').trim();
    return this.currentSite(id).pipe(
      map((s) => (s ? { on: /^(true|on|1)$/i.test(text(s, 'autoTask')), site: text(s, 'name'), by: text(s, 'autoTaskUpdatedBy'), at: text(s, 'autoTaskUpdatedTime') } : null)),
    );
  }

  /**
   * Switches Auto Task with PUT /sites/{id}. That call replaces the whole site, so every other field is sent back as the
   * server has it now; a site that is not in GET /sites is not saved at all (its real values are unknown).
   */
  public setAutoTask(id: string, on: boolean, by: string, clientId: string): Observable<unknown> {
    return this.currentSite(id).pipe(
      switchMap((site) => {
        if (!site) return throwError(() => new Error('SITE_NOT_FOUND'));
        const body: Record<string, unknown> = {};
        for (const k of SITE_KEYS) {
          const v = field(site, k);
          if (v !== undefined) body[k] = v;
        }
        body['ClientId'] ||= clientId;
        Object.assign(body, { AutoTask: on, AutoTaskUpdatedBy: by, AutoTaskUpdatedTime: new Date().toISOString() });
        return executeServerMutation(this.serverState, this.http.put(`${this.endpointUrl}/${id}`, body), { invalidatePrefixes: ['sites:'] });
      }),
    );
  }

  public setStatus(id: string, status: string): Observable<void> {
    return executeServerMutation(this.serverState, this.http.patch<void>(`${this.endpointUrl}/${id}/status`, { status }), {
      invalidatePrefixes: ['sites:'],
    });
  }

  public addLocation(id: string, body: { name: string; code: string; type: string; status: string }): Observable<unknown> {
    return executeServerMutation(this.serverState, this.http.post(`${this.endpointUrl}/${id}/locations`, body), {
      invalidatePrefixes: ['sites:'],
    });
  }

  public setActive(id: string, active: boolean): Observable<void> {
    return executeServerMutation(this.serverState, this.http.patch<void>(`${this.endpointUrl}/${id}/active/${active}`, {}), {
      invalidatePrefixes: ['sites:'],
    });
  }
}
