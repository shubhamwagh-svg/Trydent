import { ParkingSlot, ParkingSlotStatus, SlotTier } from '../yard-map.models';
import { YARD_VIEW } from '../yard-map.service';

export type YardViewMode = 'satellite' | 'canvas2d' | 'view3d';

export type YardStructureType =
  | 'warehouse'
  | 'office'
  | 'canteen'
  | 'gate-in'
  | 'gate-out'
  | 'weighbridge'
  | 'hold-zone'
  | 'road'
  | 'reefer-station'
  | 'custom';

export interface YardStructure {
  id: string;
  type: YardStructureType;
  label: string;
  sublabel?: string;
  /** Center X in yard meters (screen-aligned at YARD_VIEW.bearing: +X right, -X left). */
  x: number;
  /** Center Y in yard meters (screen-aligned at YARD_VIEW.bearing: +Y down, -Y up). */
  y: number;
  /** Width along local X axis (meters). */
  width: number;
  /** Length/depth along local Y axis (meters). */
  length: number;
  /** 3D height (meters). */
  heightMeters: number;
  /** Clockwise rotation in degrees. */
  angleDeg: number;
  color: string;
  hasSolarPanels?: boolean;
  locked?: boolean;
}

export interface YardSlotOverride {
  id: string;
  name: string;
  code: string;
  block: string;
  bay: string;
  row: string;
  stack: string;
  x: number;
  y: number;
  lengthMeters: number;
  widthMeters: number;
  angleDeg: number;
  maxTiers: number;
  slotType: '20FT' | '40FT';
  isCustom?: boolean;
  deleted?: boolean;
  statusOverride?: ParkingSlotStatus;
}

export interface YardLayoutDocument {
  version: 1;
  siteId: string;
  straightened: boolean;
  gridSizeMeters: number;
  structures: YardStructure[];
  customSlots: YardSlotOverride[];
  slotOverrides: Record<string, Partial<YardSlotOverride>>;
}

export interface YardRenderSlot {
  id: string;
  name: string;
  code: string;
  block: string;
  bay: string;
  row: string;
  stack: string;
  x: number;
  y: number;
  /** Long dimension (6.06m for 20ft, 12.19m for 40ft). */
  lengthMeters: number;
  /** Short dimension (2.44m). */
  widthMeters: number;
  /** Clockwise degrees of the long edge from +X axis. */
  angleDeg: number;
  maxTiers: number;
  isForty: boolean;
  isCustom: boolean;
  isOverridden?: boolean;
  status: ParkingSlotStatus;
  tiers: SlotTier[];
  containerNumber?: string;
  zoneLabel?: string;
  cycle?: string;
  lat: number;
  lng: number;
  sourceSlot: ParkingSlot;
}

const ORIGIN_LAT = YARD_VIEW.center[0];
const ORIGIN_LNG = YARD_VIEW.center[1];
const BEARING_RAD = (YARD_VIEW.bearing * Math.PI) / 180;
const COS_B = Math.cos(BEARING_RAD);
const SIN_B = Math.sin(BEARING_RAD);
const M_PER_DEG_LAT = 110_660;
const M_PER_DEG_LNG = 111_320 * Math.cos((ORIGIN_LAT * Math.PI) / 180);

/** Projects GPS (lat, lng) into yard-local screen-aligned meters (+X right, +Y down). */
export function gpsToYardMeters(lat: number, lng: number): { x: number; y: number } {
  const east = (lng - ORIGIN_LNG) * M_PER_DEG_LNG;
  const north = (lat - ORIGIN_LAT) * M_PER_DEG_LAT;
  return {
    x: east * COS_B + north * SIN_B,
    y: east * SIN_B - north * COS_B,
  };
}

/** Inverse projection from yard-local meters back to GPS (lat, lng). */
export function yardMetersToGps(x: number, y: number): { lat: number; lng: number } {
  const east = x * COS_B + y * SIN_B;
  const north = x * SIN_B - y * COS_B;
  return {
    lat: ORIGIN_LAT + north / M_PER_DEG_LAT,
    lng: ORIGIN_LNG + east / M_PER_DEG_LNG,
  };
}

/** Computes clean box center, dimensions (meters), and clockwise angle in yard meter space from a ParkingSlot. */
export function extractSlotMeterGeometry(slot: ParkingSlot): {
  x: number;
  y: number;
  lengthMeters: number;
  widthMeters: number;
  angleDeg: number;
} {
  const isForty = slot.isoCode === '40FT' || (slot.lengthMeters ?? 6.06) > 9;
  const fallbackLen = isForty ? 12.19 : 6.06;
  const fallbackWid = slot.widthMeters ?? 2.44;
  const center = gpsToYardMeters(slot.lat, slot.lng);

  const pts = slot.polygonPoints;
  if (!pts || pts.length < 3) {
    return {
      x: center.x,
      y: center.y,
      lengthMeters: fallbackLen,
      widthMeters: fallbackWid,
      angleDeg: 0,
    };
  }

  const mPts = pts.slice(0, 4).map((p) => gpsToYardMeters(p.lat, p.lng));
  const cx = mPts.reduce((s, p) => s + p.x, 0) / mPts.length;
  const cy = mPts.reduce((s, p) => s + p.y, 0) / mPts.length;

  const p0 = mPts[0];
  const p1 = mPts[1];
  const p2 = mPts[2];
  const d01 = Math.hypot(p1.x - p0.x, p1.y - p0.y);
  const d12 = Math.hypot(p2.x - p1.x, p2.y - p1.y);
  const longDx = d01 >= d12 ? p1.x - p0.x : p2.x - p1.x;
  const longDy = d01 >= d12 ? p1.y - p0.y : p2.y - p1.y;

  let angleDeg = (Math.atan2(longDy, longDx) * 180) / Math.PI;
  while (angleDeg > 90) angleDeg -= 180;
  while (angleDeg <= -90) angleDeg += 180;

  return {
    x: Number.isFinite(cx) ? cx : center.x,
    y: Number.isFinite(cy) ? cy : center.y,
    lengthMeters: isForty ? 12.19 : Math.max(5.6, Math.min(6.6, Math.max(d01, d12) || fallbackLen)),
    widthMeters: Math.max(2.2, Math.min(2.8, Math.min(d01, d12) || fallbackWid)),
    angleDeg: Math.round(angleDeg * 10) / 10,
  };
}

interface BlockGridSpec {
  orientation: 'h' | 'v';
  /** Start coordinate along bay axis (left X for 'h', top Y for 'v') */
  startAlong: number;
  /** Target end coordinate along bay axis (right X for 'h', bottom Y for 'v') */
  endAlong: number;
  /** Origin across rows (bottom Y for 'h', left X for 'v') */
  originAcross: number;
  /** Step per row letter */
  rowStep: number;
  /** Slot width across rows */
  slotWidth: number;
}

const STEP_ACROSS = 3.2;

/**
 * Target boundaries for Blocks A–I so every block fills its exact zone cleanly
 * regardless of how many stacks the live API returns:
 * - Horizontal blocks A, B, C, D, E, G, I all align cleanly to X = +152 on the right
 * - Warehouses align to the same right edge (+155) between E and G
 * - Block F stretches down to Block I (+118); Block H stretches down alongside Warehouses (+62)
 */
const BLOCK_GRID_SPECS: Record<string, BlockGridSpec> = {
  A: { orientation: 'h', startAlong: -16, endAlong: 150, originAcross: -152, rowStep: -STEP_ACROSS, slotWidth: 2.44 },
  B: { orientation: 'h', startAlong: -56, endAlong: 150, originAcross: -112, rowStep: -STEP_ACROSS, slotWidth: 2.44 },
  C: { orientation: 'h', startAlong: -56, endAlong: 150, originAcross: -64, rowStep: -STEP_ACROSS, slotWidth: 2.44 },
  D: { orientation: 'h', startAlong: -56, endAlong: 150, originAcross: -12, rowStep: -STEP_ACROSS, slotWidth: 2.44 },
  E: { orientation: 'h', startAlong: -56, endAlong: 150, originAcross: 22, rowStep: -STEP_ACROSS, slotWidth: 2.44 },
  G: { orientation: 'h', startAlong: -56, endAlong: 150, originAcross: 78, rowStep: -STEP_ACROSS, slotWidth: 2.44 },
  I: { orientation: 'h', startAlong: -56, endAlong: 150, originAcross: 118, rowStep: -STEP_ACROSS, slotWidth: 2.44 },
  F: { orientation: 'v', startAlong: -66, endAlong: 118, originAcross: -116, rowStep: STEP_ACROSS, slotWidth: 2.44 },
  H: { orientation: 'v', startAlong: -118, endAlong: 62, originAcross: 174, rowStep: STEP_ACROSS, slotWidth: 2.44 },
};

/** Small extension sub-blocks (BX, CX, DX, EX, E9, HS) mapped into their parent block. */
const SUB_BLOCK_PARENT: Record<string, string> = {
  BX: 'B',
  CX: 'C',
  ED: 'C',
  DX: 'D',
  EX: 'E',
  E9: 'E',
  HS: 'D',
  '14': 'F',
};

function parseSlotCoords(s: YardRenderSlot): {
  rawBlock: string;
  parentBlock: string;
  isSub: boolean;
  stackNum: number;
  rowIdx: number;
} {
  const m = /^([A-Z0-9]+)[-_/\s]+(\d+)[-_/\s]+([A-Z])/i.exec((s.name || '').trim());
  const mShort = !m ? /^([A-Z0-9]+)[-_/\s]+([A-Z])/i.exec((s.name || '').trim()) : null;
  const rawBlock = (m?.[1] ?? mShort?.[1] ?? s.block ?? '').trim().toUpperCase();
  const parent = SUB_BLOCK_PARENT[rawBlock];
  const parentBlock = parent ?? rawBlock;

  const stackCand = Number(s.stack);
  const bayCand = Number(s.bay);
  const stackNum =
    Number.isFinite(stackCand) && stackCand >= 1
      ? stackCand
      : m
        ? Number(m[2])
        : Number.isFinite(bayCand) && bayCand >= 1
          ? bayCand
          : 1;

  const rowChar = (m?.[3] ?? mShort?.[2] ?? s.row ?? 'A').trim().toUpperCase();
  const rowIdx = rowChar.length === 1 && rowChar >= 'A' && rowChar <= 'Z' ? rowChar.charCodeAt(0) - 65 : 0;
  return { rawBlock, parentBlock, isSub: !!parent, stackNum, rowIdx };
}

function placeOnBlockGrid(
  s: YardRenderSlot,
  spec: BlockGridSpec,
  stackNum: number,
  rowIdx: number,
  minStack: number,
  bayStep: number,
  slotLen: number,
): YardRenderSlot {
  const bayIdx = (stackNum - minStack) / 2;
  const fortyLen = Math.round((bayStep + slotLen - 0.3) * 10) / 10;
  const len = s.isForty ? fortyLen : slotLen;
  if (spec.orientation === 'h') {
    return {
      ...s,
      x: Math.round((spec.startAlong + bayIdx * bayStep) * 10) / 10,
      y: Math.round((spec.originAcross + rowIdx * spec.rowStep) * 10) / 10,
      angleDeg: 0,
      lengthMeters: len,
      widthMeters: spec.slotWidth,
    };
  }
  return {
    ...s,
    x: Math.round((spec.originAcross + rowIdx * spec.rowStep) * 10) / 10,
    y: Math.round((spec.startAlong + bayIdx * bayStep) * 10) / 10,
    angleDeg: 90,
    lengthMeters: len,
    widthMeters: spec.slotWidth,
  };
}

/**
 * Straightens every block A–I into crisp, well-spaced lines filling each block's exact yard span
 * while tucking extension sub-blocks (BX, CX, DX, EX, E9, HS, 14) cleanly inside their parent block.
 */
export function straightenRenderSlots(slots: YardRenderSlot[]): YardRenderSlot[] {
  const parsed = slots.map((s) => ({ s, info: parseSlotCoords(s) }));
  const occupied = new Set<string>();
  const minStackByBlock = new Map<string, number>();
  const maxStackByBlock = new Map<string, number>();

  // Pass 1: record cells & min/max stacks for primary A–I slots
  for (const { s, info } of parsed) {
    if (s.isCustom || s.isOverridden || info.isSub) continue;
    if (!BLOCK_GRID_SPECS[info.parentBlock]) continue;
    const oddStack = info.stackNum % 2 === 0 ? info.stackNum - 1 : info.stackNum;
    occupied.add(`${info.parentBlock}|${oddStack}|${info.rowIdx}`);
    const curMin = minStackByBlock.get(info.parentBlock);
    if (curMin === undefined || oddStack < curMin) minStackByBlock.set(info.parentBlock, oddStack);
    const curMax = maxStackByBlock.get(info.parentBlock) ?? 1;
    if (oddStack > curMax) maxStackByBlock.set(info.parentBlock, oddStack);
  }

  // Pass 2: assign stack numbers for sub-blocks so we know final block stack bounds
  const nextSubStack = new Map<string, number>();
  const subRowCursor = new Map<string, number>();
  const resolved = parsed.map(({ s, info }) => {
    if (s.isCustom || s.isOverridden || !BLOCK_GRID_SPECS[info.parentBlock]) {
      return { s, info, finalStack: info.stackNum, finalRow: info.rowIdx };
    }
    if (!info.isSub) {
      return { s, info, finalStack: info.stackNum, finalRow: info.rowIdx };
    }
    const parentMax = maxStackByBlock.get(info.parentBlock) ?? 1;
    let col = info.parentBlock === 'E' ? Math.min(31, parentMax) : (nextSubStack.get(info.parentBlock) ?? parentMax + 2);
    let row = info.rowIdx;
    while (occupied.has(`${info.parentBlock}|${col}|${row}`)) {
      row = subRowCursor.get(info.parentBlock) ?? 0;
      if (row >= 5) {
        col += 2;
        if (info.parentBlock === 'E' && col > parentMax) col = parentMax + 2;
        row = 0;
      }
      subRowCursor.set(info.parentBlock, row + 1);
    }
    occupied.add(`${info.parentBlock}|${col}|${row}`);
    if (col > parentMax) {
      maxStackByBlock.set(info.parentBlock, col);
      nextSubStack.set(info.parentBlock, col);
    }
    return { s, info, finalStack: col, finalRow: row };
  });

  // Compute dynamic bayStep & slotLength per block so every block spans [startAlong, endAlong]
  const blockMetrics = new Map<string, { minStack: number; bayStep: number; slotLen: number }>();
  for (const [blk, spec] of Object.entries(BLOCK_GRID_SPECS)) {
    const minS = minStackByBlock.get(blk) ?? 1;
    const maxS = maxStackByBlock.get(blk) ?? minS;
    const steps = Math.max(1, (maxS - minS) / 2);
    const span = Math.max(10, spec.endAlong - spec.startAlong);
    const bayStep = maxS === minS ? 7.6 : span / steps;
    const slotLen = Math.min(9.0, Math.max(5.8, Math.round(bayStep * 0.82 * 10) / 10));
    blockMetrics.set(blk, { minStack: minS, bayStep, slotLen });
  }

  return resolved.map(({ s, info, finalStack, finalRow }) => {
    if (s.isCustom || s.isOverridden) return s;
    const spec = BLOCK_GRID_SPECS[info.parentBlock];
    const metrics = blockMetrics.get(info.parentBlock);
    if (!spec || !metrics) {
      const angleDeg = Math.abs(s.angleDeg) <= 45 ? 0 : 90;
      return { ...s, angleDeg, lengthMeters: s.isForty ? 13.4 : 6.06, widthMeters: 2.44 };
    }
    return placeOnBlockGrid(s, spec, finalStack, finalRow, metrics.minStack, metrics.bayStep, metrics.slotLen);
  });
}
