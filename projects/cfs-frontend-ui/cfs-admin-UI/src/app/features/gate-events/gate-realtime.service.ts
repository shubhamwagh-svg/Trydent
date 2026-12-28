import { DestroyRef, Injectable, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { HubConnection, HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { Observable, auditTime, filter, map, tap } from 'rxjs';
import { AuthService } from 'core/services/auth/auth.service';
import { environment } from 'environment/environment';
import { RealtimeScope } from 'app/features/tasks/task-realtime.service';
import { TaskRealtimeEvents } from 'app/features/tasks/task-realtime-events';
import { GateEventService } from 'shared/services/gate-event.service';
import { ServerStateClient } from 'shared/server-state';

export interface GateEventChangedNotification {
  clientId?: string;
  siteId?: string;
  kind?: string;
  visitId?: string | null;
  eventId?: string | null;
  gatePassNumber?: string | null;
  containerNumber?: string | null;
  occurredAt?: string;
}

type State = 'Disconnected' | 'Connecting' | 'Connected' | 'Reconnecting';
const guid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const norm = (v?: string | null) => (v ?? '').trim().toLowerCase();
const scopeKey = (s: RealtimeScope) => `${norm(s.clientId)}|${norm(s.siteId)}|${norm(s.userId)}`;
const RETRY_MS = [2000, 5000, 10_000, 30_000];

/**
 * SignalR listener for CFS.Gate (`<gateApiBaseUrl>/gate/hub`) plus shared active-refresh stream for Gate screens.
 * Uses the shared TaskRealtimeEvents epoch owned by TaskRealtimeService (never resets it directly) and filters incoming
 * `GateEventChanged` events strictly by active tenant scope (`clientId` & `siteId`).
 */
@Injectable({ providedIn: 'root' })
export class GateRealtimeService {
  private readonly auth = inject(AuthService);
  private readonly events = inject(TaskRealtimeEvents);
  private readonly serverState = inject(ServerStateClient);

  private readonly state = signal<State>('Disconnected');
  readonly connectionStatus = this.state.asReadonly();

  private connection?: HubConnection;
  private scope?: RealtimeScope;
  private teardown: Promise<void> = Promise.resolve();
  private retry?: ReturnType<typeof setTimeout>;
  private attempts = 0;

  private allowed(s: RealtimeScope): boolean {
    const authorized =
      this.auth.hasAdminAccess() ||
      (typeof this.auth.hasModuleAccess === 'function' &&
        (this.auth.hasModuleAccess('gate-events') ||
          this.auth.hasModuleAccess('inventory') ||
          this.auth.hasModuleAccess('dashboard')));
    return (
      environment.yardOpsRealtimeEnabled &&
      this.auth.authenticated() &&
      !this.auth.sessionExpired() &&
      !this.auth.isBypassMode() &&
      authorized &&
      !this.auth.contextLoading() &&
      norm(this.auth.selectedClientId()) === norm(s.clientId) &&
      norm(this.auth.selectedSiteId()) === norm(s.siteId) &&
      norm(this.auth.getUserId()) === norm(s.userId)
    );
  }

  private current(s: RealtimeScope, epoch: number): boolean {
    return !!this.scope && scopeKey(this.scope) === scopeKey(s) && this.events.snapshot() === epoch;
  }

  /** Connects to CFS.Gate SignalR hub for the active client/site/user, or disconnects when `null`. */
  setScope(next: RealtimeScope | null): void {
    if (next && (!guid.test(next.clientId) || !guid.test(next.siteId) || !next.userId || !this.allowed(next))) {
      next = null;
    }
    if (next && this.scope && scopeKey(next) === scopeKey(this.scope)) return;
    if (!next && !this.scope && !this.connection) return;

    this.scope = next ?? undefined;
    this.attempts = 0;
    clearTimeout(this.retry);
    this.retry = undefined;
    const old = this.connection;
    this.connection = undefined;
    this.state.set('Disconnected');
    this.teardown = this.teardown.then(() => old?.stop().catch(() => {})).then(() => {});
    if (!next) return;

    const epoch = this.events.snapshot();
    this.teardown.then(() => this.connect(next!, epoch));
  }

  /**
   * Live-refresh stream for Gate UI views (Gate Events table, Pending/Review, Detail view, Gate Passes):
   * - Strictly Gate SignalR `GateEventChanged` events (`events.gateEvents$`) for the current client/site scope.
   * No periodic timers, no tab-visibility reloads, no unrelated Task/Alert/Yard events, and no non-Gate HTTP saves.
   */
  watchActiveRefresh(options?: { allowPollWhen?: () => boolean; destroyRef?: DestroyRef }): Observable<void> {
    const destroyRef = options?.destroyRef ?? inject(DestroyRef);
    const hasSession = () => typeof sessionStorage !== 'undefined' && !!sessionStorage.getItem('cfs_admin_token');

    return this.events.gateEvents$.pipe(
      filter((e) => hasSession() && this.events.isCurrent(e)),
      auditTime(1500),
      map(() => void 0),
      tap(() => this.serverState.invalidate('gate:')),
      takeUntilDestroyed(destroyRef),
    );
  }

  private async connect(s: RealtimeScope, epoch: number): Promise<void> {
    if (!this.current(s, epoch)) return;
    this.state.set('Connecting');

    const params = new URLSearchParams({ clientId: s.clientId, siteId: s.siteId });
    const url = `${GateEventService.getResolvedGateBaseUrl()}/gate/hub?${params}`;
    const c = new HubConnectionBuilder()
      .withUrl(url, {
        headers: { 'X-Client-Id': s.clientId, 'X-Site-Id': s.siteId },
        accessTokenFactory: () => {
          if (!this.current(s, epoch)) throw new Error('Scope changed');
          const token = this.auth.getRealtimeAccessToken();
          if (!token) throw new Error('No valid session token');
          return token;
        },
      })
      .withAutomaticReconnect([0, 2000, 5000, 10_000, 30_000])
      .configureLogging(environment.production ? LogLevel.Warning : LogLevel.Information)
      .build();

    this.connection = c;
    c.on('GateEventChanged', (n: GateEventChangedNotification) => this.onNotification(s, epoch, n));
    c.onreconnecting(() => {
      if (this.connection === c && this.current(s, epoch)) this.state.set('Reconnecting');
    });
    c.onreconnected(() => {
      if (this.connection !== c || !this.current(s, epoch)) return;
      this.attempts = 0;
      this.state.set('Connected');
    });
    c.onclose(() => {
      if (this.connection !== c) return;
      this.state.set('Disconnected');
      if (this.current(s, epoch)) this.scheduleRetry(s, epoch);
    });

    try {
      await c.start();
      if (!this.current(s, epoch) || this.connection !== c) {
        c.stop().catch(() => {});
        return;
      }
      this.attempts = 0;
      this.state.set('Connected');
    } catch {
      if (this.connection === c) {
        this.state.set('Disconnected');
        if (this.current(s, epoch)) this.scheduleRetry(s, epoch);
      }
    }
  }

  private scheduleRetry(s: RealtimeScope, epoch: number): void {
    if (this.attempts >= 12) return;
    const delay = RETRY_MS[Math.min(this.attempts++, RETRY_MS.length - 1)];
    clearTimeout(this.retry);
    this.retry = setTimeout(() => {
      if (this.current(s, epoch)) this.connect(s, epoch);
    }, delay);
  }

  private onNotification(s: RealtimeScope, epoch: number, n?: GateEventChangedNotification): void {
    if (!this.current(s, epoch)) return;
    if (n?.clientId && norm(n.clientId) !== norm(s.clientId)) return;
    if (n?.siteId && norm(n.siteId) !== norm(s.siteId)) return;
    this.events.publishGateEvent(epoch);
  }
}
