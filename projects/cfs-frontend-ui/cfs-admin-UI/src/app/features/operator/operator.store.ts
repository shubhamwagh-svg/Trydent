import { Injectable, computed, effect, inject, signal, untracked } from '@angular/core';
import { Observable, catchError, forkJoin, of, tap, throwError } from 'rxjs';
import { Task, TaskStore, TStatus, apiError, chainOrder, taskLines, taskNo } from 'app/features/tasks/task-store';
import { AuthService } from 'core/services/auth/auth.service';
import { LocalizationService } from 'app/core/services/localization.service';
import { Alert, AlertsApi } from 'app/features/alerts/alerts.api';
import { Scan, SCANS } from './operator.data';
import { activeTask, operatorKey, setActiveTask } from './active-task';
import { OperatorTaskList } from './operator-task-list';
import { OperatorProfileDto, TaskApi } from 'app/features/tasks/task-api';
import { TaskNotifier, ToastKind } from 'app/features/tasks/task-notifier';
import { mapYardEvent } from 'app/features/tasks/pages/yard-events/yard-events.component';

export interface OperatorAlertItem {
  id: string;
  title: string;
  detail: string;
  time: string;
  tone: 'warn' | 'danger';
  level?: string;
  status?: string;
  containerNo?: string;
  location?: string;
  raw?: Alert;
}

export type OpTab = 'assigned' | 'unassigned' | 'completed' | 'all' | 'review';
/** Which tab a task belongs to besides All: Unassigned, Review, Completed, Assigned (any other open status), none if cancelled. */
const bucket = (t: Task): OpTab | '' => (t.status === 'Unassigned' ? 'unassigned' : t.status === 'Completed' ? 'completed' : t.status === 'Review' ? 'review' : t.status === 'Cancelled' ? '' : 'assigned');
/** Tasks of a tab. Assigned / Unassigned / Completed / Review: this operator's own tasks (`mine`); All Tasks: everyone's (`all`), except those
 * in Review, which show in the Review tab only. */
export function tabTasks(all: Task[], mine: Task[], tab: OpTab): Task[] {
  // Review: just the tasks sent there with Complete, one row each, without the other steps of their cascading task.
  if (tab === 'review') return [...new Map(mine.filter((t) => t.status === 'Review').map((t) => [t.id, { ...t, subTasks: undefined }])).values()];
  const list = tab === 'all' ? all : mine.filter((t) => bucket(t) === tab);
  // A cascading Sub task in this tab brings its whole group (Main + Subs, merged rows) so every tab shows the chain
  // the same way; the group is listed once.
  const mainOf = new Map(all.flatMap((m) => (m.subTasks ?? []).map((x) => [x.id, m] as const)));
  const groups = [...new Map(list.map((t) => mainOf.get(t.id) ?? t).map((t) => [t.id, t])).values()];
  const steps = (g: Task) => [g, ...(g.subTasks ?? [])];
  // A cascading task with steps still to do stays in All, its step in Review included; with only Review left it goes.
  if (tab === 'all') return groups.filter((g) => !steps(g).some((x) => x.status === 'Review') || steps(g).some((x) => x.status !== 'Review' && x.status !== 'Completed'));
  // Completed: a cascading task only once its Main and every Sub task are completed.
  return tab === 'completed' ? groups.filter((g) => steps(g).every((x) => x.status === 'Completed')) : groups;
}
/**
 * Tab counts = tasks the tab lists, a cascading task (Main + its Sub tasks) counted as ONE task; the Sub tasks the
 * API also lists on their own are not counted again.
 */
export function tabCounts(all: Task[], mine: Task[]): Record<OpTab, number> {
  const n = (k: OpTab) => taskLines(tabTasks(all, mine, k)).filter((l) => l.span).length;
  return { assigned: n('assigned'), unassigned: n('unassigned'), completed: n('completed'), all: n('all'), review: n('review') };
}

export interface ModalAction {
  label: string;
  tone?: 'primary' | 'danger' | 'ghost' | 'green';
  run?: () => void;
}
export interface Modal {
  icon: string;
  tone: 'info' | 'warn' | 'danger' | 'ok';
  title: string;
  body: string;
  actions: ModalAction[];
}

export const STATUS_ICON: Record<TStatus, string> = {
  Unassigned: 'person_off',
  Assigned: 'pending_actions',
  'In Progress': 'play_circle',
  'Arrived at Pickup': 'place',
  'Pickup Done': 'inventory',
  Waiting: 'lock_clock',
  'On Hold': 'block',
  Review: 'rate_review',
  Completed: 'task_alt',
  Failed: 'error',
  Cancelled: 'cancel',
};
/** Statuses the operator can still work on (or see blocked). */
const OPEN: TStatus[] = ['Unassigned', 'Assigned', 'In Progress', 'Arrived at Pickup', 'Pickup Done', 'Waiting', 'On Hold'];
/** Statuses the operator can start from. */
export const STARTABLE: TStatus[] = ['Unassigned', 'Assigned', 'In Progress', 'Arrived at Pickup', 'Pickup Done'];
/** Statuses once the operator has opened the task, in step order. */
const WORKING: TStatus[] = ['In Progress', 'Arrived at Pickup', 'Pickup Done'];

export const hhmm = (ms?: number): string => (ms ? new Date(ms).toTimeString().slice(0, 5) : '--');
export const stamp = (ms?: number): string => (ms ? new Date(ms).toLocaleString('en-GB', { dateStyle: 'medium', timeStyle: 'short' }) : '--');

/**
 * Operator-side state. Tasks are the main Tasks module's tasks (the same TaskStore and fields), so a task created there
 * shows up here, and starting or completing it here updates it there. Everything else (scans, sync queue, modal) is local.
 */
@Injectable({ providedIn: 'root' })
export class OperatorStore {
  private readonly store = inject(TaskStore);
  /** The tasks this module needs, loaded in small parts (never the whole site's list). */
  readonly list = inject(OperatorTaskList);
  private readonly auth = inject(AuthService);
  /** The tasks loaded now: mine still open, the page on the Tasks screen and the open task; a Main carries its Sub tasks. */
  readonly tasks = computed(() => this.list.latest());
  /** O(N) lookup index built once per tasks change so task(), chainOf(), myTasks and unfinishedChain stay O(1) per item. */
  private readonly taskIndex = computed(() => {
    const latest = this.tasks();
    const byId = new Map<string, Task>();
    const mainOf = new Map<string, Task>();
    for (const t of latest) byId.set(t.id, t);
    for (const m of latest) {
      if (!m.subTasks?.length) continue;
      mainOf.set(m.id, m);
      for (const x of m.subTasks) mainOf.set(x.id, m);
    }
    return { byId, mainOf };
  });
  /** The signed-in user is the operator. */
  readonly name = this.auth.userName;
  /** Key of this operator's remembered unfinished task (survives logout, reopened on the next login). */
  readonly key = (): string => operatorKey(this.auth);
  /** The task is this operator's: assigned to or started by them (matched across AuthService claims AND `/operators/me` profile). */
  mine(t: Task): boolean {
    const p = this.profile();
    const claims = this.auth.userClaims?.() ?? null;
    const norm = (v?: unknown) => (v == null ? '' : String(v).trim().toLowerCase());
    const opName = norm(t.operator);
    const opId = norm(t.operatorId);
    const claimVals = claims
      ? [
          claims['name'],
          claims['unique_name'],
          claims['preferred_username'],
          claims['email'],
          claims['sub'],
          claims['http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name'],
          claims['http://schemas.xmlsoap.org/ws/2005/05/identity/claims/emailaddress'],
          claims['http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier'],
          claims['userId'],
          claims['UserId'],
          claims['user_id'],
          claims['id'],
          claims['Id'],
        ]
      : [];
    const myKeys = new Set(
      [this.name(), this.auth.getUserId(), p?.name, p?.id, p?.badge, p?.email, ...claimVals]
        .map(norm)
        .filter((v) => v && v !== 'user' && v !== 'unassigned'),
    );
    if (opName && opName !== 'unassigned' && myKeys.has(opName)) return true;
    if (opId && myKeys.has(opId)) return true;
    return false;
  }
  /** The whole cascading task (Main + all Sub tasks, latest status) that `t` belongs to; just [t] for a normal task. */
  chainOf(t: Task): Task[] {
    const { byId, mainOf } = this.taskIndex();
    const main = mainOf.get(t.id);
    if (!main) return [t];
    const fresh = (x: Task) => byId.get(x.id) ?? x;
    return [fresh(main), ...(main.subTasks ?? []).map(fresh)];
  }
  /**
   * The earlier step of a cascading task that is not completed yet, so `t` cannot be worked on (only viewed) until it is.
   * Work order: first Sub ... last Sub, then Main. Undefined for a normal task or when every earlier step is done.
   */
  waitingFor(t: Task): Task | undefined {
    const chain = this.chainOf(t);
    if (chain.length < 2) return undefined;
    const order = chainOrder(chain[0]).map((x) => chain.find((y) => y.id === x.id) ?? x);
    return order.slice(0, order.findIndex((x) => x.id === t.id)).find((x) => x.status !== 'Completed');
  }
  /** The steps of `t`'s cascading task after `t` that are not completed yet, in work order (empty for a normal task). */
  stepsAfter(t: Task): Task[] {
    const chain = this.chainOf(t);
    if (chain.length < 2) return [];
    const order = chainOrder(chain[0]).map((x) => chain.find((y) => y.id === x.id) ?? x);
    return order.slice(order.findIndex((x) => x.id === t.id) + 1).filter((x) => x.status !== 'Completed');
  }
  /**
   * A cascading task this operator has started (a step done or in progress) and not finished: it has to be completed,
   * Main included, before any other task can be started. Its remaining steps, in work order; empty when there is none.
   * A chain whose next step is in Review has nothing the operator can do now, so it does not hold up other tasks.
   */
  readonly unfinishedChain = computed(() => {
    for (const m of this.tasks().filter((x) => x.subTasks?.length)) {
      const chain = this.chainOf(m);
      if (!chain.some((x) => this.mine(x))) continue;
      const started = chain.some((x) => x.status === 'Completed' || WORKING.includes(x.status));
      const left = chainOrder(chain[0]).map((x) => chain.find((y) => y.id === x.id) ?? x).filter((x) => x.status !== 'Completed');
      if (started && left.length && left[0].status !== 'Review') return left;
    }
    return [] as Task[];
  });
  /** Set when another task cannot be started yet: the step of the unfinished cascading task to finish first. */
  finishFirst(t: Task): Task | undefined {
    const left = this.unfinishedChain();
    return left.length && !left.some((x) => x.id === t.id) ? left[0] : undefined;
  }
  /** "Sub 1", "Sub 2" ... "Main": a step's name in its cascading task (work order). */
  /** The number shown for `t`: its Main task's number for a step of a linked task (one job, one number). */
  taskNo(t: Task): string {
    const chain = this.chainOf(t);
    return chain.length > 1 ? chain[0].id : taskNo(t, this.tasks());
  }
  stepName(t: Task): string {
    const chain = this.chainOf(t);
    if (chain.length < 2) return t.id;
    const order = chainOrder(chain[0]);
    const i = order.findIndex((x) => x.id === t.id);
    return i === order.length - 1 ? 'Main' : `Sub ${i + 1}`;
  }
  /**
   * Who can open a task: its own operator; an unassigned task anyone can pick up. A cascading task is ONE job for ONE
   * operator: once any of its steps has an operator, every step belongs to that operator only.
   */
  canOpen(t: Task): boolean {
    // A step back at Unassigned (operator cancelled it) is nobody's, even if the server still carries the old name.
    const owner = this.chainOf(t).find((x) => x.status !== 'Unassigned' && x.operator && x.operator !== 'Unassigned');
    if (owner) return this.mine(owner);
    return t.status === 'Unassigned' || this.mine(t);
  }
  /** This operator's tasks: their assigned / completed ones plus the unassigned ones anyone can take. */
  readonly myTasks = computed(() => this.tasks().filter((t) => this.canOpen(t)));
  /** Someone else's task: says so instead of opening it. */
  deny(t: Task): void {
    this.confirm({
      icon: 'lock',
      tone: 'warn',
      title: this.i18n.translate('OPERATOR.DENY_OPEN_TITLE'),
      body: `${t.id} (${t.container}) ${this.i18n.translate('OPERATOR.BELONGS_TO')} ${t.operator || this.i18n.translate('OPERATOR.ANOTHER_OPERATOR')}. ${this.i18n.translate('OPERATOR.ONLY_THAT_OPERATOR')}`,
      actions: [{ label: this.i18n.translate('COMMON.OK') }],
    });
  }
  readonly loading = this.list.loading;
  readonly error = this.list.error;
  readonly scans = signal<Scan[]>([...SCANS]);
  readonly online = signal(true);
  readonly duty = signal<'On Duty' | 'On Break'>('On Duty');
  readonly shiftEnded = signal(false);
  readonly queue = signal({ tasks: 0, scans: 0, failed: 0, lastSync: '--' });
  readonly modal = signal<Modal | null>(null);
  readonly profile = signal<OperatorProfileDto | null>(null);
  readonly profileLoading = signal(false);
  readonly alertsItems = signal<OperatorAlertItem[]>([]);
  readonly alertsLoading = signal(false);
  readonly alertsError = signal('');
  /** Open alerts assigned to the logged-in operator (`GET /alerts?module=operator&operatorId=me&status=open`). */
  get alerts(): OperatorAlertItem[] {
    return this.alertsItems();
  }

  /** Home cards: read straight from GET /api/operators/me/task-counts (cascading groups counted as 1 task by backend). */
  readonly counts = computed(() => {
    const t = this.list.totals();
    return { all: t.all, assigned: t.assigned, unassigned: t.unassigned, completed: t.completed, review: t.review, alerts: t.alerts };
  });
  /** This operator's tasks still to do (open statuses). */
  readonly pending = computed(() => this.myTasks().filter((t) => OPEN.includes(t.status)));

  task(id: string): Task | undefined {
    return this.taskIndex().byId.get(id);
  }
  refresh(): void {
    this.list.refresh();
  }

  constructor() {
    // The remembered unfinished task is forgotten once it is finished / cancelled or given to another operator (here or in
    // the main module). Not on Assigned: right after Start the list still says Assigned until In Progress comes back.
    effect(() => {
      const id = activeTask(this.key());
      const t = id ? this.task(id) : undefined;
      if (t && (['Review', 'Completed', 'Cancelled', 'Failed'].includes(t.status) || !this.canOpen(t))) setActiveTask(this.key(), null);
    });
    // Stacker pick / drop already reported by the yard: GET /yard-events/recent (latest 50) once per change of this operator's
    // open tasks or their status (a new task arrives, a pick moved one on), not on a timer.
    effect(() => {
      const open = this.pending().filter((t) => this.mine(t));
      const sig = open.map((t) => `${t.id}:${t.status}`).sort().join(',');
      if (!sig || sig === this.yardChecked) return;
      this.yardChecked = sig;
      untracked(() => this.api.recentYardEvents(50, false).subscribe({ next: (items) => this.autoProgress(items.map(mapYardEvent)), error: () => undefined }));
    });
    // Load logged-in operator profile & open operator alerts whenever the module becomes active.
    effect(() => {
      if (!this.list.active?.()) return;
      untracked(() => {
        this.loadProfile();
        this.loadAlerts();
      });
    });
  }
  private readonly api = inject(TaskApi);
  private readonly alertsApi = inject(AlertsApi, { optional: true });
  private readonly notifier = inject(TaskNotifier);
  private readonly i18n = inject(LocalizationService);
  private yardChecked = '';

  /** Loads GET /operators/me for the signed-in operator. */
  loadProfile(): void {
    if (typeof this.api?.operatorMe !== 'function') return;
    this.profileLoading.set(true);
    this.api.operatorMe().subscribe({
      next: (p) => {
        this.profile.set(p);
        this.profileLoading.set(false);
      },
      error: () => this.profileLoading.set(false),
    });
  }

  /** Loads GET /alerts?module=operator&operatorId=me&status=open&page=1&pageSize=25. */
  loadAlerts(): void {
    if (typeof this.alertsApi?.list !== 'function') return;
    this.alertsLoading.set(true);
    this.alertsError.set('');
    this.alertsApi.list({ module: 'operator', operatorId: 'me', status: 'open', page: 1, pageSize: 25 }).subscribe({
      next: (page) => {
        this.alertsItems.set(
          page.items.map((a): OperatorAlertItem => ({
            id: a.id,
            title: a.title || a.code,
            detail: a.description || [a.containerNo, a.location].filter(Boolean).join(' · '),
            time: stamp(Date.parse(a.raisedAt || a.occurredAt || '') || 0),
            tone: a.level === 'CRITICAL' || a.level === 'HIGH' ? 'danger' : 'warn',
            level: a.level,
            status: a.status,
            containerNo: a.containerNo,
            location: a.location,
            raw: a,
          })),
        );
        this.alertsLoading.set(false);
      },
      error: (err) => {
        this.alertsError.set(apiError(err, 'Unable to load alerts.'));
        this.alertsLoading.set(false);
      },
    });
  }
  /** Asks GET /yard-events/recent again (timer in the operator layout), only while one of my tasks is started and not done. */
  recheckYard(): void {
    if (!this.pending().some((t) => this.mine(t) && STARTABLE.includes(t.status) && !this.waitingFor(t))) return;
    this.api.recentYardEvents(50, false).subscribe({ next: (items) => this.autoProgress(items.map(mapYardEvent)), error: () => undefined });
  }
  /** Short confirmation for the operator (toast at the top of the screen). */
  say(message: string, kind: ToastKind = 'success'): void {
    this.notifier.show(message, kind);
  }

  /**
   * From the yard's own pick events, without a button press: a pick of the task's container after the task was created
   * sets In Progress. A drop never completes the task here: only Confirm Drop (and Yes when the yard has no event) does,
   * because completing is what updates the container's yard location in Inventory. Locked cascading steps wait.
   */
  autoProgress(events: ReturnType<typeof mapYardEvent>[]): void {
    const norm = (x: string) => x.replace(/\s+/g, '').toUpperCase();
    for (const t of this.pending().filter((x) => this.mine(x) && STARTABLE.includes(x.status) && !this.waitingFor(x))) {
      const mine = events
        .filter((e) => norm(e.container) === norm(t.container) && Date.parse(e.at) >= (t.created ?? 0))
        .sort((a, b) => Date.parse(a.at) - Date.parse(b.at));
      const pick = mine.find((e) => e.pickup || e.status === 'PICK');
      if (pick && (t.status === 'Unassigned' || t.status === 'Assigned')) this.pickup(t, true);
    }
  }

  /**
   * Start (the task list's Start, or opening a task to work on it): POST /tasks/{id}/status In Progress with the
   * signed-in operator, so the task shows their name. Already In Progress: nothing is sent. The other steps of a
   * cascading task without an operator are assigned to them too (one job, one operator). Confirm Drop then completes it.
   */
  start(t: Task): void {
    setActiveTask(this.key(), t.id);
    if (WORKING.includes(t.status)) return;
    const me = this.name();
    const rest = this.chainOf(t).filter((x) => x.id !== t.id && (!x.operator || x.operator === 'Unassigned')).map((x) => x.id);
    if (rest.length) this.store.assign(rest, me).subscribe({ error: (e) => this.fail(e) });
    this.store.setStatus(t.id, 'In Progress', me).subscribe({
      next: () => {
        const dropText = t.dest?.trim() ? ` ${this.i18n.translate('OPERATOR.DROP_AT')} ${t.dest}` : '';
        this.say(`${this.i18n.translate('TASKS.TASK_PREFIX')} ${t.id} ${this.i18n.translate('OPERATOR.IS_IN_PROGRESS_PICK')} ${t.container} ${this.i18n.translate('OPERATOR.AT_LOWER')} ${t.source}${dropText}.`);
      },
      error: (e) => this.fail(e),
    });
  }
  /**
   * Cancel Task on the execution screen: the task goes back to Unassigned (no operator), so every operator sees it and
   * can start it. A cascading task is one job: its other steps not started yet (Assigned) are released with it.
   */
  release(t: Task): void {
    setActiveTask(this.key(), null);
    const steps = [t, ...this.chainOf(t).filter((x) => x.id !== t.id && x.status === 'Assigned')].filter((x) => x.status === 'Assigned' || WORKING.includes(x.status));
    if (!steps.length) return;
    forkJoin(steps.map((x) => this.store.setStatus(x.id, 'Unassigned'))).subscribe({
      next: () => this.say(`${this.i18n.translate('TASKS.TASK_PREFIX')} ${t.id} ${this.i18n.translate('OPERATOR.TASK_RELEASED_NOTE')}`, 'info'),
      error: (e) => this.fail(e),
    });
  }
  /** Step 2, Pickup (container scanned and confirmed): the task becomes In Progress. Never moves a task backwards. */
  pickup(t: Task, auto = false): void {
    if (t.status === 'Unassigned' || t.status === 'Assigned')
      this.store.setStatus(t.id, 'In Progress', t.operator === 'Unassigned' ? this.name() : t.operator).subscribe({
        next: () => {
          const nextDrop = t.dest?.trim() ? ` ${this.i18n.translate('OPERATOR.NEXT_DROP_AT')} ${t.dest}.` : '';
          this.say(auto
            ? `${t.container}: ${this.i18n.translate('OPERATOR.YARD_REPORTED_PICKUP')} ${t.id} ${this.i18n.translate('OPERATOR.NOW_IN_PROGRESS_DROP')}${t.dest?.trim() ? ' ' + t.dest : ''}.`
            : `${this.i18n.translate('OPERATOR.PICKUP_CONFIRMED_FOR')} ${t.container}.${nextDrop}`);
        },
        error: (e) => this.fail(e),
      });
  }

  /**
   * The server already has the task Completed (GET /tasks/{id}/status, from the yard's drop): no complete call is sent,
   * the tablet just logs the pick + drop, forgets the open task and reloads the list.
   */
  completedOnServer(t: Task): void {
    const time = hhmm(Date.now());
    setActiveTask(this.key(), null);
    const mk = (action: Scan['action']): Scan => ({ time, container: t.container, type: t.type, action, ok: true });
    this.scans.update((l) => [mk('Drop'), mk('Pick Up'), ...l]);
    this.refresh();
  }

  /**
   * Complete while the yard has not reported the drop: the task goes to Review, for everyone. It becomes Completed when the
   * yard reports the drop, or with Mark completed in Tasks > Review.
   */
  sendToReview(t: Task): Observable<unknown> {
    return this.store.setStatus(t.id, 'Review').pipe(
      tap(() => {
        setActiveTask(this.key(), null);
        this.say(this.i18n.translate(this.stepsAfter(t).length ? 'OPERATOR.SENT_TO_REVIEW_STEP' : 'OPERATOR.SENT_TO_REVIEW', { id: t.id, container: t.container }), 'info');
      }),
    );
  }

  /** Completes the task in the main module and logs the pick + drop; counts them as queued if offline. */
  complete(t: Task): void {
    const time = hhmm(Date.now());
    setActiveTask(this.key(), null);
    const mk = (action: Scan['action']): Scan => ({ time, container: t.container, type: t.type, action, ok: true });
    this.store.completeThrough(t, t.operator === 'Unassigned' ? this.name() : t.operator).subscribe({ error: (e) => this.fail(e) }); // sends any step the screen skipped
    this.scans.update((l) => [mk('Drop'), mk('Pick Up'), ...l]);
    if (!this.online()) this.queue.update((q) => ({ ...q, tasks: q.tasks + 1, scans: q.scans + 2 }));
  }

  logManual(container: string, type: string): void {
    this.scans.update((l) => [{ time: hhmm(Date.now()), container, type, action: 'Manual', ok: true }, ...l]);
    if (!this.online()) this.queue.update((q) => ({ ...q, scans: q.scans + 1 }));
  }

  saveManualMove(move: { containerNo: string; from?: string; to: string; reason: string; notes?: string; equipmentId?: string; equipment?: string }): Observable<unknown> {
    if (!this.online()) {
      this.queue.update((q) => ({ ...q, tasks: q.tasks + 1 }));
      return of(null);
    }
    const p = this.profile();
    const equipmentId = move.equipmentId || p?.equipmentId || undefined;
    const equipment = move.equipment || (!equipmentId && p?.equipment ? p.equipment : undefined);
    const req$ = typeof this.api?.manualMove === 'function'
      ? this.api.manualMove({
          containerNo: move.containerNo,
          from: move.from,
          to: move.to,
          reason: move.reason,
          notes: move.notes,
          equipmentId,
          equipment,
        })
      : this.store.add({
          type: 'Rehandle',
          priority: 'Medium',
          status: 'Completed',
          container: move.containerNo,
          source: move.from,
          dest: move.to,
          operator: this.name(),
          equipmentId,
          equipment,
          reason: move.reason,
          due: Date.now(),
          notes: move.notes ? `${move.reason}: ${move.notes}` : move.reason,
        });
    const out$ = req$.pipe(
      tap(() => {
        this.refresh();
        this.store.changed?.update?.((n) => n + 1);
      }),
      catchError((err) => {
        this.fail(err);
        return throwError(() => err);
      }),
    );
    return out$;
  }

  setOnline(on: boolean): void {
    this.online.set(on);
    if (!on) this.confirm({ icon: 'wifi_off', tone: 'danger', title: this.i18n.translate('OPERATOR.OFFLINE_TITLE'), body: this.i18n.translate('OPERATOR.OFFLINE_BODY'), actions: [{ label: this.i18n.translate('COMMON.OK'), tone: 'primary' }] });
  }

  sync(): void {
    this.queue.set({ tasks: 0, scans: 0, failed: 0, lastSync: stamp(Date.now()) });
    this.online.set(true);
    this.refresh();
    this.say(this.i18n.translate('OPERATOR.ALL_UPDATES_SENT'));
  }

  fail(err: unknown): void {
    this.confirm({ icon: 'error', tone: 'danger', title: this.i18n.translate('OPERATOR.COULD_NOT_UPDATE_TASK'), body: apiError(err), actions: [{ label: this.i18n.translate('COMMON.OK') }] });
  }
  confirm(m: Modal): void {
    this.modal.set(m);
  }
  closeModal(): void {
    this.modal.set(null);
  }
}
