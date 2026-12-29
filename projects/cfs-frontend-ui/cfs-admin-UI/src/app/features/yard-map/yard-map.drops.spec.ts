import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { DestroyRef } from '@angular/core';
import { Subject } from 'rxjs';
import { LiveRefreshService } from 'core/services/live-refresh.service';
import { YardMapService } from './yard-map.service';

const ev = (id: string, container: string, spot: string, at: string, tier: unknown = null) => ({
  id, eventType: 'STACKER_DROP', eventStatus: 'DROP', containerNumber: container, parkingSpotName: spot, tier,
  eventTimestamp: at, dropDetected: true, pickupDetected: false,
});

describe('Yard Map: container drops from Yard Events go on slots and tiers', () => {
  it('asks GET /yard-events/recent (Count 2500, IncludeImages=false) and places what the backend sends, one place per container', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const svc = TestBed.inject(YardMapService);
    const http = TestBed.inject(HttpTestingController);
    svc.loadEventDrops();
    const req = http.expectOne((r) => r.url.endsWith('/yard-events/recent'));
    expect(req.request.params.get('Count')).toBe('2500');
    expect(req.request.params.get('IncludeImages')).toBe('false');
    // The backend already sends only drops of known containers with a location; the map does not filter them again.
    req.flush([
      ev('a', 'TCKU6170290', 'C-23-G', '2026-12-07T10:00:00Z', 1), // tier from the event
      ev('e', 'TGHU1111111', 'C-27-G', '2026-12-07T09:00:00Z'),
      ev('f', 'TGHU1111111', 'C-31-G', '2026-12-07T09:30:00Z'), // a later drop of the same container: it moved here
      ev('g', 'CAIU2222222', 'C-29-G-G', '2026-12-07T10:04:00Z', 3), // tier in the spot name wins
    ]);
    expect(svc.eventDrops().map((d) => [d.containerNo, d.location])).toEqual([
      ['TCKU6170290', 'C-23-G-1'],
      ['TGHU1111111', 'C-31-G'],
      ['CAIU2222222', 'C-29-G-G'],
    ]);
    http.match(() => true); // size lookups

    // Even if parking-spots flags occupied or completedDrops has items, placedSlots shows ONLY eventDrops
    svc.completedDrops.set([{ taskId: 'T1', containerNo: 'STALE999999', cycle: '', location: 'C-25-G-G', taskType: 'Drop', status: 'Completed', priority: 'Medium', source: 'GATE', equipmentId: '', operatorName: '', due: 0, createdAt: 9e15 }]);
    svc.loadParkingSpots().subscribe();
    http.expectOne((r) => r.url.includes('parking-spots')).flush([
      { id: '1', name: 'C-23-G', bay: 'C', stackNumber: 23, row: 'G', activeContainers: 0 },
      { id: '2', name: 'C-25-G', bay: 'C', stackNumber: 25, row: 'G', activeContainers: 3, isOccupied: true, containerNumber: 'OLDFLAG0001' },
    ]);
    const placed = svc.placedSlots();
    expect(placed.find((s) => s.name === 'C-23-G')?.containerNumber).toBe('TCKU6170290');
    expect(placed.find((s) => s.name === 'C-25-G')).toMatchObject({ status: 'available', containerNumber: undefined });
  });

  describe('a level holds one container: the newest drop stays, older ones have left', () => {
    /** Slot name -> its containers as [tier, number], from these events. */
    const tiersFor = (events: unknown[], ...slots: string[]) => {
      TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
      const svc = TestBed.inject(YardMapService);
      const http = TestBed.inject(HttpTestingController);
      svc.loadEventDrops();
      http.expectOne((r) => r.url.endsWith('/yard-events/recent')).flush(events);
      http.match(() => true); // the service's own first load and size lookups
      svc.loadParkingSpots().subscribe();
      http.expectOne((r) => r.url.includes('parking-spots')).flush(slots.map((name, i) => ({ id: String(i), name, bay: name.split('-')[0], stackNumber: Number(name.split('-')[1]), row: name.split('-')[2] })));
      return slots.map((n) => (svc.placedSlots().find((s) => s.name === n)?.tiers ?? []).map((t) => [t.tier, t.containerNo]));
    };
    const at = (min: number) => `2026-12-07T10:${String(min).padStart(2, '0')}:00Z`;
    const sized = (e: object, containerSize: string) => ({ ...e, containerSize });

    it('several drops on the same tier show only the latest one', () => {
      expect(tiersFor([
        ev('1', 'AAAU0000001', 'C-23-G', at(1), 1), ev('3', 'AAAU0000003', 'C-23-G', at(3), 1),
        ev('2', 'AAAU0000002', 'C-23-G', at(2), 1), ev('4', 'AAAU0000004', 'C-23-G', at(4), 'G'),
      ].map((e) => sized(e, '20FT')), 'C-23-G')).toEqual([[[0, 'AAAU0000004'], [1, 'AAAU0000003']]]);
    });

    it('drops without a tier never go above tier 3: the latest four stay, in the order they were put down', () => {
      const six = Array.from({ length: 6 }, (_, i) => sized(ev(String(i), `AAAU000000${i}`, 'C-23-G', at(i)), '20FT'));
      expect(tiersFor(six, 'C-23-G')).toEqual([[[0, 'AAAU0000002'], [1, 'AAAU0000003'], [2, 'AAAU0000004'], [3, 'AAAU0000005']]]);
    });

    it('a drop without a tier does not share a level with one that names it', () => {
      expect(tiersFor([ev('1', 'AAAU0000001', 'C-23-G', at(1)), ev('2', 'AAAU0000002', 'C-23-G', at(2), 'G')].map((e) => sized(e, '20FT')), 'C-23-G'))
        .toEqual([[[0, 'AAAU0000002'], [1, 'AAAU0000001']]]);
    });

    it('two 20 ft share a level side by side; a newer 40 ft across both replaces them', () => {
      const pair = [sized(ev('1', 'AAAU0000001', 'C-23-G', at(1), 1), '20FT'), sized(ev('2', 'AAAU0000002', 'C-25-G', at(2), 1), '20FT')];
      expect(tiersFor(pair, 'C-23-G', 'C-25-G')).toEqual([[[1, 'AAAU0000001']], [[1, 'AAAU0000002']]]);
      TestBed.resetTestingModule();
      expect(tiersFor([...pair, sized(ev('3', 'AAAU0000003', 'C-24-G', at(3), 1), '40FT')], 'C-23-G', 'C-25-G')).toEqual([[[1, 'AAAU0000003']], [[1, 'AAAU0000003']]]);
    });
  });
});

describe('Yard Map: live refresh while the events are still loading', () => {
  it('a yard event stored during a load is not missed: one more load follows; a site switch drops the queued one', () => {
    const ticks = new Subject<{ timer: boolean }>();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: LiveRefreshService, useValue: { watch: () => ticks } }],
    });
    const svc = TestBed.inject(YardMapService);
    const http = TestBed.inject(HttpTestingController);
    const recent = () => http.expectOne((r) => r.url.endsWith('/yard-events/recent'));
    svc.watchLive(TestBed.inject(DestroyRef));
    svc.loadEventDrops();
    const first = recent();
    ticks.next({ timer: false });
    expect(first.cancelled).toBe(false);
    first.flush([]);
    const second = recent();
    second.flush([ev('a', 'TCKU6170290', 'C-23-G', '2026-12-07T10:00:00Z', 1)]);
    expect(svc.eventDrops().length).toBe(1);

    svc.loadEventDrops();
    const old = recent();
    ticks.next({ timer: false });
    svc.loadEventDrops(true);
    expect(old.cancelled).toBe(true);
    http.match((r) => r.url.endsWith('/yard-events/recent')).filter((r) => !r.cancelled).forEach((r, i) => { expect(i).toBe(0); r.flush([]); });
    http.expectNone((r) => r.url.endsWith('/yard-events/recent'));
  });
});
