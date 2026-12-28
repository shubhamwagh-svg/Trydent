import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { of } from 'rxjs';
import { describe, expect, it, vi } from 'vitest';
import { CATALOG_DOMAINS } from '../reports-demo.data';
import { DeviceEventsApi, mapSnapshot } from '../../equipment/sensor-master/device-events';
import { YardMapService } from '../../yard-map/yard-map.service';
import { GateMasterReportComponent } from './gate-master-report.component';
import { SensorMasterReportComponent } from './sensor-master-report.component';
import { recordChanges } from './equipment-logs';

const rec = (id: string, at: string, location: string, cams: [string, string][]) =>
  mapSnapshot({
    id, device_id: 'EDGE-1', location, timestamp: at, total_cameras: cams.length, cameras_on: cams.filter((c) => c[1] === 'ONLINE').length,
    cameras: cams.map(([cid, status]) => ({ camera_id: cid, camera_name: cid.toUpperCase(), status, enabled: true })),
  });
// Gate In device: newest first. cam2 went offline at 10:00, cam1 always online.
const IN_NOW = rec('r3', '2026-12-18T10:00:00Z', 'GATE_IN', [['cam1', 'ONLINE'], ['cam2', 'OFFLINE']]);
const IN_OLD = rec('r2', '2026-12-18T08:00:00Z', 'GATE_IN', [['cam1', 'ONLINE'], ['cam2', 'ONLINE']]);
const OUT_NOW = rec('o1', '2026-12-18T09:00:00Z', 'GATE_OUT', [['cam3', 'ONLINE']]);

function setup<T>(cmp: new (...a: any[]) => T) {
  TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
  const api = TestBed.inject(DeviceEventsApi);
  vi.spyOn(api, 'latest').mockReturnValue(of([OUT_NOW, IN_NOW]));
  const before = vi.spyOn(api, 'before').mockImplementation((_d, loc, at) => of(loc === 'GATE_IN' && at > IN_OLD.at ? IN_OLD : undefined));
  const yard = TestBed.inject(YardMapService);
  vi.spyOn(yard, 'loadGates').mockReturnValue(of([] as any));
  vi.spyOn(yard, 'gates').mockReturnValue([
    { type: 'GATE_OUT', name: 'Main Gate Out', center: { lat: 19.1, lng: 72.9 }, points: [{}, {}, {}] },
    { type: 'GATE_IN', name: 'Main Gate In', center: { lat: 19.2, lng: 72.8 }, points: [{}, {}, {}, {}] },
  ] as any);
  const f = TestBed.createComponent(cmp);
  f.detectChanges();
  return { c: f.componentInstance as any, f, before };
}

describe('Equipment reports: Gate Master and Sensor Master', () => {
  it('are tabs of Equipment & Assets, after Equipment Register', () => {
    const d = CATALOG_DOMAINS.find((x) => x.id === 'equipment')!;
    expect(d.reports.slice(0, 3).map((r) => [r.key, r.built])).toEqual([['equipment-register', true], ['gate-master', true], ['sensor-master', true]]);
  });

  it('says which camera changed between two records', () => {
    expect(recordChanges(IN_NOW, IN_OLD)).toEqual(['CAM2: Online → Offline']);
    expect(recordChanges(IN_OLD)).toEqual([]);
  });

  it('Gate Master: the gates with their cameras on, and the gate logs newest first', () => {
    const { c, f, before } = setup(GateMasterReportComponent);
    expect(before).toHaveBeenCalled();
    expect(c.gates().map((g: any) => [g.gateId, g.devices, g.on, g.total])).toEqual([['GATE-IN', 1, 1, 2], ['GATE-OUT', 1, 1, 1]]);
    expect(c.logRows().map((r: any) => [r.gate, r.changes.join(), r.first])).toEqual([
      ['Gate In', 'CAM2: Online → Offline', false],
      ['Gate Out', '', true],
      ['Gate In', '', true],
    ]);
    c.gate.set('OUT');
    f.detectChanges();
    expect(c.gates().map((g: any) => g.gateId)).toEqual(['GATE-OUT']);
    expect(c.logRows().length).toBe(1);
    expect(f.nativeElement.querySelectorAll('[data-gm-log]').length).toBe(1);
  });

  it('Sensor Master: every camera, and each camera\'s state changes with how long they lasted', () => {
    const { c, f } = setup(SensorMasterReportComponent);
    expect(c.allCameras().map((x: any) => [x.gate, x.name, x.state])).toEqual([['Gate In', 'CAM1', 'Online'], ['Gate In', 'CAM2', 'Offline'], ['Gate Out', 'CAM3', 'Online']]);
    const cam2 = c.logRows().filter((r: any) => r.camera === 'CAM2');
    expect(cam2.map((r: any) => [r.state, r.lasted])).toEqual([['Offline', expect.any(String)], ['Online', '2h 0m']]);
    c.state.set('Offline');
    f.detectChanges();
    expect(c.cameras().map((x: any) => x.name)).toEqual(['CAM2']);
    expect(f.nativeElement.querySelectorAll('[data-sm-row]').length).toBe(1);
  });
});
