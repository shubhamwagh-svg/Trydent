export type TType = 'Export' | 'Pickup' | 'Drop' | 'Rehandle' | 'Cascading' | 'Empty';
export type TPriority = 'High' | 'Medium' | 'Low';
/** Shared priority pill classes used by both Tasks and Stacker Operator modules (matches `<app-status-badge>`). */
export const PRIORITY_BADGE_CLS: Record<TPriority, string> = {
  High: 'inline-flex items-center rounded-full border border-red-200 bg-red-100 px-2.5 py-0.5 text-xs font-semibold uppercase tracking-wide text-red-800 dark:border-red-800/40 dark:bg-red-950/40 dark:text-red-300',
  Medium: 'inline-flex items-center rounded-full border border-amber-200 bg-amber-100 px-2.5 py-0.5 text-xs font-semibold uppercase tracking-wide text-amber-800 dark:border-amber-800/40 dark:bg-amber-950/40 dark:text-amber-300',
  Low: 'inline-flex items-center rounded-full border border-sky-200 bg-sky-100 px-2.5 py-0.5 text-xs font-semibold uppercase tracking-wide text-sky-800 dark:border-sky-800/40 dark:bg-sky-950/40 dark:text-sky-300',
};
export type TStatus = 'Unassigned' | 'Assigned' | 'In Progress' | 'Arrived at Pickup' | 'Pickup Done' | 'Waiting' | 'On Hold' | 'Review' | 'Completed' | 'Failed' | 'Cancelled';
export type TSla = 'On Track' | 'In Time' | 'At Risk' | 'Overdue';

export interface StatusEvent {
  at: number;
  from?: TStatus;
  to: TStatus;
  /** who made the change */
  by?: string;
}
export interface TaskStep {
  no: number;
  label: string;
  state: 'done' | 'active' | 'pending';
  at?: number;
}
export interface TaskCheck {
  label: string;
  pass: boolean;
}

export interface Task {
  id: string; // TSK-001248
  type: TType;
  priority: TPriority;
  status: TStatus;
  container: string;
  /** Container size sent on create ("20FT" / "40FT"), as the gate recorded it. */
  containerSize?: string;
  /** ISO type code of the container (45G1, 22R1...); its type (Dry / Reefer...) is derived from it on create. */
  containerIso?: string;
  /** From the inventory record (Create Task): sent so the backend has them on the task. */
  category?: { containerType: string; movementCategory: string; specialHandling: string };
  source: string;
  dest: string;
  equipment: string;
  operator: string; // 'Unassigned' when none
  due: number; // epoch ms
  sla: TSla;
  created: number;
  site: string;
  notes?: string;
  dependsOn?: string[]; // task ids that must complete first (cascading chains)
  parent?: string; // group of linked tasks (same as groupId)
  groupId?: string;
  /** Linked dig-out tasks of a main task (GET /tasks `subTasks`). */
  subTasks?: Task[];
  /** Last change (epoch ms). */
  updated?: number;
  /** Set when the task reached Completed. */
  completedAt?: number;
  /** Every status the task went through. */
  log?: StatusEvent[];
  operatorId?: string;
  equipmentId?: string;
  /** Tasks ever created for the container (latest view). */
  taskCount?: number;
  /** Cascading group view: lock state of this task. */
  unlocked?: boolean;
  blockedByStep?: number;
  /** Execution steps and pre-move checks of the task detail. */
  steps?: TaskStep[];
  checks?: TaskCheck[];
}

export const TYPES: TType[] = ['Pickup', 'Drop', 'Rehandle', 'Cascading', 'Empty'];
/** Label shown for a task type (the value sent to the API stays the same): Drop = Import, Pickup = Export. */
export const typeName = (t: string): string => (t === 'Drop' ? 'Import' : t === 'Pickup' || t === 'Export' ? 'Export' : t);
/**
 * The Status filter and the In Progress card: Unassigned, In Progress (every open task past Unassigned: Assigned, the
 * operator's steps, Waiting, On Hold), Review (the operator is done, not confirmed yet) and Completed. Failed has its own card.
 */
export const STATUS_GROUPS: Record<string, TStatus[]> = {
  Unassigned: ['Unassigned'],
  'In Progress': ['Assigned', 'In Progress', 'Arrived at Pickup', 'Pickup Done', 'Waiting', 'On Hold'],
  Review: ['Review'],
  Completed: ['Completed'],
};
/** Area of a location: its block ("A-2-A-1" = A), or GATE ("GATE IN"), TMP ("TMP-01") and the like. */
export const areaOf = (location: string): string => location.trim().toUpperCase().split(/[-\s/]/)[0];
export const PRIORITIES: TPriority[] = ['High', 'Medium', 'Low'];
export const STATUSES: TStatus[] = ['Unassigned', 'Assigned', 'In Progress', 'Arrived at Pickup', 'Pickup Done', 'Waiting', 'On Hold', 'Review', 'Completed', 'Failed', 'Cancelled'];
/** Dropdown value for the "+ Create new ..." entry in operator / equipment lists. */
export const NEW_ENTRY = '__new__';

// ---- Container / slot view models (filled from the containers and recommendations APIs)
export interface FactorScore {
  name: string;
  weight: number;
  score: number;
  note: string;
}
export interface Alt {
  slot: string;
  score: number;
  tags: string[];
  /** suitability label from the API (Excellent / Good / Fair) */
  label?: string;
  /** 7-factor score breakdown */
  factors?: FactorScore[];
}
export interface Container {
  no: string;
  sizeType: string;
  location: string; // A-12-03
  detail: string; // Block A, Row 12, Tier 3
  hold?: string; // e.g. 'Customs'
  above?: string[]; // container numbers stacked above, in dig-out order
  suggested: Alt; // AI suggestion
  alternatives: Alt[];
  gateHistory?: unknown[];
}

// ---- Rehandle Strategy Settings - governs the optimization and cascading screens
export type RehandleMode = 'Minimize Rehandles' | 'Balance Distance vs Rehandles' | 'Custom Rules';
export interface Settings {
  mode: RehandleMode;
  tempArea: string; // e.g. 'TMP-01'
  maxTempHours: number;
  sameBlock: boolean;
  avoidCritical: boolean;
  vesselSequence: boolean;
  weights: number[]; // 7 scoring weights, same order as the optimization factors; total 100
}
export const DEFAULT_SETTINGS: Settings = {
  mode: 'Minimize Rehandles', tempArea: 'TMP-01', maxTempHours: 72, sameBlock: true, avoidCritical: true, vesselSequence: true,
  weights: [25, 20, 15, 15, 10, 10, 5],
};

/**
 * Table lines for a task list: a linked (cascading) task shows as "Main" with its subTasks under it as "Sub", "Sub"…;
 * `span` is the rowspan for the merged cells (Task ID, Type, Priority, Operator), 0 on the sub lines. The subtasks the
 * API also lists on their own are not repeated.
 * ponytail: only hides subtasks whose main task is in `rows` or `all`; a main task on another page shows its subs twice.
 */
/**
 * Sub tasks in dependency order for the list, read bottom-up: the lowest row has no unfinished dependency and is done
 * first, each row above waits for the one(s) below it, and the Main task (top row) comes last.
 */
export function subsByDependency(subs: Task[]): Task[] {
  const byId = new Map(subs.map((s) => [s.id, s]));
  const depth = (s: Task, seen = new Set<string>()): number =>
    seen.has(s.id) ? 0 : Math.max(-1, ...(s.dependsOn ?? []).map((id) => byId.get(id)).filter((d): d is Task => !!d).map((d) => depth(d, new Set(seen).add(s.id)))) + 1;
  return [...subs].sort((a, b) => depth(b) - depth(a)); // most dependent first (top), first step last (bottom)
}

/**
 * The task number people see. Linked tasks (cascading, bulk upload, reshuffle) are ONE job, so every Sub task shows its
 * Main task's number; the Sub task's own number is kept only for API calls (start, complete, open).
 */
export function taskNo(t: Task, all: Task[] = []): string {
  if (t.subTasks?.length) return t.id;
  const main =
    all.find((m) => m.subTasks?.some((s) => s.id === t.id)) ?? (t.groupId ? all.find((m) => m.groupId === t.groupId && !!m.subTasks?.length) : undefined);
  return main?.id ?? t.id;
}

/** A cascading chain in the order the operator works it: first Sub task ... last Sub task, then the Main task. */
export function chainOrder(main: Task): Task[] {
  return [...subsByDependency(main.subTasks ?? [])].reverse().concat(main);
}

export function taskLines(rows: Task[], all: Task[] = []) {
  const subIds = new Set([...rows, ...all].flatMap((t) => t.subTasks?.map((s) => s.id) ?? []));
  return rows
    .filter((t) => !subIds.has(t.id))
    .flatMap((t) => {
      const group = [t, ...subsByDependency(t.subTasks ?? [])];
      const ids = group.map((x) => x.id);
      const op = group.find((x) => x.operator !== 'Unassigned')?.operator ?? 'Unassigned';
      return group.map((x, i) => ({ t: x, role: group.length > 1 ? (i ? 'Sub' : 'Main') : '', span: i ? 0 : group.length, ids, op }));
    });
}
