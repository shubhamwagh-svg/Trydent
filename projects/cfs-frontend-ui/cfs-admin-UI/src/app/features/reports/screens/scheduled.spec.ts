import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { ReportsApiService } from '../reports-api.service';
import { ScheduledComponent, formatTime12h, nextRun, parseTimeInput } from './scheduled.component';

function setupOfflineScheduled() {
  TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
  const api = TestBed.inject(ReportsApiService);
  vi.spyOn(api, 'listSchedules').mockReturnValue(of({ items: [], page: 1, pageSize: 100, totalCount: 0 }));
  vi.spyOn(api, 'listCustom').mockReturnValue(of({ items: [], page: 1, pageSize: 100, totalCount: 0 }));
  vi.spyOn(api, 'deliveryLogs').mockReturnValue(of({ items: [], page: 1, pageSize: 10, totalCount: 0 }));
  vi.spyOn(api, 'createSchedule').mockReturnValue(throwError(() => new Error('offline')));
  vi.spyOn(api, 'updateSchedule').mockReturnValue(throwError(() => new Error('offline')));
}

describe('Scheduled Reports', () => {
  beforeEach(() => localStorage.removeItem('rp.schedules'));

  it('works out the next run', () => {
    const from = new Date(2026, 11, 4, 10, 30); // Fri 4 Dec 2026, 10:30
    expect(nextRun({ frequency: 'Hourly', time: '00:15', day: 1 }, from)).toEqual(new Date(2026, 11, 4, 11, 15));
    expect(nextRun({ frequency: 'Daily', time: '08:00', day: 1 }, from)).toEqual(new Date(2026, 11, 5, 8, 0));
    expect(nextRun({ frequency: 'Daily', time: '18:00', day: 1 }, from)).toEqual(new Date(2026, 11, 4, 18, 0));
    expect(nextRun({ frequency: 'Weekly', time: '08:00', day: 1 }, from)).toEqual(new Date(2026, 11, 7, 8, 0)); // Monday
    expect(nextRun({ frequency: 'Monthly', time: '08:00', day: 4 }, from)).toEqual(new Date(2027, 0, 4, 8, 0));
  });

  it('adds an inbuilt schedule through the two steps, checks e-mails and keeps it', () => {
    setupOfflineScheduled();
    const c = TestBed.createComponent(ScheduledComponent).componentInstance;
    c.open();
    c.pickKind('Inbuilt');
    expect(c.step()).toBe(2);
    c.pickReport('containers/dwell-aging');
    expect(c.draft()!.name).toBe('Dwell Time & Aging');
    c.set({ recipients: 'ops@x.com, nope' });
    expect(c.problem()).toContain('"nope"');
    c.set({ recipients: 'ops@x.com; boss@x.com' });
    c.save();

    expect(c.all()).toEqual([expect.objectContaining({ name: 'Dwell Time & Aging', kind: 'Inbuilt', recipients: 'ops@x.com, boss@x.com', active: true })]);
    TestBed.flushEffects();
    expect(JSON.parse(localStorage.getItem('rp.schedules')!)).toHaveLength(1);
  });

  it('exports the schedules that match the search as CSV', async () => {
    setupOfflineScheduled();
    const c = TestBed.createComponent(ScheduledComponent).componentInstance;
    const add = (name: string) => { c.open(); c.pickKind('Inbuilt'); c.pickReport('containers/dwell-aging'); c.set({ name, recipients: 'ops@x.com', frequency: 'Weekly', day: 1 }); c.save(); };
    add('Dwell weekly');
    add('Other report');
    c.query.set('dwell');
    let blob: Blob | undefined;
    const create = vi.spyOn(URL, 'createObjectURL').mockImplementation((b) => ((blob = b as Blob), 'blob:x'));
    vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => {});
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});

    c.export();

    expect(create).toHaveBeenCalled();
    expect(click).toHaveBeenCalled();
    const text = await blob!.text();
    expect(text).toContain('"Report Name","Type","Frequency","Format","Recipients","Last Run","Next Run","Status"');
    expect(text).toContain('"Dwell weekly","Inbuilt","Weekly, Monday 08:00","CSV","ops@x.com","—"');
    expect(text).not.toContain('Other report');
    vi.restoreAllMocks();
  });

  it('adds and removes recipient emails as chips via the + button', () => {
    setupOfflineScheduled();
    const f = TestBed.createComponent(ScheduledComponent);
    const c = f.componentInstance;
    c.open();
    c.pickKind('Inbuilt');
    c.pickReport('containers/dwell-aging');
    c.newRecipient.set('invalid-mail');
    c.addRecipient();
    expect(c.recipientError()).toContain('"invalid-mail"');
    expect(c.recipientList()).toEqual([]);

    c.newRecipient.set('ops@x.com');
    c.addRecipient();
    expect(c.recipientList()).toEqual(['ops@x.com']);
    expect(c.newRecipient()).toBe('');

    c.newRecipient.set('boss@x.com');
    c.addRecipient();
    f.detectChanges();
    const chips = (f.nativeElement as HTMLElement).querySelector('[data-sd-chips]')?.textContent ?? '';
    expect(chips).toContain('ops@x.com');
    expect(chips).toContain('boss@x.com');
    expect((f.nativeElement as HTMLElement).querySelector('[data-sd-add-mail]')).toBeTruthy();

    c.removeRecipient('ops@x.com');
    expect(c.recipientList()).toEqual(['boss@x.com']);
    c.save();
    expect(c.all()[0].recipients).toBe('boss@x.com');
  });

  it('shows 12-hour AM/PM time options dropdown, supports manual entry, and updates draft time', () => {
    expect(formatTime12h('00:00')).toBe('12:00 AM');
    expect(formatTime12h('08:30')).toBe('08:30 AM');
    expect(formatTime12h('12:00')).toBe('12:00 PM');
    expect(formatTime12h('15:30')).toBe('03:30 PM');
    expect(parseTimeInput('9:15 PM')).toBe('21:15');
    expect(parseTimeInput('12:05 am')).toBe('00:05');
    expect(parseTimeInput('14:42')).toBe('14:42');
    expect(parseTimeInput(':22', true)).toBe('00:22');
    expect(parseTimeInput('bad')).toBeNull();

    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const f = TestBed.createComponent(ScheduledComponent);
    const c = f.componentInstance;
    c.open();
    c.pickKind('Inbuilt');
    f.detectChanges();

    const input = (f.nativeElement as HTMLElement).querySelector('[data-sd-time-input]') as HTMLInputElement;
    const btn = (f.nativeElement as HTMLElement).querySelector('[data-sd-time-btn]') as HTMLButtonElement;
    expect(c.timeText()).toBe('08:00 AM');
    btn.click();
    f.detectChanges();

    const menu = (f.nativeElement as HTMLElement).querySelector('[data-sd-time-menu]') as HTMLElement;
    expect(menu).toBeTruthy();
    expect(menu.textContent).toContain('12:00 AM');
    expect(menu.textContent).toContain('02:30 PM');
    const pmOpt = Array.from(menu.querySelectorAll('button')).find((b) => b.textContent?.includes('02:30 PM'))!;
    pmOpt.click();
    f.detectChanges();

    expect(c.draft()!.time).toBe('14:30');
    expect(c.timeText()).toBe('02:30 PM');
    expect((f.nativeElement as HTMLElement).querySelector('[data-sd-time-menu]')).toBeNull();

    // Manual typing of an arbitrary time (e.g. 9:17 AM)
    c.onTimeType('9:17 am');
    c.commitTime();
    f.detectChanges();
    expect(c.draft()!.time).toBe('09:17');
    expect(c.timeText()).toBe('09:17 AM');
    expect(input).toBeTruthy();
  });

  it('opens Delivery Logs drawer, loads logs from ReportsApiService, and retries a failed delivery', () => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const api = TestBed.inject(ReportsApiService);
    const failedLog = {
      logId: 'log-fail-1',
      scheduleId: 'sch-1',
      scheduleName: 'Daily Gate',
      kind: 'Inbuilt',
      report: 'yard/gate-operations',
      trigger: 'SCHEDULED' as const,
      format: 'CSV',
      rowCount: 15,
      fileName: 'daily-gate.csv',
      fileSizeBytes: 1024,
      status: 'FAILED' as const,
      mailSent: false,
      sentCount: 0,
      failedCount: 1,
      recipients: [{ email: 'ops@x.com', status: 'FAILED', sentAt: null, errorMessage: 'SMTP 500' }],
      startedAt: '2026-12-23T08:00:00Z',
      completedAt: '2026-12-23T08:00:02Z',
      durationMs: 2000,
      errorMessage: 'SMTP 500',
      retryCount: 0,
      triggeredBy: 'scheduler',
    };
    vi.spyOn(api, 'listSchedules').mockReturnValue(of({
      items: [{
        id: 1, serverId: 'sch-1', name: 'Daily Gate', kind: 'Inbuilt', report: 'yard/gate-operations',
        frequency: 'Daily', time: '08:00', day: 1, format: 'CSV', recipients: 'ops@x.com',
        lastRun: '23 Dec 2026, 08:00', nextRun: '24 Dec 2026, 08:00', active: true,
      }],
      page: 1, pageSize: 100, totalCount: 1,
    }));
    const logsSpy = vi.spyOn(api, 'deliveryLogs').mockReturnValue(of({ items: [failedLog], page: 1, pageSize: 25, totalCount: 1 }));
    const retrySpy = vi.spyOn(api, 'retryDeliveryLog').mockReturnValue(of({ logId: 'log-fail-1', status: 'QUEUED' }));
    const runSpy = vi.spyOn(api, 'runScheduleNow').mockReturnValue(of({ logId: 'log-run-2', scheduleId: 'sch-1', status: 'QUEUED', queuedAt: '2026-12-23T10:00:00Z' }));

    const f = TestBed.createComponent(ScheduledComponent);
    const c = f.componentInstance;
    f.detectChanges();

    expect(c.all()[0].serverId).toBe('sch-1');
    c.run(c.all()[0]);
    expect(runSpy).toHaveBeenCalledWith('sch-1');
    expect(c.toast()).toContain('log-run-2');

    ((f.nativeElement as HTMLElement).querySelector('[data-sd-open-logs]') as HTMLButtonElement).click();
    f.detectChanges();
    expect(logsSpy).toHaveBeenCalled();
    const drawer = (f.nativeElement as HTMLElement).querySelector('[data-sd-logs-drawer]') as HTMLElement;
    expect(drawer).toBeTruthy();
    expect(drawer.textContent).toContain('Daily Gate');
    expect(drawer.textContent).toContain('FAILED');
    expect(drawer.textContent).toContain('SMTP 500');

    (drawer.querySelector('[data-sd-retry-log]') as HTMLButtonElement).click();
    expect(retrySpy).toHaveBeenCalledWith('log-fail-1');
    vi.restoreAllMocks();
  });
});
