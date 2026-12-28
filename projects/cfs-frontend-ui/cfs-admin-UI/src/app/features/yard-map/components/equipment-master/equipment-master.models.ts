export type EquipmentType =
  | 'Reach Stacker'
  | 'RTG'
  | 'Forklift'
  | 'Tablet'
  | 'EdgeBox'
  | 'GPS Device'
  | 'OCR Camera';

export type EquipmentStatus = 'Active' | 'In Service' | 'Maintenance' | 'Offline';

export interface EquipmentRecord {
  id: string;
  equipmentId: string;
  type: EquipmentType;
  makeModel: string;
  status: EquipmentStatus;
  currentLocation: string;
  lastUpdate: string;
  batteryLevel?: number;
  assignedOperator?: string;
  serialNumber?: string;
  /** Device health (see deviceHealth) and the reason behind it. */
  health?: DeviceHealth;
  healthNote?: string;
}

export type DeviceHealth = 'Good' | 'Warning' | 'Critical' | 'Unknown';

const HOUR = 3_600_000;
const ago = (ms: number): string => (ms >= 48 * HOUR ? `${Math.floor(ms / (24 * HOUR))} days` : `${Math.floor(ms / HOUR)} h`);

/**
 * A device's health. A health value sent by the API wins; otherwise it is worked out from what the equipment reports:
 * Offline, battery under 20% or no signal for a day is Critical; Maintenance, battery under 40% or no signal for an hour
 * is Warning; no battery and no last-seen time is Unknown; anything else is Good.
 */
export function deviceHealth(
  d: { status: EquipmentStatus; batteryLevel?: number; lastSeenAt?: number; apiHealth?: string },
  now = Date.now(),
): { health: DeviceHealth; note: string } {
  const api = (d.apiHealth ?? '').trim();
  if (api) {
    const health: DeviceHealth = /crit|fail|offline|down|disconn|bad|red/i.test(api) ? 'Critical' : /warn|degrad|low|amber|yellow/i.test(api) ? 'Warning' : /good|health|ok|online|normal|green/i.test(api) ? 'Good' : 'Unknown';
    return { health, note: api };
  }
  const b = typeof d.batteryLevel === 'number' && Number.isFinite(d.batteryLevel) ? d.batteryLevel : undefined;
  const since = d.lastSeenAt ? now - d.lastSeenAt : undefined;
  if (d.status === 'Offline') return { health: 'Critical', note: 'Device offline' };
  if (b !== undefined && b < 20) return { health: 'Critical', note: `Low battery (${b}%)` };
  if (since !== undefined && since > 24 * HOUR) return { health: 'Critical', note: `No signal for ${ago(since)}` };
  if (d.status === 'Maintenance') return { health: 'Warning', note: 'Under maintenance' };
  if (b !== undefined && b < 40) return { health: 'Warning', note: `Battery ${b}%` };
  if (since !== undefined && since > HOUR) return { health: 'Warning', note: `Last signal ${ago(since)} ago` };
  if (b === undefined && since === undefined) return { health: 'Unknown', note: 'No device data' };
  return { health: 'Good', note: b !== undefined ? `Battery ${b}%` : 'Reporting' };
}
