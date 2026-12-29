import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { TaskRealtimeEvents } from '../../task-realtime-events';
import { TaskStore } from '../../task-store';
import { TaskListComponent } from '../task-list/task-list.component';
import { TaskWorkbenchComponent } from './workbench.component';

/** The Tasks screen asks for the page on screen only: never every task, 100 per call. */
describe('Tasks screen: GET /tasks calls', () => {
  beforeEach(() => (vi.useFakeTimers(), sessionStorage.setItem('cfs_admin_token', 'test')));
  afterEach(() => (vi.useRealTimers(), sessionStorage.removeItem('cfs_admin_token')));

  async function open() {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(TaskWorkbenchComponent);
    const settle = async (ms = 0) => { f.detectChanges(); await vi.advanceTimersByTimeAsync(ms); f.detectChanges(); await vi.advanceTimersByTimeAsync(0); };
    /** The /tasks calls since the last look, answered; "page/size status". */
    const calls = () => http.match((r) => /\/tasks$/.test(r.url)).filter((r) => !r.cancelled).map((r) => {
      const p = r.request.params;
      r.flush({ items: [], totalCount: 0 });
      return `${p.get('page')}/${p.get('pageSize')}${p.get('status') ? ' ' + p.get('status') : ''}`;
    });
    const summaries = () => http.match((r) => /\/tasks\/summary$/.test(r.url)).filter((r) => !r.cancelled).map((r) => r.flush({ total: 0, byStatus: {} })).length;
    const list = f.debugElement.query((d) => d.componentInstance instanceof TaskListComponent).componentInstance as TaskListComponent;
    const event = async () => { const bus = TestBed.inject(TaskRealtimeEvents); bus.publish(bus.reset()); await settle(500); };
    return { f, list, settle, calls, summaries, event };
  }

  it('opens with page 1 of 10 only, and live timer only reloads that 1/10 page', async () => {
    const t = await open();
    await t.settle();
    expect(t.calls()).toEqual(['1/10']);
    expect(t.summaries()).toBe(0); // the cards are hidden
    await t.settle(120_000);
    const timed = t.calls();
    expect(timed.length).toBeGreaterThanOrEqual(1);
    expect(timed.every((c) => c === '1/10')).toBe(true);
    expect(t.summaries()).toBe(0);
  });

  it('a live task event reloads that one page, even after another screen loaded the full list', async () => {
    const t = await open();
    const store = TestBed.inject(TaskStore);
    store.refresh();
    await t.settle();
    t.calls();
    await t.event();
    expect(t.calls()).toEqual(['1/10']);
  });

  it('a filter is answered by the server, one page of 10', async () => {
    const t = await open();
    await t.settle();
    t.calls();
    t.list.applied.set({ ...t.list.applied(), status: 'Completed', q: 'MSCU' });
    await t.settle();
    expect(t.calls()).toEqual(['1/10 COMPLETED']);
    t.list.applied.set({ ...t.list.applied(), status: 'In Progress', q: '' });
    await t.settle();
    expect(t.calls()).toEqual(['ASSIGNED', 'IN_PROGRESS', 'ARRIVED_AT_PICKUP', 'PICKUP_DONE', 'WAITING', 'ON_HOLD'].map((s) => `1/10 ${s}`));
  });

  it('the cards ask the summary once shown', async () => {
    const t = await open();
    await t.settle();
    t.calls();
    t.f.componentInstance.flipAll();
    await t.settle();
    expect(t.summaries()).toBe(1);
    expect(t.calls()).toEqual([]);
  });
});
