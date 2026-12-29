import { slotLabel } from 'app/features/yard-map/yard-map.service';
import { fmtDateTime } from 'shared/types/inventory/inventory-view';
import { pick, realValue } from 'shared/services/inventory-api.service';
import { parseAnyDate } from 'shared/utility/date-filter.util';
import { Task } from 'app/features/tasks/task-models';

/** A Gate In / Gate Out of a container. */
export interface GateRow {
  t: number;
  out: boolean;
  /** OCR confidence, %. */
  conf: number | null;
  actor?: string;
  device?: string;
  truck?: string;
  driver?: string;
}

const SAME_EVENT_MS = 60_000;

/** The gate events in GET /inventory/containers/{no}/audit (the trail also holds edits, holds...). */
export function gateRowsOfAudit(rows: any[]): GateRow[] {
  return rows.flatMap((a): GateRow[] => {
    const kind = /^gate[\s_-]?(in|out)$/i.exec(String(pick(a, 'action') ?? '').trim());
    const t = parseAnyDate(pick(a, 'at', 'createdAt', 'timestamp'))?.getTime();
    if (!kind || t == null || isNaN(t)) return [];
    const conf = /(\d+(?:\.\d+)?)\s*%/.exec(String(pick(a, 'text', 'description') ?? ''));
    return [{ t, out: kind[1].toLowerCase() === 'out', conf: conf ? Math.round(Number(conf[1])) : null, actor: realValue(pick(a, 'actor', 'user', 'userName', 'performedBy')) || undefined }];
  });
}

/** The truck, driver and device of the same gate events, which only the gate visits carry. */
export function withVisitDetails(rows: GateRow[], visits: GateRow[]): GateRow[] {
  return rows.map((r) => {
    const v = visits.find((x) => x.out === r.out && Math.abs(x.t - r.t) <= SAME_EVENT_MS);
    return v ? { ...r, device: v.device, truck: v.truck, driver: v.driver, conf: r.conf ?? v.conf } : r;
  });
}

/** One event of the history. `facts` holds only what is known. */
export interface HistoryStep {
  kind: 'in' | 'out' | 'drop';
  seq: number;
  t: number;
  title: string;
  at: string;
  tone: 'green' | 'blue' | 'amber';
  /** From → to. */
  path: string;
  /** Where the container is after it. */
  place: string;
  badge?: string;
  /** Who and what did it, in one line. */
  by: string;
  facts: { icon: string; label: string; value: string; missing?: boolean }[];
}

/** Where a drop was made, "18.902439, 73.046878" (6 decimals = about 10 cm), or '' without a GPS fix. */
export function gpsOf(drop: any): string {
  const gps = pick(drop, 'gps');
  const [lat, lng] = [pick(drop, 'latitude') ?? pick(gps, 'latitude'), pick(drop, 'longitude') ?? pick(gps, 'longitude')].map((v) => (v == null ? NaN : Number(v)));
  return isNaN(lat) || isNaN(lng) || (!lat && !lng) ? '' : `${lat.toFixed(6)}, ${lng.toFixed(6)}`;
}

const TASK_MATCH_MS = 30 * 60_000;
const same = (a: string, b: string): boolean => a.trim().toUpperCase() === b.trim().toUpperCase();

/**
 * The task a drop completed. The drops do not name it, but the backend puts the drop's location on the task it completes:
 * a completed task to the same place, closest in time (30 minutes at most) to the drop or to when it reached the server.
 */
export function taskOfDrop(drop: any, tasks: Task[]): Task | undefined {
  const size = pick(drop, 'containerSize');
  const spot = slotLabel(String(pick(drop, 'parkingSpotName') ?? 'UNKNOWN'), size);
  const times = [pick(drop, 'eventTimestamp', 'capturedAt'), pick(drop, 'createdAt')].map((v) => parseAnyDate(v)?.getTime() ?? NaN).filter((t) => !isNaN(t));
  const gap = (t: Task) => Math.min(...times.map((x) => Math.abs(x - t.completedAt!)));
  return tasks
    .filter((t) => t.status === 'Completed' && t.completedAt && same(slotLabel(t.dest, size), spot) && gap(t) <= TASK_MATCH_MS)
    .sort((a, b) => gap(a) - gap(b))[0];
}

/** Movement history, newest first: the gate events and, between them, the yard drops (GET /yard-events/container-drops). */
export function movementSteps(gate: GateRow[], drops: any[], tasks: Task[], tr: (key: string) => string): HistoryStep[] {
  const steps: HistoryStep[] = [];
  const all = [
    ...gate.map((g) => ({ t: g.t, g, d: undefined as any })),
    ...drops.map((d) => ({ t: parseAnyDate(pick(d, 'eventTimestamp', 'capturedAt', 'createdAt'))?.getTime() ?? NaN, g: undefined, d })),
  ].filter((x) => !isNaN(x.t)).sort((a, b) => a.t - b.t);
  const join = (...v: (string | undefined)[]) => v.filter(Boolean).join(' · ');
  const known = (list: [icon: string, key: string, value: string | undefined][]) => list.filter((f) => f[2]).map(([icon, key, value]) => ({ icon, label: tr(key), value: value! }));

  let from = ''; // where the container was before this step, within the same stay
  let last = ''; // the same, with the coordinates of an unknown location
  for (const { t, g, d } of all) {
    const base = { seq: steps.length + 1, t, at: fmtDateTime(new Date(t).toISOString()) };
    if (g) {
      const place = tr(g.out ? 'INVENTORY.EXIT_GATE' : 'INVENTORY.TERMINAL_GATE');
      const who = g.actor ?? 'OCR Gate System';
      steps.push({
        ...base, kind: g.out ? 'out' : 'in', title: tr(g.out ? 'INVENTORY.GATE_OUT' : 'INVENTORY.GATE_IN'), tone: g.out ? 'blue' : 'green',
        path: g.out && from ? `${from} → ${place}` : place, place, badge: g.conf == null ? undefined : `OCR ${g.conf}%`, by: join(who, g.truck),
        facts: known([['badge', 'INVENTORY.RECORDED_BY', who], ['videocam', 'INVENTORY.GATE_DEVICE', g.device], ['local_shipping', 'INVENTORY.TRUCK', g.truck], ['person', 'INVENTORY.DRIVER', g.driver]]),
      });
      from = last = g.out ? '' : place;
      continue;
    }
    const name = realValue(pick(d, 'parkingSpotName'));
    const size = realValue(pick(d, 'containerSize'));
    const gps = gpsOf(d);
    const unknown = !name || /^unknown/i.test(name);
    const spot = unknown ? tr('INVENTORY.UNKNOWN_LOCATION') : slotLabel(name, size);
    const place = unknown && gps ? `${spot} (${gps})` : spot;
    const raw = Number(pick(d, 'containerConfidence'));
    const machine = realValue(pick(d, 'deviceId'));
    const tier = realValue(pick(d, 'tier'));
    const type = realValue(pick(d, 'sensorType')).toLowerCase().replace(/_/g, ' ').replace(/^./, (c) => c.toUpperCase());
    const task = taskOfDrop(d, tasks);
    const operator = task && task.operator !== 'Unassigned' ? task.operator : '';
    steps.push({
      ...base, kind: 'drop', title: tr('INVENTORY.YARD_DROP'), tone: 'amber', place, path: from && last !== place ? `${from} → ${place}` : place,
      badge: raw > 0 ? `OCR ${Math.round(raw <= 1 ? raw * 100 : raw)}%` : undefined, by: join(operator, machine),
      facts: [
        { icon: 'person', label: tr('INVENTORY.OPERATOR'), value: operator || tr('INVENTORY.NOT_RECORDED'), missing: !operator },
        ...known([
          ['precision_manufacturing', 'INVENTORY.MACHINE', machine], ['sensors', 'INVENTORY.SENSOR', join(type, realValue(pick(d, 'sensorId')))],
          ['layers', 'INVENTORY.TIER', tier], ['straighten', 'FILTER.SIZE', size], ['my_location', 'INVENTORY.GPS', gps], ['assignment', 'INVENTORY.TASK', task?.id],
        ]),
      ],
    });
    from = spot;
    last = place;
  }
  return steps.reverse();
}
