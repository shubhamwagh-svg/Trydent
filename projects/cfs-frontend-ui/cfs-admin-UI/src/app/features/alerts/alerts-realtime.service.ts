import { Injectable, inject, signal } from '@angular/core';
import { HubConnection, HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { AuthService } from 'core/services/auth/auth.service';
import { environment } from 'environment/environment';
import { RealtimeScope } from 'app/features/tasks/task-realtime.service';
import { TaskRealtimeEvents } from 'app/features/tasks/task-realtime-events';

type State = 'Disconnected' | 'Connecting' | 'Connected' | 'Reconnecting';
const guid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const norm = (v?: string | null) => (v ?? '').trim().toLowerCase();
const scopeKey = (s: RealtimeScope) => `${norm(s.clientId)}|${norm(s.siteId)}|${norm(s.userId)}`;
const RETRY_MS = [2000, 5000, 10_000, 30_000, 60_000];

/**
 * SignalR listener for CFS.Alerts (`<alertsApiBaseUrl>/alerts/hub`) listening to
 * `AlertRaised`, `AlertUpdated`, and `DeviceStatusChanged` for the active client & site.
 * Pushes invalidation hints through `TaskRealtimeEvents.publishAlertEvent` so Dashboard KPIs,
 * Alert grids, Alert type counts, and Reports update automatically without browser refresh.
 */
@Injectable({ providedIn: 'root' })
export class AlertsRealtimeService {
  private readonly auth = inject(AuthService);
  private readonly events = inject(TaskRealtimeEvents);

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
        (this.auth.hasModuleAccess('alerts') || this.auth.hasModuleAccess('dashboard')));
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
    void this.teardown.then(() => this.connect(next!, epoch));
  }

  private async connect(s: RealtimeScope, epoch: number): Promise<void> {
    if (!this.current(s, epoch)) return;
    this.state.set('Connecting');

    const base = (environment as { alertsApiBaseUrl?: string }).alertsApiBaseUrl ?? 'https://api.smartyard.prosperinfotech.com/alerts/api';
    const params = new URLSearchParams({ clientId: s.clientId, siteId: s.siteId });
    const url = `${base.replace(/\/+$/, '')}/alerts/hub?${params}`;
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
      .configureLogging(LogLevel.None)
      .build();

    this.connection = c;
    const handle = () => {
      if (this.connection === c && this.current(s, epoch) && this.auth.getRealtimeAccessToken()) {
        this.events.publishAlertEvent(epoch);
      }
    };

    c.on('AlertRaised', handle);
    c.on('AlertUpdated', handle);
    c.on('DeviceStatusChanged', handle);
    c.onreconnecting(() => {
      if (this.connection === c && this.current(s, epoch)) this.state.set('Reconnecting');
    });
    c.onreconnected(() => {
      if (this.connection !== c || !this.current(s, epoch)) return;
      this.attempts = 0;
      this.state.set('Connected');
      this.events.publishAlertEvent(epoch);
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
}
