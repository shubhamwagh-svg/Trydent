import { TestBed } from '@angular/core/testing';
import { Subject, throwError } from 'rxjs';
import { GateEventService } from 'shared/services/gate-event.service';
import { InventoryApiService } from 'shared/services/inventory-api.service';
import { presetRange } from 'shared/components/molecules/date-picker/date-range-preset-picker.component';
import { DashboardService } from './dashboard.service';

/** Cards show "—" until the API with their real number answers: never 200 visits, then all-time totals, then the count. */
describe('Dashboard counts while loading', () => {
  function setup(yard?: () => any) {
    const s = { last24: new Subject<any>(), series: new Subject<any>(), counts: new Subject<any>(), visits: new Subject<any>(), yard: new Subject<any>(), dwell: new Subject<any>(), summary: new Subject<any>() };
    const gate = { last24hGateCounts: () => s.last24, getCountsSeries: () => s.series, getGateCounts: () => s.counts, getVisits: () => s.visits };
    const inv = { yardSummary: yard ?? (() => s.yard), dwellSummary: () => s.dwell, summary: () => s.summary };
    TestBed.configureTestingModule({ providers: [{ provide: GateEventService, useValue: gate }, { provide: InventoryApiService, useValue: inv }] });
    const d = TestBed.inject(DashboardService);
    d.loadGateActivities();
    TestBed.tick();
    const card = (id: string) => d.kpiMetrics().find((m) => m.id === id)!.value;
    return { s, d, card };
  }
  const now = Date.now();
  const visit = { visitId: 'v1', containerNumber: 'MSCU1234567', status: 'IN_YARD', events: [{ eventType: 'GATE_IN', capturedAt: new Date(now - 3_600_000).toISOString() }] };
  const summary = { total: 7832, byCargo: { import: 2565, export: 0, empty: 2, hazardous: 1, hazardousBreakdown: { import: 1, export: 0, empty: 0 } } };

  it('goes from "—" straight to the real number from GET /gate/counts/series and GET /inventory/yard/summary', () => {
    const { s, d, card } = setup();
    const ids = ['total-containers', 'gate-in', 'gate-out', 'in-yard', 'avg-dwell', 'alerts'];
    expect(ids.map(card)).toEqual(ids.map(() => '—')); // alerts: no demo number either
    s.counts.next({ totalGateIn: 7832, totalGateOut: 5267, totalCount: 13099, activeAlert: 4 });
    s.summary.next(summary);
    s.dwell.next({ inYard: 2567 });
    expect(card('alerts')).toBe('4');
    expect(['total-containers', 'gate-in', 'gate-out', 'in-yard'].map(card)).toEqual(['—', '—', '—', '—']);
    expect(d.yardPending()).toBe(true);
    s.series.next([{ at: now - 3_600_000, gateIn: 171, gateOut: 187, inYard: null }]);
    s.yard.next({ inYard: 2567, avgDwell: { value: 9 }, byCargo: summary.byCargo });
    expect(['total-containers', 'gate-in', 'gate-out', 'in-yard'].map(card)).toEqual(['358', '171', '187', '2,567']);
    expect(d.yardBreakdown().total).toBe(2567);
  });

  it('another range waits for its own series', () => {
    const { s, d, card } = setup();
    s.counts.next({ totalGateIn: 7832, totalGateOut: 5267, totalCount: 13099 });
    s.series.next([{ at: now - 3_600_000, gateIn: 3, gateOut: 1, inYard: null }]);
    d.range.set(presetRange('Last 7 Days'));
    TestBed.tick();
    expect(card('gate-in')).toBe('—'); // not the 24 hours' 3
    s.series.next([{ at: d.rangeBounds().start, gateIn: 900, gateOut: 800, inYard: null }]);
    expect(card('gate-in')).toBe('900');
  });

  it('a live refresh keeps the numbers until the new ones arrive; another site shows "—" again', () => {
    const { s, d, card } = setup();
    const ids = ['gate-in', 'in-yard', 'alerts'];
    s.counts.next({ totalGateIn: 7832, totalGateOut: 5267, totalCount: 13099, activeAlert: 4 });
    s.yard.next({ inYard: 2567, avgDwell: { value: 9 }, byCargo: summary.byCargo });
    s.series.next([{ at: now - 3_600_000, gateIn: 171, gateOut: 187, inYard: null }]);
    d.loadGateActivities(); // what the Dashboard does on each live tick
    d.liveTick.update((n) => n + 1);
    TestBed.tick();
    expect(ids.map(card)).toEqual(['171', '2,567', '4']);
    expect([d.seriesPending(), d.gateSeries()?.length]).toEqual([false, 1]);
    s.series.next([{ at: now - 3_600_000, gateIn: 172, gateOut: 187, inYard: null }]);
    s.yard.next({ inYard: 2568, avgDwell: { value: 9 }, byCargo: summary.byCargo });
    expect(ids.map(card)).toEqual(['172', '2,568', '4']);
    d.loadGateActivities('other-site');
    expect(card('gate-in')).toBe('—');
  });

  it('falls back to the other yard APIs only when the yard summary fails', () => {
    const { s, d, card } = setup(() => throwError(() => ({ status: 500 })));
    s.dwell.next({ inYard: 2567 });
    s.summary.next(summary);
    expect(card('in-yard')).toBe('2,567');
    expect(d.yardBreakdown()).toMatchObject({ importCount: 2564, emptyCount: 2, hazardousCount: 1, total: 2567 });
  });
});
