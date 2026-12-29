import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { CustomReportPayload, ReportsApiService, SchedulePayload } from './reports-api.service';

describe('ReportsApiService (all 17 endpoints)', () => {
  let api: ReportsApiService;
  let http: HttpTestingController;
  const base = 'https://api.smartyard.prosperinfotech.com/alerts/api';

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    api = TestBed.inject(ReportsApiService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('calls all 5 custom reports CRUD endpoints and maps fields', () => {
    const payload: CustomReportPayload = {
      name: 'Open Tasks',
      description: 'Active tasks',
      source: 'tasks',
      cols: ['id', 'status'],
      period: '30d',
      rules: [],
      groupBys: ['status'],
      chart: 'bar',
      sortBy: 'id',
      asc: true,
      format: 'xlsx',
      schedule: 'Daily',
      recipients: ['ops@example.com'],
    };
    const serverRow = { ...payload, id: 'cr-1', updatedAt: '2026-12-23T08:00:00Z' };

    api.listCustom({ q: 'Open', source: 'tasks', page: 1, pageSize: 20 }).subscribe((res) => {
      expect(res.totalCount).toBe(1);
      expect(res.items[0].id).toBe('cr-1');
      expect(res.items[0].groupBys).toEqual(['status']);
      expect(res.items[0].format).toBe('xlsx');
    });
    const listReq = http.expectOne((r) => r.url === `${base}/reports/custom` && r.method === 'GET');
    expect(listReq.request.params.get('q')).toBe('Open');
    expect(listReq.request.params.get('source')).toBe('tasks');
    listReq.flush({ items: [serverRow], page: 1, pageSize: 20, totalCount: 1 });

    api.getCustom('cr-1').subscribe((r) => expect(r.name).toBe('Open Tasks'));
    http.expectOne(`${base}/reports/custom/cr-1`).flush(serverRow);

    api.createCustom(payload).subscribe((r) => expect(r.id).toBe('cr-1'));
    const postReq = http.expectOne((r) => r.url === `${base}/reports/custom` && r.method === 'POST');
    expect(postReq.request.body).toEqual(payload);
    postReq.flush(serverRow);

    api.updateCustom('cr-1', payload).subscribe((r) => expect(r.id).toBe('cr-1'));
    const putReq = http.expectOne((r) => r.url === `${base}/reports/custom/cr-1` && r.method === 'PUT');
    expect(putReq.request.body).toEqual(payload);
    putReq.flush(serverRow);

    api.deleteCustom('cr-1').subscribe();
    http.expectOne((r) => r.url === `${base}/reports/custom/cr-1` && r.method === 'DELETE').flush(null);
  });

  it('calls custom report query and export endpoints', () => {
    const q = { source: 'gate' as const, cols: ['container'], period: '7d' as const, rules: [], groupBys: [], asc: true, page: 1, pageSize: 200 };

    api.queryCustom(q).subscribe((res) => {
      expect(res.totalCount).toBe(1);
      expect(res.items[0]['container']).toBe('MSCU1234567');
    });
    http.expectOne((r) => r.url === `${base}/reports/custom/query` && r.method === 'POST').flush({
      columns: [{ key: 'container', label: 'Container No', kind: 'text' }],
      items: [{ container: 'MSCU1234567' }],
      groups: [],
      page: 1,
      pageSize: 200,
      totalCount: 1,
    });

    const blob = new Blob(['a,b'], { type: 'text/csv' });
    api.exportCustom({ ...q, format: 'csv', fileName: 'gate-report' }).subscribe((b) => expect(b).toBeInstanceOf(Blob));
    const expReq = http.expectOne((r) => r.url === `${base}/reports/custom/export` && r.method === 'POST');
    expect(expReq.request.responseType).toBe('blob');
    expReq.flush(blob);
  });

  it('calls all 7 scheduled reports endpoints', () => {
    const payload: SchedulePayload = {
      name: 'Morning Gate',
      kind: 'Inbuilt',
      report: 'yard/gate-operations',
      frequency: 'Daily',
      time: '08:00',
      day: 1,
      timezone: 'Asia/Kolkata',
      format: 'CSV',
      recipients: ['ops@example.com'],
    };
    const row = { ...payload, id: 'sch-uuid-1', active: true, lastRunAt: '2026-12-23T08:00:00Z', nextRunAt: '2026-12-24T08:00:00Z' };

    api.listSchedules({ status: 'active', page: 1, pageSize: 50 }).subscribe((res) => {
      expect(res.items[0].serverId).toBe('sch-uuid-1');
      expect(res.items[0].recipients).toBe('ops@example.com');
    });
    const listReq = http.expectOne((r) => r.url === `${base}/reports/schedules` && r.method === 'GET');
    expect(listReq.request.params.get('status')).toBe('active');
    listReq.flush({ items: [row], page: 1, pageSize: 50, totalCount: 1 });

    api.getSchedule('sch-uuid-1').subscribe((s) => expect(s.serverId).toBe('sch-uuid-1'));
    http.expectOne(`${base}/reports/schedules/sch-uuid-1`).flush(row);

    api.createSchedule(payload).subscribe((s) => expect(s.serverId).toBe('sch-uuid-1'));
    http.expectOne((r) => r.url === `${base}/reports/schedules` && r.method === 'POST').flush(row);

    api.updateSchedule('sch-uuid-1', payload).subscribe((s) => expect(s.name).toBe('Morning Gate'));
    http.expectOne((r) => r.url === `${base}/reports/schedules/sch-uuid-1` && r.method === 'PUT').flush(row);

    api.setScheduleStatus('sch-uuid-1', false).subscribe((s) => expect(s.active).toBe(false));
    const patchReq = http.expectOne((r) => r.url === `${base}/reports/schedules/sch-uuid-1/status` && r.method === 'PATCH');
    expect(patchReq.request.body).toEqual({ active: false });
    patchReq.flush({ ...row, active: false });

    api.runScheduleNow('sch-uuid-1').subscribe((res) => expect(res.logId).toBe('log-1'));
    http.expectOne((r) => r.url === `${base}/reports/schedules/sch-uuid-1/run-now` && r.method === 'POST').flush({
      logId: 'log-1',
      scheduleId: 'sch-uuid-1',
      status: 'QUEUED',
      queuedAt: '2026-12-23T09:00:00Z',
    });

    api.deleteSchedule('sch-uuid-1').subscribe();
    http.expectOne((r) => r.url === `${base}/reports/schedules/sch-uuid-1` && r.method === 'DELETE').flush(null);
  });

  it('calls all 3 delivery logs & retry endpoints', () => {
    const logItem = {
      logId: 'log-9',
      scheduleId: 'sch-uuid-1',
      scheduleName: 'Morning Gate',
      kind: 'Inbuilt',
      report: 'yard/gate-operations',
      trigger: 'SCHEDULED',
      format: 'CSV',
      rowCount: 12,
      fileName: 'morning-gate.csv',
      fileSizeBytes: 512,
      status: 'FAILED',
      mailSent: false,
      sentCount: 0,
      failedCount: 1,
      recipients: [{ email: 'ops@example.com', status: 'FAILED', sentAt: null, errorMessage: 'SMTP timeout' }],
      startedAt: '2026-12-23T08:00:00Z',
      completedAt: '2026-12-23T08:00:03Z',
      durationMs: 3000,
      errorMessage: 'SMTP timeout',
      retryCount: 0,
      triggeredBy: 'scheduler',
    };

    api.scheduleLogs('sch-uuid-1', { status: 'FAILED' }).subscribe((res) => {
      expect(res.items[0].logId).toBe('log-9');
      expect(res.items[0].mailSent).toBe(false);
    });
    const schLogReq = http.expectOne((r) => r.url === `${base}/reports/schedules/sch-uuid-1/logs` && r.method === 'GET');
    expect(schLogReq.request.params.get('status')).toBe('FAILED');
    schLogReq.flush({ items: [logItem], page: 1, pageSize: 25, totalCount: 1 });

    api.deliveryLogs({ status: 'FAILED', recipient: 'ops@example.com' }).subscribe((res) => {
      expect(res.items[0].recipients[0].errorMessage).toBe('SMTP timeout');
    });
    const allLogReq = http.expectOne((r) => r.url === `${base}/reports/delivery-logs` && r.method === 'GET');
    expect(allLogReq.request.params.get('recipient')).toBe('ops@example.com');
    allLogReq.flush({ items: [logItem], page: 1, pageSize: 25, totalCount: 1 });

    api.retryDeliveryLog('log-9').subscribe((res) => expect(res.status).toBe('QUEUED'));
    http.expectOne((r) => r.url === `${base}/reports/delivery-logs/log-9/retry` && r.method === 'POST').flush({
      logId: 'log-9',
      status: 'QUEUED',
    });
  });
});
