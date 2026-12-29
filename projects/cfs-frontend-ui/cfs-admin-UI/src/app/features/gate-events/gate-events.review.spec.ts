import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { GateEventsComponent } from './gate-events.component';
import { GateEventService } from 'shared/services/gate-event.service';
import { gateStatusLabel } from 'shared/utility/gate-status';

/** Visits: even ones Pending (in review), odd ones Active (GateStatus from the server). */
const visit = (i: number) => {
  const at = new Date(Date.UTC(2026, 11, 1) + i * 60_000).toISOString();
  return {
    visitId: `V-${i}`, containerNumber: `MSCU${1000000 + i}`, containerConfidence: 0.97, containerSize: '20', truckNumber: `T${i}`,
    status: 'IN_YARD', gateStatus: i % 2 ? 'Active' : 'Pending', createdAt: at,
    events: [{ sourceEventId: `E-${i}`, eventType: 'GATE_IN', capturedAt: at, detectedContainerNumber: `MSCU${1000000 + i}`, detectedContainerConfidence: 0.97, images: [] }],
  };
};
let ALL = Array.from({ length: 6 }, (_, i) => visit(i));

function setup(reviewOnly: boolean) {
  TestBed.configureTestingModule({
    imports: [GateEventsComponent],
    providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([]), { provide: ActivatedRoute, useValue: { snapshot: { data: { mode: 'all', ...(reviewOnly ? { reviewOnly } : {}) }, paramMap: { get: () => null } } } }],
  });
  const svc = TestBed.inject(GateEventService);
  vi.spyOn(svc, 'getGateCounts').mockReturnValue(of({} as any));
  vi.spyOn(svc, 'getVisitTabCounts').mockReturnValue(of(null));
  // Fake server: filters by gateStatus before paging, as GET /gate/visits does.
  vi.spyOn(svc, 'getVisits').mockImplementation((o: any) => {
    const list = o?.gateStatus ? ALL.filter((v) => v.gateStatus === o.gateStatus) : ALL;
    return of({ items: list.slice(((o?.page ?? 1) - 1) * (o?.pageSize ?? 25), (o?.page ?? 1) * (o?.pageSize ?? 25)), totalCount: list.length } as any);
  });
  const fixture = TestBed.createComponent(GateEventsComponent);
  fixture.detectChanges();
  return fixture.componentInstance;
}

describe('Gate Events Review tab', () => {
  it('shows only the Pending (in review) events, and has no Status filter', () => {
    const c = setup(true);
    expect((TestBed.inject(GateEventService).getVisits as any).mock.lastCall[0]).toEqual(expect.objectContaining({ gateStatus: 'Pending' }));
    expect(c.paginatedEvents().map((e) => e.containerNo).sort()).toEqual(['MSCU1000000', 'MSCU1000002', 'MSCU1000004']);
    expect(c.paginatedEvents().every((e) => e.status === 'Review')).toBe(true);
    expect(c.filterFields().some((f) => f.key === 'status')).toBe(false);
  });
  it('shows no count cards and asks for no counts', () => {
    const c = setup(true);
    const f = TestBed.createComponent(GateEventsComponent);
    f.detectChanges();
    expect(f.nativeElement.querySelector('.kpi-metrics-grid')).toBeNull();
    expect(TestBed.inject(GateEventService).getGateCounts).not.toHaveBeenCalled();
    expect(c.paginatedEvents().length).toBe(3);
  });
  it('All still shows every event', () => {
    const c = setup(false);
    expect(c.paginatedEvents().length).toBe(6);
    expect(c.filterFields().some((f) => f.key === 'status')).toBe(true);
  });
});

describe('Gate Events Status filter', () => {
  it('offers Active, Pending, Reviewed and Manual, the words the Status column shows', () => {
    const c = setup(false);
    const status = c.filterFields().find((f) => f.key === 'status') as any;
    expect(status.options.map((o: any) => [o.label, o.value])).toEqual([['All Statuses', 'All'], ...['Active', 'Pending', 'Reviewed', 'Manual'].map((x) => [x, x])]);
  });

  it('each status is filtered by the server, one page at a time', () => {
    const before = ALL;
    // Of 60: some entered by hand (server: Manual), some approved (server: Reviewed), the rest Active / Pending.
    ALL = Array.from({ length: 60 }, (_, i) => {
      const v: any = visit(i);
      if (i % 5 === 0) return { ...v, gateStatus: 'Manual', source: 'MANUAL', events: [{ ...v.events[0], deviceId: 'MANUAL' }] };
      if (i % 5 === 1) return { ...v, gateStatus: 'Reviewed', reviewedAt: v.createdAt, reviewedByUserName: 'asha' };
      return v;
    });
    const c = setup(false);
    const svc = TestBed.inject(GateEventService);
    const all = vi.spyOn(svc, 'getAllVisits');
    // The server filters gateStatus (Active / Pending / Reviewed / Manual) before paging.
    const get = vi.spyOn(svc, 'getVisits').mockImplementation((o: any) => {
      const list = ALL.filter((v) => !o.gateStatus || gateStatusLabel(v, v.gateStatus === 'Pending') === o.gateStatus);
      return of({ items: list.slice(0, o.pageSize), totalCount: list.length } as any);
    });
    const got = ['Active', 'Pending', 'Reviewed', 'Manual'].map((s) => {
      c.statusFilter.set(s);
      c.loadGateEvents();
      expect(new Set(c.filteredEvents().map((e) => c.statusLabel(e)))).toEqual(new Set([s]));
      return c.totalItems();
    });
    expect(got).toEqual([18, 18, 12, 12]);
    expect(got.reduce((a, n) => a + n)).toBe(60); // every entry has one status
    expect(all).not.toHaveBeenCalled();
    expect(get.mock.calls.filter(([o]: any) => o.gateStatus && o.pageSize > 1).map(([o]: any) => [o.gateStatus, o.displayStatus, o.page])).toEqual([['Active', undefined, 1], ['Pending', undefined, 1], ['Reviewed', undefined, 1], ['Manual', undefined, 1]]);
    ALL = before;
  });
});

describe('Gate Events Review tab: opening an entry', () => {
  it('opens a Gate In entry in Inbound Review & Correction and a Gate Out entry in Outbound', () => {
    const c = setup(true);
    const nav = vi.spyOn((c as any).router, 'navigate').mockResolvedValue(true);
    const e = c.paginatedEvents()[0];
    c.openDetails({ ...e, direction: 'IN' });
    expect(nav).toHaveBeenLastCalledWith(['/gate-events/review', 'in', expect.any(String)], { state: { fromReview: true } });
    c.openDetails({ ...e, direction: 'OUT' });
    expect(nav.mock.lastCall![0]).toEqual(['/gate-events/review', 'out', expect.any(String)]);
  });
  it('All still opens Arrival Details / Departure Validation', () => {
    const c = setup(false);
    const nav = vi.spyOn((c as any).router, 'navigate').mockResolvedValue(true);
    c.openDetails({ ...c.paginatedEvents()[0], direction: 'IN' });
    expect(nav.mock.lastCall![0][0]).toBe('/gate-events/in/details');
  });
});

describe('Gate Events routes: Review & Correction lives in the Review tab', () => {
  it('opens an entry at /gate-events/review/in|out/:id; old Inbound / Outbound review links redirect there', async () => {
    const { GATE_EVENTS_ROUTES } = await import('./gate-events.routes');
    const kids = GATE_EVENTS_ROUTES.find((r) => r.children)!.children!;
    const at = (p: string) => kids.find((r) => r.path === p)!;
    expect(at('review/in/:visitId').data).toEqual({ mode: 'in', detail: true, view: 'review' });
    expect(at('review/out/:visitId').data).toEqual({ mode: 'out', detail: true, view: 'review' });
    expect([at('in/review/:visitId').redirectTo, at('out/review/:visitId').redirectTo, at('in/review').redirectTo]).toEqual(['review/in/:visitId', 'review/out/:visitId', 'review']);
  });
});

describe('Gate Events: a visit marked active', () => {
  it('is Active (leaves the Review list) once it has a review time and is Approved', async () => {
    const { markedActive } = await import('./gate-events.component');
    expect(markedActive({ reviewStatus: 'Approved', reviewedAt: '2026-12-18T06:00:00Z' })).toBe(true);
    expect(markedActive({ reviewStatus: 'Approved' })).toBe(false); // every visit is Approved by default
    expect(markedActive({ reviewStatus: 'Flagged', reviewedAt: '2026-12-18T06:00:00Z' })).toBe(false);
  });
});

describe('Gate Events: one status wording, and what is sent to the server', () => {
  it('the API status wins: "Active" / "Pending"', async () => {
    const { markedActive } = await import('./gate-events.component');
    expect(markedActive({ reviewStatus: 'Active' })).toBe(true);
    expect(markedActive({ gateStatus: 'Pending', reviewStatus: 'Approved', reviewedAt: '2026-12-18T06:00:00Z' })).toBe(false);
  });

  it('All, Inbound and Outbound show Active / Pending', () => {
    const c = setup(false);
    expect(c.statusLabel({ status: 'Verified' })).toBe('Active');
    expect(c.statusLabel({ status: 'Review' })).toBe('Pending');
  });

  it('a manual entry shows Manual until it is reviewed; a pending entry marked active shows Reviewed', () => {
    const c = setup(false);
    const manual = { source: 'MANUAL', events: [{ eventType: 'GATE_IN', deviceId: 'MANUAL' }, { eventType: 'GATE_OUT', deviceId: 'CAM-1' }] } as any;
    expect(c.statusLabel({ status: 'Review', rawVisit: manual, direction: 'IN' })).toBe('Manual');
    expect(c.statusLabel({ status: 'Review', rawVisit: manual, direction: 'OUT' })).toBe('Pending'); // the camera's gate-out
    expect(c.statusLabel({ status: 'Verified', rawVisit: { ...manual, reviewedAt: '2026-12-21T05:00:00Z' }, direction: 'IN' })).toBe('Reviewed');
    expect(c.statusLabel({ status: 'Review', rawVisit: { reviewedAt: '2026-12-21T05:00:00Z' } as any })).toBe('Pending'); // sent back to review
  });

  it('Save Correction sends the status, who, when and each change old → new; Mark as Active sends Status Reviewed', () => {
    const c = setup(false);
    const svc = TestBed.inject(GateEventService);
    const patch = vi.spyOn(svc, 'patchVisit').mockReturnValue(of({}));
    const approve = vi.spyOn(svc, 'approveVisit').mockReturnValue(of({}));
    const ev = c.paginatedEvents().find((e) => e.status === 'Review')!;
    c.selectedEventForDetails.set(ev);

    c.saveCorrection({ container: 'MSCU9999999', truck: ev.truckNo, sizeType: ev.size, seal: '', needsReview: true, notes: 'fix' });
    const body = patch.mock.calls[0][1];
    expect(body).toMatchObject({ ContainerNumber: 'MSCU9999999', Status: 'Pending', Notes: 'fix' });
    expect(typeof body.UpdatedBy).toBe('string');
    expect(Date.parse(body.UpdatedAt!)).not.toBeNaN();
    expect(body.Changes).toEqual([{ Field: 'ContainerNumber', OldValue: ev.containerNo, NewValue: 'MSCU9999999' }]);

    c.markActive();
    expect(approve.mock.calls[0][1]).toMatchObject({ Status: 'Reviewed', PreviousStatus: 'Pending', ContainerNumber: 'MSCU9999999' });
    expect(c.selectedEventForDetails()!.status).toBe('Verified');
    expect(c.statusLabel(c.selectedEventForDetails()!)).toBe('Reviewed');
  });
});

describe('Gate Events: Mark as Active from the Review tab', () => {
  it('Save Correction does the same: Reviewed on the server, out of Review; a server that keeps it Pending is said', async () => {
    const c = setup(true);
    (c as any).view = 'review';
    const { Router } = await import('@angular/router');
    const nav = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const patch = vi.spyOn(TestBed.inject(GateEventService), 'patchVisit').mockReturnValue(of({ gateStatus: 'Pending' }));
    const toast = vi.spyOn(c as any, 'showToast');
    const ev = c.paginatedEvents()[0];
    const form = { container: 'MSCU7777777', truck: ev.truckNo, sizeType: ev.size ?? '', seal: '', needsReview: false, notes: '' };
    c.selectedEventForDetails.set(ev);
    c.saveCorrection(form);
    expect(toast.mock.lastCall![0]).toContain('kept this entry as Pending');
    expect([nav.mock.calls.length, c.selectedEventForDetails()!.status]).toEqual([0, 'Review']);

    patch.mockReturnValue(of({ gateStatus: 'Reviewed' }));
    c.saveCorrection(form);
    expect(patch.mock.lastCall![1]).toMatchObject({ Status: 'Reviewed', ContainerNumber: 'MSCU7777777' });
    expect(c.statusLabel(c.selectedEventForDetails()!)).toBe('Reviewed');
    expect(nav).toHaveBeenCalledWith(['/gate-events', 'in'], expect.objectContaining({ replaceUrl: true }));
    expect(c.paginatedEvents().some((e) => e.id === ev.id)).toBe(false);
  });

  it('goes to the entry\'s own list (Inbound / Outbound) and the entry stays out of Review on the next load', async () => {
    TestBed.resetTestingModule();
    const c = setup(true);
    (c as any).view = 'review';
    const svc = TestBed.inject(GateEventService);
    // The server sets GateStatus = Reviewed and keeps it.
    vi.spyOn(svc, 'approveVisit').mockImplementation((id: string) => {
      ALL = ALL.map((v) => (v.visitId === id ? { ...v, gateStatus: 'Reviewed' } : v));
      return of({ gateStatus: 'Reviewed' });
    });
    const { Router } = await import('@angular/router');
    const nav = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const ev = c.paginatedEvents()[0];
    c.selectedEventForDetails.set(ev);

    c.markActive();
    expect(nav).toHaveBeenCalledWith(['/gate-events', 'in'], expect.objectContaining({ replaceUrl: true }));
    expect(c.paginatedEvents().some((e) => e.id === ev.id)).toBe(false); // gone from Review

    // Next load of the Review list: still not there.
    TestBed.resetTestingModule();
    const again = setup(true);
    expect(again.paginatedEvents().some((e) => e.containerNo === ev.containerNo)).toBe(false);
    ALL = Array.from({ length: 6 }, (_, i) => visit(i));
  });
});

describe('Arrival Details: View Gate Pass', () => {
  it('picks the visit\'s gate pass no., else the container\'s newest Gate In pass', async () => {
    const { pickGatePass } = await import('./gate-passes/gate-passes.component');
    const p = (number: string, container: string, gateType: string, createdAt: string) => ({ number, container, gateType, createdAt }) as any;
    const passes = [p('GP-1', 'MSCU1234567', 'GATE_IN', '2026-12-01'), p('GP-2', 'MSCU1234567', 'GATE_OUT', '2026-12-05'), p('GP-3', 'MSCU1234567', 'GATE_IN', '2026-12-03')];
    expect(pickGatePass(passes, 'MSCU 1234567', 'GP-1')?.number).toBe('GP-1');
    expect(pickGatePass(passes, 'MSCU1234567')?.number).toBe('GP-3');
    expect(pickGatePass(passes, 'TGHU0000000')).toBeUndefined();
  });

  it('Inbound has no Arrival Details tab; /in/details without an event opens the Truck Queue', async () => {
    const { GATE_EVENTS_ROUTES } = await import('./gate-events.routes');
    const flat = (GATE_EVENTS_ROUTES as any[]).flatMap((r) => [r, ...(r.children ?? [])]);
    expect(flat.find((r) => r.path === 'in/details')?.redirectTo).toBe('in');
    expect(flat.some((r) => r.path === 'in/details/:visitId')).toBe(true);
  });
});

describe('Departure Details: View Gate Pass', () => {
  it('a departure prefers the container\'s newest Gate Out pass; /out/validation without an event opens Departure Requests', async () => {
    const { pickGatePass } = await import('./gate-passes/gate-passes.component');
    const p = (number: string, gateType: string, createdAt: string) => ({ number, container: 'MSCU1234567', gateType, createdAt }) as any;
    const passes = [p('GP-IN', 'GATE_IN', '2026-12-05'), p('GP-OUT', 'GATE_OUT', '2026-12-03')];
    expect(pickGatePass(passes, 'MSCU1234567', undefined, 'GATE_OUT')?.number).toBe('GP-OUT');
    const { GATE_EVENTS_ROUTES } = await import('./gate-events.routes');
    const flat = (GATE_EVENTS_ROUTES as any[]).flatMap((r) => [r, ...(r.children ?? [])]);
    expect(flat.find((r) => r.path === 'out/validation')?.redirectTo).toBe('out');
    expect(flat.some((r) => r.path === 'out/validation/:visitId')).toBe(true);
  });
});
