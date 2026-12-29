import { TestBed } from '@angular/core/testing';
import { ActivatedRoute } from '@angular/router';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { MODULE_REPORTS } from 'app/core/layout/shell/shell.component';
import { TaskApi, TaskQuery, mapTask } from 'app/features/tasks/task-api';
import { AlertQuery, AlertsApi, mapAlert } from 'app/features/alerts/alerts.api';
import { GateEventService, toTabCounts } from 'shared/services/gate-event.service';
import { CATALOG_DOMAINS } from '../reports-demo.data';
import { REPORTS_ROUTES } from '../reports.routes';
import { AlertsReportComponent } from './alerts-report.component';
import { GateExceptionsReportComponent, exceptionRow } from './gate-exceptions-report.component';
import { TaskExceptionsReportComponent } from './task-exceptions-report.component';

const alert = (i: number, o: object = {}) => mapAlert({ id: `ALT-${i}`, module: 'GATE_IN', code: 'GI-01', level: 'HIGH', status: 'OPEN', title: 'Low OCR', raisedAt: '2026-12-18T10:00:00Z', ...o });
const visit = (i: number, o: object = {}) => ({
  visitId: `v${i}`, containerNumber: `ABCU${i}`, truckNumber: 'MH12', containerConfidence: 0.81, gateStatus: 'Pending',
  events: [{ eventType: 'GATE_IN', capturedAt: '2026-12-18T10:00:00Z' }], exceptions: [{ type: 'lowConfidence', detail: 'Container OCR confidence 81% is below 90%', severity: 'Review' }], ...o,
});
/** Pages `all` as the servers do. */
const slice = <T>(all: T[], q: { page?: number; pageSize?: number }) => all.slice((q.page! - 1) * q.pageSize!, q.page! * q.pageSize!);
/** Both report screens wait on timers: 0 ms, or 350 ms while typing. */
function mount<T>(type: new (...a: any[]) => T, provide: unknown, useValue: unknown) {
  TestBed.configureTestingModule({ providers: [{ provide, useValue }] });
  const f = TestBed.createComponent(type);
  const settle = () => (f.detectChanges(), vi.advanceTimersByTime(400), f.detectChanges());
  settle();
  const el = f.nativeElement as HTMLElement;
  const pick = (sel: string, v: string) => {
    const s = el.querySelector(sel) as HTMLSelectElement;
    s.value = v;
    s.dispatchEvent(new Event(s.tagName === 'INPUT' ? 'input' : 'change'));
    settle();
  };
  return { c: f.componentInstance, el, settle, pick };
}
/** What the file would hold (last section = the list). */
const spyCsv = () => vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:x');

beforeEach(() => void vi.useFakeTimers({ now: new Date(2026, 11, 21, 12) }));
afterEach(() => (vi.useRealTimers(), vi.restoreAllMocks()));

describe('Exceptions & Alerts reports: where they open', () => {
  it('Alerts and Gate Exceptions are built tabs, and the module report icons open them', () => {
    const d = CATALOG_DOMAINS.find((x) => x.id === 'exceptions')!;
    expect(d.reports.map((r) => [r.key, r.built])).toEqual([['alerts', true], ['gate-exceptions', true], ['task-exceptions', true], ...['yard', 'operator', 'hold', 'inventory', 'device', 'security'].map((m) => [`${m}-exceptions`, true])]);
    expect(REPORTS_ROUTES.find((r) => r.path === 'exceptions')!.children!.find((r) => r.path === 'holds')!.redirectTo).toBe('/reports/exceptions/hold-exceptions'); // old links
    const at = (url: string) => MODULE_REPORTS.find((m) => m.show.test(url))!.report;
    expect(at('/alerts/types')).toBe('alerts');
    expect(at('/gate-events/in/exceptions')).toBe('gate-exceptions');
    expect(at('/gate-events/out/exceptions')).toBe('gate-exceptions');
    expect(at('/gate-events/in')).toBe('gate-operations');
  });
});

describe('Alerts report', () => {
  function setup(n = 60, over: object = {}) {
    const all = Array.from({ length: n }, (_, i) => alert(i));
    const list = vi.fn((q: AlertQuery) => of({ items: slice(all, q), total: n }));
    return { ...mount(AlertsReportComponent, AlertsApi, { list, ...over }), list };
  }

  it('opens on the last 7 days as a list only: one page of alerts, no tabs inside, no counts and no charts', () => {
    const { el, list } = setup();
    expect(list).toHaveBeenCalledTimes(1);
    expect(list.mock.calls[0][0]).toMatchObject({ page: 1, pageSize: 25, from: new Date(2026, 11, 15).toISOString() });
    expect(el.querySelectorAll('[data-ar-row]').length).toBe(25);
    expect(el.querySelector('[role=tab]')).toBeNull();
    expect(el.querySelector('thead')!.textContent).toContain('Module');
    expect(el.querySelector('rp-kpis, rp-chart, rp-donut')).toBeNull();
  });

  it('Yard Exceptions is the same list and export for that module only, without the Module column', () => {
    const yard = REPORTS_ROUTES.find((r) => r.path === 'exceptions')!.children!.find((r) => r.path === 'yard-exceptions')!;
    TestBed.configureTestingModule({ providers: [{ provide: ActivatedRoute, useValue: { snapshot: { data: yard.data } } }] });
    const { c, el, list, settle } = setup();
    expect(list.mock.calls[0][0]).toMatchObject({ module: 'YARD', page: 1 });
    expect(el.textContent).toContain('Yard Exceptions');
    expect(el.querySelector('thead')!.textContent).not.toContain('Module');
    expect(el.querySelectorAll('[data-ar-row]:first-child td').length).toBe(c.headers.length);
    c.clear();
    settle();
    expect(list.mock.calls.at(-1)![0]).toMatchObject({ module: 'YARD' });
    const names: string[] = [];
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) { names.push(this.download); });
    spyCsv();
    c.export('csv');
    expect(list.mock.calls.at(-1)![0]).toMatchObject({ module: 'YARD', pageSize: 200 });
    expect(names[0]).toMatch(/^alerts-yard-/);
  });

  it('sends the filters to the server from page 1', () => {
    const { c, list, pick, settle } = setup();
    c.page.set(2);
    settle();
    pick('[data-ar-level]', 'CRITICAL');
    pick('[data-ar-status]', 'OPEN');
    pick('[data-ar-search]', 'ABCU');
    expect(list.mock.calls.at(-1)![0]).toMatchObject({ page: 1, level: 'CRITICAL', status: 'OPEN', q: 'ABCU' });
  });

  it('says why when it cannot load, not "no alerts"', () => {
    const { el } = setup(0, { list: () => throwError(() => ({ status: 403 })) });
    expect(el.querySelector('[data-ar-error]')!.textContent).toContain('no access');
    expect(el.querySelector('[data-ar-table]')!.textContent).not.toContain('No alerts');
  });

  it('Export reads every page', () => {
    const { c, list } = setup(450);
    const file = spyCsv();
    list.mockClear();
    c.export('csv');
    expect(list.mock.calls.map(([q]) => [q.page, q.pageSize])).toEqual([[1, 200], [2, 200], [3, 200]]);
    expect(file).toHaveBeenCalledTimes(1);
  });
});

describe('Gate Exceptions report', () => {
  const counts = toTabCounts({ all: 90, active: 60, pending: 30, exceptions: { any: 30, unmatchedOcr: 5, lowConfidence: 20, damaged: 1, noGatePass: 9, wrongContainer: 2, documentMismatch: 3 } });
  function setup(n = 30, over: object = {}) {
    const all = Array.from({ length: n }, (_, i) => visit(i));
    const getVisits = vi.fn((q: any) => of({ items: slice(all, q), totalCount: n }));
    const getVisitTabCounts = vi.fn((_q: any) => of(counts));
    return { ...mount(GateExceptionsReportComponent, GateEventService, { getVisits, getVisitTabCounts, ...over }), getVisits, getVisitTabCounts };
  }

  it('opens on Gate In as a list only, without asking for counts', () => {
    const { el, getVisits, getVisitTabCounts } = setup();
    expect(getVisits.mock.calls[0][0]).toMatchObject({ page: 1, pageSize: 25, exceptionType: 'any', eventType: 'GATE_IN', includeImages: false, eventFrom: new Date(2026, 11, 15).toISOString() });
    expect(getVisitTabCounts).not.toHaveBeenCalled();
    expect(el.querySelector('.rp-head app-report-tabs')).not.toBeNull(); // on the filters' row
    expect([...el.querySelectorAll('[role=tab]')].map((t) => t.getAttribute('data-tab'))).toEqual(['GATE_IN', 'GATE_OUT']);
    expect(el.querySelector('rp-kpis')).toBeNull();
    const row = el.querySelector('[data-gx-row]')!.textContent!;
    for (const t of ['ABCU0', '81%', 'Low Confidence', 'is below 90%', 'Pending']) expect(row).toContain(t);
  });

  it('type and status filter the list; Gate Out has its own types', () => {
    const { c, el, settle, getVisits, pick } = setup();
    pick('[data-gx-type]', 'damaged');
    expect(getVisits.mock.calls.at(-1)![0]).toMatchObject({ exceptionType: 'damaged' });
    pick('[data-gx-status]', 'Manual');
    expect(getVisits.mock.calls.at(-1)![0]).toMatchObject({ exceptionType: 'damaged', gateStatus: 'Manual', page: 1, pageSize: 25 });
    pick('[data-gx-status]', 'Pending');
    expect(getVisits.mock.calls.at(-1)![0]).toMatchObject({ gateStatus: 'Pending' });
    expect(c.rows().length).toBe(25);
    c.clear();
    pick('[data-gx-type]', 'noGatePass');
    (el.querySelector('[data-tab=GATE_OUT]') as HTMLElement).click();
    settle();
    expect(getVisits.mock.calls.at(-1)![0]).toMatchObject({ eventType: 'GATE_OUT', exceptionType: 'any', page: 1 }); // No Gate Pass is a Gate In type
    const types = [...el.querySelectorAll('[data-gx-type] option')].map((o) => (o as HTMLOptionElement).value);
    expect(types).toEqual(['any', 'unmatchedOcr', 'lowConfidence', 'damaged', 'wrongContainer', 'documentMismatch']);

  });

  it('an empty answer while the counts say otherwise is an error, not "none"', () => {
    const { el } = setup(0);
    expect(el.querySelector('[data-gx-error]')).not.toBeNull();
    const none = toTabCounts({ exceptions: {} });
    TestBed.resetTestingModule();
    const ok = setup(0, { getVisitTabCounts: () => of(none) });
    expect(ok.el.querySelector('[data-gx-error]')).toBeNull();
    expect(ok.el.textContent).toContain('No gate exceptions');
  });

  it('Export makes no file when a page is missing', () => {
    const file = spyCsv();
    const all = Array.from({ length: 300 }, (_, i) => visit(i));
    const { c } = setup(300, { getVisits: (q: any) => of(q.page === 2 && q.pageSize === 200 ? { items: [], totalCount: 0 } : { items: slice(all, q), totalCount: 300 }) });
    c.export('csv');
    expect(file).not.toHaveBeenCalled();
    expect(c.exportError()).toContain('no file was made');
  });

  it('reads a gate-out event and the reviewer', () => {
    const r = exceptionRow(visit(1, { gateStatus: 'Reviewed', reviewedByUserName: 'asha', events: [{ eventType: 'GATE_OUT', capturedAt: '2026-12-18T10:00:00Z' }], exceptions: [{ type: 'wrongContainer', detail: 'x', severity: 'Stop' }] }));
    expect(r).toMatchObject({ status: 'Reviewed', reviewedBy: 'asha', confidence: 81 });
    expect(r.issues[0]).toMatchObject({ type: 'Wrong Container', status: 'Stop' });
  });
});

describe('Task Exceptions report', () => {
  const dto = (id: string, status: string) => ({ id, type: 'DROP', priority: 'HIGH', status, containerNo: 'C' + id, dueAt: '2026-12-20T10:00:00Z', createdAt: '2026-12-19T10:00:00Z' });
  const setup = () => {
    const listPage = vi.fn((q: TaskQuery) => of({ items: [mapTask(dto('T1', q.status ?? 'ASSIGNED'))], total: 60 }));
    const listTasks = vi.fn((_q: TaskQuery) => of([mapTask(dto('T1', 'FAILED'))]));
    return { ...mount(TaskExceptionsReportComponent, TaskApi, { listPage, listTasks }), listPage, listTasks };
  };

  it('Overdue = open tasks past their due time; On Hold and Failed by status', () => {
    const { c, el, settle, listPage } = setup();
    const overdue = listPage.mock.calls[0][0];
    expect(overdue).toMatchObject({ page: 1, pageSize: 25, view: 'latest' });
    expect(Date.parse(overdue.dueTo!)).toBeLessThanOrEqual(Date.now());
    expect(overdue.statuses).toContain('IN_PROGRESS');
    expect(overdue.statuses).not.toMatch(/COMPLETED|FAILED|CANCELLED/);
    c.page.set(2);
    for (const [tab, status] of [['hold', 'ON_HOLD'], ['failed', 'FAILED']]) {
      (el.querySelector(`[data-tab=${tab}]`) as HTMLElement).click();
      settle();
      expect(listPage.mock.calls.at(-1)![0]).toMatchObject({ status, page: 1 });
      expect(listPage.mock.calls.at(-1)![0].dueTo).toBeUndefined();
    }
    expect(el.querySelector('[data-tx-row]')!.textContent).toContain('CT1');
  });

  it('Export saves the open tab with its filters', () => {
    const { c, settle, pick, listTasks } = setup();
    const file = spyCsv();
    pick('[data-tx-priority]', 'High');
    c.open('failed');
    settle();
    c.export('csv');
    expect(listTasks.mock.calls[0][0]).toMatchObject({ status: 'FAILED', priority: 'HIGH' });
    expect(file).toHaveBeenCalledTimes(1);
  });
});
