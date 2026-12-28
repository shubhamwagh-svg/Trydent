import { DestroyRef, Injectable, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Observable, Subject, auditTime, filter, map, merge, share, tap } from 'rxjs';
import { ServerStateClient } from 'shared/server-state/server-state.client';
import { TaskRealtimeEvents } from 'app/features/tasks/task-realtime-events';

/** How often an open screen quietly reloads while the tab is visible, for data the backend does not push (gate, yard events, reports). */
export const LIVE_POLL_MS = 15_000;

/** Minimum time away from the tab before returning triggers an automatic cache invalidation. */
const VISIBILITY_COOLDOWN_MS = 15_000;

/** One refresh: `timer` when only the 30 s timer asked (no save / task event / tab return since the last one). */
export interface LiveTick {
  timer: boolean;
  /** Only a save made in this tab asked (no task event, no tab return): the screen that saved has usually reloaded already. */
  savedOnly: boolean;
  /** Only stacker yard events asked (a PICK / DROP was stored): screens without yard data can skip it. */
  yardOnly: boolean;
}

/** Cached reference data that does not change with yard activity: kept across live refreshes. */
const KEEP_CACHED = /^(i18n:|auth:me:|gate:ref:|roles:|clients:|sites:|tasks:settings|tasks:ref:sites|inventory:lookups)/;

/**
 * One "data may have changed" signal for every screen, so the UI shows live data without a Refresh click:
 * - a save / edit / delete anywhere succeeded (liveRefreshInterceptor), e.g. a popup was saved and closed;
 * - the SignalR hubs sent a task, yard, gate, or alert event.
 * No periodic polling timers and no tab-visibility reloads.
 * A burst becomes one reload (auditTime). Screens subscribe with `watch()` and reload quietly (no spinner, no reset).
 */
@Injectable({ providedIn: 'root' })
export class LiveRefreshService {
  private readonly serverState = inject(ServerStateClient);
  private readonly hub = inject(TaskRealtimeEvents);
  private readonly changes = new Subject<void>();

  private readonly authed = () => typeof sessionStorage !== 'undefined' && !!sessionStorage.getItem('cfs_admin_token');

  /** Set when something other than the timer asked for the pending refresh (a save, a task event, back to the tab). */
  private eventful = false;
  private saved = false;
  private other = false;
  /** Epoch (client / site scope) of the task events in the pending refresh; -1 when there are none. */
  private hubEpoch = -1;
  /** Epoch of the stacker yard events in the pending refresh; -1 when there are none. */
  private yardEpoch = -1;
  /** Epoch of the Gate SignalR events in the pending refresh; -1 when there are none. */
  private gateEpoch = -1;
  /** Epoch of the Alerts SignalR events in the pending refresh; -1 when there are none. */
  private alertEpoch = -1;

  private readonly ticks$: Observable<LiveTick> = merge(
    // Something changed: drop cached answers so the reload sees it (the 20–60 s query cache would hide it).
    this.changes.pipe(tap(() => (this.invalidate(), (this.eventful = true), (this.saved = true)))),
    this.hub.invalidations$.pipe(filter((e) => this.hub.isCurrent(e)), tap((e) => (this.invalidate(), (this.eventful = true), (this.hubEpoch = e.epoch)))),
    this.hub.yardEvents$.pipe(filter((e) => this.hub.isCurrent(e)), tap((e) => (this.invalidate(), (this.eventful = true), (this.yardEpoch = e.epoch)))),
    this.hub.gateEvents$.pipe(filter((e) => this.hub.isCurrent(e)), tap((e) => (this.invalidate(), (this.eventful = true), (this.gateEpoch = e.epoch)))),
    this.hub.alertEvents$.pipe(filter((e) => this.hub.isCurrent(e)), tap((e) => (this.invalidate(), (this.eventful = true), (this.alertEpoch = e.epoch)))),
  ).pipe(
    filter(() => this.authed()),
    auditTime(400),
    map(() => {
      const hub = this.hubEpoch >= 0;
      const yard = this.yardEpoch >= 0;
      const gate = this.gateEpoch >= 0;
      const alert = this.alertEpoch >= 0;
      // Only hub events asked, and the client / site changed since: they belong to the old scope, drop them.
      const pushEpoch = hub ? this.hubEpoch : gate ? this.gateEpoch : alert ? this.alertEpoch : this.yardEpoch;
      const stale = (hub || yard || gate || alert) && !this.saved && !this.other && pushEpoch !== this.hub.snapshot();
      const tick: LiveTick | null = stale
        ? null
        : {
            timer: !this.eventful,
            savedOnly: this.saved && !this.other && !hub && !yard && !gate && !alert,
            yardOnly: yard && !hub && !gate && !alert && !this.saved && !this.other,
          };
      this.eventful = this.saved = this.other = false;
      this.hubEpoch = this.yardEpoch = this.gateEpoch = this.alertEpoch = -1;
      return tick;
    }),
    filter((tick): tick is LiveTick => tick !== null),
    share(),
  );

  /** A change was saved (called by liveRefreshInterceptor after a successful POST / PUT / PATCH / DELETE). */
  notifyChange(): void {
    this.changes.next();
  }

  /** Emits when the screen should reload quietly; stops when the caller is destroyed. Call in an injection context. */
  watch(destroyRef: DestroyRef = inject(DestroyRef)): Observable<LiveTick> {
    return this.ticks$.pipe(takeUntilDestroyed(destroyRef));
  }

  public invalidate(): void {
    // Drop yard / task / gate / inventory answers; keep translations and other reference lists.
    const keep = (k: string) => KEEP_CACHED.test(k);
    this.serverState.invalidateWhere((key) => !keep(key));
  }
}
