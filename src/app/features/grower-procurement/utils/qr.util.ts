export interface QrCell {
  readonly x: number;
  readonly y: number;
}

/**
 * Deterministic inline SVG QR-like matrix generator (zero external APIs,
 * works 100% offline during client demos).
 */
export function buildQrCells(payload: string, size = 21): QrCell[] {
  const cells: QrCell[] = [];
  const occupied = new Set<string>();
  const add = (x: number, y: number): void => {
    const k = `${x},${y}`;
    if (!occupied.has(k)) {
      occupied.add(k);
      cells.push({ x, y });
    }
  };

  const drawFinder = (ox: number, oy: number): void => {
    for (let y = 0; y < 7; y++) {
      for (let x = 0; x < 7; x++) {
        const border = x === 0 || y === 0 || x === 6 || y === 6;
        const inner = x >= 2 && x <= 4 && y >= 2 && y <= 4;
        if (border || inner) add(ox + x, oy + y);
      }
    }
  };

  drawFinder(0, 0);
  drawFinder(size - 7, 0);
  drawFinder(0, size - 7);

  let hash = 2166136261;
  for (let i = 0; i < payload.length; i++) {
    hash ^= payload.charCodeAt(i);
    hash = Math.imul(hash, 16777619);
  }

  for (let y = 0; y < size; y++) {
    for (let x = 0; x < size; x++) {
      const inTL = x < 8 && y < 8;
      const inTR = x >= size - 8 && y < 8;
      const inBL = x < 8 && y >= size - 8;
      if (inTL || inTR || inBL) continue;
      if (x === 6 || y === 6) {
        if ((x + y) % 2 === 0) add(x, y);
        continue;
      }
      hash ^= x * 73 + y * 131 + payload.length;
      hash = Math.imul(hash, 16777619);
      if ((hash >>> 0) % 10 < 5) {
        add(x, y);
      }
    }
  }
  return cells;
}
