import { screenMetres, Warehouse } from '../../canvas-layout';
import { GpsPoint, ParkingSlot } from '../../yard-map.models';
import { slotUsage, YARD_VIEW } from '../../yard-map.service';

/** The yard in 3D, metres: x to the right and z towards the viewer at the map's default rotation, y up. */
export type V3 = [number, number, number];
/** A box standing at any angle: middle, half length along (cos, sin), half width across it, bottom and top. */
export interface Box { x: number; z: number; cos: number; sin: number; l: number; w: number; y0: number; y1: number }
export interface Container extends Box { no: string; tier: number }
export interface Stack { slot: ParkingSlot; pad: Box; boxes: Container[] }

export const { xy, gps } = screenMetres(YARD_VIEW.bearing);

/** Each level of a stack has its own colour, so the colour on top tells how high the stack is. */
export const TIER_COLORS = ['#1d6fb8', '#0f9d76', '#d9720f', '#b3263a'];
export const tierColor = (tier: number): string => TIER_COLORS[tier] ?? '#6d3fb0';

/** Containers at their real height, so a stack of 4 stands as tall as it is in the yard. */
const HEIGHT = 1;
/** A container is 2.6 m high, 2.44 m wide and 6.06 m (20 ft) or 12.19 m (40 ft) long. */
export const TIER_H = 2.6 * HEIGHT;
const LENGTH = { 20: 6.06, 40: 12.19 };
const PAD_Y = 0.05;

/** The warehouse walls and the ridge of its roof, metres: half of the estimated real height, so they do not hide Block E. */
const WALL_H = 4.5;
export const RIDGE_H = 6.25;

const key = (name: string) => name.trim().toUpperCase().split('-').slice(0, 3).join('-');
const turned = (angle: number) => ({ cos: Math.cos((angle * Math.PI) / 180), sin: Math.sin((angle * Math.PI) / 180) });
/** The point `a` metres along and `b` metres across a box. */
export const spot = (b: Pick<Box, 'x' | 'z' | 'cos' | 'sin'>, a: number, c: number, y: number): V3 => [b.x + a * b.cos - c * b.sin, y, b.z + a * b.sin + c * b.cos];

/** The surveyed shape as a straight box: its middle, the direction of its long side, and its size. */
export function footprint(points: GpsPoint[]): Omit<Box, 'y0' | 'y1'> {
  const p = points.map(xy);
  let long: [number, number] = [1, 0];
  let best = 0;
  p.forEach((a, i) => {
    const b = p[(i + 1) % p.length];
    const len = Math.hypot(b[0] - a[0], b[1] - a[1]);
    if (len > best) [best, long] = [len, [(b[0] - a[0]) / len, (b[1] - a[1]) / len]];
  });
  // The opposite long side is seldom quite parallel: take the angle between the two.
  if (p.length === 4) {
    const side = (i: number): [number, number] => [p[(i + 1) % 4][0] - p[i][0], p[(i + 1) % 4][1] - p[i][1]];
    const first = Math.hypot(...side(0)) + Math.hypot(...side(2)) >= Math.hypot(...side(1)) + Math.hypot(...side(3)) ? 0 : 1;
    const [a, b] = [side(first), side(first + 2)];
    const sum = [a[0] - b[0], a[1] - b[1]];
    const len = Math.hypot(sum[0], sum[1]) || 1;
    long = [sum[0] / len, sum[1] / len];
  }
  const [cos, sin] = long;
  const along = p.map(([x, z]) => x * cos + z * sin);
  const across = p.map(([x, z]) => z * cos - x * sin);
  const [a0, a1, c0, c1] = [Math.min(...along), Math.max(...along), Math.min(...across), Math.max(...across)];
  const [a, c] = [(a0 + a1) / 2, (c0 + c1) / 2];
  return { x: a * cos - c * sin, z: a * sin + c * cos, cos, sin, l: (a1 - a0) / 2, w: (c1 - c0) / 2 };
}

/** Every slot with the containers standing on it. `raw` are the 20 ft slots: a 20 ft container on a 40 ft block stands on its own half. */
export function buildStacks(slots: ParkingSlot[], raw: ParkingSlot[]): Stack[] {
  const byName = new Map(raw.map((s) => [key(s.name), s]));
  return slots.flatMap((slot): Stack[] => {
    if ((slot.polygonPoints?.length ?? 0) < 3) return [];
    const at = footprint(slot.polygonPoints!);
    const boxes = (slot.tiers ?? [])
      .map((t): Container => {
        const half = t.size === 20 && slot.isoCode === '40FT' ? byName.get(key(t.location))?.polygonPoints : undefined;
        const on = half?.length ? footprint(half) : at;
        return { ...on, l: Math.min(on.l - 0.06, LENGTH[t.size === 40 ? 40 : 20] / 2), w: Math.min(on.w - 0.06, 1.22), y0: PAD_Y + t.tier * TIER_H, y1: PAD_Y + (t.tier + 1) * TIER_H - 0.05, no: t.containerNo, tier: t.tier };
      })
      .sort((a, b) => a.tier - b.tier);
    return [{ slot, pad: { ...at, y0: 0, y1: PAD_Y }, boxes }];
  });
}

/** The halls of the warehouse, where the Canvas layout puts it. */
export const halls = (w: Warehouse | null): Box[] =>
  w ? w.halls.map((h) => ({ x: (h.x0 + h.x1) / 2, z: (w.y0 + w.y1) / 2, cos: 1, sin: 0, l: (h.x1 - h.x0) / 2, w: (w.y1 - w.y0) / 2, y0: 0, y1: WALL_H })) : [];

// ---------- Camera ----------

/** What the camera looks at (metres), the map zoom that gives the same size on screen, and its turn and tilt in degrees. */
export interface Camera { x: number; z: number; zoom: number; yaw: number; pitch: number }
/** Looking down at 50 degrees: the sides of the stacks show, as standing in the yard. */
export const PITCH = 50;
/** Tilt range: from almost along the ground to straight down. */
export const PITCH_MIN = 25;
export const PITCH_MAX = 88;
/** A normal lens (40 degrees): near stacks bigger than far ones, which gives the depth. */
const TAN = Math.tan((40 / 2) * (Math.PI / 180));
const dot = (a: V3, b: V3) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];

/** Leaflet's scale at the yard's latitude, so both views show the same area at the same zoom. */
export const metresPerPixel = (zoom: number): number => (156543.034 * Math.cos((18.9029 * Math.PI) / 180)) / 2 ** zoom;

/** The camera for a screen of w x h pixels: places points on the screen and shoots rays through it. */
export class Lens {
  public readonly eye: V3;
  public readonly matrix: Float32Array;
  /** From the camera to what it looks at, metres. */
  public readonly distance: number;
  private readonly right: V3;
  private readonly up: V3;
  private readonly fwd: V3;

  public constructor(cam: Camera, private readonly w: number, private readonly h: number) {
    const { cos: cy, sin: sy } = turned(cam.yaw);
    const { cos: cp, sin: sp } = turned(cam.pitch);
    const dist = (h * metresPerPixel(cam.zoom)) / (2 * TAN);
    this.distance = dist;
    this.eye = [cam.x + dist * cp * sy, dist * sp, cam.z + dist * cp * cy];
    this.right = [cy, 0, -sy];
    this.up = [-sp * sy, cp, -sp * cy];
    this.fwd = [-cp * sy, -sp, -cp * cy];
    const [near, far] = [Math.max(0.5, dist * 0.05), dist * 3 + 1500];
    const rows = [
      { v: this.right, k: h / (TAN * w), t: 0 },
      { v: this.up, k: 1 / TAN, t: 0 },
      { v: this.fwd, k: (far + near) / (far - near), t: (-2 * far * near) / (far - near) },
      { v: this.fwd, k: 1, t: 0 },
    ];
    this.matrix = new Float32Array(16); // column by column
    rows.forEach((r, i) => {
      for (let c = 0; c < 3; c++) this.matrix[c * 4 + i] = r.v[c] * r.k;
      this.matrix[12 + i] = -dot(r.v, this.eye) * r.k + r.t;
    });
  }

  /** The pixel of a point, and how far it is from the camera (0 or less: behind it). */
  public toScreen(p: V3): { x: number; y: number; far: number } {
    const v = this.from(p);
    const far = dot(v, this.fwd);
    const k = this.h / (2 * TAN * far);
    return { x: this.w / 2 + dot(v, this.right) * k, y: this.h / 2 - dot(v, this.up) * k, far };
  }

  /** From the camera to a point. */
  public from(p: V3): V3 {
    return [p[0] - this.eye[0], p[1] - this.eye[1], p[2] - this.eye[2]];
  }

  /** The direction from the camera through a pixel. */
  public ray(px: number, py: number): V3 {
    const [a, b] = [((2 * px) / this.w - 1) * TAN * (this.w / this.h), (1 - (2 * py) / this.h) * TAN];
    return [0, 1, 2].map((i) => this.fwd[i] + this.right[i] * a + this.up[i] * b) as V3;
  }

  /** The point under a pixel at a height (0 = the ground); null at or above the horizon. */
  public ground(px: number, py: number, y = 0): [number, number] | null {
    const d = this.ray(px, py);
    if (d[1] >= -1e-3) return null;
    const t = (y - this.eye[1]) / d[1];
    return [this.eye[0] + d[0] * t, this.eye[2] + d[2] * t];
  }
}

/** How far along the ray it enters the box (in ray lengths); Infinity when it misses. */
export function hitBox(o: V3, d: V3, b: Box): number {
  const [ox, oz] = [o[0] - b.x, o[2] - b.z];
  let near = 0;
  let far = Infinity;
  for (let i = 0; i < 3; i++) {
    const at = i === 0 ? ox * b.cos + oz * b.sin : i === 1 ? o[1] : oz * b.cos - ox * b.sin;
    const by = i === 0 ? d[0] * b.cos + d[2] * b.sin : i === 1 ? d[1] : d[2] * b.cos - d[0] * b.sin;
    const lo = i === 0 ? -b.l : i === 1 ? b.y0 : -b.w;
    const hi = i === 0 ? b.l : i === 1 ? b.y1 : b.w;
    if (Math.abs(by) < 1e-12) {
      if (at < lo || at > hi) return Infinity;
      continue;
    }
    const p = (lo - at) / by;
    const q = (hi - at) / by;
    near = Math.max(near, Math.min(p, q));
    far = Math.min(far, Math.max(p, q));
  }
  return near <= far ? near : Infinity;
}

/** The slot under a pixel: the nearest container or pad the ray meets, unless the warehouse is in front of it; `y` is the height it meets. */
export function pickStack(lens: Lens, px: number, py: number, stacks: Stack[], walls: Box[]): { stack: Stack; y: number } | null {
  const d = lens.ray(px, py);
  let best = Math.min(Infinity, ...walls.map((b) => hitBox(lens.eye, d, b)));
  let found: Stack | null = null;
  for (const s of stacks) {
    for (const b of s.boxes) {
      const t = hitBox(lens.eye, d, b);
      if (t < best) [best, found] = [t, s];
    }
  }
  // The ground is drawn under every stack: a slot counts only where no stack or wall is.
  if (best === Infinity)
    for (const s of stacks) {
      const t = hitBox(lens.eye, d, s.pad);
      if (t < best) [best, found] = [t, s];
    }
  return found && { stack: found, y: lens.eye[1] + d[1] * best };
}

// ---------- Faces for the graphics card ----------

/** Numbers per corner: position (3), colour (3), place on the face in metres (2), face size (2), kind of face. */
export const STRIDE = 11;
/** Kinds: plain, steel wall with ribs, container door. */
const [PLAIN, RIBS, DOOR] = [0, 1, 2];
export interface Look {
  slot: (s: Stack) => { line: string; fill: string };
  box: (s: Stack, c: Container) => string;
  /** Lines on the ground (zone boundaries): closed outlines, each in its colour. */
  ground?: { points: GpsPoint[]; color: string }[];
}

/** A closed outline on the ground as a band `width` metres wide, centred on its edges. */
export function outlineFaces(out: number[], points: GpsPoint[], color: string, width = 0.6): void {
  const p = points.map(xy);
  if (p.length < 2) return;
  const y = PAD_Y + 0.025;
  const c = rgb(color);
  for (let i = 0; i < p.length; i++) {
    const [a, b] = [p[i], p[(i + 1) % p.length]];
    const len = Math.hypot(b[0] - a[0], b[1] - a[1]);
    if (len < 1e-6) continue;
    // Out from the edge by half the width, and a little past each end so the corners close.
    const [ux, uz] = [(b[0] - a[0]) / len, (b[1] - a[1]) / len];
    const [nx, nz] = [-uz * (width / 2), ux * (width / 2)];
    const [ex, ez] = [ux * (width / 2), uz * (width / 2)];
    const at = (q: [number, number], s: number, k: number): V3 => [q[0] + nx * s + ex * k, y, q[1] + nz * s + ez * k];
    face(out, at(a, -1, -1), at(b, -1, 1), at(b, 1, 1), at(a, 1, -1), c);
  }
}
/** Corners of the slots, then of the shadows, then of everything standing up. */
export interface Faces { data: Float32Array; pads: number; shadows: number; solids: number }

const rgb = (hex: string): V3 => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255) as V3;

function face(out: number[], a: V3, b: V3, c: V3, d: V3, color: V3, light = 1, kind = PLAIN): void {
  const [w, h] = [Math.hypot(b[0] - a[0], b[1] - a[1], b[2] - a[2]), Math.hypot(d[0] - a[0], d[1] - a[1], d[2] - a[2])];
  const [r, g, bl] = [color[0] * light, color[1] * light, color[2] * light];
  const put = (p: V3, u: number, v: number) => out.push(p[0], p[1], p[2], r, g, bl, u, v, w, h, kind);
  put(a, 0, 0);
  put(b, w, 0);
  put(c, w, h);
  put(a, 0, 0);
  put(c, w, h);
  put(d, 0, h);
}

/** Light comes from the upper left: a wall is brighter the more it faces the light. */
const LIGHT = { x: -0.45, z: 0.6 };
const lit = (nx: number, nz: number) => 0.68 + 0.27 * ((nx * LIGHT.x + nz * LIGHT.z) / Math.hypot(LIGHT.x, LIGHT.z));

function walls(out: number[], b: Box, color: V3, side: number, end: number): void {
  const at = (a: number, c: number, y: number) => spot(b, a * b.l, c * b.w, y);
  face(out, at(-1, 1, b.y1), at(1, 1, b.y1), at(1, 1, b.y0), at(-1, 1, b.y0), color, lit(-b.sin, b.cos), side);
  face(out, at(1, -1, b.y1), at(-1, -1, b.y1), at(-1, -1, b.y0), at(1, -1, b.y0), color, lit(b.sin, -b.cos), side);
  face(out, at(1, 1, b.y1), at(1, -1, b.y1), at(1, -1, b.y0), at(1, 1, b.y0), color, lit(b.cos, b.sin), end);
  face(out, at(-1, -1, b.y1), at(-1, 1, b.y1), at(-1, 1, b.y0), at(-1, -1, b.y0), color, lit(-b.cos, -b.sin), end);
}

/** The shadow on the ground: the footprint, and the same moved away from the light by the height, with all between. */
function shadow(out: number[], b: Box, top: number): void {
  const y = PAD_Y + 0.03;
  const [dx, dz] = [-LIGHT.x * top * 0.35, -LIGHT.z * top * 0.35];
  const foot = ([[-1, -1], [1, -1], [1, 1], [-1, 1]] as const).map(([a, c]) => spot(b, a * b.l, c * b.w, y));
  const cast = foot.map((p): V3 => [p[0] + dx, y, p[2] + dz]);
  const black: V3 = [0, 0, 0];
  face(out, cast[0], cast[1], cast[2], cast[3], black);
  for (let i = 0; i < 4; i++) face(out, foot[i], foot[(i + 1) % 4], cast[(i + 1) % 4], cast[i], black);
}

export function yardFaces(stacks: Stack[], warehouse: Warehouse | null, look: Look): Faces {
  const out: number[] = [];
  const count = () => out.length / STRIDE;
  for (const s of stacks) {
    const at = (a: number, c: number) => spot(s.pad, a * (s.pad.l - 0.04), c * (s.pad.w - 0.04), PAD_Y);
    const { line, fill } = look.slot(s);
    // The slot in the line colour, and a little smaller on top of it in the fill colour: that leaves the outline.
    face(out, at(-1, -1), at(1, -1), at(1, 1), at(-1, 1), rgb(line));
    const inner = (a: number, c: number) => spot(s.pad, a * (s.pad.l - 0.16), c * (s.pad.w - 0.16), PAD_Y + 0.015);
    face(out, inner(-1, -1), inner(1, -1), inner(1, 1), inner(-1, 1), rgb(fill));
  }
  for (const g of look.ground ?? []) outlineFaces(out, g.points, g.color);
  const pads = count();
  for (const s of stacks) for (const b of s.boxes) shadow(out, b, b.y1);
  for (const h of halls(warehouse)) shadow(out, h, WALL_H);
  const shadows = count() - pads;
  for (const s of stacks)
    for (const b of s.boxes) {
      const color = rgb(look.box(s, b));
      walls(out, b, color, RIBS, DOOR);
      const at = (a: number, c: number) => spot(b, a * b.l, c * b.w, b.y1);
      face(out, at(-1, -1), at(1, -1), at(1, 1), at(-1, 1), color, 1.12, RIBS);
    }
  if (warehouse) warehouseFaces(out, warehouse);
  return { data: new Float32Array(out), pads, shadows, solids: count() - pads - shadows };
}

/** The two halls: walls, a roof with its ridge along the building, and the solar panels lying on the roof. */
function warehouseFaces(out: number[], w: Warehouse): void {
  const [wall, roof, solar] = [rgb('#d3cec6'), rgb('#b1a89b'), rgb('#26324a')];
  for (const b of halls(w)) {
    walls(out, b, wall, PLAIN, PLAIN);
    const at = (a: number, c: number, y: number) => spot(b, a * b.l, c * b.w, y);
    const [low, ridge] = [WALL_H, RIDGE_H];
    face(out, at(-1, -1, low), at(1, -1, low), at(1, 0, ridge), at(-1, 0, ridge), roof, 0.92);
    face(out, at(-1, 0, ridge), at(1, 0, ridge), at(1, 1, low), at(-1, 1, low), roof, 1.06);
    for (const a of [-1, 1]) face(out, at(a, -1, low), at(a, 1, low), at(a, 0, ridge), at(a, 0, ridge), wall, lit(a * b.cos, a * b.sin));
  }
  const mid = (w.y0 + w.y1) / 2;
  const onRoof = (x: number, z: number): V3 => [x, RIDGE_H - ((RIDGE_H - WALL_H) * Math.abs(z - mid)) / (w.y1 - mid) + 0.3, z];
  for (const p of w.panels)
    for (let x = p.x0; x < p.x1 - 0.1; x += 3.5) {
      const end = Math.min(x + 3.4, p.x1);
      face(out, onRoof(x, p.y0), onRoof(end, p.y0), onRoof(end, p.y1), onRoof(x, p.y1), solar);
    }
}

// ---------- Street map on the ground ----------

export interface Tile { key: string; url: string; corners: [V3, V3, V3, V3] }
/** The yard and its surroundings, metres from the middle of the scene. */
const REACH = 420;

/** The street map tiles of one zoom level under the part of the ground between the given points. */
export function streetTiles(zoom: number, points: [number, number][]): Tile[] {
  const n = 2 ** zoom;
  const col = (lng: number) => ((lng + 180) / 360) * n;
  const row = (lat: number) => ((1 - Math.asinh(Math.tan((lat * Math.PI) / 180)) / Math.PI) / 2) * n;
  const lng = (c: number) => (c / n) * 360 - 180;
  const lat = (r: number) => (Math.atan(Math.sinh(Math.PI * (1 - (2 * r) / n))) * 180) / Math.PI;
  const near = points.map(([x, z]) => gps([Math.max(-REACH, Math.min(REACH, x)), Math.max(-REACH, Math.min(REACH, z))]));
  const [cols, rows] = [near.map((p) => col(p.lng)), near.map((p) => row(p.lat))];
  const tiles: Tile[] = [];
  const at = (c: number, r: number): V3 => {
    const [x, z] = xy({ lat: lat(r), lng: lng(c) });
    return [x, 0, z];
  };
  for (let c = Math.floor(Math.min(...cols)); c <= Math.floor(Math.max(...cols)); c++)
    for (let r = Math.floor(Math.min(...rows)); r <= Math.floor(Math.max(...rows)); r++)
      tiles.push({ key: `${zoom}/${c}/${r}`, url: `https://mt1.google.com/vt/lyrs=m&x=${c}&y=${r}&z=${zoom}`, corners: [at(c, r), at(c + 1, r), at(c + 1, r + 1), at(c, r + 1)] });
  return tiles;
}
