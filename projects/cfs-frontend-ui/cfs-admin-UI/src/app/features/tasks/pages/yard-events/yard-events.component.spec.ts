import { Router } from '@angular/router';
import { YardMapFocus } from 'app/features/yard-map/yard-map-focus';
import { vi } from 'vitest';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { LiveRefreshService } from 'core/services/live-refresh.service';
import { Subject } from 'rxjs';
import { TaskNotifier } from '../../task-notifier';
import { YardEventsComponent, mapYardEvent } from './yard-events.component';

/** GET /yard-events (live shape, shortened). */
const DROP = {
  id: '681d5ccf', eventType: 'STACKER_DROP', eventStatus: 'DROP', deviceId: 'EDGE-STACKER-01', eventTimestamp: '2026-11-26T03:24:10.272+00:00',
  containerNumber: 'UNKNOWN', containerSize: '20FT', latitude: 18.90282917, longitude: 73.04683133, sensorType: 'ULTRASONIC', sensorId: 'US-STACKER-01',
  distanceMm: 3400, pickupDetected: false, dropDetected: true, parkingSpotName: 'C-23-G-1',
  images: [{ imageType: 'STACKER', url: 'https://blob/drop.jpg' }],
};
const PICK = { ...DROP, id: '51678331', eventType: 'STACKER_PICK', eventStatus: 'PICK', distanceMm: 386, pickupDetected: true, dropDetected: false, parkingSpotName: 'D-15-H' };

describe('Tasks > Yard Events', () => {
  it('reads an event as one table row', () => {
    expect(mapYardEvent(DROP)).toMatchObject({ status: 'DROP', container: 'UNKNOWN', size: '20FT', spot: 'C-23-G-1', device: 'EDGE-STACKER-01', sensor: 'ULTRASONIC · US-STACKER-01', distanceMm: 3400, drop: true, pickup: false, lat: 18.90282917, image: 'https://blob/drop.jpg' });
  });

  it('loads page 1 of GET /yard-events and shows a row per event', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const f = TestBed.createComponent(YardEventsComponent);
    f.detectChanges();
    const req = TestBed.inject(HttpTestingController).expectOne((r) => r.url.endsWith('/yard-events'));
    expect([req.request.params.get('Page'), req.request.params.get('PageSize')]).toEqual(['1', '30']);
    req.flush([DROP, PICK]); // the API answers a bare array
    f.detectChanges();
    const rows = (f.nativeElement as HTMLElement).querySelectorAll('tbody tr');
    expect(rows.length).toBe(2);
    expect(rows[0].textContent).toContain('C-23-G-1');
    expect(rows[1].textContent).toContain('PICK');
  });
});

describe('Yard Events paging: 30 per page, like the other lists', () => {
  it('shows "Showing 1 to 30 of N events" from the API count, and Rows per page changes the page size', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const f = TestBed.createComponent(YardEventsComponent);
    f.detectChanges();
    const http = TestBed.inject(HttpTestingController);
    const page = Array.from({ length: 30 }, (_, i) => ({ ...DROP, id: 'e' + i }));
    http.expectOne((r) => r.url.endsWith('/yard-events') && r.params.get('Page') === '1').flush(page, { headers: { 'X-Total-Count': '5402' } });
    f.detectChanges();
    const text = () => (f.nativeElement as HTMLElement).textContent!.replace(/\s+/g, ' ');
    expect(f.componentInstance.totalItems()).toBe(5402);
    expect(text()).toContain('Showing 1 to 30 of 5402 events');
    expect(text()).toContain('Rows per page:');
    f.componentInstance.page.set(2);
    f.detectChanges();
    http.expectOne((r) => r.params.get('Page') === '2' && r.params.get('PageSize') === '30').flush(page, { headers: { 'X-Total-Count': '5402' } });
    f.componentInstance.setPageSize(50);
    f.detectChanges();
    http.expectOne((r) => r.params.get('Page') === '1' && r.params.get('PageSize') === '50').flush([]);
  });

  it('without a count from the API, a full page keeps Next available', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const f = TestBed.createComponent(YardEventsComponent);
    f.detectChanges();
    TestBed.inject(HttpTestingController).expectOne((r) => r.url.endsWith('/yard-events')).flush(Array.from({ length: 30 }, (_, i) => ({ ...DROP, id: 'e' + i })));
    expect(f.componentInstance.totalItems()).toBe(60); // 30 seen + one more page
  });
});

describe('Yard Events: API that sends every event at once', () => {
  it('still shows 30 per page; page 2 shows the next 30 without a new call', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const f = TestBed.createComponent(YardEventsComponent);
    f.detectChanges();
    const http = TestBed.inject(HttpTestingController);
    http.expectOne((r) => r.url.endsWith('/yard-events')).flush(Array.from({ length: 75 }, (_, i) => ({ ...DROP, id: 'e' + i, parkingSpotName: 'S-' + i })));
    f.detectChanges();
    const c = f.componentInstance;
    expect(c.rows().length).toBe(30);
    expect(c.totalItems()).toBe(75);
    expect((f.nativeElement as HTMLElement).querySelectorAll('tbody tr').length).toBe(30);
    c.page.set(2);
    f.detectChanges();
    http.expectNone((r) => r.url.endsWith('/yard-events'));
    expect(c.rows().map((e) => e.spot)[0]).toBe('S-30'); // the next 30
    c.page.set(3);
    expect(c.rows().length).toBe(15); // the last 15
  });
});

describe('Yard Events: search and Detected filter', () => {
  it('searches any text in the list and filters PICK / DROP', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const f = TestBed.createComponent(YardEventsComponent);
    f.detectChanges();
    const events = [
      ...Array.from({ length: 20 }, (_, i) => ({ ...DROP, id: 'd' + i, parkingSpotName: 'C-23-G-' + i })),
      ...Array.from({ length: 20 }, (_, i) => ({ ...PICK, id: 'p' + i, parkingSpotName: 'D-15-H-' + i })),
    ];
    TestBed.inject(HttpTestingController).expectOne((r) => r.url.endsWith('/yard-events')).flush(events);
    const c = f.componentInstance;
    c.setDetected('PICK');
    expect(c.totalItems()).toBe(20);
    expect(c.rows().every((e) => e.status === 'PICK')).toBe(true);
    c.setDetected('DROP');
    c.setQuery('c-23-g-1'); // C-23-G-1 and C-23-G-10..19
    expect(c.rows().map((e) => e.spot)).toEqual(['C-23-G-1', ...Array.from({ length: 10 }, (_, i) => 'C-23-G-1' + i)]);
    c.setQuery('');
    c.setDetected('');
    expect(c.totalItems()).toBe(40);
  });
});

describe('Yard Events: images', () => {
  it('the photo icon asks GET /yard-events/{id} and opens its images in the viewer', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const f = TestBed.createComponent(YardEventsComponent);
    const http = TestBed.inject(HttpTestingController);
    f.detectChanges();
    http.expectOne((r) => r.url.endsWith('/yard-events')).flush([{ ...DROP, images: [] }]);
    f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    const icon = () => el.querySelector<HTMLButtonElement>('tbody [data-photos]')!;
    const one = () => http.expectOne((r) => r.url.endsWith('/yard-events/681d5ccf'));
    const c = f.componentInstance;
    expect(el.querySelector('tbody img')).toBeNull(); // nothing is downloaded until the click
    icon().click();
    f.detectChanges();
    expect(icon().disabled).toBe(true);
    // The live shape: the event apart, and the visit's other events and images next to it
    const pick = { ...PICK, images: [{ cameraId: 'top-left', url: 'https://blob/pick.jpg' }] };
    const images = [{ yardEventId: PICK.id, url: 'https://blob/pick.jpg' }, { yardEventId: DROP.id, url: 'https://blob/drop.jpg' }];
    one().flush({ lookupIdentifier: DROP.id, matchedBy: 'EVENT_ID', event: DROP, task: { id: 'TSK-002686' }, placement: { id: 'p1' }, events: [pick, DROP], images });
    f.detectChanges();
    expect(document.body.querySelector('app-image-viewer')).not.toBeNull(); // the viewer opens over the page (moved to <body>)
    expect(c.viewer()!.photos.map((p) => p.url)).toEqual(['https://blob/drop.jpg']);
    c.viewer.set(null);
    c.openImages(c.rows()[0]);
    one().flush({ event: { ...DROP, images: [] }, images }); // images only in the joined list: this event's own
    expect(c.viewer()!.photos.map((p) => p.url)).toEqual(['https://blob/drop.jpg']);
    c.viewer.set(null);

    const toasts = () => TestBed.inject(TaskNotifier).toasts().map((t) => t.kind);
    c.openImages(c.rows()[0]);
    one().flush({ ...DROP, images: [] }); // one event, no images
    c.openImages(c.rows()[0]);
    one().flush('', { status: 500, statusText: 'x' });
    expect(toasts()).toEqual(['info', 'error']);
    expect([c.viewer(), c.photosLoading()]).toEqual([null, '']);
  });
});

describe('Yard Events: Yard Map column', () => {
  it("opens the event's coordinates on our Yard Map; Device, Sensor and Distance are gone", () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const f = TestBed.createComponent(YardEventsComponent);
    f.detectChanges();
    TestBed.inject(HttpTestingController).expectOne((r) => r.url.endsWith('/yard-events')).flush([DROP, { ...PICK, latitude: null, longitude: null }]);
    f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    const heads = [...el.querySelectorAll('thead th')].map((th) => th.textContent?.trim());
    expect(heads.slice(0, 2)).toEqual(['Yard Map', 'Time']);
    expect(heads).not.toContain('Device');
    expect(heads).not.toContain('Sensor');
    expect(heads).not.toContain('Distance');
    const nav = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const buttons = el.querySelectorAll<HTMLButtonElement>('[data-view-on-map]');
    expect(buttons.length).toBe(1); // the row without coordinates shows a dash
    expect(buttons[0].textContent).toContain('View on map');
    buttons[0].click();
    expect(nav).toHaveBeenCalledWith(['/yard-map']);
    expect(TestBed.inject(YardMapFocus).take()).toMatchObject({ kind: 'event', event: { lat: 18.90282917, lng: 73.04683133 } });
    expect(el.innerHTML).not.toContain('google.com');
  });
});

describe('Yard Events: fast loading and live refresh', () => {
  const rowsOf = (prefix: string, n = 30) => Array.from({ length: n }, (_, i) => ({ ...DROP, id: prefix + i, parkingSpotName: prefix + i }));
  const body = (prefix: string, n = 30) => ({ items: rowsOf(prefix, n), totalCount: 90 });
  const EVENT = { timer: false, savedOnly: false, yardOnly: true };
  const TIMER = { timer: true, savedOnly: false, yardOnly: false };

  function open() {
    const ticks = new Subject<typeof EVENT>();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: LiveRefreshService, useValue: { watch: () => ticks } }],
    });
    const f = TestBed.createComponent(YardEventsComponent);
    f.detectChanges();
    const http = TestBed.inject(HttpTestingController);
    const page = (n: number) => http.expectOne((r) => r.url.endsWith('/yard-events') && r.params.get('Page') === String(n));
    return { f, c: f.componentInstance, http, page, ticks };
  }

  it('loads the next page ahead: Next shows it at once, Previous comes from the cache', () => {
    const { f, c, http, page } = open();
    page(1).flush(body('A'));
    page(2).flush(body('B'));
    c.page.set(2);
    f.detectChanges();
    expect(c.rows()[0].spot).toBe('B0');
    expect(c.loading()).toBe(false);
    page(3); // the page after it is already on its way
    c.page.set(1);
    f.detectChanges();
    expect(c.rows()[0].spot).toBe('A0');
    http.expectNone((r) => r.params.get('Page') === '1');
  });

  it('Next while the next page is still loading ahead reuses that request', () => {
    const { f, c, page } = open();
    page(1).flush(body('A'));
    const ahead = page(2);
    c.page.set(2);
    f.detectChanges();
    expect(ahead.cancelled).toBe(false);
    ahead.flush(body('B')); // expectOne above: no second request was made
    expect(c.rows()[0].spot).toBe('B0');
  });

  it('does not load ahead after the last page', () => {
    const { http, page } = open();
    page(1).flush({ items: rowsOf('A'), totalCount: 30 });
    http.expectNone((r) => r.url.endsWith('/yard-events'));
  });

  it('events during a load do not cancel it; one more load follows', () => {
    const { c, http, page, ticks } = open();
    const first = page(1);
    ticks.next(EVENT);
    ticks.next(EVENT);
    expect(first.cancelled).toBe(false);
    first.flush(body('A'));
    expect(c.rows()[0].spot).toBe('A0');
    page(1).flush(body('NEW')); // exactly one, and not from the cache
    expect(c.rows()[0].spot).toBe('NEW0');
    http.expectNone((r) => r.params.get('Page') === '1');
  });

  it('a timer refresh during a load adds no extra load', () => {
    const { http, page, ticks } = open();
    const first = page(1);
    ticks.next(TIMER);
    first.flush({ items: rowsOf('A'), totalCount: 30 });
    http.expectNone((r) => r.url.endsWith('/yard-events'));
  });

  it('a live refresh keeps the rows on screen, also when it fails or the API sends every event at once', () => {
    const { c, page, ticks } = open();
    page(1).flush(rowsOf('A', 75));
    ticks.next(EVENT);
    expect(c.rows().length).toBe(30);
    expect(c.loading()).toBe(false);
    page(1).flush('x', { status: 500, statusText: 'x' });
    expect(c.rows().length).toBe(30);
    expect(c.error()).toBe('');
    ticks.next(EVENT);
    page(1).flush(rowsOf('NEW', 75));
    expect(c.rows()[0].spot).toBe('NEW0');
  });

  it('Refresh asks the server, never the cache', () => {
    const { c, page } = open();
    page(1).flush(body('A'));
    page(2);
    c.reload();
    page(1).flush(body('NEW'));
    expect(c.rows()[0].spot).toBe('NEW0');
  });
});
