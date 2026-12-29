import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { describe, expect, it } from 'vitest';
import { TaskApi, newTaskBody } from 'app/features/tasks/task-api';
import { TaskStore } from 'app/features/tasks/task-store';
import { AlertsApi } from 'app/features/alerts/alerts.api';
import { AuthService } from 'core/services/auth/auth.service';
import { OperatorTaskList } from './operator-task-list';
import { OperatorStore } from './operator.store';
import { HistoryComponent } from './pages/history.component';
import { SessionsComponent } from './pages/sessions.component';
import { AlertsComponent } from './pages/scan-alerts.component';
import { provideRouter } from '@angular/router';

const YARD = 'https://api.smartyard.prosperinfotech.com/yardops/api';
const ALERTS = 'https://api.smartyard.prosperinfotech.com/alerts/api';

describe('New YardOps & updated endpoints binding (10 new + 5 updated)', () => {
  it('1. POST /api/yard/manual-moves sends container, from, to, reason, notes, equipmentId', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const api = TestBed.inject(TaskApi);
    const http = TestBed.inject(HttpTestingController);

    let res: any;
    api.manualMove({
      containerNo: 'csqu3054383',
      from: 'b-5-a-1',
      to: 'c-3-a-g',
      reason: 'Re-stacking to clear bottom container',
      notes: 'Moved via tablet manual move',
      equipmentId: 'RS-01',
    }).subscribe((v) => (res = v));

    const req = http.expectOne(`${YARD}/yard/manual-moves`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({
      containerNo: 'CSQU3054383',
      from: 'B-5-A-1',
      to: 'C-3-A-G',
      reason: 'Re-stacking to clear bottom container',
      notes: 'Moved via tablet manual move',
      equipmentId: 'RS-01',
    });
    req.flush({ data: { taskId: 'TSK-MM-1', status: 'COMPLETED' } });
    expect(res.taskId).toBe('TSK-MM-1');
  });

  it('2. GET /api/yard/occupancy works with all blocks and with ?block=B', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const api = TestBed.inject(TaskApi);
    const http = TestBed.inject(HttpTestingController);

    let all: any;
    api.yardOccupancy().subscribe((v) => (all = v));
    const r1 = http.expectOne(`${YARD}/yard/occupancy`);
    expect(r1.request.params.has('block')).toBe(false);
    r1.flush({ containers: [{ containerNo: 'CSQU3054383', slot: 'B-5-A-1', block: 'B', size: '40FT' }], totalCount: 1 });
    expect(all.total).toBe(1);
    expect(all.items[0]).toMatchObject({ containerNo: 'CSQU3054383', slot: 'B-5-A-1', block: 'B' });

    let b: any;
    api.yardOccupancy('B').subscribe((v) => (b = v));
    const r2 = http.expectOne((r) => r.url === `${YARD}/yard/occupancy` && r.params.get('block') === 'B');
    r2.flush({ items: [{ containerNo: 'MSKU1234567', slotCode: 'B-1-A-G' }] });
    expect(b.block).toBe('B');
    expect(b.items[0]).toMatchObject({ containerNo: 'MSKU1234567', slot: 'B-1-A-G', block: 'B' });
  });

  it('3. GET /api/operators/me maps logged-in operator profile', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const api = TestBed.inject(TaskApi);
    const http = TestBed.inject(HttpTestingController);

    let profile: any;
    api.operatorMe().subscribe((v) => (profile = v));
    const req = http.expectOne(`${YARD}/operators/me`);
    expect(req.request.method).toBe('GET');
    req.flush({ data: { id: 'op-1', fullName: 'Prajwal Khwatkoff', badgeNo: 'OP-42', equipmentCode: 'RS-01', equipmentId: 'eq-1', shiftName: 'Morning', zone: 'B' } });
    expect(profile).toMatchObject({ id: 'op-1', name: 'Prajwal Khwatkoff', badge: 'OP-42', equipment: 'RS-01', equipmentId: 'eq-1', shift: 'Morning', zone: 'B' });
  });

  it('4–8. Shift & Break lifecycle endpoints call the exact routes in sequence', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const api = TestBed.inject(TaskApi);
    const http = TestBed.inject(HttpTestingController);

    api.startOperatorShift().subscribe();
    const r1 = http.expectOne(`${YARD}/operators/me/shift/start`);
    expect(r1.request.method).toBe('POST');
    expect(r1.request.body).toBeNull();
    r1.flush({ status: 'ON_DUTY', startedAt: '2026-12-22T02:30:00Z' });

    api.startOperatorBreak().subscribe();
    const r2 = http.expectOne(`${YARD}/operators/me/break/start`);
    expect(r2.request.method).toBe('POST');
    expect(r2.request.body).toBeNull();
    r2.flush({ status: 'ON_BREAK', startedAt: '2026-12-22T02:30:00Z', breakStartedAt: '2026-12-22T05:00:00Z' });

    api.endOperatorBreak().subscribe();
    const r3 = http.expectOne(`${YARD}/operators/me/break/end`);
    expect(r3.request.method).toBe('POST');
    expect(r3.request.body).toBeNull();
    r3.flush({ status: 'ON_DUTY', startedAt: '2026-12-22T02:30:00Z', breakMinutes: 15 });

    api.endOperatorShift().subscribe();
    const r4 = http.expectOne(`${YARD}/operators/me/shift/end`);
    expect(r4.request.method).toBe('POST');
    expect(r4.request.body).toBeNull();
    r4.flush({ status: 'ENDED', startedAt: '2026-12-22T02:30:00Z', endedAt: '2026-12-22T10:30:00Z' });

    let snap: any;
    api.operatorShift('2026-12-22').subscribe((v) => (snap = v));
    const r5 = http.expectOne((r) => r.url === `${YARD}/operators/me/shift` && r.params.get('date') === '2026-12-22');
    expect(r5.request.method).toBe('GET');
    r5.flush({ date: '2026-12-22', status: 'ENDED', startedAt: '2026-12-22T02:30:00Z', endedAt: '2026-12-22T10:30:00Z', totalBreakMinutes: 15 });
    expect(snap).toMatchObject({ date: '2026-12-22', status: 'ENDED', breakTotalMs: 15 * 60_000 });
  });

  it('9. GET /api/operators/me/moves?date=2026-12-22 populates HistoryComponent', () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: OperatorStore, useValue: { scans: signal([]) } },
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(HistoryComponent);
    const init = http.expectOne((r) => r.url === `${YARD}/operators/me/moves`);
    init.flush([]);

    f.componentInstance.load('2026-12-22');
    const req = http.expectOne((r) => r.url === `${YARD}/operators/me/moves` && r.params.get('date') === '2026-12-22');
    req.flush([
      { id: 'm1', containerNo: 'CSQU3054383', action: 'MANUAL_MOVE', taskType: 'REHANDLE', from: 'B-5-A-1', to: 'C-3-A-G', occurredAt: '2026-12-22T06:15:00Z', status: 'COMPLETED' },
    ]);
    expect(f.componentInstance.rows()[0]).toMatchObject({
      container: 'CSQU3054383',
      action: 'Manual',
      from: 'B-5-A-1',
      to: 'C-3-A-G',
      ok: true,
    });
  });

  it('10. GET /api/operators/sessions populates SessionsComponent', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(SessionsComponent);
    const req = http.expectOne(`${YARD}/operators/sessions`);
    expect(req.request.method).toBe('GET');
    req.flush([
      { operatorId: 'op-1', name: 'Prajwal', badge: 'OP-42', equipment: 'RS-01', status: 'ONLINE', location: 'Block B', completedTasks: 4, totalTasks: 6, batteryPercent: 88 },
      { operatorId: 'op-2', name: 'Amit', badge: 'OP-43', equipment: 'RS-02', status: 'OFFLINE', location: 'Gate', batteryPercent: 10 },
    ]);
    expect(f.componentInstance.sessions().length).toBe(2);
    expect(f.componentInstance.online()).toBe(1);
    expect(f.componentInstance.offline()).toBe(1);
    expect(f.componentInstance.low()).toBe(0); // offline device ignored for low-battery alert count
  });

  it('B1. POST /api/tasks payload includes COMPLETED status and reason', () => {
    const body = newTaskBody({
      type: 'Rehandle',
      priority: 'High',
      status: 'Completed',
      container: 'CSQU3054383',
      source: 'B-5-A-1',
      dest: 'C-3-A-G',
      reason: 'Manual move from tablet',
      operator: 'Prajwal Khwatkoff',
      equipment: 'RS-01',
    });
    expect(body).toEqual({
      type: 'REHANDLE',
      priority: 'HIGH',
      status: 'COMPLETED',
      containerNo: 'CSQU3054383',
      source: 'B-5-A-1',
      destination: 'C-3-A-G',
      reason: 'Manual move from tablet',
      operator: 'Prajwal Khwatkoff',
      equipment: 'RS-01',
    });
  });

  it('B2 & B3. POST /tasks/{id}/status and /complete send Idempotency-Key and optional operatorId/stepNo', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const api = TestBed.inject(TaskApi);
    const http = TestBed.inject(HttpTestingController);

    api.setStatus('TSK-1', 'In Progress', undefined, undefined, 'mob-status-001').subscribe();
    const sReq = http.expectOne(`${YARD}/tasks/TSK-1/status`);
    expect(sReq.request.headers.get('Idempotency-Key')).toBe('mob-status-001');
    expect(sReq.request.body).toEqual({ status: 'IN_PROGRESS' });
    sReq.flush({});

    api.complete('TSK-1', null, 'mob-complete-001').subscribe();
    const cReq = http.expectOne(`${YARD}/tasks/TSK-1/complete`);
    expect(cReq.request.headers.get('Idempotency-Key')).toBe('mob-complete-001');
    expect(cReq.request.body).toEqual({ stepNo: null });
    cReq.flush({});
  });

  it('B4. OperatorTaskList uses GET /operators/me/task-counts on Home and tab=assigned on /tasks', () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: TaskStore, useValue: { changed: signal(0) } },
        { provide: AuthService, useValue: { userName: signal('Ravi'), getUserId: () => 'u1' } },
      ],
    });
    const list = TestBed.inject(OperatorTaskList);
    const http = TestBed.inject(HttpTestingController);

    // Home screen: single lightweight counts call
    list.home.set(true);
    list.active.set(true);
    TestBed.flushEffects();
    const countsReq = http.expectOne(`${YARD}/operators/me/task-counts`);
    expect(countsReq.request.method).toBe('GET');
    countsReq.flush({ all: 12, assigned: 3, unassigned: 4, completed: 5, review: 1, alerts: 2 });
    expect(list.totals()).toEqual({ all: 12, assigned: 3, unassigned: 4, completed: 5, review: 1, alerts: 2 });
    http.expectNone((r) => r.url === `${YARD}/tasks`);

    // Tasks screen: sends tab=assigned directly without substring q=<name>
    list.home.set(false);
    list.view.set({ tab: 'assigned', text: '', priority: '', status: '', type: '', page: 1, pageSize: 10 });
    TestBed.flushEffects();
    const reqs = http.match((r) => r.url === `${YARD}/tasks`);
    expect(reqs.length).toBeGreaterThanOrEqual(1);
    for (const r of reqs) {
      expect(r.request.params.get('tab')).toBe('assigned');
      expect(r.request.params.has('q')).toBe(false);
      r.flush({ items: [], totalCount: 0 });
    }
  });

  it('B5. OperatorStore.loadAlerts requests module=operator&operatorId=me&status=open&page=1&pageSize=25', () => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: TaskStore, useValue: { changed: signal(0), latest: signal([]), loading: signal(false), error: signal('') } },
        { provide: AuthService, useValue: { userName: signal('Ravi'), getUserId: () => 'u1' } },
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const store = TestBed.inject(OperatorStore);

    store.loadAlerts();
    const req = http.expectOne((r) => r.url === `${ALERTS}/alerts`);
    expect(req.request.params.get('module')).toBe('operator');
    expect(req.request.params.get('operatorId')).toBe('me');
    expect(req.request.params.get('status')).toBe('open');
    expect(req.request.params.get('page')).toBe('1');
    expect(req.request.params.get('pageSize')).toBe('25');
    req.flush({
      items: [{ id: 'ALT-10', code: 'STACK_HOLD', module: 'OPERATOR', level: 'HIGH', status: 'OPEN', title: 'Blocked container', description: 'Check B-5-A-1', containerNo: 'CSQU3054383', location: 'B-5-A-1', raisedAt: '2026-12-22T06:00:00Z' }],
      totalCount: 1,
    });

    expect(store.alerts.length).toBe(1);
    expect(store.alerts[0]).toMatchObject({ id: 'ALT-10', title: 'Blocked container', tone: 'danger', containerNo: 'CSQU3054383' });

    // AlertsComponent triggers refresh on open
    const f = TestBed.createComponent(AlertsComponent);
    f.detectChanges();
    const r2 = http.expectOne((r) => r.url === `${ALERTS}/alerts`);
    r2.flush({ items: [], totalCount: 0 });
    expect(f.componentInstance.s.alerts.length).toBe(0);
    // Avoid unused import warning
    expect(TestBed.inject(AlertsApi)).toBeTruthy();
  });
});
