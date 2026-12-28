import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { describe, expect, it } from 'vitest';
import { AlertsApi } from './alerts.api';
import { AlertsGridComponent, actionsFor } from './pages/alerts-grid/alerts-grid.component';

const BASE = 'https://api.smartyard.prosperinfotech.com/alerts/api';
const dto = (id: string, status = 'OPEN', level = 'HIGH') => ({
  id, internalId: 'u-' + id, code: 'OCR_MISMATCH', module: 'GATE_IN', level, status, title: 'OCR container differs', description: 'OCR read MSCU1 vs pass MSCU2',
  clientId: 'c1', siteId: 's1', containerNo: 'MSCU1234567', taskId: null, occurredAt: '2026-12-18T09:00:00Z', raisedAt: '2026-12-18T09:00:05Z', dueAt: '2026-12-18T09:15:00Z',
  images: ['https://x/1.jpg'], documents: [], systemAction: 'Notify', basis: 'PN_120', assignedTo: null, acknowledgedBy: null, escalationLevel: 0, occurrenceCount: 1, lastOccurredAt: '2026-12-18T09:00:00Z',
});
const summary = { totalOpen: 4, totalAcknowledged: 2, totalInProgress: 1, totalResolved: 9, totalEscalated: 1, totalOverdueSla: 3, criticalOpen: 1, byLevel: { HIGH: 3 }, byStatus: {}, byModule: { GATE_IN: 4 } };

function setup() {
  TestBed.configureTestingModule({ imports: [AlertsGridComponent], providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
  const http = TestBed.inject(HttpTestingController);
  const f = TestBed.createComponent(AlertsGridComponent);
  f.detectChanges();
  const flushFirst = (items = [dto('ALT-000001'), dto('ALT-000002', 'ACKNOWLEDGED', 'CRITICAL')]) => {
    http.expectOne((r) => r.url === `${BASE}/alerts`).flush({ items, page: 1, pageSize: 25, totalCount: 42 });
    http.expectOne((r) => r.url === `${BASE}/alerts/summary`).flush(summary);
    f.detectChanges();
  };
  return { f, c: f.componentInstance, http, flushFirst };
}

describe('Alerts API binding', () => {
  it('loads one page of GET /alerts with the filters, and the counts from /alerts/summary', () => {
    const { f, c, http, flushFirst } = setup();
    const list = http.expectOne((r) => r.url === `${BASE}/alerts`);
    expect(list.request.params.get('page')).toBe('1');
    expect(list.request.params.get('pageSize')).toBe('25');
    expect(Date.parse(list.request.params.get('from')!)).toBeLessThan(Date.now()); // last 7 days
    expect(list.request.params.has('status')).toBe(false);
    list.flush({ items: [dto('ALT-000001')], totalCount: 42 });
    http.expectOne((r) => r.url === `${BASE}/alerts/summary`).flush(summary);
    f.detectChanges();
    expect(c.total()).toBe(42);
    expect(c.rows()[0]).toMatchObject({ id: 'ALT-000001', level: 'HIGH', status: 'OPEN', containerNo: 'MSCU1234567', module: 'GATE_IN' });
    expect(c.cards().map((x) => x.value)).toEqual([4, 2, 9]);
    const el: HTMLElement = f.nativeElement;
    expect(el.querySelectorAll('[data-alert-row]').length).toBe(1);
    expect(el.querySelector('[data-alert-counts]')!.textContent).toContain('Critical Open');

    c.pickStatus('OPEN');
    const again = http.expectOne((r) => r.url === `${BASE}/alerts`);
    expect(again.request.params.get('status')).toBe('OPEN');
    again.flush({ items: [], totalCount: 0 });
    void flushFirst;
  });

  it('offers only the actions the alert status allows', () => {
    expect(actionsFor({ status: 'OPEN' })).toEqual(['ack', 'note', 'resolve']);
    expect(actionsFor({ status: 'ACKNOWLEDGED' })).toEqual(['note', 'resolve']);
    expect(actionsFor({ status: 'RESOLVED' })).toEqual([]);
  });

  it('Acknowledge, Assign, Add Note and Resolve post to the alert and update its row', () => {
    const { c, http, flushFirst } = setup();
    flushFirst();
    const a = c.rows()[0];

    c.startAction(a, 'ack');
    c.submitAction();
    const ack = http.expectOne(`${BASE}/alerts/ALT-000001/acknowledge`);
    expect(ack.request.method).toBe('POST');
    ack.flush({ ...dto('ALT-000001', 'ACKNOWLEDGED'), acknowledgedBy: 'site.admin' });
    http.expectOne((r) => r.url === `${BASE}/alerts/summary`).flush(summary);
    expect(c.rows()[0].status).toBe('ACKNOWLEDGED');
    expect(c.displayStatusLabel(c.rows()[0])).toBe('Acknowledged');
    expect(c.owner(c.rows()[0])).toBe('site.admin');

    c.startAction(c.rows()[0], 'assign');
    expect(c.canSubmit()).toBe(false); // an assignee is needed
    c.text = 'Gate Ops';
    c.submitAction();
    const assign = http.expectOne(`${BASE}/alerts/ALT-000001/assign`);
    expect(assign.request.body).toEqual({ assignee: 'Gate Ops', note: null });
    assign.flush({ ...dto('ALT-000001', 'ACKNOWLEDGED'), assignedTo: 'Gate Ops' });
    http.expectOne((r) => r.url === `${BASE}/alerts/summary`).flush(summary);
    expect(c.displayStatusLabel(c.rows()[0])).toBe('Acknowledged');

    c.startAction(c.rows()[0], 'note');
    c.text = 'Checked the pass';
    c.submitAction();
    const note = http.expectOne(`${BASE}/alerts/ALT-000001/notes`);
    expect(note.request.body).toEqual({ text: 'Checked the pass', images: [], documents: [] });
    note.flush({ alert: dto('ALT-000001', 'IN_PROGRESS'), notes: [{ id: 'n1', text: 'Checked the pass', images: [], documents: [], createdBy: 'site.admin', createdAt: '2026-12-18T10:00:00Z' }], history: [] });
    http.expectOne((r) => r.url === `${BASE}/alerts/summary`).flush(summary);
    expect(c.rows()[0].status).toBe('IN_PROGRESS');

    c.startAction(c.rows()[0], 'resolve');
    expect(c.canSubmit()).toBe(false); // the action taken is required
    c.text = 'Pass corrected';
    c.reason = 'OCR misread';
    c.submitAction();
    const res = http.expectOne(`${BASE}/alerts/ALT-000001/resolve`);
    expect(res.request.body).toEqual({ actionTaken: 'Pass corrected', closureReason: 'OCR misread', images: [], documents: [] });
    res.flush(dto('ALT-000001', 'RESOLVED'));
    http.expectOne((r) => r.url === `${BASE}/alerts/summary`).flush(summary);
    expect(c.rows()[0].status).toBe('RESOLVED');
    expect(c.action()).toBeNull();
  });

  it('a failed action keeps the popup open with the reason', () => {
    const { c, http, flushFirst } = setup();
    flushFirst();
    c.startAction(c.rows()[0], 'ack');
    c.submitAction();
    http.expectOne(`${BASE}/alerts/ALT-000001/acknowledge`).flush({ message: 'Alert already acknowledged' }, { status: 409, statusText: 'Conflict' });
    expect(c.action()).not.toBeNull();
    expect(c.actionError()).toBe('Alert already acknowledged');
  });

  it('opens the detail with notes and history (newest first)', () => {
    const { f, c, http, flushFirst } = setup();
    flushFirst();
    c.openDetail(c.rows()[0]);
    http.expectOne(`${BASE}/alerts/ALT-000001`).flush({
      alert: dto('ALT-000001', 'ACKNOWLEDGED'),
      notes: [{ id: 'n1', text: 'Looking', images: [], documents: [], createdBy: 'site.admin', createdAt: '2026-12-18T09:05:00Z' }],
      history: [
        { id: 'h1', action: 'RAISED', fromStatus: null, toStatus: 'OPEN', details: 'Raised by gate check', performedBy: 'system', performedAt: '2026-12-18T09:00:05Z' },
        { id: 'h2', action: 'ACKNOWLEDGED', fromStatus: 'OPEN', toStatus: 'ACKNOWLEDGED', details: '', performedBy: 'site.admin', performedAt: '2026-12-18T09:04:00Z' },
      ],
    });
    f.detectChanges();
    expect(c.detail()!.history.map((h) => c.historyLine(h))).toEqual(['Acknowledged: Open → Acknowledged', 'Raised']);
    const el: HTMLElement = f.nativeElement;
    expect(el.querySelectorAll('[data-alert-note]').length).toBe(1);
    expect(el.querySelectorAll('[data-alert-history]').length).toBe(2);
  });

  it('export asks GET /alerts/export?format=csv with the filters', () => {
    const api = (TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] }), TestBed.inject(AlertsApi));
    const http = TestBed.inject(HttpTestingController);
    api.export({ page: 2, pageSize: 25, level: 'HIGH', q: 'x' }).subscribe();
    const r = http.expectOne((x) => x.url === `${BASE}/alerts/export`);
    expect(r.request.params.get('format')).toBe('csv');
    expect(r.request.params.get('level')).toBe('HIGH');
    expect(r.request.params.has('page')).toBe(false);
  });

  it('shows why the list could not load', () => {
    const { f, c, http } = setup();
    http.expectOne((r) => r.url === `${BASE}/alerts`).flush({}, { status: 403, statusText: 'Forbidden' });
    http.expectOne((r) => r.url === `${BASE}/alerts/summary`).flush({}, { status: 403, statusText: 'Forbidden' });
    f.detectChanges();
    expect(c.error()).toContain('no access');
    expect((f.nativeElement as HTMLElement).querySelector('[data-alert-error]')).not.toBeNull();
  });

  it('moduleSummary and byCode query aggregated endpoints in a single HTTP call each', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const api = TestBed.inject(AlertsApi);
    const http = TestBed.inject(HttpTestingController);

    let modSum: any;
    api.moduleSummary('GATE_IN', '2026-12-01T00:00:00Z').subscribe((v) => (modSum = v));
    const sReq = http.expectOne((r) => r.url === `${BASE}/alerts/summary`);
    expect(sReq.request.params.get('module')).toBe('GATE_IN');
    expect(sReq.request.params.get('from')).toBe('2026-12-01T00:00:00Z');
    sReq.flush(summary);
    expect(modSum.open).toBe(4);
    expect(modSum.byModule).toEqual({ GATE_IN: 4 });

    let counts: any;
    api.byCode().subscribe((v) => (counts = v));
    const cReq = http.expectOne((r) => r.url === `${BASE}/alerts/counts/by-code`);
    cReq.flush([{ code: 'GATE_IN_CONTAINER_MISMATCH', total: 10, open: 2, acknowledged: 1, inProgress: 1, resolved: 6 }]);
    expect(counts).toEqual([{ code: 'GATE_IN_CONTAINER_MISMATCH', total: 10, open: 4 }]);
  });
});
