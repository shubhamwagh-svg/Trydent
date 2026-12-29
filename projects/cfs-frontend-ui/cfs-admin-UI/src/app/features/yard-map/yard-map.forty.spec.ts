import { RAW_CFS_GEOFENCES } from './yard-map-data';
import { fortyFootShape, hull } from './yard-map.service';

const slots = new Map(RAW_CFS_GEOFENCES.map((g) => [g.name.trim().toUpperCase().replace(/-\d+$/, ''), g.coords.map(([lat, lng]) => ({ lat, lng }))]));
const metres = (a: { lat: number; lng: number }, b: { lat: number; lng: number }) => Math.hypot((a.lat - b.lat) * 110_660, (a.lng - b.lng) * 105_320);

describe('40 ft container outline', () => {
  it('keeps the outline of both slots where they are in one line', () => {
    const [a, b] = [slots.get('A-1-A')!, slots.get('A-3-A')!];
    expect(fortyFootShape(a, b)).toEqual(hull([...a, ...b]));
  });

  it('is a straight 40 ft box, never bent or stretched, for every other pair of the real yard', () => {
    let straight = 0;
    for (const [name, a] of slots) {
      const m = /^([A-Z0-9]+)-(\d+)-([A-Z])$/.exec(name);
      const b = m && Number(m[2]) % 2 ? slots.get(`${m[1]}-${Number(m[2]) + 2}-${m[3]}`) : undefined;
      if (!b) continue;
      const s = fortyFootShape(a, b);
      if (JSON.stringify(s) === JSON.stringify(hull([...a, ...b]))) continue;
      straight++;
      expect(s).toHaveLength(4);
      expect(metres(s[0], s[1])).toBeCloseTo(12.2, 0);
      expect(metres(s[2], s[3])).toBeCloseTo(12.2, 0);
      expect(metres(s[0], s[2])).toBeCloseTo(metres(s[1], s[3]), 0); // equal diagonals: a rectangle
      expect(metres(s[1], s[2])).toBeLessThan(4);
      expect(Math.min(...a.map((p) => metres(p, s[0])))).toBeLessThan(1); // starts at the first slot's own corner
    }
    expect(straight).toBeGreaterThan(200);
  });
});
