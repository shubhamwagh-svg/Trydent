import { DestroyRef, Injectable, inject, signal } from '@angular/core';
import { EMPTY, Subscription, catchError, expand, from, mergeMap, of, take, tap } from 'rxjs';
import { CameraState, DeviceEventsApi, DeviceSnapshot } from '../../equipment/sensor-master/device-events';

/** Device records kept per device and gate, newest first. */
export type DeviceLogs = Record<string, DeviceSnapshot[]>;
export const logKey = (d: { deviceId: string; location: string }): string => `${d.deviceId}|${d.location}`;

/** GATE_IN -> Gate In. */
export const placeName = (location: string): string => location.replace(/[_-]+/g, ' ').toLowerCase().replace(/\b\w/g, (c) => c.toUpperCase());
export const isOutGate = (location: string): boolean => /OUT/i.test(location);

export const when = (t: number): string =>
  t ? new Date(t).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', second: '2-digit', hour12: false }) : '—';

export const STATE_PILL: Record<CameraState, string> = { Online: 'green', Offline: 'red', Disabled: 'gray', Unknown: 'amber' };

/** What changed from the older record to the newer one: "Cam 2: Online → Offline". Empty for the oldest record. */
export function recordChanges(newer: DeviceSnapshot, older?: DeviceSnapshot): string[] {
  if (!older) return [];
  const out: string[] = [];
  for (const c of newer.cameras) {
    const was = older.cameras.find((o) => o.id === c.id);
    if (!was) out.push(`${c.name || c.id}: added (${c.state})`);
    else if (was.state !== c.state) out.push(`${c.name || c.id}: ${was.state} → ${c.state}`);
  }
  for (const o of older.cameras) if (!newer.cameras.some((c) => c.id === o.id)) out.push(`${o.name || o.id}: removed`);
  return out;
}

/** How long a state lasted: from `start` to `end` (ms). */
export function span(start: number, end: number): string {
  const min = Math.max(0, Math.round((end - start) / 60_000));
  if (min < 60) return `${min} min`;
  if (min < 1440) return `${Math.floor(min / 60)}h ${min % 60}m`;
  return `${Math.floor(min / 1440)}d ${Math.floor((min % 1440) / 60)}h`;
}

/**
 * The gate devices and their stored records for the Equipment reports, from GET /gate/devices/events: the latest record
 * of every device and gate, then up to `PAGE` older records each (the server keeps one per camera status change).
 */
@Injectable()
export class EquipmentLogsStore {
  static readonly PAGE = 10;
  private readonly api = inject(DeviceEventsApi);
  readonly devices = signal<DeviceSnapshot[]>([]);
  readonly logs = signal<DeviceLogs>({});
  readonly loading = signal(false);
  readonly error = signal(false);
  /** Devices whose oldest record has been reached. */
  readonly done = signal<Record<string, boolean>>({});
  /** Devices reading older records now. */
  readonly busy = signal<Record<string, boolean>>({});
  private subs: Subscription[] = [];

  constructor() {
    inject(DestroyRef).onDestroy(() => this.subs.forEach((s) => s.unsubscribe()));
  }

  load(): void {
    this.subs.forEach((s) => s.unsubscribe());
    this.subs = [];
    this.loading.set(true);
    this.error.set(false);
    this.subs.push(
      this.api.latest().subscribe({
        next: (list) => {
          const sorted = [...list].sort((a, b) => Number(isOutGate(a.location)) - Number(isOutGate(b.location)) || a.location.localeCompare(b.location) || a.deviceId.localeCompare(b.deviceId));
          this.devices.set(sorted);
          this.logs.set(Object.fromEntries(sorted.map((d) => [logKey(d), [d]])));
          this.done.set({});
          this.loading.set(false);
          // Older records of every device, two devices at a time.
          this.subs.push(from(sorted).pipe(mergeMap((d) => this.older$(logKey(d)), 2)).subscribe());
        },
        error: () => {
          this.error.set(true);
          this.loading.set(false);
        },
      }),
    );
  }

  /** Up to PAGE more records of one device, older than its oldest one loaded. */
  loadOlder(key: string): void {
    if (this.busy()[key] || this.done()[key]) return;
    this.subs.push(this.older$(key).subscribe());
  }

  private older$(key: string) {
    const oldest = this.logs()[key]?.at(-1);
    if (!oldest) return EMPTY;
    const step = (at: number) => this.api.before(oldest.deviceId, oldest.location, at);
    this.busy.update((b) => ({ ...b, [key]: true }));
    return step(oldest.at).pipe(
      expand((r) => (r ? step(r.at) : EMPTY)),
      take(EquipmentLogsStore.PAGE),
      tap((r) => {
        if (r) this.logs.update((l) => ({ ...l, [key]: (l[key] ?? []).some((x) => x.id === r.id) ? l[key] : [...(l[key] ?? []), r] }));
        else this.done.update((d) => ({ ...d, [key]: true }));
      }),
      catchError(() => of(undefined)),
      tap({ finalize: () => this.busy.update((b) => ({ ...b, [key]: false })) }),
    );
  }
}
