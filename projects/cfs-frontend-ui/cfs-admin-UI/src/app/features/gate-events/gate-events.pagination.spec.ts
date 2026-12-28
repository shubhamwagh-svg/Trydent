import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { ALL_EVENTS_FROM, GateEventsComponent, queueStatus } from './gate-events.component';
import { laneFromDevice } from './gate-events.util';
import { GateEventService } from 'shared/services/gate-event.service';

/** Fake server: 40 visits, 25 completed (gate in + gate out), 15 still in yard. Pages by visit. */
function visit(i: number, out: boolean) {
  const t = Date.UTC(2026, 9, 20, 0, 0) + i * 60_000;
  const ev = (type: string, at: number) => ({
    sourceEventId: `${type}-${i}`,
    eventType: type,
    capturedAt: new Date(at).toISOString(),
    detectedContainerNumber: `MSCU${String(1000000 + i)}`,
    detectedContainerConfidence: 0.97,
    detectedContainerSize: i % 2 ? '40' : '20',
    images: [],
  });
  return {
    visitId: `V-${i}`,
    containerNumber: `MSCU${String(1000000 + i)}`,
    containerConfidence: 0.97,
    containerSize: i % 2 ? '40' : '20',
    truckNumber: `MH12AB${1000 + i}`,
    status: out ? 'DEPARTED' : 'IN_YARD',
    gateStatus: i % 3 === 0 ? 'Pending' : 'Active',
    createdAt: new Date(t).toISOString(),
    events: out ? [ev('GATE_IN', t), ev('GATE_OUT', t + 30 * 60_000)] : [ev('GATE_IN', t)],
  };
}
const ALL = Array.from({ length: 40 }, (_, i) => visit(i, i < 25));

function setup(cap = 1000) {
  TestBed.configureTestingModule({
    imports: [GateEventsComponent],
    providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
  });
  const svc = TestBed.inject(GateEventService);
  vi.spyOn(svc, 'getGateCounts').mockReturnValue(of({ totalGateIn: 40, totalGateOut: 25, totalCount: 40 } as any));
  // The server filters (eventType, gateStatus, size) and sorts (sort=eventAt: oldest first) before paging.
  const match = (o: any) => {
    let list = o?.eventType ? ALL.filter((v) => v.events.some((e) => e.eventType === o.eventType)) : ALL;
    if (o?.size) list = list.filter((v) => v.containerSize === o.size);
    return list;
  };
  vi.spyOn(svc, 'getVisitTabCounts').mockImplementation((o: any) => {
    const list = match(o);
    const n = (g: string) => list.filter((v) => v.gateStatus === g).length;
    return of({ all: list.length, active: n('Active'), pending: n('Pending'), reviewed: 3, manual: 1, exceptions: { any: 2, unmatchedOcr: 1, lowConfidence: 1, damaged: 0, noGatePass: 0, wrongContainer: 0, documentMismatch: 0 } });
  });
  const getVisits = vi.spyOn(svc, 'getVisits').mockImplementation((o: any) => {
    let list = match(o);
    if (o?.gateStatus) list = list.filter((v) => v.gateStatus === o.gateStatus);
    if (o?.sort === 'eventAt') list = [...list].reverse();
    const page = o?.page ?? 1;
    const size = Math.min(o?.pageSize ?? 25, cap);
    const items = list.slice((page - 1) * size, page * size);
    return of({ items, page, pageSize: size, totalCount: list.length, totalPages: Math.ceil(list.length / size) } as any);
  });
  const fixture = TestBed.createComponent(GateEventsComponent);
  fixture.detectChanges();
  return { c: fixture.componentInstance, getVisits };
}

describe('GateEventsComponent server paging', () => {
  it('sends the direction to the API: none on All, GATE_IN on Inbound, GATE_OUT on Outbound', () => {
    const { c, getVisits } = setup();
    for (const [mode, type] of [['all', undefined], ['in', 'GATE_IN'], ['out', 'GATE_OUT']] as const) {
      c.setMode(mode);
      const sent = getVisits.mock.lastCall![0] as any;
      expect(sent.eventType).toBe(type);
    }
  });

  for (const [mode, dir, total] of [['in', 'IN', 40], ['out', 'OUT', 25]] as const) {
    it(`${mode}: pages ${dir} rows on the server (one page per request), exact rows per page`, () => {
      const { c, getVisits } = setup();
      c.setMode(mode);
      expect(c.needsAllRows()).toBe(false);
      expect(getVisits).toHaveBeenLastCalledWith(expect.objectContaining({ page: 1, pageSize: 10, eventType: `GATE_${dir}` }));
      for (const size of [10, 25]) {
        c.onPageSizeChange(size);
        const pages = Math.ceil(total / size);
        let seen = 0;
        for (let p = 1; p <= pages; p++) {
          c.setPage(p);
          const rows = c.paginatedEvents();
          expect(rows.length).toBe(p < pages ? size : total - size * (pages - 1));
          expect(rows.every((e) => e.direction === dir)).toBe(true);
          seen += rows.length;
        }
        expect(seen).toBe(total);
        expect(c.totalPages()).toBe(pages);
      }
    });
  }

  it('all: pages by visit; a visit with gate in and gate out shows both rows', () => {
    const { c, getVisits } = setup();
    c.setMode('all');
    c.onPageSizeChange(10);
    expect(getVisits).toHaveBeenLastCalledWith(expect.objectContaining({ page: 1, pageSize: 10 }));
    expect(c.totalPages()).toBe(4); // 40 visits / 10
    expect(c.paginatedEvents().length).toBe(20); // the first 10 visits all have gate in + gate out
  });

  it('All: the size filter goes to the server; still one page per request', () => {
    const { c, getVisits } = setup();
    c.onPageSizeChange(25);
    c.setMode('all');
    c.onFilterApply({ values: { size: '40' }, sort: 'date-desc' });
    expect(c.needsAllRows()).toBe(false);
    expect(getVisits).toHaveBeenLastCalledWith(expect.objectContaining({ size: '40', page: 1, pageSize: 25, sort: '-eventAt' }));
    expect(c.totalItems()).toBe(20); // the server's total of 40 ft visits
    expect(c.paginatedEvents().every((e) => e.rawVisit!.containerSize === '40')).toBe(true);

    c.resetFilters();
    expect((getVisits.mock.lastCall![0] as any).size).toBeUndefined();
    expect(c.totalPages()).toBe(2); // 40 visits / 25
  });

  it('sort, status and OCR confidence go to the server as sort, gateStatus, minConfidence / maxConfidence', () => {
    const { c, getVisits } = setup();
    c.setMode('all');
    c.onFilterApply({ values: {}, sort: 'date-asc' });
    expect(getVisits).toHaveBeenLastCalledWith(expect.objectContaining({ sort: 'eventAt', page: 1 }));
    for (const [sort, sent] of [['container-asc', 'containerNumber'], ['container-desc', '-containerNumber'], ['status', 'gateStatus'], ['size', 'size'], ['direction', 'direction']]) {
      c.setSort(sort);
      expect((getVisits.mock.lastCall![0] as any).sort).toBe(sent);
    }
    c.statusFilter.set('Pending');
    c.confidenceFilter.set('Medium');
    expect(c.serverFilters()).toEqual(expect.objectContaining({ gateStatus: 'Pending', minConfidence: 90, maxConfidence: 94.99 }));
    c.confidenceFilter.set('Low');
    expect(c.serverFilters()).toEqual(expect.objectContaining({ minConfidence: undefined, maxConfidence: 89.99 }));
  });

  it('Inbound Truck Queue: All, Active, Pending, Reviewed, Manual, Exceptions tabs count and filter rows', () => {
    const { c } = setup();
    c.setMode('in');
    c.onPageSizeChange(10);
    const tabs = Object.fromEntries(c.queueTabs().map((t) => [t.id, t.count]));
    expect(tabs).toEqual({ all: 40, active: 26, pending: 14, reviewed: 3, manual: 1, exceptions: 2 }); // GET /gate/visits/counts
    expect(c.queueRows().length).toBe(10);
    expect(['Active', 'Pending']).toContain(c.queueRows()[0].status);
    expect(c.queueRows()[0].no).toBe(1);
    c.setPage(2);
    expect(c.queueRows()[0].no).toBe(11);
    c.setQueueTab('pending');
    expect(c.currentPage()).toBe(1);
    expect(c.totalItems()).toBe(14);
    expect(c.queueRows().every((r) => r.status === 'Pending')).toBe(true);
    c.setQueueTab('active');
    expect(c.queueRows().every((r) => r.status === 'Active')).toBe(true);
    c.setQueueTab('reviewed');
    expect(c.serverFilters().gateStatus).toBe('Reviewed');
    c.setQueueTab('manual');
    expect(c.serverFilters().gateStatus).toBe('Manual');
    c.setQueueTab('exceptions');
    expect(c.serverFilters().exceptionType).toBe('any');
  });
});

describe('Outbound Departure Request List', () => {
  it('lists departures with All, Active, Pending, Reviewed, Manual tabs', () => {
    const { c } = setup();
    c.setMode('out');
    c.onPageSizeChange(10);
    const tabs = Object.fromEntries(c.sectionTabs().map((t) => [t.id, t.count]));
    expect(tabs).toEqual({ all: 25, active: 16, pending: 9, reviewed: 3, manual: 1 });
    const rows = c.departureRows();
    expect(rows.length).toBe(10);
    expect(rows.every((r) => ['Active', 'Pending'].includes(r.status) && r.e.direction === 'OUT')).toBe(true);
    expect(rows[0].taskId).toMatch(/^DEP\d{9}$/);
    expect(rows[0].gatePass).toMatch(/^GP-\d{6}$/);
    c.setPage(3);
    expect(c.departureRows()[0].no).toBe(21);
    c.setSectionTab('active');
    expect(c.departureRows().every((r) => r.status === 'Active')).toBe(true);
    c.setSectionTab('pending');
    expect(c.departureRows().every((r) => r.status === 'Pending')).toBe(true);
  });
});

describe('Truck Queue helpers', () => {
  const row = { containerNo: 'MSCU1234567', damageFlag: false, status: 'Verified' as const, confidence: 97 };
  it('derives the status from real data', () => {
    expect(queueStatus(row)).toBe('Processed');
    expect(queueStatus({ ...row, confidence: 85 })).toBe('OCR Review');
    expect(queueStatus({ ...row, status: 'Review' })).toBe('OCR Review');
    expect(queueStatus({ ...row, damageFlag: true })).toBe('Exception');
    expect(queueStatus({ ...row, containerNo: 'MSCU 000000 0' })).toBe('Exception');
    expect(queueStatus({ ...row, containerNo: '' })).toBe('Exception');
  });
  it('reads the lane from the camera device id', () => {
    expect(laneFromDevice('CAM-L6-IN-01')).toBe('L6');
    expect(laneFromDevice('lane_2')).toBe('L2');
    expect(laneFromDevice('9f3a2b1c-77')).toBe('9F3A2B1C-77'); // no lane number: the whole id
    expect(laneFromDevice('EDGE-GATE-01')).toBe('EDGE-GATE-01'); // not a cut-off EDGE-G
    expect(laneFromDevice('')).toBe('—');
  });
});

describe('GateEventsComponent All tab: event count', () => {
  it('Direction All: the list goes by event time, so the API total is already events: no extra Gate In / Gate Out count calls', () => {
    const { c, getVisits } = setup();
    c.setMode('all');
    expect(c.allEventsTotal()).toBeNull();
    expect(c.totalItems()).toBe(40); // the API's totalCount (events, with eventFrom)
    // (the 24 Hrs cards' own count asks from now - 24 h; the list has no such count calls)
    expect(getVisits.mock.calls.filter((a) => (a[0] as any).pageSize === 1 && (a[0] as any).eventFrom === ALL_EVENTS_FROM)).toHaveLength(0);
    expect(getVisits.mock.calls.every((a) => !!(a[0] as any).eventFrom)).toBe(true);
    c.onFilterApply({ values: { direction: 'IN' }, sort: '' } as any);
    expect(c.totalItems()).toBe(40);
  });
});
