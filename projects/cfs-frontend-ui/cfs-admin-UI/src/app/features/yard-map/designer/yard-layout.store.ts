import { Injectable, computed, inject, signal } from '@angular/core';
import { ParkingSlot } from '../yard-map.models';
import { mergeFortyFootSlots, YardMapService } from '../yard-map.service';
import { YardGate } from '../gate-layer';
import {
  YardLayoutDocument,
  YardRenderSlot,
  YardSlotOverride,
  YardStructure,
  YardStructureType,
  extractSlotMeterGeometry,
  gpsToYardMeters,
  straightenRenderSlots,
  yardMetersToGps,
} from './yard-layout.models';

const STORAGE_PREFIX = 'cfs_yard_layout_v7_';

function uid(prefix: string): string {
  return `${prefix}-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 6)}`;
}

/** Default structures matching the user's yard layout schematic (Office/Canteen top-left, Gates, Roads, 2 Warehouses between E & G). */
export function buildDefaultStructures(_gates: YardGate[]): YardStructure[] {
  return [
    // Yard Roads / Driveways (render beneath slots & buildings)
    {
      id: 'road-west-aisle',
      type: 'road',
      label: 'West Spine Road',
      x: -76,
      y: -12,
      width: 14,
      length: 280,
      heightMeters: 0.08,
      angleDeg: 0,
      color: '#334155',
    },
    {
      id: 'road-center-aisle',
      type: 'road',
      label: 'Central Yard Road',
      x: 45,
      y: -53,
      width: 245,
      length: 10,
      heightMeters: 0.08,
      angleDeg: 0,
      color: '#334155',
    },
    {
      id: 'road-warehouse-apron',
      type: 'road',
      label: 'Warehouse Apron',
      x: 45,
      y: 0,
      width: 245,
      length: 9,
      heightMeters: 0.08,
      angleDeg: 0,
      color: '#334155',
    },
    {
      id: 'road-east-aisle',
      type: 'road',
      label: 'East Perimeter Road',
      x: 162,
      y: -18,
      width: 10,
      length: 230,
      heightMeters: 0.08,
      angleDeg: 0,
      color: '#334155',
    },
    // Hold Area (C-01 Hold-1)
    {
      id: 'hold-c01',
      type: 'hold-zone',
      label: 'C-01 Hold-1',
      sublabel: 'Customs / Inspection Hold',
      x: -50,
      y: -78,
      width: 18,
      length: 24,
      heightMeters: 0.25,
      angleDeg: 0,
      color: '#dc2626',
    },
    // Two Compact Warehouses aligned cleanly from -59 to +154 (matching Block E above & Block G below)
    {
      id: 'wh-block-g',
      type: 'warehouse',
      label: 'WAREHOUSE 1',
      sublabel: 'CFS Covered Shed 1',
      x: -7,
      y: 43,
      width: 104,
      length: 28,
      heightMeters: 9.0,
      angleDeg: 0,
      color: '#64748b',
      hasSolarPanels: false,
    },
    {
      id: 'wh-block-e',
      type: 'warehouse',
      label: 'WAREHOUSE 2 (SOLAR)',
      sublabel: 'CFS Covered Shed 2',
      x: 101,
      y: 43,
      width: 106,
      length: 28,
      heightMeters: 9.0,
      angleDeg: 0,
      color: '#475569',
      hasSolarPanels: true,
    },
    // Gates touching (chiktun) the Gate Office building in the middle
    {
      id: 'gate-in-main',
      type: 'gate-in',
      label: 'GATE IN',
      sublabel: 'Main Entry Lane',
      x: -110,
      y: -117.5,
      width: 16,
      length: 7,
      heightMeters: 4.2,
      angleDeg: 0,
      color: '#16a34a',
    },
    {
      id: 'gate-cabin-mid',
      type: 'office',
      label: '',
      sublabel: 'Gate Office Cabin',
      x: -110,
      y: -110,
      width: 14,
      length: 8,
      heightMeters: 3.8,
      angleDeg: 0,
      color: '#475569',
    },
    {
      id: 'gate-out-main',
      type: 'gate-out',
      label: 'GATE OUT',
      sublabel: 'Main Exit Lane',
      x: -110,
      y: -102.5,
      width: 16,
      length: 7,
      heightMeters: 4.2,
      angleDeg: 0,
      color: '#dc2626',
    },
    // Office & Canteen (Top-Left above Gates, left of Block A)
    {
      id: 'office-main',
      type: 'office',
      label: 'OFFICE',
      sublabel: 'CFS Admin Office',
      x: -106,
      y: -165,
      width: 26,
      length: 16,
      heightMeters: 7.0,
      angleDeg: 0,
      color: '#2563eb',
    },
    {
      id: 'canteen-main',
      type: 'canteen',
      label: 'CANTEEN',
      sublabel: 'Staff & Drivers Mess',
      x: -68,
      y: -165,
      width: 22,
      length: 16,
      heightMeters: 4.5,
      angleDeg: 0,
      color: '#ea580c',
    },
    {
      id: 'weighbridge-1',
      type: 'weighbridge',
      label: 'WEIGHBRIDGE',
      sublabel: '60 MT Scale',
      x: -76,
      y: -110,
      width: 16,
      length: 5,
      heightMeters: 1.2,
      angleDeg: 90,
      color: '#0284c7',
    },
  ];
}

export const STRUCTURE_PRESETS: Record<
  YardStructureType,
  { label: string; width: number; length: number; heightMeters: number; color: string; hasSolarPanels?: boolean }
> = {
  warehouse: { label: 'Warehouse Shed', width: 42, length: 24, heightMeters: 9.0, color: '#64748b', hasSolarPanels: false },
  office: { label: 'Admin Office', width: 18, length: 10, heightMeters: 6.5, color: '#2563eb' },
  canteen: { label: 'Canteen', width: 14, length: 9, heightMeters: 4.2, color: '#ea580c' },
  'gate-in': { label: 'GATE IN', width: 10, length: 6, heightMeters: 4.2, color: '#16a34a' },
  'gate-out': { label: 'GATE OUT', width: 10, length: 6, heightMeters: 4.2, color: '#dc2626' },
  weighbridge: { label: 'Weighbridge', width: 15, length: 4.5, heightMeters: 1.2, color: '#0284c7' },
  'hold-zone': { label: 'Hold Area', width: 18, length: 14, heightMeters: 0.25, color: '#dc2626' },
  road: { label: 'Yard Road', width: 40, length: 8, heightMeters: 0.08, color: '#334155' },
  'reefer-station': { label: 'Reefer Plug Station', width: 16, length: 6, heightMeters: 3.2, color: '#0891b2' },
  custom: { label: 'Custom Area', width: 14, length: 10, heightMeters: 3.0, color: '#7c3aed' },
};

@Injectable({ providedIn: 'root' })
export class YardLayoutStore {
  private readonly yardService = inject(YardMapService);

  private readonly _siteId = signal<string>('default');
  private readonly _history = signal<YardLayoutDocument[]>([]);
  private readonly _doc = signal<YardLayoutDocument>({
    version: 1,
    siteId: 'default',
    straightened: true,
    gridSizeMeters: 1,
    structures: buildDefaultStructures([]),
    customSlots: [],
    slotOverrides: {},
  });

  public readonly document = this._doc.asReadonly();
  public readonly canUndo = computed(() => this._history().length > 0);
  public readonly customSlotCount = computed(() => this._doc().customSlots.filter((s) => !s.deleted).length);
  public readonly straightened = computed(() => this._doc().straightened);
  public readonly gridSizeMeters = computed(() => this._doc().gridSizeMeters);
  public readonly structures = computed(() => this._doc().structures);
  public readonly customSlots = computed(() => this._doc().customSlots);

  /** Combined live API slots + custom user-added slots + geometry overrides + optional grid straightening. */
  public readonly renderSlots = computed<YardRenderSlot[]>(() => {
    const doc = this._doc();
    const live = mergeFortyFootSlots(this.yardService.placedSlots());
    const overrides = doc.slotOverrides;
    const out: YardRenderSlot[] = [];

    for (const slot of live) {
      const ov = overrides[slot.id] ?? overrides[slot.name];
      if (ov?.deleted) continue;
      const g = extractSlotMeterGeometry(slot);
      const isForty = ov?.slotType ? ov.slotType === '40FT' : slot.isoCode === '40FT' || g.lengthMeters > 9;
      out.push({
        id: slot.id,
        name: ov?.name ?? slot.name,
        code: ov?.code ?? slot.code,
        block: (ov?.block ?? slot.block ?? 'YARD').toUpperCase(),
        bay: ov?.bay ?? slot.bay ?? '',
        row: ov?.row ?? slot.row ?? '',
        stack: ov?.stack ?? String(slot.stackNumber ?? slot.stack ?? ''),
        x: ov?.x ?? g.x,
        y: ov?.y ?? g.y,
        lengthMeters: ov?.lengthMeters ?? (isForty ? 12.19 : g.lengthMeters),
        widthMeters: ov?.widthMeters ?? g.widthMeters,
        angleDeg: ov?.angleDeg ?? g.angleDeg,
        maxTiers: ov?.maxTiers ?? slot.maxTiers ?? 4,
        isForty,
        isCustom: false,
        isOverridden: !!(ov && (ov.x !== undefined || ov.y !== undefined || ov.angleDeg !== undefined)),
        status: ov?.statusOverride ?? slot.status,
        tiers: slot.tiers ?? [],
        containerNumber: slot.containerNumber,
        zoneLabel: slot.zoneLabel,
        cycle: slot.cycle,
        lat: slot.lat,
        lng: slot.lng,
        sourceSlot: slot,
      });
    }

    for (const cs of doc.customSlots) {
      if (cs.deleted) continue;
      const gps = yardMetersToGps(cs.x, cs.y);
      const synthetic: ParkingSlot = {
        id: cs.id,
        code: cs.code || cs.name,
        name: cs.name,
        block: cs.block,
        bay: cs.bay,
        row: cs.row,
        stack: cs.stack,
        zone: 'truck-parking',
        zoneLabel: `Block ${cs.block} (Custom)`,
        status: cs.statusOverride ?? 'available',
        xPercent: 50,
        yPercent: 50,
        lat: gps.lat,
        lng: gps.lng,
        maxTiers: cs.maxTiers,
        isoCode: cs.slotType,
        lengthMeters: cs.lengthMeters,
        widthMeters: cs.widthMeters,
        orientationAngle: cs.angleDeg,
      };
      out.push({
        id: cs.id,
        name: cs.name,
        code: cs.code || cs.name,
        block: cs.block.toUpperCase(),
        bay: cs.bay,
        row: cs.row,
        stack: cs.stack,
        x: cs.x,
        y: cs.y,
        lengthMeters: cs.lengthMeters,
        widthMeters: cs.widthMeters,
        angleDeg: cs.angleDeg,
        maxTiers: cs.maxTiers,
        isForty: cs.slotType === '40FT',
        isCustom: true,
        status: cs.statusOverride ?? 'available',
        tiers: [],
        zoneLabel: synthetic.zoneLabel,
        cycle: 'Custom Yard Spot',
        lat: gps.lat,
        lng: gps.lng,
        sourceSlot: synthetic,
      });
    }

    return doc.straightened ? straightenRenderSlots(out) : out;
  });

  /** Initializes or loads saved layout for the active site. */
  public loadForSite(siteId: string, gates: YardGate[]): void {
    const id = (siteId || 'default').trim() || 'default';
    this._siteId.set(id);
    try {
      const raw = localStorage.getItem(STORAGE_PREFIX + id);
      if (raw) {
        const parsed = JSON.parse(raw) as YardLayoutDocument;
        if (parsed && Array.isArray(parsed.structures)) {
          this._doc.set({
            version: 1,
            siteId: id,
            straightened: parsed.straightened ?? true,
            gridSizeMeters: parsed.gridSizeMeters ?? 1,
            structures: parsed.structures,
            customSlots: Array.isArray(parsed.customSlots) ? parsed.customSlots : [],
            slotOverrides: parsed.slotOverrides ?? {},
          });
          return;
        }
      }
    } catch {
      /* ignore corrupted local storage */
    }
    this._history.set([]);
    this._doc.set({
      version: 1,
      siteId: id,
      straightened: true,
      gridSizeMeters: 1,
      structures: buildDefaultStructures(gates),
      customSlots: [],
      slotOverrides: {},
    });
  }

  private pushUndo(): void {
    const snap = JSON.parse(JSON.stringify(this._doc())) as YardLayoutDocument;
    this._history.update((h) => [...h.slice(-29), snap]);
  }

  public undo(): boolean {
    const h = this._history();
    if (!h.length) return false;
    const prev = h[h.length - 1];
    this._history.set(h.slice(0, -1));
    this._doc.set(prev);
    this.persist();
    return true;
  }

  public clearCustomSlots(): number {
    const count = this.customSlotCount();
    if (!count) return 0;
    this.pushUndo();
    this._doc.update((d) => ({ ...d, customSlots: [] }));
    this.persist();
    return count;
  }

  private persist(): void {
    const doc = this._doc();
    try {
      localStorage.setItem(STORAGE_PREFIX + doc.siteId, JSON.stringify(doc));
    } catch {
      /* storage quota / private mode */
    }
  }

  public setStraightened(value: boolean): void {
    this._doc.update((d) => ({ ...d, straightened: value }));
    this.persist();
  }

  public setGridSize(meters: number): void {
    this._doc.update((d) => ({ ...d, gridSizeMeters: Math.max(0.25, meters) }));
    this.persist();
  }

  public addStructure(type: YardStructureType, x: number, y: number, customLabel?: string): YardStructure {
    this.pushUndo();
    const p = STRUCTURE_PRESETS[type];
    const count = this._doc().structures.filter((s) => s.type === type).length + 1;
    const item: YardStructure = {
      id: uid(type),
      type,
      label: customLabel?.trim() || (count > 1 && type !== 'gate-in' && type !== 'gate-out' ? `${p.label} ${count}` : p.label),
      x: Math.round(x * 10) / 10,
      y: Math.round(y * 10) / 10,
      width: p.width,
      length: p.length,
      heightMeters: p.heightMeters,
      angleDeg: 0,
      color: p.color,
      hasSolarPanels: p.hasSolarPanels,
    };
    this._doc.update((d) => ({ ...d, structures: [...d.structures, item] }));
    this.persist();
    return item;
  }

  public updateStructure(id: string, patch: Partial<YardStructure>): void {
    this._doc.update((d) => ({
      ...d,
      structures: d.structures.map((s) => (s.id === id ? { ...s, ...patch } : s)),
    }));
    this.persist();
  }

  public deleteStructure(id: string): void {
    this.pushUndo();
    this._doc.update((d) => ({
      ...d,
      structures: d.structures.filter((s) => s.id !== id),
    }));
    this.persist();
  }

  /** Adds a single new 20ft or 40ft parking spot at (x, y). */
  public addCustomSlot(opts: {
    x: number;
    y: number;
    block?: string;
    bay?: string;
    row?: string;
    name?: string;
    slotType?: '20FT' | '40FT';
    angleDeg?: number;
    maxTiers?: number;
  }): YardSlotOverride {
    this.pushUndo();
    const doc = this._doc();
    const block = (opts.block || 'NEW').toUpperCase();
    const nextNum = doc.customSlots.filter((c) => c.block === block && !c.deleted).length + 1;
    const bay = opts.bay || String(nextNum);
    const row = (opts.row || 'A').toUpperCase();
    const name = opts.name?.trim() || `${block}-${bay}-${row}-1`;
    const slotType = opts.slotType ?? '20FT';
    const created: YardSlotOverride = {
      id: uid('slot'),
      name,
      code: name,
      block,
      bay,
      row,
      stack: bay,
      x: Math.round(opts.x * 10) / 10,
      y: Math.round(opts.y * 10) / 10,
      lengthMeters: slotType === '40FT' ? 12.19 : 6.06,
      widthMeters: 2.44,
      angleDeg: opts.angleDeg ?? 0,
      maxTiers: opts.maxTiers ?? 4,
      slotType,
      isCustom: true,
    };
    this._doc.update((d) => ({ ...d, customSlots: [...d.customSlots, created] }));
    this.persist();
    return created;
  }

  /** Adds an entire straight rectangular block of parking spots (rows × stacks) centered around (x, y). */
  public addBlockGrid(opts: {
    x: number;
    y: number;
    block: string;
    rows: number;
    stacks: number;
    slotType: '20FT' | '40FT';
    angleDeg: number;
    maxTiers?: number;
  }): YardSlotOverride[] {
    this.pushUndo();
    const block = (opts.block || 'J').trim().toUpperCase() || 'J';
    const rows = Math.max(1, Math.min(12, Math.round(opts.rows)));
    const stacks = Math.max(1, Math.min(25, Math.round(opts.stacks)));
    const len = opts.slotType === '40FT' ? 12.19 : 6.06;
    const wid = 2.44;
    const gapAlong = 0.45;
    const gapAcross = 0.35;
    const stepX = len + gapAlong;
    const stepY = wid + gapAcross;
    const rad = (opts.angleDeg * Math.PI) / 180;
    const cos = Math.cos(rad);
    const sin = Math.sin(rad);

    const created: YardSlotOverride[] = [];
    const totalW = (stacks - 1) * stepX;
    const totalH = (rows - 1) * stepY;

    for (let r = 0; r < rows; r++) {
      const rowLetter = String.fromCharCode(65 + r);
      const localY = r * stepY - totalH / 2;
      for (let s = 0; s < stacks; s++) {
        const stackNum = s * 2 + 1;
        const localX = s * stepX - totalW / 2;
        const wx = opts.x + localX * cos - localY * sin;
        const wy = opts.y + localX * sin + localY * cos;
        const name = `${block}-${stackNum}-${rowLetter}-1`;
        created.push({
          id: uid('slot'),
          name,
          code: name,
          block,
          bay: String(stackNum),
          row: rowLetter,
          stack: String(stackNum),
          x: Math.round(wx * 10) / 10,
          y: Math.round(wy * 10) / 10,
          lengthMeters: len,
          widthMeters: wid,
          angleDeg: opts.angleDeg,
          maxTiers: opts.maxTiers ?? 4,
          slotType: opts.slotType,
          isCustom: true,
        });
      }
    }

    this._doc.update((d) => ({ ...d, customSlots: [...d.customSlots, ...created] }));
    this.persist();
    return created;
  }

  public updateSlot(slot: YardRenderSlot, patch: Partial<YardSlotOverride>): void {
    if (slot.isCustom) {
      this._doc.update((d) => ({
        ...d,
        customSlots: d.customSlots.map((c) => {
          if (c.id !== slot.id) return c;
          const next = { ...c, ...patch };
          if (patch.slotType) {
            next.lengthMeters = patch.slotType === '40FT' ? 12.19 : 6.06;
          }
          if (patch.name) next.code = patch.name;
          return next;
        }),
      }));
    } else {
      this._doc.update((d) => {
        const prev = d.slotOverrides[slot.id] ?? {};
        const next: Partial<YardSlotOverride> = { ...prev, ...patch };
        if (patch.slotType) {
          next.lengthMeters = patch.slotType === '40FT' ? 12.19 : 6.06;
        }
        return {
          ...d,
          slotOverrides: { ...d.slotOverrides, [slot.id]: next },
        };
      });
    }
    this.persist();
  }

  public deleteSlot(slot: YardRenderSlot): void {
    this.pushUndo();
    if (slot.isCustom) {
      this._doc.update((d) => ({
        ...d,
        customSlots: d.customSlots.filter((c) => c.id !== slot.id),
      }));
    } else {
      this._doc.update((d) => ({
        ...d,
        slotOverrides: {
          ...d.slotOverrides,
          [slot.id]: { ...(d.slotOverrides[slot.id] ?? {}), deleted: true },
        },
      }));
    }
    this.persist();
  }

  public resetLayout(gates: YardGate[]): void {
    this.pushUndo();
    const id = this._siteId();
    try {
      localStorage.removeItem(STORAGE_PREFIX + id);
    } catch {
      /* ignore */
    }
    this._doc.set({
      version: 1,
      siteId: id,
      straightened: true,
      gridSizeMeters: 1,
      structures: buildDefaultStructures(gates),
      customSlots: [],
      slotOverrides: {},
    });
  }

  public exportLayoutJson(): string {
    return JSON.stringify(this._doc(), null, 2);
  }

  public importLayoutJson(raw: string): boolean {
    try {
      const parsed = JSON.parse(raw) as YardLayoutDocument;
      if (!parsed || !Array.isArray(parsed.structures)) return false;
      const id = this._siteId();
      this._doc.set({
        version: 1,
        siteId: id,
        straightened: parsed.straightened ?? true,
        gridSizeMeters: parsed.gridSizeMeters ?? 1,
        structures: parsed.structures,
        customSlots: Array.isArray(parsed.customSlots) ? parsed.customSlots : [],
        slotOverrides: parsed.slotOverrides ?? {},
      });
      this.persist();
      return true;
    } catch {
      return false;
    }
  }
}
