import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from 'core/services/auth/auth.service';
import { mapYardEvent } from '../tasks/pages/yard-events/yard-events.component';
import { YardMapComponent } from './yard-map.component';
import { YardMapFocus } from './yard-map-focus';

describe('Yard Map: "View on map" of a yard event', () => {
  const setup = () => {
    TestBed.configureTestingModule({ imports: [YardMapComponent], providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    const c = TestBed.createComponent(YardMapComponent).componentInstance as any;
    for (const r of TestBed.inject(HttpTestingController).match((req) => req.url.includes('parking-spots'))) {
      r.flush([23, 27].map((n) => ({ id: `c${n}`, name: `C-${n}-G`, bay: 'C', stackNumber: n, row: 'G', activeContainers: 0, centerLatitude: 18.903 + n / 1e5, centerLongitude: 73.0469 })));
    }
    return c;
  };
  const event = (parkingSpotName: string | null, containerSize = '20') => mapYardEvent({ id: 'e1', containerNumber: 'MSCU1234567', containerSize, parkingSpotName, dropDetected: true, gps: { latitude: 18.9031, longitude: 73.0468 } });

  it('finds the event\'s slot, with or without a tier; an unknown or unlisted spot has none, so only the pin shows', () => {
    const c = setup();
    expect(c.slotOfEvent(event('C-23-G'))?.name).toBe('C-23-G');
    expect(c.slotOfEvent(event('C-23-G-1'))?.name).toBe('C-23-G');
    for (const spot of ['UNKNOWN', null, 'Z-99-Z']) expect(c.slotOfEvent(event(spot))).toBeUndefined();
  });

  it('has a "Go to Yard Events" button, only with access to Tasks', () => {
    setup();
    const access = vi.spyOn(TestBed.inject(AuthService), 'hasModuleAccess').mockReturnValue(true);
    const link = () => {
      const f = TestBed.createComponent(YardMapComponent);
      f.detectChanges();
      return f.nativeElement.querySelector('[data-yard-events]')?.getAttribute('href') ?? null;
    };
    expect(link()).toBe('/tasks/yard-events');
    access.mockImplementation((m) => m !== 'tasks');
    expect(link()).toBeNull();
  });

  it('takes the waiting event once and centres on its own coordinates, with its details open', () => {
    const c = setup();
    const e = event('UNKNOWN');
    const setView = vi.fn();
    c.renderGpsPolygons = vi.fn();
    c.map = { setView, remove: vi.fn(), off: vi.fn() };
    TestBed.inject(YardMapFocus).set({ kind: 'event', event: e });
    c.showRequestedFocus();
    expect(setView).toHaveBeenCalledWith([18.9031, 73.0468], 20, { animate: false });
    expect([c.selectedDrop(), c.searchedDrop()]).toEqual([e, e]);
    expect(TestBed.inject(YardMapFocus).pending()).toBeNull();
    c.map = null;
  });
});
