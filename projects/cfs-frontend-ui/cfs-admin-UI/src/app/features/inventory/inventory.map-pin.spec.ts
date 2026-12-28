import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { TaskNotifier } from 'app/features/tasks/task-notifier';
import { YardMapFocus } from 'app/features/yard-map/yard-map-focus';
import { InventoryComponent } from './inventory.component';

const row = (containerNo: string, currentLocation: string, out = false) => ({ id: containerNo, containerNo, sizeType: '20GP', yardStatus: out ? 'Gate Out' : 'In Yard', currentLocation, gateInAt: '2026-12-16T05:00:00Z', ...(out ? { gateOutAt: '2026-12-16T09:00:00Z' } : {}) });

describe('Inventory: map pin after an unknown Current Location', () => {
  const setup = () => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const f = TestBed.createComponent(InventoryComponent);
    const http = TestBed.inject(HttpTestingController);
    f.detectChanges();
    const items = [row('MSCU1234567', 'UNKNOWN'), row('TCLU7654321', 'A-1-A-G'), row('CSDU4627581', 'UNKNOWN', true)];
    http.match(() => true).forEach((r) => r.flush(r.request.url.endsWith('/containers/records') ? { items, totalCount: 3 } : []));
    f.detectChanges();
    const open = vi.spyOn(window, 'open');
    const nav = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const pins = [...(f.nativeElement as HTMLElement).querySelectorAll<HTMLButtonElement>('[data-map-pin]')];
    const drops = () => http.expectOne((r) => r.url.endsWith('/yard-events/container-drops') && r.params.get('ContainerNumber') === 'MSCU1234567');
    return { pins, open, nav, drops };
  };
  afterEach(() => vi.restoreAllMocks());

  it('is shown only for a container in the yard at an unknown place, and pins its latest drop on our Yard Map', () => {
    const { pins, open, nav, drops } = setup();
    expect(pins.map((p) => p.getAttribute('aria-label'))).toEqual(['Show on map MSCU1234567']);
    pins[0].click();
    drops().flush({ items: [
      { eventTimestamp: '2026-12-16T06:00:00Z', gps: { latitude: 18.1, longitude: 73.1 } },
      { eventTimestamp: '2026-12-16T08:00:00Z', gps: { latitude: 18.902439, longitude: 73.046878 } },
    ] });
    expect(open).not.toHaveBeenCalled();
    expect(nav.mock.calls).toEqual([[['/yard-map']]]); // the row itself is not opened
    expect(TestBed.inject(YardMapFocus).take()).toMatchObject({ kind: 'event', event: { container: 'MSCU1234567', lat: 18.902439, lng: 73.046878, drop: true } });
  });

  it('without coordinates on the latest drop, or when the call fails: stays here and says why', () => {
    const { pins, nav, drops } = setup();
    const last = () => TestBed.inject(TaskNotifier).toasts().at(-1)?.message;
    pins[0].click();
    drops().flush({ items: [{ eventTimestamp: '2026-12-16T06:00:00Z', gps: { latitude: 18.1, longitude: 73.1 } }, { eventTimestamp: '2026-12-16T08:00:00Z', gps: null }] });
    expect(last()).toContain('No map coordinates');
    pins[0].click();
    drops().flush('', { status: 500, statusText: 'x' });
    expect(last()).toContain('could not be loaded');
    expect(nav).not.toHaveBeenCalled();
  });
});
