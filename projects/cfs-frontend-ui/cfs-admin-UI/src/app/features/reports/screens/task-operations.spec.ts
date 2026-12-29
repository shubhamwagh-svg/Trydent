import { TestBed } from '@angular/core/testing';
import { Subject, of, throwError } from 'rxjs';
import { LiveRefreshService } from 'app/core/services/live-refresh.service';
import { TaskApi, TaskQuery, mapTask } from 'app/features/tasks/task-api';
import { TaskOperationsComponent } from './task-operations.component';

const at = (d: number, h: number) => new Date(2026, 11, d, h).toISOString();
const dto = (id: string, status: string, o: object = {}) => ({ id, type: 'DROP', priority: 'HIGH', status, containerNo: 'C' + id, source: 'GATE', destination: 'A-1-A-G', operatorName: 'Asha', createdAt: at(1, 1), ...o });

/** A server that filters and pages like GET /tasks?view=latest. `db` is newest first. */
function setup(db: any[]) {
  const listPage = vi.fn((q: TaskQuery) => {
    const hit = db.filter((t) => (!q.status || t.status === q.status) && (!q.type || t.type === q.type) && (!q.q || JSON.stringify(t).includes(q.q)));
    const size = q.pageSize!;
    return of({ items: hit.slice((q.page! - 1) * size, q.page! * size).map(mapTask), total: hit.length });
  });
  const summary = vi.fn(() => of({ byStatus: db.reduce((c, t) => ({ ...c, [t.status]: (c[t.status] ?? 0) + 1 }), {}) }));
  const listTasks = vi.fn((q: TaskQuery) => of(db.filter((t) => !q.status || t.status === q.status).map(mapTask)));
  const live = new Subject<any>();
  TestBed.configureTestingModule({
    providers: [{ provide: TaskApi, useValue: { listPage, summary, listTasks } }, { provide: LiveRefreshService, useValue: { watch: () => live } }],
  });
  const f = TestBed.createComponent(TaskOperationsComponent);
  const settle = () => (f.detectChanges(), vi.advanceTimersByTime(400), f.detectChanges());
  settle();
  const el = f.nativeElement as HTMLElement;
  const tabs = [...el.querySelectorAll<HTMLButtonElement>('[role=tab]')];
  const ids = () => (settle(), f.componentInstance.lines().map((l) => l.t.id));
  return { c: f.componentInstance, tabs, ids, settle, listPage, summary, listTasks, live };
}
const many = (n: number, status: string, p: string) => Array.from({ length: n }, (_, i) => dto(p + i, status));

describe('Reports > Task Operations', () => {
  beforeEach(() => void vi.useFakeTimers());
  afterEach(() => void vi.useRealTimers());

  it('reads one page of 30 and the counts, nothing else', () => {
    const { c, tabs, ids, listPage, summary, listTasks } = setup([...many(50, 'COMPLETED', 'c'), ...many(5, 'UNASSIGNED', 'u')]);
    expect(listPage).toHaveBeenCalledTimes(1);
    expect(listPage.mock.calls[0][0]).toMatchObject({ view: 'latest', page: 1, pageSize: 30 });
    expect(summary).toHaveBeenCalledTimes(1);
    expect(listTasks).not.toHaveBeenCalled();
    expect(tabs.map((t) => /\((.*)\)/.exec(t.textContent!)![1])).toEqual(['55', '5', '0', '0', '50']);
    c.page.set(2);
    expect(ids().length).toBe(25);
    c.pageSize.set(50);
    c.page.set(1);
    expect(ids().length).toBe(50);
    tabs[1].click();
    expect(ids()).toEqual(['u0', 'u1', 'u2', 'u3', 'u4']);
    expect(listPage.mock.calls.at(-1)![0]).toMatchObject({ status: 'UNASSIGNED', page: 1, pageSize: 50 });
    expect(summary).toHaveBeenCalledTimes(1); // paging and tabs reuse the counts
  });

  it('lists the last changed task first, so a task just completed is on top', () => {
    const { listPage } = setup(many(3, 'COMPLETED', 'c'));
    expect(listPage.mock.calls[0][0].sort).toBe('-updatedAt');
  });

  it('In Progress pages run through its statuses with no row lost or repeated', () => {
    const { c, tabs, ids } = setup([...many(45, 'ASSIGNED', 'a'), ...many(20, 'IN_PROGRESS', 'p'), ...many(33, 'WAITING', 'w'), ...many(9, 'UNASSIGNED', 'u')]);
    tabs[2].click();
    expect(tabs[2].textContent).toContain('In Progress (98)');
    const seen: string[] = [];
    for (let p = 1; p <= 4; p++) {
      c.page.set(p);
      seen.push(...ids());
    }
    expect(seen.length).toBe(98);
    expect(new Set(seen).size).toBe(98);
    expect(seen.some((x) => x.startsWith('u'))).toBe(false);
  });

  it('search is done by the server and the tab counts follow it', () => {
    const { c, ids } = setup([dto('1', 'UNASSIGNED', { operatorName: 'Ravi' }), dto('2', 'COMPLETED'), dto('3', 'COMPLETED', { operatorName: 'Ravi' })]);
    c.q.set('Ravi');
    expect(ids()).toEqual(['1', '3']);
    expect(c.count('completed')).toBe(1);
  });

  it('a created date and time range stops reading at its start', () => {
    const db = [dto('late', 'COMPLETED', { createdAt: at(10, 20) }), dto('hit', 'ASSIGNED', { createdAt: at(10, 12) }), dto('early', 'UNASSIGNED', { createdAt: at(9, 8) }), ...many(500, 'COMPLETED', 'old')];
    const { c, ids, listPage } = setup(db);
    listPage.mockClear();
    c.from.set('2026-12-09');
    c.to.set('2026-12-10');
    expect(ids()).toEqual(['late', 'hit', 'early']);
    expect(listPage).toHaveBeenCalledTimes(1); // the first 100 already reach past the start
    c.timeFrom.set('09:00');
    c.timeTo.set('18:00');
    expect(ids()).toEqual(['hit']);
    expect(c.count('assigned')).toBe(1);
    expect(c.count('completed')).toBe(0);
  });

  it('a task event reloads the page; the 30 s timer does not', () => {
    const { live, settle, listPage } = setup(many(3, 'UNASSIGNED', 'u'));
    live.next({ timer: true });
    settle();
    expect(listPage).toHaveBeenCalledTimes(1);
    live.next({ timer: false });
    settle();
    expect(listPage).toHaveBeenCalledTimes(2);
  });

  it('a failed call shows an error and the next one recovers', () => {
    const { c, ids, listPage, settle } = setup(many(3, 'UNASSIGNED', 'u'));
    listPage.mockReturnValueOnce(throwError(() => ({ status: 500 })));
    c.refresh();
    settle();
    expect(c.error()).not.toBe('');
    c.refresh();
    expect(ids().length).toBe(3);
    expect(c.error()).toBe('');
  });

  it('exports every task of the open tab, not only the page', async () => {
    const { c, tabs, settle } = setup([...many(40, 'UNASSIGNED', 'u'), ...many(2, 'COMPLETED', 'c')]);
    let blob: Blob | undefined;
    URL.createObjectURL = (b: Blob | MediaSource) => ((blob = b as Blob), 'blob:x');
    URL.revokeObjectURL = () => undefined;
    HTMLAnchorElement.prototype.click = () => undefined;
    (tabs[1] as any).dispatchEvent(new Event('click'));
    settle();
    c.export('csv');
    vi.useRealTimers();
    const text = await blob!.text();
    expect(text).toContain('"Cu39"');
    expect(text).not.toContain('"Cc0"');
    expect(c.exporting()).toBe(false);
  });
});
