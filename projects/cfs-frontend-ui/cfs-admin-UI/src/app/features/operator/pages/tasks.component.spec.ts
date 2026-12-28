import { Signal, computed, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { Task } from 'app/features/tasks/task-store';
import { OperatorStore, tabCounts, tabTasks } from '../operator.store';
import { TasksComponent } from './tasks.component';
import { TaskView, viewQuery } from '../operator-task-list';
import { OperatorPrefs } from '../operator-prefs';
import { setActiveTask } from '../active-task';

const task = (id: string, status: Task['status'], operator = 'Unassigned', extra: Partial<Task> = {}): Task =>
  ({ id, type: 'Rehandle', priority: 'Medium', status, container: id + 'C', source: 'A-1-A', dest: 'B-1-B', equipment: '', operator, due: 0, sla: 'On Track', created: 0, site: '', ...extra }) as Task;

/** GET /tasks shape: the linked Main task carries its Subs, and the Subs are also listed on their own. */
/** Stands in for the server: `rows` is the page it sent. */
const listOf = (rows: Signal<Task[]>) => ({
  mineRows: rows, pageRows: rows, ready: signal(true), loading: signal(false), view: signal<TaskView | null>(null),
  pageTotal: signal(0),
});
const server = () => TestBed.inject(OperatorStore).list as unknown as ReturnType<typeof listOf>;

function setup(tab?: string) {
  const sub1 = task('TSK-001013', 'Unassigned');
  const sub2 = task('TSK-001014', 'Waiting', 'Ravi');
  const tasks = signal<Task[]>([
    task('TSK-001015', 'Waiting', 'Ravi', { type: 'Pickup', subTasks: [sub1, sub2] }),
    sub2,
    sub1,
    task('TSK-001012', 'Unassigned'),
    task('TSK-001008', 'Completed', 'Ravi'),
    task('TSK-001007', 'Assigned', 'Someone Else'),
  ]);
  const canOpen = (t: Task) => t.status === 'Unassigned' || t.operator === 'Ravi';
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      { provide: ActivatedRoute, useValue: { queryParamMap: of(convertToParamMap(tab ? { tab } : {})) } },
      { provide: OperatorStore, useValue: { tasks, list: listOf(tasks), task: (id: string) => tasks().find((x) => x.id === id), myTasks: computed(() => tasks().filter(canOpen)), canOpen, mine: (t: Task) => t.operator === 'Ravi', deny: () => true, waitingFor: () => undefined, finishFirst: () => undefined, stepName: (x: Task) => x.id, taskNo: (x: Task) => (['TSK-001013', 'TSK-001014'].includes(x.id) ? 'TSK-001015' : x.id), loading: signal(false), refresh: () => {}, start: () => {}, key: () => 'u1' } },
    ],
  });
  const f = TestBed.createComponent(TasksComponent);
  f.detectChanges();
  return f;
}

const countsOf = (c: TasksComponent) => tabCounts(c.s.tasks(), c.s.myTasks());

describe('Stacker operator task tabs', () => {
  it('shows tab titles and displays counts from GET /operators/me/task-counts once loaded', () => {
    const f = setup();
    const titles = Array.from((f.nativeElement as HTMLElement).querySelectorAll('[role=tab]')).map((t) => {
      const icon = t.querySelector('.material-icons')?.textContent ?? '';
      const cnt = t.querySelector('[data-tab-count]')?.textContent ?? '';
      return t.textContent!.replace(icon, '').replace(cnt, '').trim();
    });
    expect(titles).toEqual(['Assigned', 'Unassigned', 'Completed', 'All Tasks', 'In Review']);
    expect((f.nativeElement as HTMLElement).querySelectorAll('[data-tab-count]').length).toBe(0);

    TestBed.resetTestingModule();
    const rows = signal<Task[]>([]);
    const totals = signal({ all: 26, assigned: 4, unassigned: 8, completed: 12, review: 2 });
    const totalsLoaded = signal(true);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { queryParamMap: of(convertToParamMap({ tab: 'assigned' })) } },
        { provide: OperatorStore, useValue: { tasks: rows, list: { ...listOf(rows), totals, totalsLoaded }, task: () => undefined, myTasks: rows, canOpen: () => true, mine: () => true, deny: () => true, waitingFor: () => undefined, stepName: (x: Task) => x.id, taskNo: (x: Task) => x.id, loading: signal(false), refresh: () => {}, start: () => {}, key: () => 'u1' } },
      ],
    });
    const f2 = TestBed.createComponent(TasksComponent);
    f2.detectChanges();
    const counts = Array.from((f2.nativeElement as HTMLElement).querySelectorAll('[data-tab-count]')).map((el) => el.textContent?.trim());
    expect(counts).toEqual(['4', '8', '12', '26', '2']);
  });

  it('counts a cascading task (Main + Subs) as ONE task in every tab (pure helper)', () => {
    const f = setup();
    const c = f.componentInstance;
    // Assigned: the cascading group = 1. Unassigned: the group (its Unassigned Sub brings it) + TSK-001012 = 2.
    // Completed: TSK-001008. All: group + 012 + 008 + 007 = 4 (not 6 rows).
    expect(countsOf(c)).toEqual({ assigned: 1, unassigned: 2, completed: 1, all: 4, review: 0 });
  });

  it('a task in review shows only in the Review tab; a cascading task with steps left also stays in All', () => {
    const s1 = task('S1', 'Review', 'Ravi');
    const all = [task('R', 'Review', 'Ravi'), task('A', 'Assigned', 'Ravi'), task('M', 'Waiting', 'Ravi', { subTasks: [s1] }), s1];
    const ids = (tab: 'assigned' | 'unassigned' | 'completed' | 'all' | 'review') => tabTasks(all, all, tab).map((t) => t.id);
    expect(ids('review')).toEqual(['R', 'S1']);
    expect(ids('all')).toEqual(['A', 'M']);
    expect(ids('assigned')).toEqual(['A', 'M']);
    expect([ids('unassigned'), ids('completed')]).toEqual([[], []]);
  });

  it('asks the server for page 1 with 10 rows; the pager, the page size and a search each ask for one page', () => {
    vi.useFakeTimers();
    const f = setup('all');
    const c = f.componentInstance;
    const asked = () => (f.detectChanges(), [server().view()!.tab, server().view()!.text, server().view()!.page, server().view()!.pageSize]);
    expect(asked()).toEqual(['all', '', 1, 10]);
    server().pageTotal.set(23);
    c.wantedPage.set(3);
    expect(asked()).toEqual(['all', '', 3, 10]);
    server().pageTotal.set(12); // the list became shorter: its last page
    f.detectChanges();
    expect(asked()).toEqual(['all', '', 2, 10]);
    c.search.set('B1');
    expect(asked()).toEqual(['all', '', 2, 10]); // still typing
    vi.advanceTimersByTime(300);
    expect(asked()).toEqual(['all', 'B1', 1, 10]);
    c.pageSize.set(50);
    expect(asked()).toEqual(['all', 'B1', 1, 50]);
    f.destroy();
    expect(server().view()).toBeNull();
    vi.useRealTimers();
  });

  it('each tab is one server query using backend tab= filtering', () => {
    const q = (v: Partial<TaskView>) => viewQuery({ tab: 'all', text: '', priority: '', status: '', type: '', page: 2, pageSize: 10, ...v });
    expect(q({ tab: 'completed' })).toEqual({ tab: 'completed', mine: true, priority: undefined, type: undefined, sort: '-updatedAt', page: 2, pageSize: 10 });
    expect(q({ tab: 'unassigned' })).toMatchObject({ tab: 'unassigned', page: 2, pageSize: 10 });
    expect(q({ tab: 'unassigned' })!.mine).toBeUndefined();
    expect(q({ tab: 'review' })).toMatchObject({ tab: 'review', mine: true, page: 2, pageSize: 10 });
    expect(q({ tab: 'assigned', status: 'On Hold', priority: 'High' })).toMatchObject({ tab: 'assigned', mine: true, status: 'ON_HOLD', priority: 'HIGH' });
    expect(q({ tab: 'assigned', status: 'Completed' })).toBeUndefined(); // nothing can match: no call
    expect(q({ tab: 'assigned', text: '002812' })).toMatchObject({ tab: 'assigned', q: '002812' });
  });

  it('Assigned tab shows only this operator\'s assigned/started open tasks (never others, unassigned, or completed)', () => {
    const c = setup('assigned').componentInstance;
    expect(c.lines().map((l) => l.t.id)).toEqual(['TSK-001015']); // excludes TSK-001007 (Someone Else), TSK-001012 (Unassigned), TSK-001008 (Completed)
  });

  it('opens Assigned when there are assigned tasks, else Unassigned', () => {
    expect(setup().componentInstance.tab()).toBe('assigned');
  });

  it('first column: Start when not started yet, Resume when started and left in between', () => {
    const c = setup().componentInstance;
    expect(c.go(task('A', 'Unassigned'))).toBe('Start');
    expect(c.go(task('B', 'Assigned', 'Ravi'))).toBe('Start');
    setActiveTask('u1', 'B'); // Start pressed on B, then back / logout: still Assigned, now Resume
    expect(c.go(task('B', 'Assigned', 'Ravi'))).toBe('Resume');
    expect(c.go(task('B2', 'Assigned', 'Ravi'))).toBe('Start');
    setActiveTask('u1', null);
    expect(c.go(task('C', 'In Progress', 'Ravi'))).toBe('Resume');
    expect(c.go(task('D', 'Pickup Done', 'Ravi'))).toBe('Resume');
    expect(c.go(task('E', 'Completed', 'Ravi'))).toBe('');
    expect(c.go(task('F', 'Assigned', 'Someone Else'))).toBe('');
    TestBed.resetTestingModule();
    const f = setup('unassigned');
    // The unassigned TSK-001012 row: Start comes first, before the Task ID.
    const row = Array.from((f.nativeElement as HTMLElement).querySelectorAll('tbody tr.trow')).find((r) => r.textContent?.includes('TSK-001012'))!;
    expect(row.querySelector('td')?.textContent).toContain('Start');
  });

  it('renders backend-filtered pageRows as one row per cascading task: Sub[N] + Main when more than 1 sub, Sub 1 → Main when 1 sub', () => {
    const s1 = task('TSK-001013', 'Unassigned');
    const s2 = task('TSK-001014', 'In Progress', 'Ravi', { dependsOn: ['TSK-001013'] });
    const main = task('TSK-001015', 'Waiting', 'Ravi', { type: 'Pickup', dependsOn: ['TSK-001014'], subTasks: [s1, s2] });
    const oneSub = task('TSK-001019', 'Assigned', 'Ravi');
    const mainOne = task('TSK-001020', 'Waiting', 'Ravi', { type: 'Pickup', dependsOn: ['TSK-001019'], subTasks: [oneSub] });
    const rows = signal<Task[]>([main, mainOne, task('TSK-001012', 'Unassigned')]);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { queryParamMap: of(convertToParamMap({ tab: 'unassigned' })) } },
        { provide: OperatorStore, useValue: { tasks: rows, list: listOf(rows), task: (id: string) => rows().find((x) => x.id === id), myTasks: rows, canOpen: () => true, mine: () => true, deny: () => true, waitingFor: () => undefined, finishFirst: () => undefined, stepName: (x: Task) => x.id, taskNo: (x: Task) => (['TSK-001013', 'TSK-001014'].includes(x.id) ? 'TSK-001015' : x.id === 'TSK-001019' ? 'TSK-001020' : x.id), loading: signal(false), refresh: () => {}, start: () => {}, key: () => 'u1' } },
      ],
    });
    const f = TestBed.createComponent(TasksComponent);
    f.detectChanges();
    const c = f.componentInstance;
    expect(c.lines().map((l) => `${l.t.id} ${l.role} ${l.open.id}`)).toEqual(['TSK-001015 Main TSK-001014', 'TSK-001020 Main TSK-001019', 'TSK-001012  TSK-001012']);
    const chains = Array.from((f.nativeElement as HTMLElement).querySelectorAll('.chain-inline')).map((el) => Array.from(el.children).map((ch) => ch.textContent?.trim()).join(' '));
    expect(chains).toEqual(['Sub[2] + Main', 'Sub 1 → Main']);
    expect(c.lines()[0].subGroup?.open.id).toBe('TSK-001014');
    expect(c.lines()[0].subGroup?.state).toBe('active');
  });

  it('a column switched off in Operator Settings leaves the task list; Reset brings it back', () => {
    const f = setup('all');
    const prefs = TestBed.inject(OperatorPrefs);
    const heads = () => Array.from((f.nativeElement as HTMLElement).querySelectorAll('thead th')).map((h) => h.textContent?.trim());
    prefs.set('columns', 'equipment', false);
    f.detectChanges();
    expect(heads()).not.toContain('Equipment');
    prefs.reset();
    f.detectChanges();
    expect(heads()).toContain('Equipment');
  });

  it('Completed renders exactly the grouped completed tasks returned by the backend', () => {
    const allSubs = [task('S3', 'Completed', 'Ravi'), task('S4', 'Completed', 'Ravi')];
    const tasks = signal<Task[]>([
      task('M2', 'Completed', 'Ravi', { subTasks: allSubs }),
    ]);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { queryParamMap: of(convertToParamMap({ tab: 'completed' })) } },
        { provide: OperatorStore, useValue: { tasks, list: listOf(tasks), task: (id: string) => tasks().find((x) => x.id === id), myTasks: tasks, canOpen: () => true, mine: () => true, deny: () => true, waitingFor: () => undefined, finishFirst: () => undefined, stepName: (x: Task) => x.id, taskNo: (x: Task) => (['TSK-001013', 'TSK-001014'].includes(x.id) ? 'TSK-001015' : x.id), loading: signal(false), refresh: () => {}, start: () => {}, key: () => 'u1' } },
      ],
    });
    const f = TestBed.createComponent(TasksComponent);
    f.detectChanges();
    expect(f.componentInstance.lines().map((l) => l.t.id)).toEqual(['M2']);
    expect(f.componentInstance.lines()[0].ids.length).toBe(3);
  });

  it('a cascading task is one block: same colour group, and a click on any of its rows opens the step to work on', () => {
    const s1 = task('TSK-001013', 'Completed', 'Ravi');
    const s2 = task('TSK-001014', 'Assigned', 'Ravi', { dependsOn: ['TSK-001013'] });
    const main = task('TSK-001015', 'Waiting', 'Ravi', { dependsOn: ['TSK-001014'], subTasks: [s1, s2] });
    const tasks = signal<Task[]>([main, s2, s1, task('TSK-001012', 'Unassigned')]);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ActivatedRoute, useValue: { queryParamMap: of(convertToParamMap({ tab: 'all' })) } },
        { provide: OperatorStore, useValue: { tasks, list: listOf(tasks), task: (id: string) => tasks().find((x) => x.id === id), myTasks: tasks, canOpen: () => true, mine: () => true, deny: () => true, waitingFor: () => undefined, finishFirst: () => undefined, stepName: (x: Task) => x.id, taskNo: (x: Task) => (['TSK-001013', 'TSK-001014'].includes(x.id) ? 'TSK-001015' : x.id), loading: signal(false), refresh: () => {}, start: () => {}, key: () => 'u1' } },
      ],
    });
    const f = TestBed.createComponent(TasksComponent);
    f.detectChanges();
    // Group 0 = Main (1 row with +2 Sub); Sub 1 is done, so clicking Start/Resume opens Sub 2 (TSK-001014). TSK-001012 is group 1.
    expect(f.componentInstance.lines().map((l) => `${l.t.id}:${l.gi}:${l.open.id}`)).toEqual([
      'TSK-001015:0:TSK-001014', 'TSK-001012:1:TSK-001012',
    ]);
  });
});

describe('Stacker operator: one task number for a linked task', () => {
  it('shows the Main number for the whole group', () => {
    const f = setup('all');
    const el = f.nativeElement as HTMLElement;
    const ids = [...el.querySelectorAll('tbody tr.trow td.nowrap')].map((td) => td.textContent!.trim());
    expect(ids).toContain('TSK-001015'); // the group's one Main number
    expect(ids.some((x) => x === 'TSK-001013' || x === 'TSK-001014')).toBe(false); // no Sub task rows
  });
});
