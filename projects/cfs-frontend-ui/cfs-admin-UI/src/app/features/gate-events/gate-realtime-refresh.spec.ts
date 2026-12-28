import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { LIVE_POLL_MS, LiveRefreshService, LiveTick } from 'core/services/live-refresh.service';
import { TaskRealtimeEvents } from 'app/features/tasks/task-realtime-events';
import { ServerStateClient } from 'shared/server-state';
import { GateEventService } from 'shared/services/gate-event.service';
import { GateRealtimeService } from './gate-realtime.service';
import { GateEventsComponent } from './gate-events.component';

describe('Gate realtime and active refresh', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    sessionStorage.clear();
  });

  afterEach(() => {
    sessionStorage.clear();
    vi.useRealTimers();
    vi.restoreAllMocks();
  });

  it('LiveRefreshService emits non-yardOnly tick and invalidates gate cache on publishGateEvent', () => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    sessionStorage.setItem('cfs_admin_token', 'header.payload.sig');

    const live = TestBed.inject(LiveRefreshService);
    const hub = TestBed.inject(TaskRealtimeEvents);
    const serverState = TestBed.inject(ServerStateClient);
    const invalidateSpy = vi.spyOn(serverState, 'invalidateWhere');

    const ticks: LiveTick[] = [];
    TestBed.runInInjectionContext(() => live.watch().subscribe((t) => ticks.push(t)));

    const epoch = hub.reset();
    hub.publishGateEvent(epoch);
    vi.advanceTimersByTime(450);

    expect(invalidateSpy).toHaveBeenCalled();
    expect(ticks).toEqual([{ timer: false, savedOnly: false, yardOnly: false }]);

    // Stale gate event from previous client/site epoch is dropped
    hub.reset();
    hub.publishGateEvent(epoch);
    vi.advanceTimersByTime(450);
    expect(ticks.length).toBe(1);
  });

  it('GateEventsComponent reloads quietly on Gate SignalR notification and does not poll when idle', () => {
    sessionStorage.setItem('cfs_admin_token', 'header.payload.sig');

    TestBed.configureTestingModule({
      imports: [GateEventsComponent],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });

    const gateSvc = TestBed.inject(GateEventService);
    const hub = TestBed.inject(TaskRealtimeEvents);
    const gateLive = TestBed.inject(GateRealtimeService);

    const getVisitsSpy = vi.spyOn(gateSvc, 'getVisits').mockReturnValue(
      of({ items: [], page: 1, pageSize: 25, totalCount: 0, totalPages: 1 }),
    );
    vi.spyOn(gateSvc, 'getGateCounts').mockReturnValue(
      of({
        totalCount: 0,
        totalGateIn: 0,
        totalGateOut: 0,
        todayArrivals: 0,
        todayDepartures: 0,
        pendingReview: 0,
      } as any),
    );
    vi.spyOn(gateSvc, 'last24hGateCounts').mockReturnValue(
      of({ gateIn: 0, gateOut: 0, from: 0, to: 1 } as any),
    );

    const fixture: ComponentFixture<GateEventsComponent> = TestBed.createComponent(GateEventsComponent);
    fixture.detectChanges();
    expect(gateLive.connectionStatus()).toBe('Disconnected');

    const initialCalls = getVisitsSpy.mock.calls.length;
    expect(initialCalls).toBeGreaterThan(0);

    // 1. SignalR GateEventChanged notification -> reloads quietly via LiveRefreshService
    const epoch = hub.reset();
    hub.publishGateEvent(epoch);
    vi.advanceTimersByTime(1600);
    expect(getVisitsSpy.mock.calls.length).toBeGreaterThan(initialCalls);

    const afterPushCalls = getVisitsSpy.mock.calls.length;

    // 2. Unrelated Alert/Yard events and periodic timers do NOT trigger Gate Events reloads
    hub.publishAlertEvent(epoch);
    hub.publishYardEvent(epoch);
    vi.advanceTimersByTime(LIVE_POLL_MS * 2);
    expect(getVisitsSpy.mock.calls.length).toBe(afterPushCalls);
  });
});
