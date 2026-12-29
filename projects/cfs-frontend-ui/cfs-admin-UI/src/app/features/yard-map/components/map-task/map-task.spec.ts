import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { Router, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { ContainerSearch } from '../../../tasks/container-search';
import { TaskApi } from '../../../tasks/task-api';
import { ParkingSlot, SlotTier } from '../../yard-map.models';
import { blockerOf, boxesOf, destError, destinations, slotCount, workOrder } from './map-task';
import { MapTaskComponent } from './map-task.component';

const tier = (containerNo: string, t: number, location: string, size: 20 | 40 = 20, status = 'Completed'): SlotTier => ({ tier: t, containerNo, size, taskId: '', cycle: '', status, location });
const slot = (name: string, tiers: SlotTier[] = [], isoCode = '20FT') => ({ id: name, code: name, name, tiers, isoCode }) as unknown as ParkingSlot;

const B1 = slot('B-1-B', [tier('LOW1', 0, 'B-1-B'), tier('TOP1', 1, 'B-1-B')]);
const B3 = slot('B-3-B', [tier('LOW3', 0, 'B-3-B'), tier('SOON', 1, 'B-3-B', 20, 'Assigned')]);
const FREE = ['C-5-A', 'C-7-A'].map((n) => slot(n));
const YARD = [B1, B3, ...FREE];
const NAMES = new Set(YARD.map((s) => s.name));

describe('Yard Map > Create Task rules', () => {
  it('takes the containers standing on the slots, not drops still to come; a 40 ft block is two slots', () => {
    expect(boxesOf([B1, B3]).map((b) => `${b.no} ${b.location}`)).toEqual(['TOP1 B-1-B-1', 'LOW1 B-1-B-G', 'LOW3 B-3-B-G']);
    expect([slotCount(B1), slotCount(slot('B-2-B', [], '40FT'))]).toEqual([1, 2]);
  });

  it('puts the ground container of the first slot last as the main one, and top tiers first', () => {
    expect(workOrder(boxesOf([B1, B3]), B1).map((b) => b.no)).toEqual(['TOP1', 'LOW3', 'LOW1']);
    expect(workOrder(boxesOf([B1, B3]), B1, 'LOW3').map((b) => b.no)).toEqual(['TOP1', 'LOW1', 'LOW3']);
  });

  it('works down from a 40 ft lying across two stacks', () => {
    const forty = tier('BIG', 1, 'B-2-B', 40);
    const a = slot('B-1-B', [tier('A', 0, 'B-1-B'), forty]);
    const b = slot('B-3-B', [tier('B', 0, 'B-3-B'), forty]);
    const rows = workOrder(boxesOf([a, b]), a);
    expect(rows.map((r) => r.no)).toEqual(['BIG', 'B', 'A']);
    expect(rows.map((_, i) => blockerOf(i, rows, boxesOf([a, b])))).toEqual([undefined, undefined, undefined]);
  });

  it('says what stands on top: later in the order, or left out of the task', () => {
    const yard = boxesOf(YARD);
    const [top, low] = ['TOP1', 'LOW1'].map((n) => yard.find((b) => b.no === n)!);
    expect(blockerOf(0, [low, top], yard)).toEqual({ no: 'TOP1', inTask: true });
    expect(blockerOf(0, [low], yard)).toEqual({ no: 'TOP1', inTask: false });
  });

  it('checks a destination only when there is one', () => {
    const yard = boxesOf(YARD);
    const rows = workOrder(boxesOf([B1]), B1); // TOP1, LOW1
    const err = (d: string, dests = new Map<string, string>()) => destError(d, 0, rows, dests, yard, NAMES).replace('YARD.MAP_TASK_ERR_', '');
    expect(['', 'GATE OUT', 'C-5-A-G', 'C-5-A', 'Z-9-Z-G', 'C-6-A-G', 'B-1-B-1', 'B-3-B-G'].map((d) => err(d))).toEqual(['', '', '', '', 'SLOT', 'SIZE', 'SAME', 'OCCUPIED']);
    expect(err('C-5-A-G', new Map([['LOW1', 'C-5-A-G']]))).toBe('TAKEN');
  });

  it('gives every container a different AI slot, never on a stack being cleared, and keeps what was typed', () => {
    const rows = workOrder(boxesOf([B1, B3]), B1);
    const alt = (s: string) => ({ slot: s, score: 90, tags: [] });
    const ai = () => ['B-3-B-2', 'C-5-A-G', 'C-7-A-G'].map(alt);
    expect([...destinations(rows, new Map(), ai, boxesOf(YARD), NAMES)]).toEqual([['TOP1', 'C-5-A-G'], ['LOW3', 'C-7-A-G'], ['LOW1', '']]);
    expect(destinations(rows, new Map([['LOW3', 'C-5-A-G'], ['TOP1', '']]), ai, boxesOf(YARD), NAMES)).toEqual(new Map([['LOW3', 'C-5-A-G'], ['TOP1', ''], ['LOW1', 'C-7-A-G']]));
  });
});

describe('Yard Map > Create Task dialog', () => {
  async function open(tasks: Record<string, unknown[]> = {}) {
    const createLinked = vi.fn((_: unknown) => of([{ id: 'TSK-1', container: 'TOP1' }, { id: 'TSK-2', container: 'LOW1' }]));
    const createTask = vi.fn((_: unknown) => of([{ id: 'TSK-9', container: 'LOW3' }]));
    const lookup = vi.fn((no: string, _: unknown) => of({ no, suggested: no === 'TOP1' ? { slot: 'C-5-A-G', score: 99, tags: [] } : { slot: '', score: 0, tags: [] }, alternatives: [] }));
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting(), { provide: ContainerSearch, useValue: { lookup } }] });
    const api = TestBed.inject(TaskApi);
    Object.assign(api, { createLinked, createTask, containerTasks: (no: string) => of(tasks[no] ?? []) });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const f = TestBed.createComponent(MapTaskComponent);
    f.componentRef.setInput('slots', [B1]);
    f.componentRef.setInput('yard', YARD);
    f.detectChanges();
    await f.whenStable();
    f.detectChanges();
    return { f, c: f.componentInstance, createLinked, createTask, lookup };
  }

  it('creates the subs as Rehandles in work order, then the main one; an empty destination is left out', async () => {
    const { c, createLinked, lookup } = await open();
    expect(lookup.mock.calls).toEqual([['LOW1', { taskType: 'Pickup' }], ['TOP1', { taskType: 'Rehandle' }]]);
    c.setType('Drop'); // Import: no "GATE OUT" of its own, and no AI slot here
    expect(c.noDest()).toBe(1);
    c.create();
    const body = createLinked.mock.calls[0][0] as { TargetContainerNo: string; Tasks: object[] };
    expect(body.TargetContainerNo).toBe('LOW1');
    expect(body.Tasks).toEqual([
      expect.objectContaining({ Type: 'REHANDLE', ContainerNo: 'TOP1', Source: 'B-1-B-1', Destination: 'C-5-A-G', ContainerSize: '20FT', Priority: 'MEDIUM' }),
      expect.objectContaining({ Type: 'DROP', ContainerNo: 'LOW1', Source: 'B-1-B-G' }),
    ]);
    expect(body.Tasks[1]).not.toHaveProperty('Destination');
  });

  it('does not create while a container has an open task, or with one on top left out', async () => {
    const { c, createLinked } = await open({ TOP1: [{ id: 'TSK-77', status: 'Assigned' }] });
    c.create();
    expect(c.lines().find((l) => l.box.no === 'TOP1')!.errors[0]).toContain('TSK-77');
    c.drop('TOP1');
    expect(c.lines()[0].errors[0]).toContain('TOP1');
    c.create();
    expect(createLinked).not.toHaveBeenCalled();
  });

  it('makes one normal task for a single container', async () => {
    const { f, c, createLinked, createTask } = await open();
    f.componentRef.setInput('slots', [B3]);
    c.ngOnInit();
    c.create();
    expect(createTask.mock.calls[0][0]).toMatchObject({ type: 'Pickup', container: 'LOW3', source: 'B-3-B-G', dest: 'GATE OUT' });
    expect(createLinked).not.toHaveBeenCalled();
  });
});
