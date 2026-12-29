import type { GpsPoint } from './yard-map.models';

/**
 * Canvas view: the yard as a clean drawing. Every slot keeps its name and its place in the block, but the rows are
 * straight: in a block, all slots of row A lie on one line, row B on the next, and so on. Only the drawing moves; the
 * real GPS position of a slot is never changed.
 */
export interface LayoutSlot {
  id: string;
  name: string;
  points: GpsPoint[];
}
export interface CanvasRowLabel {
  text: string;
  at: GpsPoint;
}
/** The warehouse as on the satellite photo: two halls side by side and the solar panels on the right one. Screen metres. */
export interface Warehouse {
  y0: number;
  y1: number;
  halls: { x0: number; x1: number }[];
  panels: { x0: number; x1: number; y0: number; y1: number }[];
}
export interface CanvasLayout {
  /** Straight box of each slot (by id): 4 corners and the centre. */
  slots: Map<string, { points: GpsPoint[]; center: GpsPoint }>;
  /** Row letter at the start of each straight row. */
  rows: CanvasRowLabel[];
  /** Block name, beside the block where no slot is under it. */
  blocks: { block: string; at: GpsPoint }[];
  /** Where a real GPS point (event, equipment) is on the drawing: it moves with the slot nearest to it. */
  place: (p: GpsPoint) => GpsPoint;
  /** The other way: the real GPS point under a point of the drawing. */
  real: (p: GpsPoint) => GpsPoint;
  /** The warehouse; null when the slots are not around it (another yard). */
  warehouse: Warehouse | null;
  /** Screen metres (x right, y down at the default rotation) to a map point. */
  gps: (p: [number, number]) => GpsPoint;
}

/** Drawn slot, metres (20 ft), and the least distance between two slots in a row / between two rows. */
const LENGTH = 5.8;
const WIDTH = 2.15;
const MIN_STEP = 6.15;
const MIN_ROW = 2.55;
/** Neighbouring stacks belong to one straight part when their row lines are at most this far apart, metres. */
const SAME_LINE = 7;
const ORIGIN = { lat: 18.9029, lng: 73.0463 };
const M_LAT = 110_660;
const M_LNG = 105_320;

/** Measured on the satellite photo: the building stands between block E and block G, 199 m long and 53 m deep. */
const HALLS = [{ x0: -90, x1: 9.5 }, { x0: 13, x1: 109 }];
const DEPTH = 53;
const PANELS = { x0: 36, x1: 106, rows: [[4.5, 9.5], [10.5, 17.5], [18.5, 24.5], [29.5, 35], [36, 43.5], [44.5, 49.5]] };
/** Slots above / below this line are on the upper / lower side of the building. */
const MIDDLE = 39;

type XY = [number, number];
interface Item { id: string; block: string; stack: number; row: number; letter: string; c: XY; angle: number }
interface Box { id: string; c: XY; vertical: boolean }
interface Part { block: string; boxes: Box[]; labels: { text: string; at: XY; end?: XY }[] }

const mean = (v: number[]) => v.reduce((a, b) => a + b, 0) / (v.length || 1);
const median = (v: number[]) => [...v].sort((a, b) => a - b)[Math.floor(v.length / 2)] ?? 0;

/** Map points in metres from the middle of the yard as seen at a map rotation (x right, y down), and back. */
export function screenMetres(bearing: number): { xy: (p: GpsPoint) => XY; gps: (p: XY) => GpsPoint } {
  const rad = (bearing * Math.PI) / 180;
  const [cos, sin] = [Math.cos(rad), Math.sin(rad)];
  return {
    xy: (p) => {
      const e = (p.lng - ORIGIN.lng) * M_LNG;
      const s = -(p.lat - ORIGIN.lat) * M_LAT;
      return [e * cos - s * sin, e * sin + s * cos];
    },
    gps: ([x, y]) => ({ lat: ORIGIN.lat - (-x * sin + y * cos) / M_LAT, lng: ORIGIN.lng + (x * cos + y * sin) / M_LNG }),
  };
}

/** `avoid`: places with a sign of their own (the gates), where no name is written. */
export function canvasLayout(slots: LayoutSlot[], bearing: number, avoid: GpsPoint[] = []): CanvasLayout {
  const { xy: toXY, gps: toGps } = screenMetres(bearing);

  const items = slots.filter((s) => s.points.length >= 3).map((s) => toItem(s, toXY));
  const parts: Part[] = [];
  for (const list of groupBy(items, (i) => i.block).values()) parts.push(...blockParts(list));
  separate(parts);
  const warehouse = placeWarehouse(parts);
  const names = namePlaces(parts, avoid.map(toXY), warehouse);

  const out = new Map<string, { points: GpsPoint[]; center: GpsPoint }>();
  for (const b of parts.flatMap((p) => p.boxes)) {
    const [w, h] = halfOf(b);
    const corners: XY[] = [[-w, -h], [w, -h], [w, h], [-w, h]];
    out.set(b.id, { points: corners.map(([x, y]) => toGps([b.c[0] + x, b.c[1] + y])), center: toGps(b.c) });
  }
  const real = new Map(items.map((i) => [i.id, i.c]));
  const pairs = parts.flatMap((p) => p.boxes).map((b) => ({ gps: real.get(b.id)!, drawn: b.c }));
  /** A point keeps its distance to the nearest slot; far from every slot it stays where it is. */
  const move = (p: GpsPoint, from: 'gps' | 'drawn', to: 'gps' | 'drawn'): GpsPoint => {
    const [x, y] = toXY(p);
    let best = 25;
    let near: (typeof pairs)[number] | undefined;
    for (const m of pairs) {
      const d = Math.hypot(m[from][0] - x, m[from][1] - y);
      if (d < best) [best, near] = [d, m];
    }
    return near ? toGps([x + near[to][0] - near[from][0], y + near[to][1] - near[from][1]]) : p;
  };
  return {
    slots: out,
    rows: names.rows.map((l) => ({ text: l.text, at: toGps(l.at) })),
    blocks: names.blocks.map((b) => ({ block: b.block, at: toGps(b.at) })),
    place: (p) => move(p, 'gps', 'drawn'),
    real: (p) => move(p, 'drawn', 'gps'),
    warehouse,
    gps: toGps,
  };
}

function toItem(s: LayoutSlot, toXY: (p: GpsPoint) => XY): Item {
  const p = s.points.slice(0, 4).map(toXY);
  const len = (a: XY, b: XY) => Math.hypot(a[0] - b[0], a[1] - b[1]);
  const [a, b] = len(p[0], p[1]) >= len(p[1], p[2]) ? [p[0], p[1]] : [p[1], p[2]];
  // The survey also has "E9-A-1": stack 9 of block E.
  const m = /^([A-Z0-9]+)-(\d+)-([A-Z])\b/i.exec(s.name.trim()) ?? /^([A-Z]+)(\d+)-([A-Z])\b/i.exec(s.name.trim());
  const letter = (m?.[3] ?? '').toUpperCase();
  return {
    id: s.id,
    block: (m?.[1] ?? (s.name.split('-')[0] || s.id)).toUpperCase(),
    stack: m ? Number(m[2]) : -1,
    row: letter ? letter.charCodeAt(0) - 65 : -1,
    letter,
    c: [mean(p.map((q) => q[0])), mean(p.map((q) => q[1]))],
    angle: Math.atan2(b[1] - a[1], b[0] - a[0]),
  };
}

interface Stack { half?: number; no: number; items: Item[]; vertical: boolean; along: number; step: number; line0: number }

/** One block: its straight parts (stacks next to each other whose rows line up). */
function blockParts(items: Item[]): Part[] {
  const parts: Part[] = [];
  const regular: Stack[] = [];
  for (const [no, list] of groupBy(items, (i) => i.stack)) {
    const s = toStack(no, list);
    if (s) regular.push(s);
    else parts.push(loosePart(list));
  }
  regular.sort((a, b) => a.no - b.no);
  const runs: Stack[][] = [];
  for (const s of regular) {
    const run = runs.find((r) => {
      const last = r[r.length - 1];
      return last.vertical === s.vertical && Math.sign(last.step) === Math.sign(s.step) && Math.abs(last.line0 - s.line0) <= SAME_LINE && Math.abs(last.along - s.along) <= 30;
    });
    if (run) run.push(s);
    else runs.push([s]);
  }
  // Parts of the block whose row lines are nearly the same share one line, also across an aisle.
  const lines = runs.map((r) => ({ run: r, line: median(r.map((s) => s.line0)), step: rowStep(r) }));
  for (const l of lines) {
    const mate = lines.find((o) => o !== l && o.run[0].vertical === l.run[0].vertical && Math.sign(o.step) === Math.sign(l.step) && Math.abs(o.line - l.line) < 4 && o.run.length >= l.run.length);
    if (mate) l.line = mate.line;
  }
  const straight = lines.map((l) => {
    // Slots standing sideways between two stacks of the row keep their place in it.
    const between = parts.filter((p) => {
      const r = bounds(p);
      const [along, cross] = l.run[0].vertical ? [r.y0 + r.y1, r.x0 + r.x1] : [r.x0 + r.x1, r.y0 + r.y1];
      const at = l.run.map((s) => s.along);
      const to = l.line + l.step * Math.max(...l.run.flatMap((s) => s.items.map((i) => i.row)));
      return p.boxes[0].vertical !== l.run[0].vertical && along / 2 > Math.min(...at) && along / 2 < Math.max(...at) && cross / 2 > Math.min(l.line, to) - 3 && cross / 2 < Math.max(l.line, to) + 3;
    });
    return straightPart(l.run, l.line, l.step, between);
  });
  return [...parts, ...straight];
}

/** Null when the letters do not run side by side (a stack laid end to end, or two by two). */
function toStack(no: number, items: Item[]): Stack | null {
  if (no < 0 || items.some((i) => i.row < 0)) return null;
  const vertical = isVertical(items);
  const [al, cr] = vertical ? [1, 0] : [0, 1];
  const list = [...items].sort((a, b) => a.row - b.row);
  const [first, last] = [list[0], list[list.length - 1]];
  const n = last.row - first.row;
  if (new Set(list.map((i) => i.row)).size !== list.length) return null;
  if (!n) return { no, items: list, vertical, along: first.c[al], step: vertical ? 1 : -1, line0: first.c[cr] + (vertical ? -1 : 1) * first.row * MIN_ROW };
  // Letters may run a little slanted: measured square to the slots' own long edge.
  const t = meanAngle(list);
  const across = (i: Item) => (vertical ? i.c[0] * Math.sin(t) - i.c[1] * Math.cos(t) : -i.c[0] * Math.sin(t) + i.c[1] * Math.cos(t));
  const sign = vertical && Math.sin(t) < 0 ? -1 : 1;
  const step = (sign * (across(last) - across(first))) / n;
  if (Math.abs(step) < 1.2 || Math.abs(step) > 4) return null;
  const s = Math.sign(step) * MIN_ROW;
  return { no, items: list, vertical, along: mean(list.map((i) => i.c[al])), step, line0: mean(list.map((i) => i.c[cr] - s * i.row)) };
}

const rowStep = (run: Stack[]) => Math.sign(run[0].step) * MIN_ROW;

function straightPart(run: Stack[], line: number, step: number, between: Part[] = []): Part {
  const vertical = run[0].vertical;
  const middle = (p: Part) => (vertical ? bounds(p).y0 + bounds(p).y1 : bounds(p).x0 + bounds(p).x1) / 2;
  const width = (p: Part) => (vertical ? bounds(p).y1 - bounds(p).y0 : bounds(p).x1 - bounds(p).x0) / 2;
  const stacks: (Stack & { part?: Part })[] = [...run, ...between.map((part) => ({ no: -1, items: [], vertical, step, line0: line, along: middle(part), half: width(part), part }))].sort((a, b) => a.along - b.along);
  const half = (s: Stack) => s.half ?? MIN_STEP / 2;
  // Keep the real distances (aisles too), but never let two stacks touch.
  const at: number[] = [];
  stacks.forEach((s, i) => at.push(i ? Math.max(s.along, at[i - 1] + half(stacks[i - 1]) + half(s)) : s.along));
  const shift = mean(at.map((v, i) => v - stacks[i].along));
  const xy = (along: number, cross: number): XY => (vertical ? [cross, along] : [along, cross]);
  const boxes: Box[] = [];
  const starts = new Map<string, { along: number; end: number; cross: number }>();
  stacks.forEach((s, i) => {
    if (s.part) for (const b of s.part.boxes) b.c[vertical ? 1 : 0] += at[i] - shift - s.along;
    for (const it of s.items) {
      const cross = line + step * it.row;
      boxes.push({ id: it.id, c: xy(at[i] - shift, cross), vertical });
      const end = at[i] - shift + LENGTH / 2 + 1.3;
      const seen = starts.get(it.letter);
      if (seen) seen.end = end;
      else starts.set(it.letter, { along: end - LENGTH - 2.6, end, cross });
    }
  });
  return { block: run[0].items[0].block, boxes, labels: [...starts].map(([text, s]) => ({ text, at: xy(s.along, s.cross), end: xy(s.end, s.cross) })) };
}

/** Slots that do not form rows: each one straight, lined up with its neighbours. */
function loosePart(items: Item[]): Part {
  const vertical = isVertical(items);
  const snap = (axis: 0 | 1, min: number) => {
    const sorted = [...items].sort((a, b) => a.c[axis] - b.c[axis]);
    const groups: Item[][] = [];
    for (const i of sorted) {
      const g = groups[groups.length - 1];
      if (g && i.c[axis] - g[g.length - 1].c[axis] < min * 0.6) g.push(i);
      else groups.push([i]);
    }
    const pos = new Map<string, number>();
    let prev = -Infinity;
    for (const g of groups) {
      prev = Math.max(mean(g.map((i) => i.c[axis])), prev + min);
      for (const i of g) pos.set(i.id, prev);
    }
    return pos;
  };
  const xs = snap(0, vertical ? MIN_ROW : MIN_STEP);
  const ys = snap(1, vertical ? MIN_STEP : MIN_ROW);
  return { block: items[0].block, boxes: items.map((i) => ({ id: i.id, c: [xs.get(i.id)!, ys.get(i.id)!], vertical })), labels: [] };
}

const halfOf = (b: Box): XY => (b.vertical ? [WIDTH / 2, LENGTH / 2] : [LENGTH / 2, WIDTH / 2]);

/** Parts that would touch each other are moved apart: the smaller one, the shortest way that clears the other. */
function separate(parts: Part[]): void {
  for (let round = 0; round < 12; round++) {
    let moved = false;
    for (let i = 0; i < parts.length; i++)
      for (let j = i + 1; j < parts.length; j++) {
        const [a, b] = [parts[i], parts[j]];
        const [ra, rb] = [bounds(a), bounds(b)];
        if (ra.x1 < rb.x0 || rb.x1 < ra.x0 || ra.y1 < rb.y0 || rb.y1 < ra.y0) continue;
        const [small, big] = a.boxes.length <= b.boxes.length ? [a, b] : [b, a];
        const ways = ([[1, 0], [-1, 0], [0, 1], [0, -1]] as XY[]).map((d) => ({ d, by: clearance(small, big, d) }));
        const way = ways.reduce((x, y) => (y.by < x.by ? y : x));
        if (way.by < 1e-6) continue;
        moved = true;
        for (const at of [...small.boxes.map((s) => s.c), ...small.labels.flatMap((s) => (s.end ? [s.at, s.end] : [s.at]))]) {
          at[0] += way.d[0] * way.by;
          at[1] += way.d[1] * way.by;
        }
      }
    if (!moved) return;
  }
}

/** How far `small` must go in direction `d` until none of its slots touches one of `big`. */
function clearance(small: Part, big: Part, d: XY): number {
  const gap = small.block === big.block ? 0.35 : 0.8;
  let by = 0;
  for (let again = true; again; ) {
    again = false;
    for (const p of small.boxes)
      for (const q of big.boxes) {
        const [hp, hq] = [halfOf(p), halfOf(q)];
        const [ox, oy] = [hp[0] + hq[0] + gap, hp[1] + hq[1] + gap];
        const [dx, dy] = [p.c[0] + d[0] * by - q.c[0], p.c[1] + d[1] * by - q.c[1]];
        if (Math.abs(dx) >= ox - 1e-6 || Math.abs(dy) >= oy - 1e-6) continue;
        by += d[0] ? ox - d[0] * dx : oy - d[1] * dy;
        again = true;
      }
  }
  return by;
}

/** Free places for the names: row letters at the start of their row (else its end), block names beside the block. */
/** Puts the building right under the slots above it; the slots below it move down until it has its real depth. */
function placeWarehouse(parts: Part[]): Warehouse | null {
  const [left, right] = [HALLS[0].x0, HALLS[1].x1];
  const near = parts.flatMap((p) => p.boxes).filter((b) => b.c[0] + halfOf(b)[0] > left && b.c[0] - halfOf(b)[0] < right);
  const above = near.filter((b) => b.c[1] < MIDDLE);
  const below = near.filter((b) => b.c[1] >= MIDDLE);
  if (!above.length || !below.length) return null;
  const y0 = Math.max(...above.map((b) => b.c[1] + halfOf(b)[1])) + 2;
  const y1 = y0 + DEPTH;
  const down = y1 + 5.4 - Math.min(...below.map((b) => b.c[1] - halfOf(b)[1])); // 5.4: room for the block name
  if (down > 0)
    for (const p of parts.filter((q) => bounds(q).y0 > MIDDLE))
      for (const at of [...p.boxes.map((b) => b.c), ...p.labels.flatMap((l) => (l.end ? [l.at, l.end] : [l.at]))]) at[1] += down;
  return { y0, y1, halls: HALLS, panels: PANELS.rows.map(([a, b]) => ({ x0: PANELS.x0, x1: PANELS.x1, y0: y0 + a, y1: y0 + b })) };
}

function namePlaces(parts: Part[], signs: XY[], building: Warehouse | null): { rows: { text: string; at: XY }[]; blocks: { block: string; at: XY }[] } {
  const boxes = parts.flatMap((p) => p.boxes);
  const taken: { c: XY; w: number; h: number }[] = signs.map((c) => ({ c, w: 2.5, h: 3 })); // as big as a gate sign when zoomed in
  const free = (c: XY, w: number, h: number) =>
    !boxes.some((b) => Math.abs(b.c[0] - c[0]) < w + halfOf(b)[0] && Math.abs(b.c[1] - c[1]) < h + halfOf(b)[1]) && !taken.some((t) => Math.abs(t.c[0] - c[0]) < w + t.w && Math.abs(t.c[1] - c[1]) < h + t.h);
  for (const h of building?.halls ?? []) taken.push({ c: [(h.x0 + h.x1) / 2, (building!.y0 + building!.y1) / 2], w: (h.x1 - h.x0) / 2, h: DEPTH / 2 });
  const rows: { text: string; at: XY }[] = [];
  for (const l of parts.flatMap((p) => p.labels)) {
    const at = [l.at, l.end].find((c): c is XY => !!c && free(c, 0.7, 0.8));
    if (!at) continue;
    taken.push({ c: at, w: 0.7, h: 0.8 });
    rows.push({ text: l.text, at });
  }
  taken.push(...signs.map((c) => ({ c, w: 7, h: 6 }))); // and at the overview zoom, where block names are read
  const blocks: { block: string; at: XY }[] = [];
  const [w, h] = [9, 2.2]; // half of a block name at the overview zoom, metres
  for (const [block, own] of groupBy(parts, (p) => p.block)) {
    const places = [...own].sort((a, b) => b.boxes.length - a.boxes.length).flatMap((p) => {
      const r = bounds(p);
      const across = [0.5, 0.35, 0.65, 0.2, 0.8, 0.05, 0.95].map((k) => r.x0 + (r.x1 - r.x0) * k);
      const down = [0.5, 0.25, 0.75].map((k) => r.y0 + (r.y1 - r.y0) * k);
      return [...across.map((x): XY => [x, r.y0 - 2.6]), ...across.map((x): XY => [x, r.y0 - 5]), ...across.map((x): XY => [x, r.y1 + 2.6]), ...down.map((y): XY => [r.x1 + w + 3, y]), ...down.map((y): XY => [r.x0 - w - 3, y])];
    });
    const at = places.find((c) => free(c, w, h)) ?? places[0];
    taken.push({ c: at, w, h });
    blocks.push({ block, at });
  }
  return { rows, blocks };
}

function bounds(p: Part) {
  const xs = p.boxes.map((b) => b.c[0]);
  const ys = p.boxes.map((b) => b.c[1]);
  const [hx, hy] = halfOf(p.boxes[0]);
  return { x0: Math.min(...xs) - hx - 0.4, x1: Math.max(...xs) + hx + 0.4, y0: Math.min(...ys) - hy - 0.4, y1: Math.max(...ys) + hy + 0.4 };
}

/** Mean direction of the long edges (an edge has no front or back, so angles are doubled). */
const meanAngle = (items: Item[]) => Math.atan2(mean(items.map((i) => Math.sin(2 * i.angle))), mean(items.map((i) => Math.cos(2 * i.angle)))) / 2;
const isVertical = (items: Item[]) => Math.abs(Math.sin(meanAngle(items))) > Math.SQRT1_2;

function groupBy<T, K>(list: T[], key: (t: T) => K): Map<K, T[]> {
  const m = new Map<K, T[]>();
  for (const t of list) {
    const k = key(t);
    const g = m.get(k);
    if (g) g.push(t);
    else m.set(k, [t]);
  }
  return m;
}
