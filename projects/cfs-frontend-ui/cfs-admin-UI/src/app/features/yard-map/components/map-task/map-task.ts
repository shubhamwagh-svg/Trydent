import { Alt } from '../../../tasks/task-models';
import { ParkingSlot } from '../../yard-map.models';
import { dropSlots, tierName } from '../../yard-map.service';

/** Create Task on the Yard Map: which containers a selection holds, their work order and their destinations. No API calls here. */

/** Most 20 ft slots one selection can have. */
export const MAX_TASK_SLOTS = 5;

/** A container standing in the yard. */
export interface Box {
  no: string;
  size: 20 | 40;
  tier: number;
  /** Where it stands, with its tier: B-1-B-G. */
  location: string;
  /** The 20 ft slots it stands on (two for a 40 ft). */
  cells: string[];
}

/** 20 ft slots a slot as drawn takes: a 40 ft block is two. */
export const slotCount = (s: Pick<ParkingSlot, 'isoCode' | 'name'>): number => (s.isoCode === '40FT' ? (dropSlots(s.name)?.names.length ?? 1) : 1);

/** The containers standing on these slots, each once, slot by slot and top tier first. A drop still to happen is not there yet. */
export function boxesOf(slots: ParkingSlot[]): Box[] {
  const seen = new Map<string, Box>();
  for (const s of slots) {
    for (const t of [...(s.tiers ?? [])].sort((a, b) => b.tier - a.tier)) {
      if (!/complet/i.test(t.status) || seen.has(t.containerNo)) continue;
      seen.set(t.containerNo, { no: t.containerNo, size: t.size, tier: t.tier, location: `${t.location}-${tierName(t.tier)}`, cells: dropSlots(t.location, t.size)?.names ?? [t.location] });
    }
  }
  return [...seen.values()];
}

const share = (a: string[], b: string[]): boolean => a.some((c) => b.includes(c));
/** `a` stands on top of `b` (directly or higher up). */
export const isOver = (a: Box, b: Box): boolean => a.tier > b.tier && share(a.cells, b.cells);

/**
 * Work order: the sub containers, then the main one last (the server makes the last task of a chain its main task).
 * Without `main`, it is the lowest container of the first slot.
 */
export function workOrder(boxes: Box[], firstSlot: ParkingSlot | undefined, main?: string): Box[] {
  const first = firstSlot ? boxesOf([firstSlot]).at(-1)?.no : undefined;
  const target = boxes.find((b) => b.no === (main ?? first)) ?? boxes.at(-1);
  if (!target) return [];
  const subs = boxes.filter((b) => b !== target);
  // Stack by stack; a 40 ft across two stacks can make that wrong, then simply the highest tiers first.
  const bad = subs.some((b, i) => subs.slice(i + 1).some((later) => isOver(later, b)));
  return [...(bad ? [...subs].sort((a, b) => b.tier - a.tier) : subs), target];
}

/** The container on top of `rows[i]` that is still there when its turn comes: later in the order, or not in the task at all. */
export function blockerOf(i: number, rows: Box[], yard: Box[]): { no: string; inTask: boolean } | undefined {
  const later = rows.slice(i + 1).find((b) => isOver(b, rows[i]));
  if (later) return { no: later.no, inTask: true };
  const left = yard.find((b) => !rows.some((r) => r.no === b.no) && isOver(b, rows[i]));
  return left && { no: left.no, inTask: false };
}

const NOT_A_SLOT = /^(GATE|TEMP|TMP|BUFFER|WORKSHOP|VESSEL|RAIL|TRUCK)/;
export const tidyDest = (v: string): string => v.trim().toUpperCase().replace(/\s+/g, ' ');

/** Why a destination cannot be used for `rows[i]` (translation key), '' when it can. Empty is fine: it is optional. */
export function destError(dest: string, i: number, rows: Box[], dests: ReadonlyMap<string, string>, yard: Box[], slots: ReadonlySet<string>): string {
  if (!dest || NOT_A_SLOT.test(dest)) return '';
  const box = rows[i];
  const at = dropSlots(dest, box.size);
  if (!at || !at.names.every((n) => slots.has(n))) return 'YARD.MAP_TASK_ERR_SLOT';
  if (at.size === 40 && box.size === 20) return 'YARD.MAP_TASK_ERR_SIZE';
  const here = (cells: string[], tier: number | undefined) => share(cells, at.names) && tier === at.tier;
  if (here(box.cells, box.tier)) return 'YARD.MAP_TASK_ERR_SAME';
  if (at.tier == null) return '';
  const taken = rows.some((r) => {
    const other = r.no !== box.no && dests.get(r.no) ? dropSlots(dests.get(r.no)!, r.size) : null;
    return !!other && here(other.names, other.tier);
  });
  if (taken) return 'YARD.MAP_TASK_ERR_TAKEN';
  const moved = new Set(rows.slice(0, i).map((r) => r.no)); // their places are free by then
  return yard.some((b) => !moved.has(b.no) && b.no !== box.no && here(b.cells, b.tier)) ? 'YARD.MAP_TASK_ERR_OCCUPIED' : '';
}

/**
 * Destination of every container: what was typed (an emptied box stays empty), else the first suggestion that is free,
 * not given to another container, and not on a stack this task is clearing.
 */
export function destinations(rows: Box[], typed: ReadonlyMap<string, string>, options: (no: string) => Alt[], yard: Box[], slots: ReadonlySet<string>): Map<string, string> {
  const out = new Map(typed);
  const clearing = rows.flatMap((r) => r.cells);
  rows.forEach((r, i) => {
    if (typed.has(r.no)) return;
    const pick = options(r.no)
      .map((o) => tidyDest(o.slot))
      .find((d) => !destError(d, i, rows, out, yard, slots) && !share(dropSlots(d, r.size)?.names ?? [], clearing));
    out.set(r.no, pick ?? '');
  });
  return out;
}
