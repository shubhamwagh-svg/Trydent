import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { InventoryService } from 'shared/services/inventory.service';
import { demoContainers } from 'shared/types/inventory/inventory-demo';
import { Task } from '../tasks/task-models';
import { gateRowsOfAudit, movementSteps, withVisitDetails } from './movement-history';
import { ContainerDetailComponent } from './screens/container-detail.component';

const drop = (eventTimestamp: string, parkingSpotName: string, tier: string) => ({ eventTimestamp, parkingSpotName, tier, containerSize: '40FT', containerConfidence: 0.9593, deviceId: 'EDGE-STACKER-01', sensorType: 'ULTRASONIC', sensorId: 'US-STACKER-01' });
const DROPS = [drop('2026-12-16T08:15:41.771+00:00', 'C-42-D-2', '2'), drop('2026-12-15T07:06:12.384+00:00', 'UNKNOWN', '1'), drop('2026-12-09T22:11:24.395+00:00', 'B-22-B-2', '2')];
const gate = (at: string, action: string) => ({ at, actor: 'OCR Gate System', action, text: `${action} recorded (94% confidence)` });
const AUDIT = [gate('2026-12-16T10:00:00Z', 'GateOut'), { at: '2026-12-12T00:00:00Z', actor: 'Asha', action: 'HoldCreated', text: 'x' }, gate('2026-12-09T20:00:00Z', 'GateIn')];
const tr = (k: string) => k.split('.')[1];

describe('Container movement history', () => {
  it('lists gate out, the drops and gate in, newest first', () => {
    const s = movementSteps(gateRowsOfAudit(AUDIT), DROPS, [], tr);
    expect(s.map((x) => `${x.seq} ${x.title} ${x.path}`)).toEqual([
      '5 GATE_OUT C-42-D-2 → EXIT_GATE',
      '4 YARD_DROP UNKNOWN_LOCATION → C-42-D-2',
      '3 YARD_DROP B-22-B-2 → UNKNOWN_LOCATION',
      '2 YARD_DROP TERMINAL_GATE → B-22-B-2',
      '1 GATE_IN TERMINAL_GATE',
    ]);
    expect(s[1].badge).toBe('OCR 96%');
    expect(s[4].badge).toBe('OCR 94%');
  });

  it('Gate Out shows only once done; an earlier stay stays below', () => {
    const s = movementSteps(gateRowsOfAudit([gate('2026-12-16T09:07:06Z', 'GateIn'), gate('2026-12-14T18:57:13Z', 'GateOut')]), [], [], tr);
    expect(s.map((x) => x.title)).toEqual(['GATE_IN', 'GATE_OUT']);
  });

  it('names the sensor, the machine and the operator of the task the drop completed', () => {
    const task = (id: string, operator: string, dest: string, done: string) => ({ id, operator, dest, status: 'Completed', completedAt: Date.parse(done) }) as Task;
    const tasks = [
      task('TSK-1', 'Ravi', 'C-42-D-2', '2026-12-16T08:17:10Z'),
      task('TSK-2', 'Asha', 'B-22-B-2', '2026-12-11T10:00:00Z'), // same place, another day
      task('TSK-3', 'Asha', 'A-1-A-1', '2026-12-15T07:07:00Z'), // same time, another place
    ];
    const s = movementSteps([], DROPS, tasks, tr);
    const facts = (i: number) => s[i].facts.map((f) => f.label + '=' + f.value);
    expect(facts(0)).toEqual(['OPERATOR=Ravi', 'MACHINE=EDGE-STACKER-01', 'SENSOR=Ultrasonic · US-STACKER-01', 'TIER=2', 'SIZE=40FT', 'TASK=TSK-1']);
    expect([facts(1)[0], facts(2)[0]]).toEqual(['OPERATOR=NOT_RECORDED', 'OPERATOR=NOT_RECORDED']);
  });

  it('an unknown location shows its GPS coordinates', () => {
    const at = (t: string, latitude: number | null) => ({ ...drop(t, 'UNKNOWN', '1'), latitude: null, longitude: null, gps: { latitude, longitude: 73.04687799199999 } });
    const s = movementSteps(gateRowsOfAudit([gate('2026-12-15T01:00:00Z', 'GateIn')]), [at('2026-12-15T07:00:00Z', 18.902439303999998), at('2026-12-15T08:00:00Z', 18.9025), at('2026-12-15T09:00:00Z', null)], [], tr);
    expect(s.map((x) => x.path)).toEqual([
      'UNKNOWN_LOCATION → UNKNOWN_LOCATION',
      'UNKNOWN_LOCATION → UNKNOWN_LOCATION (18.902500, 73.046878)',
      'TERMINAL_GATE → UNKNOWN_LOCATION (18.902439, 73.046878)',
      'TERMINAL_GATE',
    ]);
    expect(s[2].facts.find((f) => f.label === 'GPS')?.value).toBe('18.902439, 73.046878');
  });

  it('takes the truck from the gate visit of the same event', () => {
    const t = Date.parse('2026-12-09T20:00:00Z');
    const rows = withVisitDetails(gateRowsOfAudit(AUDIT), [{ t: t + 900, out: false, conf: 90, truck: 'MH12' }]);
    expect(rows.map((r) => [r.truck, r.conf])).toEqual([[undefined, 94], ['MH12', 94]]);
  });

  it('the tab asks for the drops and the audit when opened, and says when the drops fail', () => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(), { provide: ActivatedRoute, useValue: { snapshot: { paramMap: convertToParamMap({ no: 'GESU1234567' }), queryParamMap: convertToParamMap({}) } } }],
    });
    TestBed.inject(InventoryService).ensureAll();
    TestBed.inject(InventoryService).containers.set(demoContainers());
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(ContainerDetailComponent);
    f.detectChanges();
    const drops = () => http.match((r) => r.url.endsWith('/yardops/api/yard-events/container-drops'));
    expect(drops().length).toBe(0);
    expect(http.match((r) => r.url.endsWith('/audit')).length).toBe(0); // only once the tab is opened
    expect(http.match((r) => r.url.endsWith('/movements')).length).toBe(0); // not used any more
    const open = (ok: boolean) => {
      f.componentInstance.tab.set('Movement History');
      f.detectChanges();
      const [d] = drops();
      expect(d.request.params.get('ContainerNumber')).toBe('GESU1234567');
      ok ? d.flush(DROPS) : d.flush('', { status: 500, statusText: 'x' });
      http.match((r) => r.url.endsWith('/inventory/containers/GESU1234567/audit')).forEach((r) => r.flush(AUDIT));
      f.detectChanges();
      return (f.nativeElement as HTMLElement).textContent!;
    };
    const text = open(true);
    expect(f.componentInstance.steps().length).toBe(5);
    expect(text).toContain('C-42-D-2');
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelectorAll('.mv-line')[1].textContent).toMatch(/16 Dec 2026 \d\d:\d\d\s*Yard Drop\s*OCR 96%/); // one line
    el.querySelector<HTMLButtonElement>('[data-view="summary"]')!.click();
    http.match((r) => r.url.endsWith('/containers/GESU1234567/tasks')).forEach((r) => r.flush([{ id: 'TSK-1', status: 'COMPLETED', operatorName: 'Ravi', destination: 'C-42-D-2', completedAt: '2026-12-16T08:17:10Z' }]));
    f.detectChanges();
    expect(el.querySelectorAll('.mv-card').length).toBe(5);
    expect(el.querySelectorAll('.mv-card')[1].textContent).toContain('Ravi');
    expect([...el.querySelectorAll('.mv-tile dt')].map((x) => x.textContent)).toEqual(['Gate In', 'Gate Out', 'Yard drops']);
    f.componentInstance.tab.set('Overview');
    f.detectChanges();
    expect(open(false)).toContain('yard drops could not be loaded');
    expect(f.componentInstance.steps().length).toBe(2);
  });
});
