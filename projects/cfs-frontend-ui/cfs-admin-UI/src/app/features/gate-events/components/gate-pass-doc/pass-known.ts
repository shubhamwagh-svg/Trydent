import { realValue } from 'shared/services/inventory-api.service';
import type { ContainerInventoryItem } from 'shared/types/inventory/inventory.interface';
import { sizeOf, typeOf } from 'shared/types/inventory/inventory-view';
import type { GateEventItem } from '../../gate-events.component';
import { GatePass, mapGatePass } from '../../gate-passes/gate-passes.component';

/**
 * What the screen already knows about a container, under the gate pass API's field names. It fills the pass until the
 * API sends those fields (a value on the pass itself always wins), and draws the layout when there is no pass yet.
 */
export interface KnownPass extends Record<string, unknown> {
  containers: Record<string, unknown>[];
}

const norm = (v: unknown) => String(v ?? '').replace(/\s+/g, '').toUpperCase();
/** Only the fields that have a real value ("-", "string", "N/A" are not). */
const filled = (o: Record<string, unknown> = {}): Record<string, unknown> =>
  Object.fromEntries(Object.entries(o).filter(([, v]) => (typeof v === 'object' ? v !== null : realValue(v) !== '')));
const first = (o: any, ...keys: string[]): string => {
  for (const k of keys) {
    const v = realValue(o?.[k]);
    if (v) return v;
  }
  return '';
};
/** Stand-ins the gate screens show when the visit has no number: never printed on a pass. */
const PLACEHOLDER = /^(MSCU0{6,7}|MH12AB0000|NA)$/;
const realNo = (v: unknown) => (PLACEHOLDER.test(norm(v)) ? '' : realValue(v));

/** From a gate event: read from the visit as sent, because the event's own fields carry defaults. */
export function knownOfEvent(e: GateEventItem): KnownPass {
  const v = (e.rawVisit ?? {}) as any;
  const sent: any[] = v.containers ?? v.Containers ?? [];
  const events: any[] = v.events ?? v.Events ?? [];
  return {
    vehicleNo: realNo(e.truckNo),
    driverName: first(v, 'driverName', 'DriverName'),
    transporter: first(v, 'transporter', 'transporterName'),
    customerName: first(v, 'customerName'),
    lineName: first(v, 'shippingLine', 'lineName'),
    bookingNo: first(v, 'bookingNo'),
    containers: (e.containers ?? []).map((c, i) => {
      const s = sent[i] ?? {};
      return {
        containerNumber: realNo(c.containerNo).replace(/\s+/g, ''),
        containerSize: first(s, 'size', 'Size', 'containerSize') || first(v, 'containerSize', 'ContainerSize') || first(events[i], 'detectedContainerSize', 'DetectedContainerSize'),
        containerType: first(s, 'containerType', 'type'),
        cargoType: first(s, 'cargoType'),
        loadType: first(s, 'fullOrEmpty'),
        sealNo: first(s, 'sealNo', 'sealNo1', 'SealNo'),
        sealNo2: first(s, 'sealNo2', 'SealNo2'),
        customSeal: first(s, 'customSealNo', 'CustomSealNo'),
        tareWeight: first(s, 'tareWeight'),
        location: first(s, 'location'),
      };
    }),
  };
}

/** From an Inventory row. Import and Full are that row's defaults, so only Export and Empty are taken from it. */
export function knownOfInventory(c: ContainerInventoryItem): KnownPass {
  const type = typeOf(c);
  return {
    customerName: c.customerName,
    lineName: c.line,
    bookingNo: c.bookingNo,
    cycleType: c.cargoType === 'Export' ? 'EXPORT' : '',
    cargoStatus: c.fullEmpty === 'Empty' ? 'EMPTY' : '',
    containers: [
      {
        containerNumber: c.containerNo,
        containerSize: sizeOf(c),
        containerType: c.details?.find((d) => d.label === 'Container Type')?.value || (type !== 'Dry' || /dry/i.test(c.sizeType) ? type : ''),
        cargoType: c.cargoDescription,
        sealNo: c.sealNo,
        tareWeight: c.tareWeight,
        grossWeight: c.grossWeightKg,
        location: c.apiLocation,
      },
    ],
  };
}

/** A pass from the API with its missing fields filled from what the screen knows (the same container only). */
export function fillPass(p: GatePass, known: KnownPass | null): GatePass {
  const own = known?.containers.find((c) => norm(c['containerNumber']) === norm(p.container));
  if (!known || !own) return p;
  const { containers: _, ...top } = known;
  return { ...mapGatePass({ ...filled(top), ...filled(own), ...filled(p.raw) }), id: p.id, number: p.number };
}

/** No pass from the API yet: the layout with the details the screen knows; no pass no. and no pass date. */
export function draftPass(container: string, direction: 'in' | 'out', known: KnownPass | null): GatePass {
  const { containers = [], ...top } = known ?? { containers: [] };
  const rows = containers.length ? containers.map(filled) : [{ containerNumber: realNo(container) }];
  return mapGatePass({ ...filled(top), ...rows[0], id: 'draft', gateType: direction === 'out' ? 'GATE_OUT' : 'GATE_IN', containers: rows });
}
