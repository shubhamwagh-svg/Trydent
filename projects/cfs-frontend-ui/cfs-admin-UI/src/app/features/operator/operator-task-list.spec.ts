import { TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { Task, TaskStore } from 'app/features/tasks/task-store';
import { OperatorTaskCounts, TaskApi, TaskQuery } from 'app/features/tasks/task-api';
import { AuthService } from 'core/services/auth/auth.service';
import { OperatorTaskList, TaskView } from './operator-task-list';

const t = (id: string, extra: Partial<Task> = {}): Task => ({ id, status: 'Assigned', operator: 'Ravi', container: id, ...extra }) as Task;
const view = (v: Partial<TaskView> = {}): TaskView => ({ tab: 'all', text: '', priority: '', status: '', type: '', page: 1, pageSize: 10, ...v });

function setup(answer: (q: TaskQuery) => Task[], group: Task[] = [], counts: OperatorTaskCounts = { all: 26, assigned: 4, unassigned: 8, completed: 12, review: 2, alerts: 1 }) {
  const listPage = vi.fn((q: TaskQuery) => {
    const items = answer(q);
    return of({ items, total: items.length });
  });
  const operatorTaskCounts = vi.fn(() => of(counts));
  const getTask = vi.fn((id: string) => of(group.find((x) => x.id === id) ?? t(id)));
  const groupFn = vi.fn(() => of(group));
  const changed = signal(0);
  TestBed.configureTestingModule({
    providers: [
      { provide: TaskApi, useValue: { listPage, operatorTaskCounts, getTask, group: groupFn } },
      { provide: TaskStore, useValue: { changed } },
      { provide: AuthService, useValue: { userName: signal('Ravi'), getUserId: () => 'u1' } },
    ],
  });
  const list = TestBed.inject(OperatorTaskList);
  const calls = () => {
    TestBed.flushEffects();
    const c = listPage.mock.calls.map(([q]) => `${q.tab ?? '-'}:${q.page}/${q.pageSize}`);
    listPage.mockClear();
    return c;
  };
  const countCalls = () => {
    const n = operatorTaskCounts.mock.calls.length;
    operatorTaskCounts.mockClear();
    return n;
  };
  return { list, calls, countCalls, changed, getTask, groupFn };
}

describe('OperatorTaskList: backend-driven counts and tab queries', () => {
  it('nothing outside module; Home calls only GET /operators/me/task-counts; Tasks loads tab= pages directly', () => {
    const { list, calls, countCalls, changed } = setup(() => [t('A')]);
    expect(calls()).toEqual([]);
    expect(countCalls()).toBe(0);

    // Home screen: 1 lightweight call to task-counts, NO /tasks list load!
    list.home.set(true);
    list.active.set(true);
    expect(calls()).toEqual([]);
    expect(countCalls()).toBe(1);
    expect(list.totals()).toEqual({ all: 26, assigned: 4, unassigned: 8, completed: 12, review: 2, alerts: 1 });

    // Switching to Tasks screen loads the requested tab page directly (+ assigned open list with pageSize=10)
    // and reuses the already-loaded task-counts (0 extra count calls).
    list.home.set(false);
    list.view.set(view({ tab: 'all' }));
    expect(calls().sort()).toEqual(['all:1/10', 'assigned:1/10']);
    expect(countCalls()).toBe(0);

    list.view.set(view({ tab: 'completed', page: 2 }));
    expect(calls()).toEqual(['completed:2/10']);
    expect(countCalls()).toBe(0);

    // Viewing Assigned page 1 reuses that single pageSize=10 request (no duplicate call!)
    list.view.set(view({ tab: 'assigned', page: 1 }));
    expect(calls()).toEqual(['assigned:1/10']);
    expect(countCalls()).toBe(0);

    // A task update refreshes both the active tab and task-counts once.
    changed.set(1);
    expect(calls()).toEqual(['assigned:1/10']);
    expect(countCalls()).toBe(1);

    list.view.set(null);
    list.active.set(false);
    changed.set(2);
    expect(calls()).toEqual([]);
    expect(countCalls()).toBe(0);
  });

  it('a finished task does not linger as open once the Tasks screen is left', () => {
    let status: Task['status'] = 'Assigned';
    const { list, calls, changed } = setup((q) => (q.tab === 'assigned' && status === 'Completed' ? [] : [t('A', { status })]));
    list.active.set(true);
    list.view.set(view());
    calls();
    list.view.set(null);
    calls();
    expect(list.latest().map((x) => x.id)).toEqual(['A']);
    status = 'Completed';
    changed.set(1);
    calls();
    expect(list.latest()).toEqual([]);
  });

  it('does not issue follow-up GET /tasks/groups calls when paging tasks (backend groups subTasks)', () => {
    const s1 = t('S1', { groupId: 'G' });
    const main = t('M', { groupId: 'G', subTasks: [s1] });
    const { list, calls, groupFn } = setup((q) => (q.q === 'S1' ? [main] : []), [s1, main]);
    list.active.set(true);
    list.view.set(view({ text: 'S1' }));
    calls();
    expect(groupFn).not.toHaveBeenCalled();
    expect(list.pageRows().map((x) => [x.id, x.subTasks?.length])).toEqual([['M', 1]]);
  });

  it('opening a step without subTasks still fetches its parent group for the execution header', () => {
    const s1 = t('S1', { groupId: 'G', status: 'Completed' });
    const s2 = t('S2', { groupId: 'G', dependsOn: ['S1'] });
    const main = t('M', { groupId: 'G', dependsOn: ['S2'] });
    const { list, calls, getTask } = setup(() => [], [s1, s2, main]);
    list.open('S2');
    list.active.set(true);
    calls();
    expect(getTask).toHaveBeenCalledWith('S2');
    expect(list.latest().map((x) => x.id).sort()).toEqual(['M', 'S1', 'S2']);
    expect(list.latest().find((x) => x.id === 'M')!.subTasks!.map((x) => x.id)).toEqual(['S1', 'S2']);
  });
});
