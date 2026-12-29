import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { describe, expect, it } from 'vitest';
import { mergeSpans } from 'shared/components/organisms/rp/rp-export';
import { containerCell, ContainerEvents, ContainerHistoryReportComponent, addGateVisits, addYardDrops, containerHistories } from './container-history-report.component';

const ago = (h: number) => new Date(Date.now() - h * 3600e3).toISOString();
const tr = (k: string) => ({ 'INVENTORY.GATE_IN': 'Gate In', 'INVENTORY.GATE_OUT': 'Gate Out', 'INVENTORY.YARD_DROP': 'Yard drop', 'INVENTORY.TERMINAL_GATE': 'Terminal gate', 'INVENTORY.EXIT_GATE': 'Exit gate' })[k] ?? k;

const visits = [
  { visitId: 'v1', containerNumber: 'TGHU1111111', truckNumber: 'MH01', events: [{ eventType: 'GATE_IN', capturedAt: ago(30), detectedContainerConfidence: 0.97 }] },
  { visitId: 'v2', containerNumber: 'MSCU1234567', events: [{ eventType: 'GATE_IN', capturedAt: ago(50) }, { eventType: 'GATE_OUT', capturedAt: ago(2) }] },
];
const yard = [
  { id: 'y1', eventType: 'DROP', containerNumber: 'TGHU1111111', parkingSpotName: 'A-03-02-1', eventTimestamp: ago(28) },
  { id: 'y2', eventType: 'PICK', containerNumber: 'TGHU1111111', parkingSpotName: 'A-03-02-1', eventTimestamp: ago(10) },
  { id: 'y3', eventType: 'DROP', containerNumber: 'TGHU1111111', parkingSpotName: 'B-01-04-1', eventTimestamp: ago(9) },
  { id: 'y4', eventType: 'DROP', containerNumber: 'MSCU1234567', parkingSpotName: 'C-02-01-1', eventTimestamp: ago(40) },
];

describe('Container History report', () => {
  it('groups the gate events and yard drops by container: steps from → to, last location, departed', () => {
    const by = new Map<string, ContainerEvents>();
    addGateVisits(by, visits);
    addYardDrops(by, yard);
    const [msc, tgh] = containerHistories(by, tr);
    expect(msc.no).toBe('MSCU1234567');
    expect(msc.departed).toBe(true);
    expect(msc.location).toBe('');
    expect(msc.steps.map((s) => s.title)).toEqual(['Gate Out', 'Yard drop', 'Gate In']);
    expect(tgh.no).toBe('TGHU1111111');
    expect(tgh.departed).toBe(false);
    expect(tgh.moves).toBe(2); // the pick does not count
    expect(tgh.steps.map((s) => s.kind)).toEqual(['drop', 'drop', 'in']);
    expect(tgh.steps[0].path).toContain('→');
    expect(tgh.location).toBe(tgh.steps[0].place);
    expect(containerCell(tgh, (k) => ({ 'REPORTS.AU_IN_YARD': 'In yard', 'REPORTS.AU_LAST_LOCATION': 'Last location', 'REPORTS.AU_MOVES': 'Yard moves' })[k] ?? k).split('\n')).toEqual(['TGHU1111111', 'In yard', `Last location: ${tgh.location}`, 'Yard moves: 2']);
  });

  it('the export merges a container\'s cells down its rows', () => {
    const rows = [['A', 'In yard', 1], ['A', 'In yard', 2], ['B', 'Departed', 1], ['A', 'In yard', 1]];
    expect(mergeSpans({ title: '', head: [], rows, merge: [0, 1] })).toEqual([2, 0, 1, 1]);
    expect(mergeSpans({ title: '', head: [], rows })).toEqual([1, 1, 1, 1]);
  });

  it('loads unified GET /inventory/containers/history with dates, status filter, search, and server pagination', async () => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({ imports: [ContainerHistoryReportComponent], providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    const f = TestBed.createComponent(ContainerHistoryReportComponent);
    const http = TestBed.inject(HttpTestingController);
    f.detectChanges();
    await new Promise((r) => setTimeout(r, 180));

    const req = http.expectOne((q) => q.url.endsWith('/inventory/containers/history'));
    expect(req.request.params.get('from')).toBeTruthy();
    expect(req.request.params.get('to')).toBeTruthy();
    expect(req.request.params.get('page')).toBe('1');
    expect(req.request.params.get('pageSize')).toBe('25');
    req.flush({
      totalCount: 42,
      items: [
        {
          containerNo: 'MSCU1234567',
          status: 'DEPARTED',
          lastLocation: '',
          moves: 1,
          steps: [
            { seq: 3, kind: 'out', at: ago(2), title: 'Gate Out', path: 'C-02-01-1 → Exit gate', by: 'CAM-OUT' },
            { seq: 2, kind: 'drop', at: ago(40), title: 'Yard drop', path: 'Terminal gate → C-02-01-1', by: 'RS-01' },
            { seq: 1, kind: 'in', at: ago(50), title: 'Gate In', path: 'Terminal gate', by: 'CAM-IN' },
          ],
        },
        {
          containerNo: 'TGHU1111111',
          status: 'IN_YARD',
          lastLocation: 'B-01-04-1',
          moves: 2,
          steps: [
            { seq: 2, kind: 'drop', at: ago(9), title: 'Yard drop', path: 'A-03-02-1 → B-01-04-1', by: 'RS-02' },
            { seq: 1, kind: 'in', at: ago(30), title: 'Gate In', path: 'Terminal gate', by: 'CAM-IN' },
          ],
        },
      ],
    });
    f.detectChanges();

    const el = f.nativeElement as HTMLElement;
    expect(f.componentInstance.total()).toBe(42);
    const rows = [...el.querySelectorAll('[data-ch-row]')];
    expect(rows.length).toBe(2);
    expect(rows[0].textContent).toContain('MSCU1234567');
    expect(rows[0].getAttribute('rowspan')).toBe('3');
    expect(el.querySelectorAll('[data-ch-step]').length).toBe(5);
    expect(el.querySelector('[data-ch-path]')?.textContent).toContain('→');

    // Other changes button still loads GET /inventory/containers/{no}/audit
    (el.querySelectorAll('[data-ch-more]')[1] as HTMLElement).click();
    http.expectOne((q) => q.url.endsWith('/inventory/containers/TGHU1111111/audit')).flush([
      { at: ago(20), actor: 'asha', action: 'HOLD_PLACED', text: 'Customs hold', reason: 'Exam' },
      { at: ago(30), actor: 'gate', action: 'GateIn', text: 'GateIn recorded' },
    ]);
    f.detectChanges();
    const other = el.querySelector('[data-ch-other]')?.textContent ?? '';
    expect(other).toContain('Hold Placed');
    expect(other).not.toContain('GateIn recorded');

    // Status filter sends status=IN_YARD and q=TGHU to the server
    f.componentInstance.status.set('IN_YARD');
    f.componentInstance.q.set('TGHU');
    f.detectChanges();
    await new Promise((r) => setTimeout(r, 180));
    const filteredReq = http.expectOne((q) => q.url.endsWith('/inventory/containers/history'));
    expect(filteredReq.request.params.get('status')).toBe('IN_YARD');
    expect(filteredReq.request.params.get('q')).toBe('TGHU');
    filteredReq.flush({ totalCount: 1, items: [] });
  });
});
