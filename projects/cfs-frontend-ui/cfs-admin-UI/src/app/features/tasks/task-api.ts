import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, EMPTY, expand, from, map, mergeMap, of, reduce, switchMap, toArray } from 'rxjs';
import { ApiUrlService } from 'core/services/api.url.service';
import { ServerStateClient, executeServerMutation } from 'shared/server-state';
import { Alt, Container, Settings, StatusEvent, Task, TaskCheck, TaskStep, TPriority, TSla, TStatus, TType, typeName } from './task-models';

/*
 * YardOps task API (https://api.smartyard.prosperinfotech.com/yardops/api). One method per endpoint of the
 * "CFS YardOps API Test Verification Report" (43 endpoints). The report gives paths and behaviour but no JSON
 * schemas, so every request body is built, and every response read, in this file only: if a field name differs on the
 * deployed API, fix it here and no screen needs to change.
 */

export interface DropLocation {
  taskId: string; containerNo: string; cycle: string; location: string; taskType: string; tierNo?: number; status: string; priority: string;
  source: string; equipmentId: string; operatorName: string; due: number; createdAt: number;
  /** Size as drop-locations reports it ("20FT" / "40FT"); not always right, the container's own size wins. */
  containerSize?: string;
}

// ---------------------------------------------------------------- reading helpers
/** First present value among the candidate keys. */
export const pick = (o: any, ...keys: string[]): any => {
  for (const k of keys) if (o?.[k] !== undefined && o[k] !== null) return o[k];
  return undefined;
};
/** A readable text for a value that may be a string or an object ({ name } / { code } ...). */
const text = (x: any): string => (x == null ? '' : typeof x === 'object' ? String(pick(x, 'name', 'displayName', 'fullName', 'code', 'label', 'id') ?? '') : String(x));
const ms = (x: any): number => {
  if (x == null || x === '') return 0;
  if (typeof x === 'number') return x < 1e11 ? x * 1000 : x;
  const t = Date.parse(String(x));
  return Number.isNaN(t) ? 0 : t;
};
const key = (s: any): string => String(s ?? '').trim().toUpperCase().replace(/[\s-]+/g, '_');
export const enumKey = key;
/** Response envelope: { data } / { result } / the value itself. */
const unwrap = (res: any): any => (res && typeof res === 'object' && !Array.isArray(res) ? (res.data ?? res.result ?? res) : res);
/** A list from `[]`, `{ items }`, `{ data: [] }`, `{ data: { items } }` ... */
export const asList = (res: any): any[] => {
  const r = unwrap(res);
  if (Array.isArray(r)) return r;
  for (const k of ['items', 'results', 'rows', 'records', 'list', 'data']) if (Array.isArray(r?.[k])) return r[k];
  return [];
};
const total = (res: any): number => {
  const r = unwrap(res);
  return Number(pick(res, 'total', 'totalCount', 'count') ?? pick(r, 'total', 'totalCount', 'count') ?? 0);
};

// ---------------------------------------------------------------- enum mapping (API UPPER_SNAKE <-> screen labels)
const STATUS_IN: Record<string, TStatus> = {
  UNASSIGNED: 'Unassigned', ASSIGNED: 'Assigned', IN_PROGRESS: 'In Progress', INPROGRESS: 'In Progress',
  // Operator steps: Go to Pickup done -> ARRIVED_AT_PICKUP; scan + Confirm Pickup -> PICKUP_DONE.
  ARRIVED_AT_PICKUP: 'Arrived at Pickup', ARRIVED: 'Arrived at Pickup', PICKUP_DONE: 'Pickup Done', PICKED_UP: 'Pickup Done',
  WAITING: 'Waiting', BLOCKED: 'Waiting', PENDING: 'Waiting', ON_HOLD: 'On Hold', HOLD: 'On Hold',
  // The operator pressed Complete and the yard has not reported the drop: waits for it, or for Mark completed.
  IN_REVIEW: 'Review', REVIEW: 'Review',
  COMPLETED: 'Completed', DONE: 'Completed', FAILED: 'Failed', CANCELLED: 'Cancelled', CANCELED: 'Cancelled',
};
const STATUS_OUT: Record<TStatus, string> = {
  Unassigned: 'UNASSIGNED', Assigned: 'ASSIGNED', 'In Progress': 'IN_PROGRESS', 'Arrived at Pickup': 'ARRIVED_AT_PICKUP', 'Pickup Done': 'PICKUP_DONE', Waiting: 'WAITING', 'On Hold': 'ON_HOLD', Review: 'IN_REVIEW',
  Completed: 'COMPLETED', Failed: 'FAILED', Cancelled: 'CANCELLED',
};
export const statusIn = (s: any): TStatus => STATUS_IN[key(s)] ?? 'Unassigned';
export const statusOut = (s: TStatus): string => STATUS_OUT[s];
const TYPES_ALL: TType[] = ['Export', 'Pickup', 'Drop', 'Rehandle', 'Cascading', 'Empty'];
// IMPORT (the label POST /tasks/linked sends for a Drop) reads back as Drop; EXPORT is its own type.
const typeIn = (s: any): TType => (key(s).replace('_', '') === 'IMPORT' ? 'Drop' : (TYPES_ALL.find((t) => t.toUpperCase() === key(s).replace('_', '')) ?? 'Export'));
const prioIn = (s: any): TPriority => (['High', 'Medium', 'Low'] as TPriority[]).find((p) => p.toUpperCase() === key(s)) ?? 'Medium';
const slaIn = (s: any): TSla => {
  const k = key(s);
  return k.includes('OVERDUE') || k.includes('BREACH') || k === 'LATE'
    ? 'Overdue'
    : k.includes('RISK') || k.includes('WARN')
      ? 'At Risk'
      : k === 'IN_TIME' || k === 'ON_TIME'
        ? 'In Time'
        : 'On Track';
};

// ---------------------------------------------------------------- mappers: API -> screen models
export function mapHistory(raw: any): StatusEvent[] {
  return asList(raw)
    .map((e) => ({
      at: ms(pick(e, 'at', 'changedAt', 'timestamp', 'createdAt', 'time', 'occurredAt', 'changedOn', 'createdOn', 'date', 'eventTime', 'changedAtUtc')),
      from: pick(e, 'from', 'fromStatus', 'previousStatus') != null ? statusIn(pick(e, 'from', 'fromStatus', 'previousStatus')) : undefined,
      to: statusIn(pick(e, 'to', 'toStatus', 'status')),
      by: text(pick(e, 'changedBy', 'by', 'user', 'userName')) || undefined,
    }))
    .filter((e) => e.at > 0) // an entry without a valid time would show as 1970
    .sort((a, b) => a.at - b.at);
}

export function mapTask(r: any): Task {
  const eq = pick(r, 'equipment', 'equipmentCode', 'equipmentName');
  const op = pick(r, 'operator', 'operatorName', 'assignedOperator', 'assignedTo');
  const history = pick(r, 'statusHistory', 'history');
  const steps = pick(r, 'steps', 'executionSteps');
  const checks = pick(r, 'checks', 'preChecks', 'validations');
  const deps = pick(r, 'dependsOn', 'dependencies', 'dependencyChain', 'blockedBy');
  const t: Task = {
    id: String(pick(r, 'id', 'taskId', 'taskNo', 'taskNumber') ?? ''),
    type: typeIn(pick(r, 'type', 'taskType')),
    priority: prioIn(pick(r, 'priority')),
    status: statusIn(pick(r, 'status')),
    container: String(pick(r, 'containerNo', 'containerNumber', 'container') ?? ''),
    containerSize: text(pick(r, 'containerSize')) || undefined,
    source: text(pick(r, 'source', 'sourceSlot', 'from', 'fromSlot', 'fromLocation')),
    dest: text(pick(r, 'destination', 'dest', 'destinationSlot', 'to', 'toSlot', 'toLocation')),
    equipment: text(eq) || text(pick(r, 'equipmentId')) || 'Unassigned',
    operator: text(op) || 'Unassigned',
    due: ms(pick(r, 'dueAt', 'due', 'dueDate', 'dueDateTime')),
    sla: slaIn(pick(r, 'sla', 'slaStatus')),
    created: ms(pick(r, 'createdAt', 'created')),
    site: text(pick(r, 'site', 'siteName')),
    notes: pick(r, 'notes', 'note') ?? undefined,
    updated: ms(pick(r, 'updatedAt', 'updated')) || undefined,
    completedAt: ms(pick(r, 'completedAt')) || undefined,
    operatorId: String(pick(r, 'operatorId') ?? pick(op, 'id') ?? '') || undefined,
    equipmentId: String(pick(r, 'equipmentId') ?? pick(eq, 'id') ?? '') || undefined,
    groupId: pick(r, 'groupId', 'cascadeGroupId', 'parent') != null ? String(pick(r, 'groupId', 'cascadeGroupId', 'parent')) : undefined,
    taskCount: Number(pick(r, 'taskCount') ?? 0) || undefined,
    unlocked: pick(r, 'isUnlocked') as boolean | undefined,
    blockedByStep: pick(r, 'blockedByStep') as number | undefined,
  };
  t.parent = t.groupId;
  if (Array.isArray(deps)) t.dependsOn = deps.map((d: any) => String(typeof d === 'object' ? pick(d, 'id', 'taskId') : d));
  const subs = pick(r, 'subTasks', 'SubTasks');
  if (Array.isArray(subs) && subs.length) t.subTasks = subs.map(mapTask);
  if (history) t.log = mapHistory(history);
  if (Array.isArray(steps)) {
    t.steps = steps.map((s: any, i: number): TaskStep => {
      const st = key(pick(s, 'status', 'state'));
      return {
        no: Number(pick(s, 'stepNo', 'no', 'step') ?? i + 1),
        label: text(pick(s, 'label', 'name', 'title', 'description')),
        state: pick(s, 'completed', 'done') === true || st === 'COMPLETED' || st === 'DONE' ? 'done' : st === 'IN_PROGRESS' || st === 'ACTIVE' ? 'active' : 'pending',
        at: ms(pick(s, 'completedAt', 'at')) || undefined,
      };
    });
  }
  if (Array.isArray(checks)) {
    t.checks = checks.map((c: any): TaskCheck => ({
      label: text(pick(c, 'label', 'name', 'title', 'check')),
      pass: pick(c, 'pass', 'passed', 'ok', 'valid') === true || key(pick(c, 'result', 'status')) === 'PASS',
    }));
  }
  return t;
}

export function mapAlt(a: any): Alt {
  return {
    slot: text(pick(a, 'slot', 'slotCode', 'code', 'location', 'destination')),
    score: Math.round(Number(pick(a, 'score', 'totalScore', 'suitability', 'suitabilityScore') ?? 0)),
    tags: (pick(a, 'tags', 'labels') ?? []).map(text),
    label: pick(a, 'suitabilityLabel', 'label') as string | undefined,
    factors: mapFactors(pick(a, 'factors', 'breakdown', 'scoreBreakdown', 'scores')),
  };
}

/** The 7-factor breakdown: [{ name, weight, score, note }] in any of the usual shapes. */
export function mapFactors(raw: any): Alt['factors'] {
  if (!raw) return undefined;
  const list = Array.isArray(raw) ? raw : Object.entries(raw).map(([name, v]) => (typeof v === 'object' ? { name, ...(v as object) } : { name, score: v }));
  return list.map((f: any) => ({
    name: text(pick(f, 'name', 'factor', 'label', 'key')),
    weight: Number(pick(f, 'weight', 'defaultWeight') ?? 0),
    score: Math.round(Number(pick(f, 'score', 'value') ?? 0)),
    note: text(pick(f, 'note', 'detail', 'description', 'reason')),
  }));
}

export interface Recommendation {
  suggested?: Alt;
  alternatives: Alt[];
  hold?: string;
  /** the response, as returned (used for fields this screen does not read yet) */
  raw: any;
  /** Parking AI cascading pick: the containers above the target and where to put each one first. */
  cascade?: Cascade;
}
export function mapRecommendation(res: any): Recommendation {
  const r = unwrap(res);
  const best = pick(r, 'suggested', 'recommended', 'recommendation', 'best', 'destination');
  const alts = pick(r, 'alternatives', 'alternates', 'others') ?? [];
  const hold = pick(r, 'hold', 'activeHold');
  return {
    suggested: best ? mapAlt(typeof best === 'string' ? { slot: best, score: pick(r, 'score', 'totalScore'), factors: pick(r, 'factors', 'breakdown') } : best) : undefined,
    alternatives: (alts as any[]).map(mapAlt),
    hold: hold ? text(pick(hold, 'type', 'name') ?? hold) : undefined,
    raw: r,
  };
}

/** Body of POST /parking-ai/api/v2/planning/container-move. */
export interface ContainerMoveRequest {
  container_number: string;
  size: number;
  source_location: string;
  weight_kg?: number;
  cargo_type: string;
  is_reefer: boolean;
  requires_power: boolean;
  hold_type: string;
  etd?: string;
  target_bay?: string;
  top_k: number;
  /** Task type exactly as Create Task shows it (Pickup, Drop, Rehandle, Cascading, Empty), sent as is. */
  task_type?: string;
  container_type?: string;
  movement_category?: string;
  special_handling?: string;
}
/** One Parking AI candidate slot (container-move `candidates`, or a cascading step's `suggested_buffer_slots`). */
function candidateAlt(c: any): Alt {
  const score = Math.round(Number(c.ai_score ?? 0));
  const spots: string[] = c.physical_spot_names ?? [];
  return {
    slot: String(c.parking_location),
    score,
    label: score >= 90 ? 'Excellent' : score >= 75 ? 'Good' : 'Fair',
    tags: [
      ...(c.distance_meters != null ? [`${c.distance_meters} m`] : []),
      ...(c.is_nearest ? ['Nearest'] : []),
      ...(spots.length > 1 ? [`Twin ${spots.join(' + ')}`] : []),
    ],
    // costs are 0-1, lower is better: shown as 0-100, higher is better
    factors: Object.entries(c.score ?? {})
      .filter(([k]) => k !== 'total_cost')
      .map(([k, v]) => ({
        name: k.replace(/_cost$/, '').replace(/_/g, ' ').replace(/^\w/, (ch) => ch.toUpperCase()),
        weight: 0,
        score: Math.round((1 - Number(v)) * 100),
        note: `cost ${v}`,
      })),
  };
}
/** Candidates best first: the recommended one, then the rest by rank, each slot once. */
function rankedAlts(best: any, list: any[]): Alt[] {
  const sorted = [...(list ?? [])].sort((x, y) => (x.rank ?? 99) - (y.rank ?? 99));
  const top = best ?? sorted[0];
  return [top, ...sorted.filter((c) => c !== top && c.parking_location !== top?.parking_location)].filter((c) => c?.parking_location).map(candidateAlt);
}

/** The container-move answer as a Recommendation: the first candidate is the suggestion, the rest are alternatives. */
export function mapContainerMove(res: any): Recommendation {
  const r = unwrap(res);
  const alts = rankedAlts(r?.recommended_slot, r?.candidates ?? []);
  let suggested = alts[0];
  const targetLoc = String(r?.target_location ?? r?.recommended_slot?.parking_location ?? '').trim();
  if (/gate.?out/i.test(targetLoc)) {
    suggested = {
      slot: 'Gate Out',
      score: 100,
      tags: ['Gate Out'],
      label: 'Gate Out',
    };
  }
  return { suggested, alternatives: alts.slice(1).filter((a) => a.slot !== 'Gate Out'), raw: r, cascade: mapCascade(r) };
}

/** One task of POST /tasks/linked (field names as the backend's Swagger). */
export interface LinkedTaskItem {
  Type: string; // REHANDLE (dig-out moves), PICKUP (the target)
  Priority: string; // HIGH / MEDIUM / LOW
  ContainerNo: string;
  ContainerSize?: string; // "40FT"
  Source: string;
  /** Optional: the server takes a linked task without one (Create Task on the Yard Map). */
  Destination?: string;
  Notes?: string;
  ContainerType?: string;
  IsoCode?: string;
  OperatorId?: string;
  EquipmentId?: string;
}
/** Body of POST /tasks/linked: the target container and its task chain, dig-out moves first. */
export interface LinkedTasksRequest {
  TargetContainerNo: string;
  Notes?: string;
  Tasks: LinkedTaskItem[];
}
/** "40", "40' Dry", 40 -> "40FT" (the form the linked-task API uses); undefined when no size is known. */
export const sizeFt = (s: unknown): string | undefined => {
  const n = /(20|40|45)/.exec(String(s ?? ''))?.[1];
  return n ? `${n}FT` : undefined;
};

/** One dig-out move of a cascading pick: a container above the target, where it is, and where the AI would put it. */
export interface CascadeStep {
  step: number;
  containerNo: string;
  size?: number;
  weightKg?: number;
  /** Where the blocker is now, e.g. F-2-A-1. */
  from: string;
  /** The AI's buffer slot for it, e.g. F-2-B-1. */
  buffer: string;
  /** Every buffer slot the AI suggested, best first (the first is `buffer`). */
  options: Alt[];
  /** The AI's instruction text for this step. */
  instruction: string;
}
/** A cascading pick from Parking AI (mode CASCADING_PICK): the target is under other containers. */
export interface Cascade {
  target: string;
  /** The answer's own `source_location` and `target_location` ('' when not sent): the target task's Source / Destination. */
  source: string;
  targetLocation: string;
  totalBlockers: number;
  canPickNow: boolean;
  steps: CascadeStep[];
  rationale: string;
}
/** The `cascading_steps` of a container-move answer; undefined when the answer has none (a normal allocation). */
export function mapCascade(r: any): Cascade | undefined {
  const steps: any[] = r?.cascading_steps ?? [];
  if (!steps.length && !/CASCAD/i.test(String(r?.mode ?? ''))) return undefined;
  return {
    target: String(r?.target_location ?? r?.source_location ?? ''),
    source: String(r?.source_location ?? ''),
    targetLocation: String(r?.target_location ?? ''),
    totalBlockers: Number(r?.total_blockers ?? steps.length),
    canPickNow: !!r?.can_pick_immediately,
    rationale: String(r?.ai_rationale ?? ''),
    steps: [...steps]
      .sort((a, b) => (a.step_number ?? 0) - (b.step_number ?? 0))
      .map((s, i): CascadeStep => {
        const options = rankedAlts(undefined, s.suggested_buffer_slots ?? []);
        return {
          step: Number(s.step_number ?? i + 1),
          containerNo: String(s.blocker_container_number ?? ''),
          size: s.blocker_size ?? undefined,
          weightKg: s.blocker_weight_kg ?? undefined,
          from: String(s.current_location ?? ''),
          buffer: String(s.recommended_buffer_slot ?? options[0]?.slot ?? ''),
          options,
          instruction: String(s.instruction ?? ''),
        };
      }),
  };
}

export function mapContainer(r: any): Container {
  const loc = pick(r, 'location', 'yardLocation', 'position', 'slot');
  const bay = pick(loc, 'bay'), row = pick(loc, 'row'), tier = pick(loc, 'tier');
  const slot = typeof loc === 'string' ? loc : text(pick(loc, 'slot', 'code')) || (bay != null ? `${text(pick(loc, 'block', 'blockName'))}-${bay}-${row}-${tier}` : '');
  const holds = asList(pick(r, 'holds', 'activeHolds'));
  const hold = pick(r, 'hold', 'holdStatus', 'activeHold') ?? holds[0];
  return {
    no: String(pick(r, 'containerNo', 'containerNumber', 'no', 'number') ?? ''),
    sizeType: text(pick(r, 'sizeType', 'size', 'containerSize')) + (pick(r, 'sizeType') ? '' : text(pick(r, 'type', 'containerType')) ? ` ${text(pick(r, 'type', 'containerType'))}` : ''),
    location: slot || 'GATE',
    detail: text(pick(r, 'locationDetail')) || (bay != null ? `Block ${text(pick(loc, 'block', 'blockName'))}, Bay ${bay}, Row ${row}, Tier ${tier}` : slot ? slot : 'At gate (not yet placed in yard)'),
    hold: hold ? text(typeof hold === 'object' ? pick(hold, 'type', 'name') : hold) || undefined : undefined,
    above: (pick(r, 'above', 'stackedAbove', 'containersAbove') ?? []).map((a: any) => String(typeof a === 'object' ? pick(a, 'containerNo', 'containerNumber', 'no') : a)),
    suggested: { slot: '', score: 0, tags: [] },
    alternatives: [],
    gateHistory: asList(pick(r, 'gateEvents', 'gateHistory')),
  };
}

/** The 7 scoring weights, in screen order. */
const WEIGHT_KEYS = ['travelDistance', 'categoryMatch', 'stackHeight', 'departureReadiness', 'hazardReeferCompliance', 'reshuffle', 'operatorProximity'];
export function mapSettings(r0: any): Partial<Settings> {
  const r = unwrap(r0);
  const w = pick(r, 'weights', 'factorWeights');
  const read = Array.isArray(w) ? w.map((x: any) => Number(typeof x === 'object' ? pick(x, 'weight', 'value') : x)) : w && typeof w === 'object' ? WEIGHT_KEYS.map((k) => Number((w as any)[k] ?? 0)) : undefined;
  const weights = read && read.reduce((a, b) => a + b, 0) > 0 ? read : undefined; // the server may hold zeros: keep the defaults then
  const mode = key(pick(r, 'mode', 'strategy'));
  return {
    ...(mode ? { mode: mode.includes('BALANCE') ? 'Balance Distance vs Rehandles' : mode.includes('CUSTOM') ? 'Custom Rules' : 'Minimize Rehandles' } : {}),
    ...(pick(r, 'tempArea') != null ? { tempArea: text(pick(r, 'tempArea')) } : {}),
    ...(pick(r, 'maxTempHours') != null ? { maxTempHours: Number(pick(r, 'maxTempHours')) } : {}),
    ...(pick(r, 'preferSameBlock', 'sameBlock') != null ? { sameBlock: !!pick(r, 'preferSameBlock', 'sameBlock') } : {}),
    ...(pick(r, 'avoidCriticalBlocks', 'avoidCritical') != null ? { avoidCritical: !!pick(r, 'avoidCriticalBlocks', 'avoidCritical') } : {}),
    ...(pick(r, 'considerVesselSequence', 'vesselSequence') != null ? { vesselSequence: !!pick(r, 'considerVesselSequence', 'vesselSequence') } : {}),
    ...(weights?.length ? { weights } : {}),
  };
}

// ---------------------------------------------------------------- request bodies: screen -> API
const MODE_OUT: Record<string, string> = { 'Minimize Rehandles': 'MINIMIZE_REHANDLES', 'Balance Distance vs Rehandles': 'BALANCE', 'Custom Rules': 'CUSTOM' };
const iso = (t?: number) => (t ? new Date(t).toISOString() : undefined);

/**
 * Container type for the API: from the ISO type code's group letter (ISO 6346, e.g. 45R1 = Reefer), else from the
 * type word in the size text ("40' Dry"). Undefined when neither says.
 */
export function containerTypeOf(iso?: string, sizeText?: string): string | undefined {
  const byIso: Record<string, string> = { G: 'DRY', V: 'DRY', R: 'REEFER', H: 'REEFER', U: 'OPEN_TOP', P: 'FLAT_RACK', T: 'TANK', B: 'BULK', S: 'NAMED_CARGO' };
  const letter = /^\w{2}([A-Z])/i.exec(iso ?? '')?.[1]?.toUpperCase();
  if (letter && byIso[letter]) return byIso[letter];
  const t = sizeText ?? '';
  return /reefer/i.test(t) ? 'REEFER' : /open\s*top/i.test(t) ? 'OPEN_TOP' : /flat/i.test(t) ? 'FLAT_RACK' : /tank/i.test(t) ? 'TANK' : /dry|gp|general/i.test(t) ? 'DRY' : undefined;
}

/** Fields of a task that a create / edit call sends (only the ones given). */
export function taskBody(t: Partial<Task>): Record<string, unknown> {
  const b: Record<string, unknown> = {};
  if (t.type) b['type'] = t.type.toUpperCase();
  if (t.priority) b['priority'] = t.priority.toUpperCase();
  if (t.container) b['containerNo'] = t.container;
  // The server otherwise fills the size from its own record, which says 20FT for some 40 ft containers.
  const ft = /^\D*(20|40|45)/.exec(t.containerSize ?? '')?.[1];
  if (ft) b['containerSize'] = ft; // just the number, as Postman sends it ("40"); the API answers "40FT". Sending "40FT" ended up stored as 20FT.
  const type = containerTypeOf(t.containerIso, t.containerSize);
  if (type) b['containerType'] = type;
  if (t.containerIso) b['isoCode'] = t.containerIso.toUpperCase();
  // Inventory Container Type / Movement Category / Special Handling (null when the inventory has none).
  if (t.category) {
    if (t.category.containerType) b['containerType'] = t.category.containerType;
    b['movementCategory'] = t.category.movementCategory || null;
    b['specialHandling'] = t.category.specialHandling || null;
  }
  if (t.source) b['source'] = t.source;
  if (t.dest) b['destination'] = t.dest;
  // An id when the name is in the registered lists, else the typed name itself.
  if (t.equipmentId) b['equipmentId'] = t.equipmentId;
  else if (t.equipment && t.equipment !== 'Unassigned') b['equipment'] = t.equipment;
  if (t.operatorId) b['operatorId'] = t.operatorId;
  else if (t.operator && t.operator !== 'Unassigned') b['operator'] = t.operator;
  if (t.due) b['due'] = iso(t.due); // the server's field is "due" (its error reports field "due")
  if (t.notes !== undefined) b['notes'] = t.notes;
  if (t.groupId) b['groupId'] = t.groupId;
  if (t.dependsOn?.length) b['dependsOn'] = t.dependsOn;
  return b;
}

/** Generates a unique Idempotency-Key header value for retriable task mutations. */
export function newIdempotencyKey(prefix = 'mob'): string {
  const rand = typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function'
    ? crypto.randomUUID()
    : `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`;
  return `${prefix}-${rand}`;
}

/** Current calendar date in IST (`Asia/Kolkata`) as `YYYY-MM-DD`. */
export function todayIstDate(now: Date = new Date()): string {
  try {
    return new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Kolkata', year: 'numeric', month: '2-digit', day: '2-digit' }).format(now);
  } catch {
    const ist = new Date(now.getTime() + 5.5 * 3_600_000);
    return ist.toISOString().slice(0, 10);
  }
}

/** What a create call takes: the task, the override reason and (bulk upload) the planned start, epoch ms, and the customer / job reference. */
export type NewTask = Partial<Task> & { overrideReason?: string; reason?: string; plannedStart?: number; reference?: string };
/** The uploaded file of a bulk create, for the server's audit record (the user comes from the token). */
export interface BulkUpload {
  fileName: string;
  /** The file itself, base64. */
  fileContent: string;
  uploadedAt: string;
  totalRecords: number;
  rejected: { rowNo: number; containerNo: string; errors: string[] }[];
}
/** Body of one new task (POST /tasks, and each entry of the POST /tasks/bulk array). */
export const newTaskBody = (t: NewTask): Record<string, unknown> => ({
  ...taskBody(t),
  ...(t.status ? { status: statusOut(t.status) } : {}),
  ...(t.reason ? { reason: t.reason } : {}),
  ...(t.overrideReason ? { overrideReason: t.overrideReason } : {}),
  ...(t.plannedStart ? { plannedStartTime: iso(t.plannedStart) } : {}),
  ...(t.reference ? { customerReference: t.reference } : {}),
});
/** How one row of a bulk create ended. */
export interface BulkTaskResult { rowNo: number; ok: boolean; taskId: string; error: string }

/** Request body of POST /yard/manual-moves. */
export interface ManualMoveRequest {
  containerNo: string;
  from?: string;
  to: string;
  reason: string;
  notes?: string;
  equipmentId?: string;
  equipment?: string;
  operatorId?: string;
  operator?: string;
}

/** One occupied container slot returned by GET /yard/occupancy. */
export interface YardOccupancyItem {
  slot: string;
  block: string;
  bay?: string | number;
  row?: string | number;
  tier?: string | number;
  containerNo: string;
  containerSize?: string;
  containerType?: string;
  status?: string;
  raw?: any;
}
export interface YardOccupancyResponse {
  items: YardOccupancyItem[];
  total: number;
  block?: string;
  raw: any;
}

/** Logged-in operator profile (GET /operators/me). */
export interface OperatorProfileDto {
  id: string;
  name: string;
  badge: string;
  equipment: string;
  equipmentId: string;
  shift: string;
  zone: string;
  status: string;
  email?: string;
  raw?: any;
}

export interface OperatorShiftBreak {
  start: number;
  end: number | null;
  durationMs: number;
}

/** Shift & break tracking snapshot (GET /operators/me/shift and POST shift/break lifecycle routes). */
export interface OperatorShiftDto {
  date: string;
  status: 'NOT_STARTED' | 'ON_DUTY' | 'ON_BREAK' | 'ENDED' | string;
  startedAt: number | null;
  endedAt: number | null;
  breakStartedAt: number | null;
  breakTotalMs: number;
  breaks: OperatorShiftBreak[];
  raw?: any;
}

/** Operator scan/move ledger row (GET /operators/me/moves). */
export interface OperatorMoveDto {
  id: string;
  at: number;
  containerNo: string;
  type: string;
  action: 'Pick Up' | 'Drop' | 'Manual' | string;
  from: string;
  to: string;
  status: string;
  ok: boolean;
  taskId?: string;
  equipment?: string;
  raw?: any;
}

/** Active operator session row for supervisors (GET /operators/sessions). */
export interface OperatorSessionDto {
  id: string;
  name: string;
  badge: string;
  equipment: string;
  status: 'Online' | 'On Break' | 'Offline' | string;
  location: string;
  tasks: string;
  battery: number | null;
  lastSeenAt?: number;
  raw?: any;
}

/** Single-call KPI counts for the Stacker Operator Home screen (GET /operators/me/task-counts). */
export interface OperatorTaskCounts {
  all: number;
  assigned: number;
  unassigned: number;
  completed: number;
  review: number;
  alerts?: number;
}

export interface TaskQuery {
  view?: 'latest';
  /** Backend tab filter (`assigned|unassigned|completed|all|review`) with cascading grouping and ownership applied server-side. */
  tab?: 'assigned' | 'unassigned' | 'completed' | 'all' | 'review';
  /** When true, server filters strictly to tasks assigned to the logged-in user (no substring false positives). */
  mine?: boolean;
  type?: string; priority?: string; status?: string; operatorId?: string; unassigned?: boolean; equipmentId?: string;
  /** First part of the location (A, C, GATE): source only / source or destination. */
  sourceBlock?: string; locationBlock?: string; containerNo?: string;
  q?: string; dueFrom?: string; dueTo?: string; sla?: string;
  /** Several statuses, comma separated; created time range (ISO). */
  statuses?: string; createdFrom?: string; createdTo?: string;
  sort?: string; page?: number; pageSize?: number;
}

export interface RefItem { id: string; name: string; extra?: any }

// ---------------------------------------------------------------- the service
@Injectable({ providedIn: 'root' })
export class TaskApi {
  private readonly http = inject(HttpClient);
  private readonly base = inject(ApiUrlService).yardOpsApiUrl;
  private readonly parkingAi = inject(ApiUrlService).parkingAiApiUrl;
  private readonly serverState = inject(ServerStateClient, { optional: true }) ?? new ServerStateClient();
  private readonly url = (p: string) => `${this.base}${p}`;

  private params(q: Record<string, unknown>): HttpParams {
    let p = new HttpParams();
    for (const [k, v] of Object.entries(q)) if (v !== undefined && v !== null && v !== '') p = p.set(k, String(v));
    return p;
  }

  // ---- 01-04 Task listing and dashboard metrics
  /** One page of tasks (`GET /tasks`, or `?view=latest` for one row per container). */
  listPage(q: TaskQuery = {}): Observable<{ items: Task[]; total: number }> {
    return this.http.get<any>(this.url('/tasks'), { params: this.params({ page: 1, pageSize: 100, ...q }) }).pipe(
      map((res) => ({ items: asList(res).map(mapTask), total: total(res) })),
    );
  }
  /** Every page of a listing, joined. */
  listTasks(q: TaskQuery = {}): Observable<Task[]> {
    const size = 100; // the server caps pageSize at 100 (asking for 200 still returns 100)
    // Page 1 says how many there are; the other pages then load 6 at a time instead of one after another (a few
    // thousand tasks took dozens of back-to-back calls). Pages are joined in page order.
    return this.listPage({ ...q, page: 1, pageSize: size }).pipe(
      switchMap((first) => {
        const pages = first.items.length >= size ? Math.ceil(Math.max(first.total, 0) / size) : 1;
        if (pages <= 1) return of(first.items);
        return from(Array.from({ length: pages - 1 }, (_, i) => i + 2)).pipe(
          mergeMap((page) => this.listPage({ ...q, page, pageSize: size }).pipe(map((r) => ({ page, items: r.items }))), 6),
          toArray(),
          map((rest) => [...first.items, ...rest.sort((a, b) => a.page - b.page).flatMap((r) => r.items)]),
        );
      }),
    );
  }
  summary(view?: 'latest', q: Pick<TaskQuery, 'type' | 'priority'> = {}): Observable<any> {
    return this.http.get<any>(this.url('/tasks/summary'), { params: this.params({ view, ...q }) }).pipe(map(unwrap));
  }

  // ---- 05-11 Task detail and lifecycle
  getTask(id: string): Observable<Task> {
    return this.http.get<any>(this.url(`/tasks/${id}`)).pipe(map((r) => mapTask(unwrap(r))));
  }
  history(id: string): Observable<StatusEvent[]> {
    return this.http.get<any>(this.url(`/tasks/${id}/history`)).pipe(map((r) => { const u = unwrap(r); return mapHistory(pick(u, 'statusHistory', 'history', 'items') ?? u); }));
  }
  /** Creates a task (and its dig-out tasks when the container is buried); returns the created tasks. */
  createTask(t: NewTask): Observable<Task[]> {
    return executeServerMutation(
      this.serverState,
      this.http.post<any>(this.url('/tasks'), newTaskBody(t)).pipe(
        map((r) => { const u = unwrap(r); const list = asList(u); return (list.length ? list : [u]).map(mapTask); }),
      ),
      { invalidatePrefixes: ['tasks:ref:yardSlots:'] },
    );
  }
  /** POST /tasks/bulk: the upload's details and `tasks`, one array in scheduling order (`sequence` 1, 2, ...); answers one result per row (`rowNo`). */
  createTasksBulk(items: { rowNo: number; task: NewTask }[], upload: BulkUpload): Observable<any[]> {
    return executeServerMutation(
      this.serverState,
      this.http.post<any>(this.url('/tasks/bulk'), { ...upload, tasks: items.map((i, n) => ({ rowNo: i.rowNo, sequence: n + 1, ...newTaskBody(i.task) })) }).pipe(
        map((r) => { const u = unwrap(r); return asList(pick(u, 'results', 'tasks') ?? u); }),
      ),
      { invalidatePrefixes: ['tasks:ref:yardSlots:'] },
    );
  }
  editTask(id: string, patch: Partial<Task>): Observable<Task> {
    return executeServerMutation(this.serverState, this.http.patch<any>(this.url(`/tasks/${id}`), taskBody(patch)).pipe(map((r) => mapTask(unwrap(r)))), {
      invalidatePrefixes: ['tasks:ref:yardSlots:'],
    });
  }
  private idempotencyHeaders(idempotencyKey?: string): HttpHeaders | undefined {
    const k = idempotencyKey?.trim();
    return k ? new HttpHeaders({ 'Idempotency-Key': k }) : undefined;
  }

  setStatus(id: string, status: TStatus, operatorId?: string, operator?: string, idempotencyKey?: string): Observable<unknown> {
    const headers = this.idempotencyHeaders(idempotencyKey);
    return executeServerMutation(
      this.serverState,
      this.http.post(
        this.url(`/tasks/${id}/status`),
        { status: statusOut(status), ...(operatorId ? { operatorId } : operator ? { operator } : {}) },
        headers ? { headers } : undefined,
      ),
      { invalidatePrefixes: ['tasks:ref:yardSlots:', 'tasks:ref:yardOccupancy:'] },
    );
  }
  complete(id: string, stepNo?: number | null, idempotencyKey?: string): Observable<unknown> {
    const headers = this.idempotencyHeaders(idempotencyKey);
    const body = stepNo !== undefined ? { stepNo } : {};
    return executeServerMutation(
      this.serverState,
      this.http.post(this.url(`/tasks/${id}/complete`), body, headers ? { headers } : undefined),
      { invalidatePrefixes: ['tasks:ref:yardSlots:', 'tasks:ref:yardOccupancy:'] },
    );
  }
  cancel(id: string, reason?: string): Observable<unknown> {
    return executeServerMutation(this.serverState, this.http.post(this.url(`/tasks/${id}/cancel`), reason ? { reason } : {}), {
      invalidatePrefixes: ['tasks:ref:yardSlots:'],
    });
  }
  /** Assigns tasks to an operator: by id when the name is a registered operator, else by the typed name. */
  bulkAssign(ids: string[], operatorId: string | undefined, operator: string): Observable<unknown> {
    return this.http.post(this.url('/tasks/bulk/assign'), { taskIds: ids, ...(operatorId ? { operatorId } : { operator }) });
  }
  bulkPriority(ids: string[], priority: TPriority): Observable<unknown> {
    return this.http.post(this.url('/tasks/bulk/priority'), { taskIds: ids, priority: priority.toUpperCase() });
  }
  bulkCancel(ids: string[]): Observable<unknown> {
    return this.http.post(this.url('/tasks/bulk/cancel'), { taskIds: ids });
  }
  /**
   * The task's current status from the server (GET /tasks/{id}/status): the Stacker Operator's Confirm Drop waits for
   * Completed (the server completes the task once the yard reports the drop). Plain text or { status } both work.
   */
  taskStatus(id: string): Observable<TStatus> {
    return this.http.get<any>(this.url(`/tasks/${id}/status`)).pipe(
      map((r) => {
        const u = unwrap(r);
        return statusIn(typeof u === 'object' && u ? pick(u, 'status', 'taskStatus', 'currentStatus') : u);
      }),
    );
  }

  // ---- Yard events (operator pickup check)
  /**
   * True when GET /yard-events lists an event for this container. The container is matched here as well, in case the
   * server ignores the containerNo filter.
   */
  hasYardEvent(containerNo: string): Observable<boolean> {
    const want = containerNo.replace(/\s+/g, '').toUpperCase();
    return this.http.get<any>(this.url('/yard-events'), { params: this.params({ containerNo, Page: 1, PageSize: 50 }) }).pipe(
      map((r) => asList(r).some((e) => String(text(pick(e, 'containerNo', 'containerNumber', 'container_no', 'container')) ?? '').replace(/\s+/g, '').toUpperCase() === want)),
    );
  }

  /** GET /yard-events/recent?Count=: the latest stacker pick / drop events, newest first (no paging). */
  recentYardEvents(count = 50, includeImages?: boolean): Observable<any[]> {
    return this.http
      .get<any>(this.url('/yard-events/recent'), {
        params: this.params({ Count: count, IncludeImages: includeImages === false ? 'false' : undefined }),
      })
      .pipe(map(asList));
  }

  /**
   * GET /yard-events/{id}: one event with its camera images (undefined when the answer does not hold it). The answer is
   * `{ event, task, placement, events, images }`: `events` / `images` also hold the visit's other events (PICK and DROP),
   * so only this event's own images are taken.
   */
  yardEvent(id: string): Observable<any | undefined> {
    return this.http.get<any>(this.url(`/yard-events/${encodeURIComponent(id)}`)).pipe(
      map((r) => {
        const body = unwrap(r);
        const events: any[] = [pick(body, 'event'), ...(pick(body, 'events') ?? []), ...asList(r), body];
        const event = events.find((e) => pick(e, 'id') === id);
        if (!event || pick(event, 'images')?.length) return event;
        return { ...event, images: (pick(body, 'images') ?? []).filter((i: any) => pick(i, 'yardEventId') === id) };
      }),
    );
  }

  /** GET /yard-events: stacker pick / drop events (sensor, GPS, spot, camera images), one page (Yard Events table). */
  yardEvents(page = 1, pageSize = 30, options?: { q?: string; detected?: string }): Observable<{ items: any[]; total: number | null }> {
    return this.http
      .get<any>(this.url('/yard-events'), {
        params: this.params({
          Page: page,
          PageSize: pageSize,
          Q: options?.q?.trim() || undefined,
          Detected: options?.detected?.trim() || undefined,
          IncludeImages: 'false',
        }),
        observe: 'response',
      })
      .pipe(
      map((res) => {
        const r = res.body;
        const items = asList(r);
        // Total events: body totalCount / total, else the X-Total-Count or X-Pagination header; null when the API sends none.
        const fromHeader = () => {
          const h = res.headers.get('X-Total-Count') ?? res.headers.get('x-total-count');
          if (h) return Number(h);
          try { return Number(pick(JSON.parse(res.headers.get('X-Pagination') ?? '{}'), 'totalCount', 'TotalCount', 'total')); } catch { return NaN; }
        };
        const body = Array.isArray(r) ? NaN : Number(pick(unwrap(r), 'totalCount', 'total') ?? NaN);
        const total = !isNaN(body) ? body : fromHeader();
        return { items, total: !isNaN(total) && total >= 0 ? total : null };
      }),
    );
  }

  // ---- 16-19 Containers
  searchContainers(q: string): Observable<Container[]> {
    return this.http.get<any>(this.url('/containers/search'), { params: this.params({ Q: q, Limit: 10 }) }).pipe(map((r) => asList(r).map(mapContainer)));
  }
  container(no: string): Observable<Container> {
    return this.http.get<any>(this.url(`/containers/${encodeURIComponent(no)}`)).pipe(map((r) => mapContainer(unwrap(r))));
  }
  holds(no: string): Observable<{ type: string; reason: string; since: number }[]> {
    return this.http.get<any>(this.url(`/containers/${encodeURIComponent(no)}/holds`)).pipe(
      map((r) => asList(r).map((h) => ({ type: text(pick(h, 'type', 'holdType', 'name')), reason: text(pick(h, 'reason', 'description')), since: ms(pick(h, 'startedAt', 'since', 'startTimestamp', 'createdAt')) }))),
    );
  }
  /** Every task ever created for a container, newest first, cancelled ones included. */
  containerTasks(no: string): Observable<Task[]> {
    return this.http.get<any>(this.url(`/containers/${encodeURIComponent(no)}/tasks`), { params: this.params({ Page: 1, PageSize: 100 }) }).pipe(map((r) => asList(r).map(mapTask)));
  }

  // ---- 20-27 Recommendations, optimization, cascading
  recommend(containerNo: string, extra: Record<string, unknown> = {}): Observable<Recommendation> {
    return this.http.post<any>(this.url('/tasks/recommendations'), { containerNo, ...extra }).pipe(map(mapRecommendation));
  }
  /** Parking AI slot plan for a container move (X-Client-Id / X-Site-Id are added by apiInterceptor). */
  containerMove(body: ContainerMoveRequest): Observable<Recommendation> {
    // Parking AI takes the task type by its label: Pickup -> Export, Drop -> Import (Rehandle / Empty as they are).
    const req = body.task_type ? { ...body, task_type: typeName(body.task_type) } : body;
    return this.http.post<any>(`${this.parkingAi}/planning/container-move`, req).pipe(map(mapContainerMove));
  }
  score(containerNo: string, slot: string): Observable<Alt> {
    return this.http.post<any>(this.url('/tasks/optimization/score'), { containerNo, slot }).pipe(map((r) => mapAlt(unwrap(r))));
  }
  optimization(id: string): Observable<Recommendation> {
    return this.http.get<any>(this.url(`/tasks/${id}/optimization`)).pipe(map(mapRecommendation));
  }
  rerunOptimization(id: string): Observable<Recommendation> {
    return this.http.post<any>(this.url(`/tasks/${id}/optimization/rerun`), {}).pipe(map(mapRecommendation));
  }
  applyOptimization(id: string, slot?: string): Observable<unknown> {
    return this.http.post(this.url(`/tasks/${id}/optimization/apply`), slot ? { slot } : {});
  }
  cascadingPlan(containerNo: string, extra: Record<string, unknown> = {}): Observable<any> {
    return this.http.post<any>(this.url('/tasks/cascading/plan'), { containerNo, ...extra }).pipe(map(unwrap));
  }
  /**
   * POST /tasks/linked: one call creates the whole chain, in order: each dig-out move, then the target's own task.
   * Body exactly as the backend's Swagger shows it (PascalCase). Reads the created tasks from the answer (`tasks`,
   * `Tasks`, `items`, or a plain list).
   */
  createLinked(body: LinkedTasksRequest): Observable<Task[]> {
    return this.http.post<any>(this.url('/tasks/linked'), body).pipe(map((r) => asList(pick(unwrap(r), 'tasks', 'Tasks') ?? r).map(mapTask)));
  }

  /** Where each DROP task places its container (GET /tasks/drop-locations); reads every page. */
  dropLocations(): Observable<DropLocation[]> {
    const SIZE = 200;
    const page = (n: number) => this.http.get<any>(this.url('/tasks/drop-locations'), { params: this.params({ Page: n, PageSize: SIZE }) }).pipe(map((r) => ({ n, rows: this.mapDrops(asList(r)) })));
    return page(1).pipe(
      expand((p) => (p.rows.length >= SIZE && p.n < 25 ? page(p.n + 1) : EMPTY)),
      reduce((all, p) => all.concat(p.rows), [] as DropLocation[]),
    );
  }
  private mapDrops(list: any[]): DropLocation[] {
    return list.map((x: any): DropLocation => {
        const label = (v: any) => String(v ?? '').toLowerCase().replace(/_/g, ' ').replace(/\b\w/g, (c) => c.toUpperCase());
        return {
          containerSize: pick(x, 'containerSize') ?? undefined,
          taskId: String(pick(x, 'taskId', 'id') ?? ''), containerNo: String(pick(x, 'containerNo') ?? ''), cycle: label(pick(x, 'cycle')),
          location: String(pick(x, 'location') ?? ''), taskType: label(pick(x, 'taskType')), tierNo: pick(x, 'tierNo'),
          status: label(pick(x, 'status')), priority: label(pick(x, 'priority')), source: String(pick(x, 'source') ?? ''),
          equipmentId: pick(x, 'equipmentId') ?? '', operatorName: text(pick(x, 'operatorName', 'operator')), due: ms(pick(x, 'due')), createdAt: ms(pick(x, 'createdAt')),
        };
    });
  }
  group(groupId: string): Observable<Task[]> {
    return this.http.get<any>(this.url(`/tasks/groups/${groupId}`)).pipe(map((r) => asList(pick(unwrap(r), 'tasks') ?? r).map(mapTask)));
  }

  // ---- 28-31 Approvals
  requestApproval(body: { taskId?: string; containerNo: string; reason?: string; destination?: string }): Observable<unknown> {
    return this.http.post(this.url('/approvals'), body);
  }
  approvals(status?: 'PENDING' | 'APPROVED' | 'REJECTED'): Observable<any[]> {
    return this.http.get<any>(this.url('/approvals'), { params: this.params({ status }) }).pipe(map(asList));
  }
  approve(id: string): Observable<unknown> {
    return this.http.post(this.url(`/approvals/${id}/approve`), {});
  }
  reject(id: string, reason?: string): Observable<unknown> {
    return this.http.post(this.url(`/approvals/${id}/reject`), reason ? { reason } : {});
  }

  // ---- 32-35 Settings and audit
  getSettings(): Observable<Partial<Settings>> {
    return this.serverState.query('tasks:settings', () => this.http.get<any>(this.url('/tasks/settings')).pipe(map(mapSettings)), { ttlMs: 60_000 });
  }
  saveSettings(s: Settings): Observable<unknown> {
    return executeServerMutation(
      this.serverState,
      this.http.put(this.url('/tasks/settings'), {
        mode: MODE_OUT[s.mode], tempArea: s.tempArea, maxTempHours: s.maxTempHours,
        preferSameBlock: s.sameBlock, avoidCriticalBlocks: s.avoidCritical, considerVesselSequence: s.vesselSequence,
        weights: Object.fromEntries(WEIGHT_KEYS.map((k, i) => [k, s.weights[i] ?? 0])),
      }),
      { invalidatePrefixes: ['tasks:settings'] },
    );
  }
  taskAudit(id: string): Observable<AuditEntry[]> {
    return this.http.get<any>(this.url(`/tasks/${id}/audit`), { params: this.params({ Page: 1, PageSize: 100 }) }).pipe(map((r) => asList(r).map(mapAudit).filter((a) => a.at > 0)));
  }
  adminAudit(q: { entity?: string; from?: string; to?: string; page?: number; pageSize?: number } = {}): Observable<AuditEntry[]> {
    // GET /audit?Page=&PageSize= (all tasks); the gateway needs both paging values.
    return this.http.get<any>(this.url('/audit'), { params: this.params({ Page: q.page ?? 1, PageSize: q.pageSize ?? 50, entity: q.entity, from: q.from, to: q.to }) }).pipe(
      map((r) => asList(r).map((a) => { const e = mapAudit(a); const id = text(pick(a, 'taskId')); return id ? { ...e, detail: `${id} · ${e.detail}` } : e; }).filter((a) => a.at > 0)),
    );
  }

  // ---- Yard manual moves & occupancy
  /** POST /yard/manual-moves: creates a completed REHANDLE task, moves placement, and logs yard event. */
  manualMove(body: ManualMoveRequest): Observable<any> {
    const payload: Record<string, unknown> = {
      containerNo: body.containerNo.trim().toUpperCase(),
      to: body.to.trim().toUpperCase(),
      reason: body.reason,
      ...(body.from?.trim() ? { from: body.from.trim().toUpperCase() } : {}),
      ...(body.notes?.trim() ? { notes: body.notes.trim() } : {}),
      ...(body.equipmentId?.trim() ? { equipmentId: body.equipmentId.trim() } : body.equipment?.trim() ? { equipment: body.equipment.trim() } : {}),
      ...(body.operatorId?.trim() ? { operatorId: body.operatorId.trim() } : body.operator?.trim() ? { operator: body.operator.trim() } : {}),
    };
    return executeServerMutation(this.serverState, this.http.post<any>(this.url('/yard/manual-moves'), payload).pipe(map(unwrap)), {
      invalidatePrefixes: ['tasks:ref:yardSlots:', 'tasks:ref:yardOccupancy:'],
    });
  }
  /** GET /yard/occupancy (optional ?block=B): lightweight list of containers currently in the yard. */
  yardOccupancy(block?: string): Observable<YardOccupancyResponse> {
    return this.http.get<any>(this.url('/yard/occupancy'), { params: this.params({ block: block?.trim() || undefined }) }).pipe(
      map((res) => mapYardOccupancy(res, block?.trim() || undefined)),
    );
  }

  // ---- Operator profile, task counts, shift/break tracking, moves & active sessions
  /** GET /operators/me/task-counts: single-call Home KPI counts (cascading groups counted as 1 task). */
  operatorTaskCounts(): Observable<OperatorTaskCounts> {
    return this.http.get<any>(this.url('/operators/me/task-counts')).pipe(map(mapOperatorTaskCounts));
  }
  /** GET /operators/me: logged-in operator profile. */
  operatorMe(): Observable<OperatorProfileDto> {
    return this.http.get<any>(this.url('/operators/me')).pipe(map(mapOperatorProfile));
  }
  /** GET /operators/me/shift (optional ?date=YYYY-MM-DD, defaults to today IST). */
  operatorShift(date?: string): Observable<OperatorShiftDto> {
    return this.http.get<any>(this.url('/operators/me/shift'), { params: this.params({ date: date?.trim() || undefined }) }).pipe(
      map((res) => mapOperatorShift(res, date)),
    );
  }
  /** POST /operators/me/shift/start: starts today's shift (no body). */
  startOperatorShift(): Observable<OperatorShiftDto> {
    return this.http.post<any>(this.url('/operators/me/shift/start'), null).pipe(map((res) => mapOperatorShift(res)));
  }
  /** POST /operators/me/break/start: starts a break (no body). */
  startOperatorBreak(): Observable<OperatorShiftDto> {
    return this.http.post<any>(this.url('/operators/me/break/start'), null).pipe(map((res) => mapOperatorShift(res)));
  }
  /** POST /operators/me/break/end: ends the active break (no body). */
  endOperatorBreak(): Observable<OperatorShiftDto> {
    return this.http.post<any>(this.url('/operators/me/break/end'), null).pipe(map((res) => mapOperatorShift(res)));
  }
  /** POST /operators/me/shift/end: ends today's shift (no body). */
  endOperatorShift(): Observable<OperatorShiftDto> {
    return this.http.post<any>(this.url('/operators/me/shift/end'), null).pipe(map((res) => mapOperatorShift(res)));
  }
  /** GET /operators/me/moves (optional ?date=YYYY-MM-DD): logged-in operator scan & move history. */
  operatorMoves(date?: string): Observable<OperatorMoveDto[]> {
    return this.http.get<any>(this.url('/operators/me/moves'), { params: this.params({ date: date?.trim() || undefined }) }).pipe(
      map((res) => asList(res).map(mapOperatorMove)),
    );
  }
  /** GET /operators/sessions: active operator sessions for supervisors. */
  operatorSessions(): Observable<OperatorSessionDto[]> {
    return this.http.get<any>(this.url('/operators/sessions')).pipe(map((res) => asList(res).map(mapOperatorSession)));
  }

  // ---- 36-39 Reference data
  operators(): Observable<RefItem[]> {
    return this.serverState.query(
      'tasks:ref:operators',
      () => this.http.get<any>(this.url('/operators')).pipe(map((r) => asList(r).map((o) => ({ id: String(pick(o, 'id', 'operatorId')), name: text(pick(o, 'name', 'fullName', 'operatorName')), extra: o })))),
      { ttlMs: 30_000 },
    );
  }
  yardSlots(q: { block?: string; available?: boolean } = {}): Observable<RefItem[]> {
    return this.serverState.query(
      `tasks:ref:yardSlots:${q.block ?? ''}|${q.available ?? ''}`,
      () => this.http.get<any>(this.url('/yard/slots'), { params: this.params({ Block: q.block, Available: q.available }) }).pipe(map((r) => asList(r).map((s) => ({ id: String(pick(s, 'id', 'slotId') ?? ''), name: text(pick(s, 'slot', 'slotCode', 'code', 'name')), extra: s })))),
      { ttlMs: 20_000 },
    );
  }
  tempAreas(): Observable<RefItem[]> {
    return this.serverState.query(
      'tasks:ref:tempAreas',
      () => this.http.get<any>(this.url('/yard/temp-areas')).pipe(map((r) => asList(r).map((s) => ({ id: String(pick(s, 'id') ?? ''), name: text(pick(s, 'id', 'code', 'slot', 'name')), extra: s })))),
      { ttlMs: 30_000 },
    );
  }
  sites(): Observable<RefItem[]> {
    return this.serverState.query(
      'tasks:ref:sites',
      () => this.http.get<any>(this.url('/sites')).pipe(map((r) => asList(r).map((s) => ({ id: String(pick(s, 'id', 'siteId')), name: text(pick(s, 'name', 'siteName')), extra: s })))),
      { ttlMs: 60_000 },
    );
  }

  // ---- 40-43 Equipment
  equipment(): Observable<EquipmentDto[]> {
    return this.serverState.query(
      'tasks:eq:all',
      () => this.http.get<any>(this.url('/equipment'), { params: this.params({ Page: 1, PageSize: 200 }) }).pipe(map((r) => asList(r).map(mapEquipment).filter((e) => e.code))),
      { ttlMs: 30_000 },
    );
  }
  /** One page of GET /equipment (Equipment screen table), with the API's total. */
  equipmentPage(page = 1, pageSize = 10): Observable<{ items: EquipmentDto[]; total: number }> {
    return this.http.get<any>(this.url('/equipment'), { params: this.params({ Page: page, PageSize: pageSize }) }).pipe(
      map((r) => ({ items: asList(r).map(mapEquipment).filter((e) => e.code), total: total(r) })),
    );
  }
  createEquipment(e: Partial<EquipmentDto>): Observable<unknown> {
    return executeServerMutation(this.serverState, this.http.post(this.url('/equipment'), equipmentBody(e)), {
      invalidatePrefixes: ['tasks:eq:'],
    });
  }
  updateEquipment(id: string, e: Partial<EquipmentDto>): Observable<unknown> {
    return executeServerMutation(this.serverState, this.http.put(this.url(`/equipment/${id}`), equipmentBody(e)), {
      invalidatePrefixes: ['tasks:eq:'],
    });
  }
  deleteEquipment(id: string): Observable<unknown> {
    return executeServerMutation(this.serverState, this.http.delete(this.url(`/equipment/${id}`)), {
      invalidatePrefixes: ['tasks:eq:'],
    });
  }

}

// ---------------------------------------------------------------- audit and equipment shapes
export interface AuditEntry { at: number; action: string; by: string; detail: string }
function mapAudit(a: any): AuditEntry {
  return {
    at: ms(pick(a, 'performedAt', 'at', 'timestamp', 'createdAt', 'occurredAt', 'time', 'changedAt', 'eventTime', 'createdOn')),
    action: text(pick(a, 'action', 'event', 'type')),
    by: text(pick(a, 'performedBy', 'user', 'userName', 'changedBy', 'by', 'actor')),
    detail: text(pick(a, 'detail', 'details', 'description', 'message')),
  };
}

export interface EquipmentDto { id: string; code: string; name: string; type: string; status: 'AVAILABLE' | 'MAINTENANCE' | 'OFFLINE' | string; raw?: any }
function mapEquipment(e: any): EquipmentDto {
  return {
    id: String(pick(e, 'equipmentId', 'id') ?? ''),
    code: text(pick(e, 'equipmentId', 'code', 'equipmentCode', 'equipmentNo', 'name')),
    name: text(pick(e, 'name', 'equipmentName', 'code')),
    type: text(pick(e, 'type', 'equipmentType')),
    status: key(pick(e, 'status')) || 'AVAILABLE',
    raw: e,
  };
}
function equipmentBody(e: Partial<EquipmentDto>): Record<string, unknown> {
  const r = e.raw ?? {};
  return {
    equipmentId: e.code, type: e.type, status: e.status, // status as the server lists it: Active, Maintenance ...
    makeModel: r['makeModel'] ?? '', serialNumber: r['serialNumber'] ?? '', assignedOperator: r['assignedOperator'] ?? null,
    ...(r['currentLocation'] !== undefined ? { currentLocation: r['currentLocation'] } : {}),
  };
}

// ---------------------------------------------------------------- yard occupancy & operator mappers
export function mapYardOccupancy(res: any, requestedBlock?: string): YardOccupancyResponse {
  const r = unwrap(res);
  const rawList = Array.isArray(r)
    ? r
    : ['containers', 'slots', 'occupancy', 'positions', 'items', 'rows', 'results', 'data']
        .map((k) => r?.[k])
        .find((v) => Array.isArray(v)) ?? [];
  const items: YardOccupancyItem[] = rawList
    .map((x: any): YardOccupancyItem => {
      const slot = text(pick(x, 'slot', 'slotCode', 'location', 'parkingSpot', 'spot', 'code', 'position'));
      const block = text(pick(x, 'block', 'blockName', 'zone')) || (slot ? slot.split('-')[0] : '') || (requestedBlock ?? '');
      return {
        slot,
        block,
        bay: pick(x, 'bay', 'bayNo'),
        row: pick(x, 'row', 'rowNo'),
        tier: pick(x, 'tier', 'tierNo'),
        containerNo: String(pick(x, 'containerNo', 'containerNumber', 'container', 'no') ?? ''),
        containerSize: text(pick(x, 'containerSize', 'size')) || undefined,
        containerType: text(pick(x, 'containerType', 'type')) || undefined,
        status: text(pick(x, 'status', 'state')) || undefined,
        raw: x,
      };
    })
    .filter((i) => !!(i.containerNo || i.slot));
  const count = Number(pick(res, 'total', 'totalCount', 'count', 'occupiedCount') ?? pick(r, 'total', 'totalCount', 'count', 'occupiedCount') ?? items.length);
  return {
    items,
    total: Number.isFinite(count) && count >= items.length ? count : items.length,
    block: text(pick(r, 'block')) || requestedBlock,
    raw: r,
  };
}

export function mapOperatorTaskCounts(res: any): OperatorTaskCounts {
  const r = unwrap(res) ?? {};
  const n = (...keys: string[]) => Number(pick(r, ...keys) ?? 0) || 0;
  const alertsRaw = pick(r, 'alerts', 'openAlerts', 'alertCount');
  return {
    all: n('all', 'total'),
    assigned: n('assigned'),
    unassigned: n('unassigned'),
    completed: n('completed'),
    review: n('review', 'inReview'),
    ...(alertsRaw !== undefined ? { alerts: Number(alertsRaw) || 0 } : {}),
  };
}

export function mapOperatorProfile(res: any): OperatorProfileDto {
  const r = unwrap(res) ?? {};
  const eq = pick(r, 'equipment', 'assignedEquipment', 'equipmentName');
  return {
    id: String(pick(r, 'id', 'operatorId', 'userId') ?? ''),
    name: text(pick(r, 'name', 'fullName', 'displayName', 'operatorName', 'userName')),
    badge: text(pick(r, 'badge', 'badgeNo', 'employeeCode', 'code', 'operatorCode')),
    equipment: text(eq) || text(pick(r, 'equipmentCode', 'equipmentId')),
    equipmentId: String(pick(r, 'equipmentId') ?? pick(eq, 'id', 'equipmentId') ?? ''),
    shift: text(pick(r, 'shift', 'shiftName', 'shiftWindow')),
    zone: text(pick(r, 'zone', 'assignedZone', 'block', 'area')),
    status: text(pick(r, 'status', 'dutyStatus', 'shiftStatus')) || 'On Duty',
    email: text(pick(r, 'email')) || undefined,
    raw: r,
  };
}

export function mapOperatorShift(res: any, fallbackDate?: string): OperatorShiftDto {
  const r0 = unwrap(res) ?? {};
  const r = pick(r0, 'shift') && typeof pick(r0, 'shift') === 'object' ? { ...r0, ...pick(r0, 'shift') } : r0;
  const startedAt = ms(pick(r, 'startedAt', 'shiftStart', 'shiftStartedAt', 'startTime', 'clockInAt')) || null;
  const endedAt = ms(pick(r, 'endedAt', 'shiftEnd', 'shiftEndedAt', 'endTime', 'clockOutAt')) || null;
  const rawBreaks = asList(pick(r, 'breaks', 'breakLogs', 'breakHistory'));
  const breaks: OperatorShiftBreak[] = rawBreaks.map((b: any) => {
    const start = ms(pick(b, 'startedAt', 'start', 'startTime', 'breakStart'));
    const end = ms(pick(b, 'endedAt', 'end', 'endTime', 'breakEnd')) || null;
    const rawMs = Number(pick(b, 'durationMs'));
    const rawSec = Number(pick(b, 'durationSeconds', 'durationSec'));
    const rawMin = Number(pick(b, 'durationMinutes', 'minutes'));
    const durationMs = Number.isFinite(rawMs) && rawMs > 0
      ? rawMs
      : Number.isFinite(rawSec) && rawSec > 0
        ? rawSec * 1000
        : Number.isFinite(rawMin) && rawMin > 0
          ? rawMin * 60_000
          : start && end
            ? Math.max(0, end - start)
            : 0;
    return { start, end, durationMs };
  }).filter((b) => b.start > 0);
  const openBreak = breaks.find((b) => !b.end);
  const breakStartedAt = ms(pick(r, 'breakStartedAt', 'activeBreakStart', 'activeBreakStartedAt', 'currentBreakStartedAt', 'breakStart')) || openBreak?.start || null;
  const totalMsRaw = pick(r, 'breakTotalMs', 'totalBreakMs', 'breakMs');
  const totalSecRaw = pick(r, 'totalBreakSeconds', 'breakSeconds');
  const totalMinRaw = pick(r, 'totalBreakMinutes', 'breakMinutes');
  const breakTotalMs = totalMsRaw != null
    ? Number(totalMsRaw) || 0
    : totalSecRaw != null
      ? (Number(totalSecRaw) || 0) * 1000
      : totalMinRaw != null
        ? (Number(totalMinRaw) || 0) * 60_000
        : breaks.filter((b) => !!b.end).reduce((sum, b) => sum + b.durationMs, 0);
  const rawStatus = key(pick(r, 'status', 'shiftStatus', 'dutyStatus'));
  const status = rawStatus === 'ON_BREAK' || rawStatus === 'BREAK' || (!!breakStartedAt && !endedAt)
    ? 'ON_BREAK'
    : rawStatus === 'ENDED' || rawStatus === 'COMPLETED' || rawStatus === 'CLOSED' || !!endedAt
      ? 'ENDED'
      : rawStatus === 'NOT_STARTED' || rawStatus === 'NONE' || (!startedAt && !rawStatus)
        ? 'NOT_STARTED'
        : 'ON_DUTY';
  const dateStr = text(pick(r, 'date', 'shiftDate')) || fallbackDate || todayIstDate();
  return {
    date: dateStr.slice(0, 10),
    status,
    startedAt,
    endedAt,
    breakStartedAt: status === 'ON_BREAK' ? breakStartedAt : null,
    breakTotalMs: Math.max(0, breakTotalMs),
    breaks,
    raw: r,
  };
}

export function mapOperatorMove(x: any): OperatorMoveDto {
  const rawAction = key(pick(x, 'action', 'eventType', 'moveType', 'kind', 'type'));
  const action = rawAction.includes('PICK')
    ? 'Pick Up'
    : rawAction.includes('DROP') || rawAction.includes('COMPLET')
      ? 'Drop'
      : rawAction.includes('MANUAL') || rawAction.includes('REHANDLE')
        ? 'Manual'
        : text(pick(x, 'action', 'eventType', 'moveType')) || 'Manual';
  const st = text(pick(x, 'status', 'result', 'state')) || 'Verified';
  const stKey = key(st);
  const ok = pick(x, 'ok', 'verified', 'success') != null
    ? !!pick(x, 'ok', 'verified', 'success')
    : !stKey.includes('FAIL') && !stKey.includes('ERROR') && !stKey.includes('REJECT');
  return {
    id: String(pick(x, 'id', 'eventId', 'moveId', 'taskId') ?? ''),
    at: ms(pick(x, 'at', 'occurredAt', 'timestamp', 'completedAt', 'createdAt', 'time')),
    containerNo: String(pick(x, 'containerNo', 'containerNumber', 'container') ?? ''),
    type: text(pick(x, 'taskType', 'type', 'containerType', 'sizeType')) || 'Rehandle',
    action,
    from: text(pick(x, 'from', 'fromLocation', 'source', 'sourceSlot')),
    to: text(pick(x, 'to', 'toLocation', 'destination', 'dest', 'destinationSlot')),
    status: st,
    ok,
    taskId: text(pick(x, 'taskId', 'taskNo')) || undefined,
    equipment: text(pick(x, 'equipment', 'equipmentCode', 'equipmentId')) || undefined,
    raw: x,
  };
}

export function mapOperatorSession(x: any): OperatorSessionDto {
  const rawStatus = key(pick(x, 'status', 'state', 'dutyStatus', 'shiftStatus'));
  const isOnline = pick(x, 'online', 'isOnline', 'active', 'isActive');
  const status = rawStatus === 'ON_BREAK' || rawStatus === 'BREAK'
    ? 'On Break'
    : rawStatus === 'OFFLINE' || rawStatus === 'ENDED' || isOnline === false
      ? 'Offline'
      : 'Online';
  const batteryRaw = pick(x, 'battery', 'batteryPercent', 'batteryLevel');
  const battery = batteryRaw != null && Number.isFinite(Number(batteryRaw)) ? Math.round(Number(batteryRaw)) : null;
  const done = pick(x, 'completedTasks', 'tasksCompleted', 'doneCount');
  const totalTasks = pick(x, 'totalTasks', 'assignedTasks', 'taskCount');
  const tasks = text(pick(x, 'tasks', 'taskProgress')) || (done != null && totalTasks != null ? `${done}/${totalTasks}` : done != null ? String(done) : '-');
  return {
    id: String(pick(x, 'id', 'operatorId', 'userId', 'sessionId') ?? ''),
    name: text(pick(x, 'name', 'operatorName', 'fullName', 'displayName')) || 'Operator',
    badge: text(pick(x, 'badge', 'badgeNo', 'employeeCode', 'operatorCode', 'code')),
    equipment: text(pick(x, 'equipment', 'equipmentCode', 'equipmentName', 'equipmentId')) || '-',
    status,
    location: text(pick(x, 'location', 'currentLocation', 'lastLocation', 'zone', 'block')) || '-',
    tasks,
    battery,
    lastSeenAt: ms(pick(x, 'lastSeenAt', 'lastActiveAt', 'updatedAt', 'timestamp')) || undefined,
    raw: x,
  };
}
