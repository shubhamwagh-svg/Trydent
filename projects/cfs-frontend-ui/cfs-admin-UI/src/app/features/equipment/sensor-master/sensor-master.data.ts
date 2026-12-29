/**
 * Sensor Master data (no API yet): the sensors on the reach stacker. The sensor names are the real ones; their
 * readings, status and health are samples. Gate cameras are live (device-events.ts).
 * ponytail: dummy data; replace with the reach stacker sensor health API when it exists.
 */

export type SensorHealth = 'Good' | 'Warning' | 'Critical';
export type SensorStatus = 'Online' | 'Degraded' | 'Offline';

export type StackerDeviceKind = 'Inclination Sensor' | 'Edge Box' | 'Camera' | 'GPS' | 'Proximity Sensor' | 'IO Master';

export interface StackerDevice {
  id: string;
  kind: StackerDeviceKind;
  name: string;
  status: SensorStatus;
  health: SensorHealth;
  /** The device's main reading (angle, CPU / temperature, frame rate, position fix, distance, ports). */
  reading: string;
  lastSeenMin: number;
  note: string;
}

export interface ReachStacker {
  id: string;
  name: string;
  devices: StackerDevice[];
}

const OK = { status: 'Online', health: 'Good', lastSeenMin: 0 } as const;

/** Sensors are fitted on the Sany reach stacker only, so far; add a machine here when it gets its own. */
export const REACH_STACKERS: ReachStacker[] = [
  {
    id: 'sany',
    name: 'Sany Reach Stacker',
    devices: [
      { id: 'inclination', kind: 'Inclination Sensor', name: 'Inclination Sensor', ...OK, reading: '1.2°', note: 'Reading normally' },
      { id: 'edge-box', kind: 'Edge Box', name: 'Edge Box', ...OK, reading: 'CPU 38% · 54 °C', note: 'Running normally' },
      { id: 'bullet-camera', kind: 'Camera', name: 'Bullet Camera', ...OK, reading: '25 fps', note: 'Streaming normally' },
      { id: 'rtk-gps', kind: 'GPS', name: 'RTK GPS', ...OK, reading: 'RTK fixed · 2 cm', note: 'Position fixed' },
      { id: 'dome-cameras', kind: 'Camera', name: 'Dome Cameras', ...OK, reading: '25 fps', note: 'Streaming normally' },
      { id: 'proximity-uc30', kind: 'Proximity Sensor', name: 'Proximity / UC30', ...OK, reading: '3.4 m', note: 'Reading normally' },
      { id: 'sig200', kind: 'IO Master', name: 'SIG200 / IO Master', ...OK, reading: 'Connected', note: 'Running normally' },
    ],
  },
];

/** "now", "5 min ago", "2 h 15 min ago". */
export function minutesAgo(m: number): string {
  if (m <= 0) return 'Just now';
  if (m < 60) return `${m} min ago`;
  const h = Math.floor(m / 60);
  return `${h} h${m % 60 ? ` ${m % 60} min` : ''} ago`;
}
