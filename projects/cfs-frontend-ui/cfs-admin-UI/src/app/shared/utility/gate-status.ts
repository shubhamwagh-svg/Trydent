/** The status words of a gate event, the same on every Gate Events tab and gate report. */
export type GateStatusLabel = 'Active' | 'Pending' | 'Reviewed' | 'Manual';

/** Filter options: label key and value (the word the Status column shows). */
export const GATE_STATUS_OPTIONS: { label: string; value: GateStatusLabel }[] = [
  { label: 'COMMON.ACTIVE', value: 'Active' },
  { label: 'COMMON.PENDING', value: 'Pending' },
  { label: 'GATE_EVENTS.STATUS_REVIEWED', value: 'Reviewed' },
  { label: 'GATE_EVENTS.STATUS_MANUAL', value: 'Manual' },
];

/** Entered by hand: that direction's event came from the MANUAL device; without a device on it, the visit's source. */
export function isManualEntry(visit: any, direction?: 'IN' | 'OUT'): boolean {
  const events: any[] = visit?.events ?? visit?.Events ?? [];
  const devices = events
    .filter((e) => !direction || /OUT|EXIT/i.test(String(e?.eventType ?? e?.EventType ?? '')) === (direction === 'OUT'))
    .map((e) => String(e?.deviceId ?? e?.DeviceId ?? '').trim())
    .filter(Boolean);
  return devices.length ? devices.some((d) => /^manual$/i.test(d)) : /^manual/i.test(String(visit?.source ?? visit?.Source ?? ''));
}

/** One of the four words, as the server spells it, or null. */
export function asGateStatus(value: unknown): GateStatusLabel | null {
  const v = String(value ?? '').trim().toLowerCase();
  return (GATE_STATUS_OPTIONS.find((o) => o.value.toLowerCase() === v)?.value as GateStatusLabel | undefined) ?? null;
}

/**
 * The server's GateStatus of the entry: that direction's event first (gate_events.gate_status, e.g. camera in and
 * manual out), else the visit's. Active (camera, auto), Pending (needs review), Reviewed (a person approved or
 * corrected it), Manual (entered by hand). Null on an older answer without it.
 */
export function serverStatusOf(visit: any, direction?: 'IN' | 'OUT'): GateStatusLabel | null {
  const events: any[] = visit?.events ?? visit?.Events ?? [];
  const ev = direction ? events.find((e) => /OUT|EXIT/i.test(String(e?.eventType ?? e?.EventType ?? '')) === (direction === 'OUT')) : undefined;
  return asGateStatus(ev?.gateStatus ?? ev?.GateStatus) ?? asGateStatus(visit?.gateStatus ?? visit?.GateStatus);
}

/**
 * The status shown for a gate event: the server's GateStatus (Active / Pending / Reviewed / Manual). Only for an older
 * answer without it, worked out from the visit: Reviewed when someone reviewed it, Manual when entered by hand.
 */
export function gateStatusLabel(visit: any, pending: boolean, direction?: 'IN' | 'OUT'): GateStatusLabel {
  const server = serverStatusOf(visit, direction);
  if (server) return server;
  if (!pending && (visit?.reviewedAt ?? visit?.ReviewedAt ?? visit?.reviewedByUserName ?? visit?.ReviewedByUserName)) return 'Reviewed';
  if (isManualEntry(visit, direction)) return 'Manual';
  return pending ? 'Pending' : 'Active';
}

/** What a Status filter asks GET /gate/visits for: gateStatus, the word itself (the server filters before paging). */
export function statusQuery(label: string): { gateStatus?: GateStatusLabel } {
  const g = asGateStatus(label);
  return g ? { gateStatus: g } : {};
}
