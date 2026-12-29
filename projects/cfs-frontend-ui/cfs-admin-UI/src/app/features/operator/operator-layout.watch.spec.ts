import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { LIVE_POLL_MS } from 'core/services/live-refresh.service';
import { TaskRealtimeEvents } from 'app/features/tasks/task-realtime-events';
import { OperatorLayoutComponent } from './operator-layout.component';

beforeEach(() => sessionStorage.setItem('cfs_admin_token', 'test'));
afterEach(() => sessionStorage.removeItem('cfs_admin_token'));

describe('Stacker Operator: live updates', () => {
  it('Home reloads only GET /operators/me/task-counts on the live timer while signed in', async () => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    TestBed.createComponent(OperatorLayoutComponent);
    await vi.advanceTimersByTimeAsync(0);
    http.match(() => true).forEach((r) => r.flush({ all: 0, assigned: 0, unassigned: 0, completed: 0, review: 0, items: [], totalCount: 0 }));

    await vi.advanceTimersByTimeAsync(LIVE_POLL_MS + 500);
    const counts = http.match((q) => /\/operators\/me\/task-counts$/.test(q.url));
    const listCalls = http.match((q) => /\/tasks$/.test(q.url));
    expect(counts.length).toBe(1);
    expect(listCalls.length).toBe(0); // Home never loads full or 100-row task lists
    counts.forEach((r) => r.flush({ all: 0, assigned: 0, unassigned: 0, completed: 0, review: 0 }));
    vi.useRealTimers();
  });

  it('reloads GET /operators/me/task-counts when a SignalR invalidation event is published', async () => {
    vi.useFakeTimers();
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const bus = TestBed.inject(TaskRealtimeEvents);
    TestBed.createComponent(OperatorLayoutComponent);
    await vi.advanceTimersByTimeAsync(0);
    http.match(() => true).forEach((r) => r.flush({ all: 0, assigned: 0, unassigned: 0, completed: 0, review: 0, items: [], totalCount: 0 }));

    bus.publish(bus.reset(), { taskId: 'TSK-99', status: 'ASSIGNED' });
    await vi.advanceTimersByTimeAsync(500);

    const counts = http.match((q) => /\/operators\/me\/task-counts$/.test(q.url));
    const listCalls = http.match((q) => /\/tasks$/.test(q.url));
    expect(counts.length).toBe(1);
    expect(listCalls.length).toBe(0);
    counts.forEach((r) => r.flush({ all: 1, assigned: 1, unassigned: 0, completed: 0, review: 0 }));
    vi.useRealTimers();
  });
});
