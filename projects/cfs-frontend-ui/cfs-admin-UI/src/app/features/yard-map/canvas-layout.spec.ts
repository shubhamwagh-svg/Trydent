import { canvasLayout } from './canvas-layout';
import { RAW_CFS_GEOFENCES } from './yard-map-data';
import { YARD_VIEW } from './yard-map.service';

const slots = RAW_CFS_GEOFENCES.map((g, i) => ({ id: String(i), name: g.name, points: g.coords.slice(0, 4).map(([lat, lng]) => ({ lat, lng })) }));
const layout = canvasLayout(slots, YARD_VIEW.bearing);
/** Metres as seen on the screen at the default rotation: x right, y down. */
const B = (YARD_VIEW.bearing * Math.PI) / 180;
const xy = (p: { lat: number; lng: number }) => {
  const [e, s] = [(p.lng - 73.0463) * 105_320, -(p.lat - 18.9029) * 110_660];
  return { x: e * Math.cos(B) - s * Math.sin(B), y: e * Math.sin(B) + s * Math.cos(B) };
};
const drawn = slots.map((s) => {
  const pts = layout.slots.get(s.id)!.points.map(xy);
  const [xs, ys] = [pts.map((p) => p.x), pts.map((p) => p.y)];
  return { name: s.name.replace(/-1$/, ''), x0: Math.min(...xs), x1: Math.max(...xs), y0: Math.min(...ys), y1: Math.max(...ys) };
});
const mid = (name: string) => {
  const d = drawn.find((s) => s.name === name)!;
  return { x: (d.x0 + d.x1) / 2, y: (d.y0 + d.y1) / 2 };
};

describe('Canvas view layout (the real yard)', () => {
  it('draws every slot once, all the same size, and none on top of another', () => {
    expect(layout.slots.size).toBe(slots.length);
    const over: string[] = [];
    drawn.forEach((a, i) => {
      expect(Math.round((a.x1 - a.x0) * (a.y1 - a.y0) * 10)).toBe(Math.round(5.8 * 2.15 * 10));
      for (const b of drawn.slice(i + 1)) if (a.x0 < b.x1 - 0.05 && b.x0 < a.x1 - 0.05 && a.y0 < b.y1 - 0.05 && b.y0 < a.y1 - 0.05) over.push(`${a.name} / ${b.name}`);
    });
    expect(over).toEqual([]);
  });

  it('puts each row letter of a block on one straight line', () => {
    for (const [block, stacks] of [['A', [1, 5, 17, 29, 39]], ['C', [1, 13, 21, 43]], ['D', [1, 21, 39, 47]]] as [string, number[]][]) {
      for (const row of ['A', 'B', 'C']) {
        const ys = stacks.map((n) => mid(`${block}-${n}-${row}`).y);
        expect(Math.max(...ys) - Math.min(...ys)).toBeLessThan(0.01);
      }
      expect(mid(`${block}-1-B`).y).not.toBeCloseTo(mid(`${block}-1-A`).y, 0);
    }
    // Block H stands upright: its rows are straight up and down.
    const xs = [1, 9, 19].map((n) => mid(`H-${n}-A`).x);
    expect(Math.max(...xs) - Math.min(...xs)).toBeLessThan(0.01);
  });

  it('keeps the stacks of a block in order, and moves an event with its slot (and back)', () => {
    const order = [1, 3, 5, 7, 9, 11, 13, 15].map((n) => mid(`D-${n}-A`).x);
    expect([...order].sort((a, b) => a - b)).toEqual(order);
    const s = slots.find((x) => x.name === 'A-29-F-1')!;
    const gps = { lat: s.points.reduce((t, p) => t + p.lat, 0) / 4, lng: s.points.reduce((t, p) => t + p.lng, 0) / 4 };
    const at = layout.slots.get(s.id)!.center;
    expect(layout.place(gps).lat).toBeCloseTo(at.lat, 7);
    expect(layout.real(at).lng).toBeCloseTo(gps.lng, 7);
    expect(layout.place({ lat: 19, lng: 73 })).toEqual({ lat: 19, lng: 73 }); // far away: untouched
  });

  it('gives the warehouse its real size, with no slot or block name on it', () => {
    const w = layout.warehouse!;
    expect([w.halls[1].x1 - w.halls[0].x0, w.y1 - w.y0]).toEqual([199, 53]);
    const on = drawn.filter((d) => d.x1 > w.halls[0].x0 && d.x0 < w.halls[1].x1 && d.y1 > w.y0 && d.y0 < w.y1).map((d) => d.name);
    expect(on).toEqual([]);
    for (const b of layout.blocks) {
      const p = xy(b.at);
      expect(p.x > w.halls[0].x0 && p.x < w.halls[1].x1 && p.y > w.y0 && p.y < w.y1).toBe(false);
    }
    expect(mid('G-1-A').y).toBeGreaterThan(w.y1);
    expect(canvasLayout(slots.filter((s) => s.name.startsWith('A-')), YARD_VIEW.bearing).warehouse).toBeNull(); // no slots around it
  });

  it('names every main block and leaves no name on a slot', () => {
    expect(layout.blocks.map((b) => b.block)).toEqual(expect.arrayContaining(['A', 'B', 'C', 'D', 'E', 'F', 'G', 'H', 'I']));
    for (const n of [...layout.blocks, ...layout.rows]) {
      const p = xy(n.at);
      expect(drawn.some((d) => p.x > d.x0 && p.x < d.x1 && p.y > d.y0 && p.y < d.y1)).toBe(false);
    }
  });
});
