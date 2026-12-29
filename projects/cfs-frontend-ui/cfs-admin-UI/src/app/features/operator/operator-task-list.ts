import { Injectable, computed, effect, inject, signal, untracked } from '@angular/core';
import { Observable, Subscription, catchError, forkJoin, map, of, switchMap } from 'rxjs';
import { Task, TaskStore, TStatus, apiError, orderChain } from 'app/features/tasks/task-store';
import { OperatorTaskCounts, TaskApi, TaskQuery, statusOut } from 'app/features/tasks/task-api';
import { AuthService } from 'core/services/auth/auth.service';

/** What the Tasks screen shows: a tab, its search text and filters, and the page. */
export interface TaskView {
  tab: 'assigned' | 'unassigned' | 'completed' | 'all' | 'review';
  text: string; priority: string; status: string; type: string;
  page: number; pageSize: number;
}
/** Tasks taken and not finished. Failed ones show in the Assigned tab too. */
const TAKEN: TStatus[] = ['Assigned', 'In Progress', 'Arrived at Pickup', 'Pickup Done', 'Waiting', 'On Hold', 'Failed'];
/** Main task's status per tab (used to reject impossible Status dropdown combinations before sending a request). */
const TAB_STATUSES: Record<TaskView['tab'], TStatus[]> = {
  assigned: TAKEN,
  unassigned: ['Unassigned', 'Waiting'],
  completed: ['Completed'],
  all: ['Unassigned', ...TAKEN, 'Completed'],
  review: ['Review'],
};
const EVERY: TStatus[] = ['Unassigned', ...TAKEN, 'Review', 'Completed'];

/**
 * GET /tasks query for a Stacker Operator tab view.
 * Sends `tab=` so the backend applies ownership, cascading grouping, tab rules, and accurate `totalCount`
 * directly — no client-side post-filtering needed.
 */
export function viewQuery(v: TaskView, _me?: Pick<TaskQuery, 'q' | 'operatorId' | 'mine'>): TaskQuery | undefined {
  const text = v.text.trim();
  const allowed = text && v.tab !== 'review' ? EVERY : TAB_STATUSES[v.tab];
  if (v.status && !allowed.includes(v.status as TStatus)) return undefined;
  const mineOnly = !text && (v.tab === 'assigned' || v.tab === 'completed' || v.tab === 'review');
  return {
    tab: v.tab,
    ...(mineOnly ? { mine: true } : {}),
    ...(text ? { q: text } : {}),
    ...(v.status ? { status: statusOut(v.status as TStatus) } : {}),
    priority: v.priority.toUpperCase() || undefined,
    type: v.type.toUpperCase() || undefined,
    sort: '-updatedAt',
    page: v.page,
    pageSize: v.pageSize,
  };
}

interface Part { at: number; rows: Task[] }
const NONE: Part = { at: 0, rows: [] };
const EMPTY_COUNTS: OperatorTaskCounts = { all: 0, assigned: 0, unassigned: 0, completed: 0, review: 0 };

/**
 * The Stacker Operator's tasks and Home counts, fully backend-driven:
 * - Home screen: **1 lightweight call** (`GET /api/operators/me/task-counts`) — no task list loaded.
 * - Tasks screen: **1 paged call** (`GET /api/tasks?tab=...&page=N&pageSize=10`) with grouping & filtering done server-side.
 * - Open task: `GET /api/tasks/{id}`.
 */
@Injectable({ providedIn: 'root' })
export class OperatorTaskList {
  private readonly api = inject(TaskApi);
  private readonly auth = inject(AuthService);
  private readonly store = inject(TaskStore);

  /** Set by the operator layout: nothing loads outside the module. */
  readonly active = signal(false);
  readonly home = signal(false);
  readonly view = signal<TaskView | null>(null, { equal: (a, b) => JSON.stringify(a) === JSON.stringify(b) });
  readonly error = signal('');
  /** This operator's counts/open tasks have loaded (or failed to). */
  readonly ready = signal(false);
  private readonly busy = signal(0);
  readonly loading = computed(() => this.busy() > 0 || (this.active() && !this.ready()));

  private readonly mine = signal<Part>(NONE);
  private readonly page = signal<Part>(NONE);
  private readonly opened = signal<Part>(NONE);
  readonly mineRows = computed(() => this.mine().rows);
  readonly pageRows = computed(() => this.page().rows);
  readonly pageTotal = signal(0);
  readonly totals = signal<OperatorTaskCounts>({ ...EMPTY_COUNTS });
  readonly totalsLoaded = signal(false);

  /** Every task known now, Sub tasks on their own too; the part that loaded last wins. */
  readonly latest = computed<Task[]>(() => {
    const byId = new Map<string, Task>();
    for (const p of [this.mine(), this.page(), this.opened()].sort((a, b) => a.at - b.at))
      for (const t of p.rows.flatMap((m) => [...(m.subTasks ?? []), m])) byId.set(t.id, t);
    return [...byId.values()];
  });

  private at = 0;
  private openId = '';
  private pageKey = '';
  private readonly again = signal(0);
  private readonly subs: Record<string, Subscription | undefined> = {};

  constructor() {
    const on = () => (this.again(), this.store.changed(), this.active());
    let lastMineTrigger = '';
    // Home loads counts only. Assigned open tasks load with pageSize=10 once per refresh/change/user,
    // and reuse loadPage()'s response when already viewing unfiltered Assigned page 1 (zero duplicate calls).
    effect(() => {
      const user = this.auth.userName();
      const active = on();
      const home = this.home();
      if (!active || home) return;
      const trigger = `${user}|${this.again()}|${this.store.changed()}`;
      if (trigger === lastMineTrigger) return;
      const v = untracked(() => this.view());
      const reusingAssigned = !!v && v.tab === 'assigned' && v.page === 1 && !v.text.trim() && !v.status && !v.priority && !v.type;
      lastMineTrigger = trigger;
      if (!reusingAssigned) untracked(() => this.loadMine());
    });
    effect(() => { const v = this.view(); this.auth.userName(); if (on()) untracked(() => this.loadPage(v)); });
    let lastTotalsTrigger = '';
    effect(() => {
      const user = this.auth.userName();
      const active = on();
      const needsTotals = this.home() || !!this.view();
      if (!active) { lastTotalsTrigger = ''; return; }
      if (!needsTotals) return;
      const trigger = `${user}|${this.again()}|${this.store.changed()}`;
      if (trigger === lastTotalsTrigger) return;
      lastTotalsTrigger = trigger;
      untracked(() => this.loadTotals());
    });
    effect(() => { if (on()) untracked(() => this.loadOpened()); });
  }

  refresh(): void {
    this.again.update((n) => n + 1);
  }

  /** The task on screen ('' for none): shows the task & its full cascading chain instantly from memory, then refreshes quietly if needed. */
  open(id: string): void {
    if (id === this.openId) return;
    this.openId = id;
    const known = this.latest();
    const row = known.find((m) => m.subTasks?.some((s) => s.id === id)) ?? known.find((t) => t.id === id);
    if (row) this.opened.set({ at: ++this.at, rows: [row] });
    else this.opened.set({ at: ++this.at, rows: [] });
    if (!this.active() || !id) return;
    // Skip blocking network re-fetch when the whole cascading group (Main + subTasks) is already in memory.
    const hasFullChain = !!row && (!!row.subTasks?.length || !row.groupId);
    if (hasFullChain) this.refreshOpenedQuietly(id);
    else this.loadOpened();
  }

  /** Newest task of the containers matching `no` (the last moved ones when empty). */
  findContainers(no: string, max: number): Observable<Task[]> {
    return this.api.listPage({ view: 'latest', containerNo: no || undefined, sort: '-updatedAt', page: 1, pageSize: max }).pipe(map((r) => r.items), catchError(() => of([])));
  }

  /** Runs one part's call; a newer call of the same part replaces it. */
  private run<T>(part: string, call: Observable<T>, done: (v: T) => void, failed?: () => void): void {
    this.subs[part]?.unsubscribe();
    this.busy.update((n) => n + 1);
    const sub = call.subscribe({
      next: (v) => (this.error.set(''), done(v)),
      error: (e) => (this.error.set(apiError(e, 'Unable to load tasks.')), failed?.()),
    });
    sub.add(() => this.busy.update((n) => n - 1));
    this.subs[part] = sub;
  }

  private loadMine(): void {
    this.run('mine', this.api.listPage({ tab: 'assigned', mine: true, sort: '-updatedAt', page: 1, pageSize: 10 }),
      (r) => (this.mine.set({ at: ++this.at, rows: r.items }), this.ready.set(true)), () => this.ready.set(true));
  }

  private loadPage(v: TaskView | null): void {
    const key = v ? JSON.stringify({ ...v, page: 0 }) : '';
    if (key !== this.pageKey && v) (this.page.set(NONE), this.pageTotal.set(0));
    const left = !v && !this.pageKey;
    this.pageKey = key;
    if (!v) {
      this.subs['page']?.unsubscribe();
      return left ? this.page.set(NONE) : undefined;
    }
    const q = viewQuery(v);
    const reuseAsMine = v.tab === 'assigned' && v.page === 1 && !v.text.trim() && !v.status && !v.priority && !v.type;
    // Backend handles grouping (subTasks included), ownership, tab rules, and totalCount directly — no post-filtering or group lookups.
    this.run('page', q ? this.api.listPage(q) : of({ items: [] as Task[], total: 0 }),
      (r) => {
        const at = ++this.at;
        this.page.set({ at, rows: r.items });
        this.pageTotal.set(r.total);
        if (reuseAsMine) {
          this.mine.set({ at, rows: r.items });
          this.ready.set(true);
        }
      }, () => { if (reuseAsMine) this.ready.set(true); });
  }

  /** Single lightweight call for Home KPI cards & Tasks tab counts (`GET /api/operators/me/task-counts`). */
  private loadTotals(): void {
    this.run('totals', this.api.operatorTaskCounts(),
      (t) => (this.totals.set(t), this.totalsLoaded.set(true), this.ready.set(true)), () => this.ready.set(true));
  }

  private loadOpened(): void {
    const id = this.openId;
    this.subs['open']?.unsubscribe();
    if (!id) return;
    this.run('open', this.api.getTask(id).pipe(switchMap((t) => {
      const cachedMain = t.groupId ? this.latest().find((m) => m.groupId === t.groupId && m.subTasks?.length) : undefined;
      if (cachedMain) return of([cachedMain, t]);
      return this.withMains([t]).pipe(map((rows) => [...rows.filter((x) => x.id !== t.id), t]));
    })), (rows) => this.opened.set({ at: ++this.at, rows }));
  }

  /** Background refresh for an already-loaded step without setting busy/loading spinner. */
  private refreshOpenedQuietly(id: string): void {
    this.subs['open']?.unsubscribe();
    this.subs['open'] = this.api.getTask(id).pipe(catchError(() => of(null))).subscribe((t) => {
      if (!t || this.openId !== id) return;
      const existing = this.opened().rows;
      const merged = existing.map((r) => {
        if (r.id === t.id) return { ...r, ...t, subTasks: t.subTasks?.length ? t.subTasks : r.subTasks };
        if (r.subTasks?.some((s) => s.id === t.id)) {
          return { ...r, subTasks: r.subTasks.map((s) => (s.id === t.id ? { ...s, ...t } : s)) };
        }
        return r;
      });
      this.opened.set({ at: ++this.at, rows: merged.length ? merged : [t] });
    });
  }

  /** Only used when GET /tasks/{id} returns a Sub task without its parent Main and subTasks attached. */
  private withMains(rows: Task[]): Observable<Task[]> {
    const inside = new Set(rows.flatMap((t) => t.subTasks?.map((s) => s.id) ?? []));
    const alone = rows.filter((t) => t.groupId && !t.subTasks?.length && !inside.has(t.id));
    const groups = [...new Set(alone.map((t) => t.groupId!))];
    if (!groups.length) return of(rows.filter((t) => !inside.has(t.id)));
    return forkJoin(groups.map((g) => this.api.group(g).pipe(catchError(() => of([] as Task[]))))).pipe(map((all) => {
      const mainOf = new Map(groups.map((g, i) => {
        const main = all[i].length > 1 ? orderChain(all[i]).at(-1) : undefined;
        return [g, main && { ...main, subTasks: all[i].filter((x) => x.id !== main.id) }] as const;
      }));
      const out = rows.filter((t) => !inside.has(t.id)).map((t) => (alone.includes(t) ? (mainOf.get(t.groupId!) ?? t) : t));
      return [...new Map(out.map((t) => [t.id, t])).values()];
    }));
  }
}
