import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { mapTask } from '../../task-api';
import { TaskRef, TaskStore } from '../../task-store';
import { TaskListComponent } from './task-list.component';

/** A task as GET /tasks answers it (enums as the backend's TaskEnums.cs). */
const dto = (id: string, o: object = {}) => mapTask({
  id, type: 'DROP', priority: 'HIGH', status: 'ASSIGNED', containerNo: 'MSCU' + id, source: 'GATE', destination: 'A-1-A-G', equipmentId: 'RS-01', operatorName: 'Asha', due: null, sla: 'ON_TRACK', ...o,
});
const TASKS = [
  dto('1'),
  dto('2', { type: 'PICKUP', source: 'D-3-B-1', destination: 'GATE OUT', sla: 'AT_RISK', due: new Date(2026, 11, 15, 2, 0).toISOString() }),
  dto('3', { type: 'REHANDLE', status: 'WAITING', source: 'AB-1-A', destination: 'TMP-01', sla: 'OVERDUE', due: new Date(2026, 11, 16, 23, 0).toISOString() }),
  dto('4', { type: 'CASCADING', status: 'ON_HOLD', source: 'F-1-A', operatorName: null, equipmentId: null }),
];

describe('Task List: filter options match the stored data', () => {
  function setup() {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const store = TestBed.inject(TaskStore);
    Object.assign(store, { latest: signal(TASKS) });
    store.everyTask.set(TASKS);
    const ref = TestBed.inject(TaskRef);
    ref.yardTierItems.set(['A-1-A-G', 'A-1-A-1', 'D-3-B-G', 'F-1-A-G'].map((name) => ({ id: name, name })));
    ref.operatorItems.set([{ id: 'op-2', name: 'Ravi' }]);
    const c = TestBed.createComponent(TaskListComponent).componentInstance;
    const options = (key: string) => c.selects().find((s) => s.key === key)!.options.map((o) => o.value);
    const ids = (f: object) => { c.applied.set({ ...c.draft(), ...f }); return c.filtered().map((t) => t.id); };
    return { c, options, ids };
  }

  it('offers what the backend stores, and the yard\'s own blocks', () => {
    const { c, options } = setup();
    expect(options('type')).toEqual(['All', 'Drop', 'Pickup', 'Rehandle', 'Cascading', 'Empty']);
    expect(options('status')).toEqual(['All', 'Unassigned', 'In Progress', 'Review', 'Completed']);
    expect(options('sla')).toEqual(['All', 'On Track', 'At Risk', 'Overdue']);
    expect(options('operator')).toEqual(['All', 'Unassigned', 'Asha', 'Ravi']);
    expect(options('equipment')).toEqual(['All', 'Unassigned', 'RS-01']);
    expect(options('source')).toEqual(['All', 'A', 'D', 'F', 'GATE', 'AB', 'TMP']);
    expect(c.selects().find((s) => s.key === 'source')!.options.map((o) => o.label).slice(1, 5)).toEqual(['Block A', 'Block D', 'Block F', 'Gate']);
  });

  it('each option finds its tasks', () => {
    const { ids } = setup();
    expect(ids({ type: 'Rehandle' })).toEqual(['3']);
    expect(ids({ type: 'Cascading' })).toEqual(['4']);
    expect(ids({ status: 'In Progress' })).toEqual(['1', '2', '3', '4']); // Assigned, Waiting, On Hold
    expect(['Unassigned', 'Completed'].flatMap((status) => ids({ status }))).toEqual([]);
    expect(['On Track', 'At Risk', 'Overdue'].map((sla) => ids({ sla }))).toEqual([['1', '4'], ['2'], ['3']]);
    expect(ids({ location: 'A' })).toEqual(['1', '4']); // not block AB
    expect(ids({ source: 'GATE' })).toEqual(['1']);
    expect(ids({ location: 'GATE' })).toEqual(['1', '2']);
    expect(ids({ operator: 'Unassigned' })).toEqual(['4']);
    expect(ids({ equipment: 'Unassigned' })).toEqual(['4']);
  });

  it('the due range uses local days and leaves out tasks without a due time', () => {
    const { ids } = setup();
    expect(ids({ from: '2026-12-15', to: '2026-12-15' })).toEqual(['2']);
    expect(ids({ to: '2026-12-16' })).toEqual(['2', '3']);
  });

  it('Failed is listed only while the Error card has it applied', () => {
    const { c, options } = setup();
    c.applied.set({ ...c.draft(), status: 'Failed' });
    expect(options('status')).toEqual(['All', 'Unassigned', 'In Progress', 'Review', 'Completed', 'Failed']);
  });

  it('the filters go to the server as GET /tasks takes them', () => {
    const { c } = setup();
    c.applied.set({ ...c.draft(), operator: 'Unassigned', source: 'GATE', location: 'A', sla: 'At Risk', status: 'Completed', container: 'MSCU1', to: '2026-12-15' });
    const p = c['queryOf'](c.applied());
    expect(p).toMatchObject({ unassigned: true, sourceBlock: 'GATE', locationBlock: 'A-', sla: 'AT_RISK', containerNo: 'MSCU1' });
    expect(p.dueTo).toBe(new Date(2026, 11, 15, 23, 59, 59, 999).toISOString());
  });

  it('shows active filter chips and clears a single chip or all filters cleanly', () => {
    const { c } = setup();
    c.applied.set({ ...c.draft(), status: 'In Progress', priority: 'High', sla: 'Overdue' });
    expect(c.activeChips().map((x) => x.key)).toEqual(['status', 'priority', 'sla']);
    c.clearChip('priority');
    expect(c.applied().priority).toBe('All');
    expect(c.activeChips().map((x) => x.key)).toEqual(['status', 'sla']);
    c.reset();
    expect(c.activeChips()).toEqual([]);
  });

  it('toggles Completed quick button on and off', () => {
    const { c } = setup();
    c.toggleCompleted();
    expect(c.applied().status).toBe('Completed');
    expect(c.activeChips().map((x) => x.key)).toEqual(['status']);
    c.toggleCompleted();
    expect(c.applied().status).toBe('All');
    expect(c.activeChips()).toEqual([]);
  });
});
