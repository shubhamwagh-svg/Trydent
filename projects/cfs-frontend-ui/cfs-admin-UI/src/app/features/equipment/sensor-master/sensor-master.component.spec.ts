import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { AuthService } from 'core/services/auth/auth.service';
import { SensorMasterComponent } from './sensor-master.component';
import { REACH_STACKERS, minutesAgo } from './sensor-master.data';
import { cameraHistory, cameraState, mapSnapshot } from './device-events';
import { EQUIPMENT_ROUTES } from '../equipment.routes';

const cam = (id: string, status: string, enabled = true) => ({ camera_id: id, camera_name: `Cam ${id}`, camera_ip: `10.0.0.${id.length}`, status, enabled, last_heartbeat_at: '2026-12-17T09:50:00Z', last_status_change_at: '2026-12-17T09:00:00Z' });
const rec = (id: string, location: string, at: string, cams: any[]) => ({
  id, event_id: `E-${id}`, device_id: 'EDGE-1', location, total_cameras: cams.length,
  cameras_on: cams.filter((c) => c.status === 'ONLINE').length, cameras_off: cams.filter((c) => c.status !== 'ONLINE').length, cameras: cams, timestamp: at, received_at: at,
});

/** The page as the route opens it: /equipment/sensors (gate) or /equipment/sensors/stackers (stacker). */
const render = (view: 'gate' | 'stacker' = 'gate') => {
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
      { provide: ActivatedRoute, useValue: { snapshot: { data: { view } } } },
      { provide: AuthService, useValue: { getActiveSiteId: () => 'S1', getActiveClientId: () => 'C1' } },
    ],
  });
  const f = TestBed.createComponent(SensorMasterComponent);
  f.detectChanges();
  return { f, el: f.nativeElement as HTMLElement, http: TestBed.inject(HttpTestingController) };
};
const links = (el: HTMLElement) => [...el.querySelectorAll<HTMLAnchorElement>('nav a')];

describe('Equipment > Sensor Master', () => {
  it('is a tab of the Equipment module', async () => {
    expect(await EQUIPMENT_ROUTES.find((r) => r.path === 'sensors')!.loadComponent!()).toBe(SensorMasterComponent);
    expect(EQUIPMENT_ROUTES.find((r) => r.path === 'sensors/stackers')?.data?.['view']).toBe('stacker');
  });

  it('Gate Cameras: live from GET /gate/devices/events, one card per device and gate, Gate In first', () => {
    const { f, el, http } = render();
    const req = http.expectOne((r) => r.url.endsWith('/gate/devices/events'));
    expect(req.request.headers.get('X-Site-Id')).toBe('S1');
    expect(req.request.headers.get('X-Client-Id')).toBe('C1');
    req.flush({ items: [rec('2', 'GATE_OUT', '2026-12-17T09:52:00Z', [cam('A', 'OFFLINE')]), rec('1', 'GATE_IN', '2026-12-17T09:51:00Z', [cam('B', 'ONLINE'), cam('C', 'ONLINE', false)])] });
    f.detectChanges();
    expect([...el.querySelectorAll('section')].map((s) => s.getAttribute('aria-label'))).toEqual(['Gate In cameras', 'Gate Out cameras']);
    expect([...el.querySelectorAll('section')][0].querySelectorAll('tbody tr').length).toBe(2);
    expect(el.textContent).toContain('Disabled');
    expect(el.textContent).toContain('Offline');
    // Gate Cameras is live: no Demo mark on its tab; Reach Stacker still has one
    const tabs = links(el).map((b) => [...b.querySelectorAll('span')].map((s) => s.textContent?.trim()));
    expect(tabs).toEqual([['Gate Cameras'], ['Reach Stacker Sensor Health', 'Demo']]);
  });

  it('a click on a camera shows its history: the older records read back with `to`, only its status changes', () => {
    const { f, el, http } = render();
    http.expectOne((r) => r.url.endsWith('/gate/devices/events') && !r.params.has('to')).flush({ items: [rec('3', 'GATE_IN', '2026-12-17T10:00:00Z', [cam('A', 'ONLINE'), cam('B', 'ONLINE')])] });
    f.detectChanges();
    el.querySelector<HTMLElement>('tbody tr')!.click();
    f.detectChanges();
    const older = [
      rec('2', 'GATE_IN', '2026-12-17T09:00:00Z', [cam('A', 'OFFLINE'), cam('B', 'ONLINE')]),
      rec('1', 'GATE_IN', '2026-12-17T08:00:00Z', [cam('A', 'OFFLINE'), cam('B', 'OFFLINE')]),
    ];
    for (const r of [...older, null]) {
      const q = http.expectOne((x) => x.params.has('to'));
      expect(q.request.params.get('deviceId')).toBe('EDGE-1');
      expect(q.request.params.get('location')).toBe('GATE_IN');
      q.flush({ items: r ? [r] : [] });
    }
    f.detectChanges();
    const panel = el.querySelector('aside[aria-label="Camera history"]')!;
    // Camera A: Online at 10:00, Offline since 08:00 (the 09:00 record is no change for it)
    const items = [...panel.querySelectorAll('li')];
    expect(items.map((li) => li.querySelector('.log-state')?.textContent?.trim())).toEqual(['Online', 'Offline']);
    expect(items[1].querySelector('.log-time')?.textContent?.trim()).toBe(f.componentInstance.when(Date.parse('2026-12-17T08:00:00Z')));
    // Offline from 08:00 to 10:00
    expect(items[1].textContent).toContain('Lasted 2h 0m');
    // No IP column on the camera list
    expect(el.querySelector('thead')!.textContent).not.toContain('IP');
    expect(el.textContent).not.toContain('10.0.0.');
    expect(panel.textContent).toContain('No older records.');
  });

  it('reads the status words and keeps only the changes', () => {
    expect(['ONLINE', 'online', 'OFFLINE', 'DISCONNECTED', 'weird'].map((s) => cameraState(s, true))).toEqual(['Online', 'Online', 'Offline', 'Offline', 'Unknown']);
    expect(cameraState('ONLINE', false)).toBe('Disabled');
    const list = [rec('3', 'G', '2026-12-17T10:00:00Z', [cam('A', 'ONLINE')]), rec('2', 'G', '2026-12-17T09:00:00Z', [cam('A', 'ONLINE')]), rec('1', 'G', '2026-12-17T08:00:00Z', [cam('A', 'OFFLINE')])].map(mapSnapshot);
    expect(cameraHistory(list, 'A').map((h) => h.state)).toEqual(['Online', 'Offline']);
  });

  it('Reach Stacker Sensor Health: the Sany reach stacker and its 7 sensors by their real names', () => {
    const { f, el } = render('stacker');
    expect(el.querySelector('nav a[aria-current="page"]')!.textContent).toContain('Reach Stacker Sensor Health');
    expect([...el.querySelectorAll('section')].map((s) => s.getAttribute('aria-label'))).toEqual(['Sany Reach Stacker']);
    expect([...el.querySelectorAll('tbody tr td:first-child')].map((td) => td.textContent?.trim())).toEqual([
      'Inclination Sensor', 'Edge Box', 'Bullet Camera', 'RTK GPS', 'Dome Cameras', 'Proximity / UC30', 'SIG200 / IO Master',
    ]);
    expect(el.querySelector('#sm-stacker')).toBeNull(); // one machine: nothing to pick
    const devices = REACH_STACKERS[0].devices;
    expect(f.componentInstance.worst(devices)).toBe('Good');
    expect(f.componentInstance.worst([...devices, { ...devices[0], health: 'Critical' }])).toBe('Critical');
  });

  it('says how long ago a device was seen', () => {
    expect(minutesAgo(0)).toBe('Just now');
    expect(minutesAgo(47)).toBe('47 min ago');
    expect(minutesAgo(135)).toBe('2 h 15 min ago');
    expect(minutesAgo(120)).toBe('2 h ago');
  });
});
