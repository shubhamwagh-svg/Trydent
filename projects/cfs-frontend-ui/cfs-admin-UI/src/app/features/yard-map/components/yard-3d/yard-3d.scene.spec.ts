import { ParkingSlot, SlotTier } from '../../yard-map.models';
import { lighter, zoneLegend, Yard3dZone } from './yard-3d.component';
import { buildStacks, outlineFaces, Camera, footprint, gps, halls, Lens, metresPerPixel, pickStack, PITCH, spot, streetTiles, STRIDE, TIER_H, tierColor, V3, xy, yardFaces } from './yard-3d.scene';

/** A slot of 6 x 2.8 m whose corner is at (x, 0), turned by `angle` degrees around it. */
const corners = (x: number, angle = 0, long = 6) => {
  const [c, s] = [Math.cos((angle * Math.PI) / 180), Math.sin((angle * Math.PI) / 180)];
  return [[0, 0], [long, 0], [long, 2.8], [0, 2.8]].map(([a, b]) => gps([x + a * c - b * s, a * s + b * c]));
};
const slot = (name: string, x: number, tiers: Partial<SlotTier>[] = [], more: Partial<ParkingSlot> = {}): ParkingSlot =>
  ({ id: name, name, code: name, status: tiers.length ? 'occupied' : 'available', tiers, polygonPoints: corners(x), ...more }) as ParkingSlot;
const cam: Camera = { x: 0, z: 0, zoom: 20, yaw: 0, pitch: PITCH };

describe('Yard Map 3D view', () => {
  it('stands every container on its own slot, at the slot angle and its own tier', () => {
    const s = buildStacks([slot('A-1-A', 0, [{ tier: 2, containerNo: 'T2', size: 20 }, { tier: 0, containerNo: 'G', size: 20 }], { polygonPoints: corners(0, 25) })], [])[0];
    expect(s.boxes.map((b) => b.no)).toEqual(['G', 'T2']); // lowest first
    expect(s.boxes[1].y0 - s.boxes[0].y0).toBeCloseTo(2 * TIER_H, 6);
    expect(Math.abs((Math.atan2(s.pad.sin, s.pad.cos) * 180) / Math.PI)).toBeCloseTo(25, 1);
    const foot = footprint(corners(0, 25));
    for (const b of s.boxes) {
      expect([b.x, b.z]).toEqual([foot.x, foot.z]);
      expect(b.l).toBeLessThanOrEqual(foot.l);
      expect(b.w).toBeLessThan(foot.w); // never over the slot line
    }
  });

  it('puts a 20 ft container of a 40 ft block on its own half', () => {
    const block = slot('A-2-A', 0, [{ tier: 0, containerNo: 'BIG', size: 40, location: 'A-2-A-G' }, { tier: 1, containerNo: 'SMALL', size: 20, location: 'A-3-A-1' }], { isoCode: '40FT', polygonPoints: corners(0, 0, 12.2) });
    const [s] = buildStacks([block], [slot('A-1-A', 0), slot('A-3-A', 6.2)]);
    expect(s.boxes[0].l * 2).toBeCloseTo(12.08, 1);
    expect(s.boxes[1].x).toBeCloseTo(9.2, 1);
    expect(s.boxes[1].l * 2).toBeCloseTo(5.88, 1); // just inside the slot line
  });

  it('gives each tier its own colour', () => {
    expect(new Set([0, 1, 2, 3].map(tierColor)).size).toBe(4);
  });

  it('finds the ground point under a pixel again from every side, as the graphics card draws it', () => {
    for (const yaw of [0, 35, 90, 200, 359]) {
      const lens = new Lens({ ...cam, x: 12, z: -7, yaw }, 1000, 600);
      const mid = lens.toScreen([12, 0, -7]);
      expect([mid.x, mid.y].map(Math.round)).toEqual([500, 300]);
      const p = lens.toScreen([30, 0, 5]);
      const back = lens.ground(p.x, p.y)!;
      expect(back[0]).toBeCloseTo(30, 3);
      expect(back[1]).toBeCloseTo(5, 3);
      const m = lens.matrix;
      const clip = [0, 1, 3].map((i) => m[i] * 30 + m[8 + i] * 5 + m[12 + i]);
      expect((clip[0] / clip[2] + 1) * 500).toBeCloseTo(p.x, 0);
      expect((1 - clip[1] / clip[2]) * 300).toBeCloseTo(p.y, 0);
    }
  });

  it('stands every stack on the ground at the real container height (2.6 m a tier)', () => {
    const four = [slot('A-1-A', 10, [0, 1, 2, 3].map((tier) => ({ tier, containerNo: 'C' + tier, size: 20 })))];
    const [s] = buildStacks(four, four);
    expect(TIER_H).toBeCloseTo(2.6, 6);
    expect(s.boxes[0].y0).toBeGreaterThan(0);
    expect(s.boxes[0].y0).toBeLessThan(0.1);
  });

  it('looks at the yard from the side: a stack shows its walls, and its foot stays on its slot from every side', () => {
    const four = [slot('A-1-A', 10, [0, 1, 2, 3].map((tier) => ({ tier, containerNo: 'C' + tier, size: 20 })))];
    const [s] = buildStacks(four, four);
    for (const yaw of [0, 90, 180, 270]) {
      const lens = new Lens({ ...cam, x: s.pad.x, z: s.pad.z, yaw }, 1000, 700);
      const [foot, top] = [0, s.boxes.at(-1)!.y1].map((y) => lens.toScreen(spot(s.pad, 0, 0, y)));
      expect(Math.hypot(foot.x - 500, foot.y - 350)).toBeLessThan(1); // the slot is where the camera looks
      expect(foot.y - top.y).toBeGreaterThan(20); // the stack rises up the screen: it is seen from the side
    }
  });

  it('a click takes the nearest stack, and nothing through the warehouse', () => {
    const stacks = buildStacks([slot('A-1-A', 0, [{ tier: 0, containerNo: 'X', size: 20 }]), slot('A-3-A', 6.4)], []);
    const lens = new Lens(cam, 1000, 600);
    const top = lens.toScreen(spot(stacks[0].boxes[0], 0, 0, TIER_H / 2));
    const hit = pickStack(lens, top.x, top.y, stacks, [])!;
    expect(hit.stack.slot.name).toBe('A-1-A');
    expect(hit.y).toBeGreaterThan(0);
    expect(hit.y).toBeLessThanOrEqual(TIER_H + 0.1); // on the container: its side or its top
    const pad = lens.toScreen(spot(stacks[1].pad, 0, 0, 0));
    expect(pickStack(lens, pad.x, pad.y, stacks, [])?.stack.slot.name).toBe('A-3-A');
    const wall = { x: 0, z: 12, cos: 1, sin: 0, l: 50, w: 8, y0: 0, y1: 9 };
    expect(pickStack(lens, pad.x, pad.y, stacks, [wall])).toBeNull();
  });

  it('draws slots, shadows and containers, and the warehouse where the Canvas layout puts it', () => {
    const stacks = buildStacks([slot('A-1-A', 0, [{ tier: 0, containerNo: 'X', size: 20 }])], []);
    const look = { slot: () => ({ line: '#2f8fcc', fill: '#e3f1fb' }), box: () => '#1d6fb8' };
    const f = yardFaces(stacks, null, look);
    expect([f.pads, f.shadows, f.solids]).toEqual([12, 30, 30]);
    expect(f.data.length).toBe((f.pads + f.shadows + f.solids) * STRIDE);
    expect(halls(null)).toEqual([]);
    const w = { y0: 10, y1: 63, halls: [{ x0: -90, x1: 9 }, { x0: 13, x1: 109 }], panels: [{ x0: 36, x1: 106, y0: 14, y1: 19 }] };
    expect(halls(w)[0]).toMatchObject({ x: -40.5, z: 36.5, l: 49.5, w: 26.5 });
    expect(yardFaces(stacks, w, look).solids).toBeGreaterThan(f.solids + 60);
  });

  it('lays the street map tiles under the part of the yard in view', () => {
    const tiles = streetTiles(19, [[-60, -40], [60, -40], [60, 40], [-60, 40]]);
    expect(tiles.length).toBeGreaterThan(3);
    expect(tiles.length).toBeLessThan(16);
    const xs = tiles.flatMap((t) => t.corners.map((c) => c[0]));
    expect(Math.min(...xs)).toBeLessThan(-60);
    expect(Math.max(...xs)).toBeGreaterThan(60);
    const [x, , z] = tiles[0].corners[0];
    const back = xy(gps([x, z]));
    expect(back[0]).toBeCloseTo(x, 4);
  });

  it('draws a zone boundary on the ground: one band per edge, in the zone colour, between the slots and the shadows', () => {
    const out: number[] = [];
    outlineFaces(out, corners(0), '#ff0000');
    expect(out.length / STRIDE).toBe(4 * 6); // 4 edges, 2 triangles each
    expect(out.slice(3, 6)).toEqual([1, 0, 0]);
    const plain = yardFaces(buildStacks([slot('A-1-A', 0)], []), null, { slot: () => ({ line: '#000000', fill: '#ffffff' }), box: () => '#000000' });
    const zoned = yardFaces(buildStacks([slot('A-1-A', 0)], []), null, { slot: () => ({ line: '#000000', fill: '#ffffff' }), box: () => '#000000', ground: [{ points: corners(0), color: '#ff0000' }] });
    expect(zoned.pads - plain.pads).toBe(24);
    expect(zoned.solids).toBe(plain.solids);
  });

  it('fills an empty zone slot with the zone colour mixed with white, and groups the legend by category', () => {
    expect(lighter('#000000', 0.5)).toBe('#808080');
    expect(lighter('#1976d2', 0)).toBe('#1976d2');
    const z = (zoneId: string, category: string): Yard3dZone => ({ id: zoneId, zoneId, zoneName: zoneId, category, categoryColor: '', color: '', at: { lat: 0, lng: 0 }, outlines: [], slots: 1, has: () => false });
    expect(zoneLegend([z('B-01', 'Reefer'), z('A-02', 'Import'), z('A-01', 'Import')]).map((g) => [g.category, g.zones.map((x) => x.zoneId)])).toEqual([['Import', ['A-01', 'A-02']], ['Reefer', ['B-01']]]);
  });
});
