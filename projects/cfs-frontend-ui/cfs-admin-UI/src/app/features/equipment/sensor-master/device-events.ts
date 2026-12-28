import { HttpClient, HttpHeaders, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { ApiUrlService } from 'core/services/api.url.service';
import { AuthService } from 'core/services/auth/auth.service';

/** A camera's state as the screen shows it. */
export type CameraState = 'Online' | 'Offline' | 'Disabled' | 'Unknown';

export interface DeviceCamera {
  id: string;
  name: string;
  ip: string;
  /** The status word the device sent (ONLINE, OFFLINE...). */
  status: string;
  state: CameraState;
  enabled: boolean;
  /** Epoch ms, 0 when not sent. */
  lastCheck: number;
  lastChange: number;
  lastHeartbeat: number;
}

/** One record of GET /gate/devices/events: an edge device at a gate and all its cameras at that moment. */
export interface DeviceSnapshot {
  id: string;
  eventId: string;
  deviceId: string;
  location: string;
  total: number;
  on: number;
  off: number;
  cameras: DeviceCamera[];
  /** When the device reported it (epoch ms). */
  at: number;
  receivedAt: number;
}

const ms = (v: unknown): number => {
  const t = v ? Date.parse(String(v)) : NaN;
  return Number.isNaN(t) ? 0 : t;
};

/** A camera's status word as Online / Offline; a camera switched off in the device is Disabled. */
export function cameraState(status: unknown, enabled: unknown): CameraState {
  if (enabled === false) return 'Disabled';
  const s = String(status ?? '');
  if (/off|down|fail|error|disconnect|lost|inactive|dead/i.test(s)) return 'Offline';
  if (/on|up|ok|active|connect|alive|healthy|running/i.test(s)) return 'Online';
  return 'Unknown';
}

export function mapSnapshot(r: any): DeviceSnapshot {
  const cameras: any[] = Array.isArray(r?.cameras) ? r.cameras : [];
  return {
    id: String(r?.id ?? ''),
    eventId: String(r?.event_id ?? r?.eventId ?? ''),
    deviceId: String(r?.device_id ?? r?.deviceId ?? ''),
    location: String(r?.location ?? ''),
    total: Number(r?.total_cameras ?? r?.totalCameras ?? cameras.length) || 0,
    on: Number(r?.cameras_on ?? r?.camerasOn ?? 0) || 0,
    off: Number(r?.cameras_off ?? r?.camerasOff ?? 0) || 0,
    cameras: cameras.map((c) => ({
      id: String(c?.camera_id ?? c?.cameraId ?? ''),
      name: String(c?.camera_name ?? c?.cameraName ?? c?.camera_id ?? ''),
      ip: String(c?.camera_ip ?? c?.cameraIp ?? ''),
      status: String(c?.status ?? ''),
      state: cameraState(c?.status, c?.enabled),
      enabled: c?.enabled !== false,
      lastCheck: ms(c?.last_successful_check ?? c?.lastSuccessfulCheck),
      lastChange: ms(c?.last_status_change_at ?? c?.lastStatusChangeAt),
      lastHeartbeat: ms(c?.last_heartbeat_at ?? c?.lastHeartbeatAt),
    })),
    at: ms(r?.timestamp),
    receivedAt: ms(r?.received_at ?? r?.receivedAt),
  };
}

/** One step of a camera's history: its state in a stored device record. */
export interface CameraHistoryEntry {
  at: number;
  state: CameraState;
  status: string;
  enabled: boolean;
  /** The whole device at that moment: cameras on / total. */
  on: number;
  total: number;
}

/**
 * A camera's history from the device's records (newest first): only the records where its state changed, plus the
 * oldest one loaded. A record without this camera is left out.
 */
export function cameraHistory(records: DeviceSnapshot[], cameraId: string): CameraHistoryEntry[] {
  const rows = records
    .map((r) => ({ r, c: r.cameras.find((c) => c.id === cameraId) }))
    .filter((x): x is { r: DeviceSnapshot; c: DeviceCamera } => !!x.c)
    .map(({ r, c }) => ({ at: r.at, state: c.state, status: c.status, enabled: c.enabled, on: r.on, total: r.total }));
  return rows.filter((e, i) => i === rows.length - 1 || e.state !== rows[i + 1].state || e.status !== rows[i + 1].status);
}

/**
 * Gate camera status from the Gate API: GET /gate/devices/events (X-Site-Id / X-Client-Id headers). The server keeps a
 * record each time a device's camera status changes and answers the latest per device and location; with `to` it
 * answers the latest at or before that time, which is how the older records are read.
 */
@Injectable({ providedIn: 'root' })
export class DeviceEventsApi {
  private readonly http = inject(HttpClient);
  private readonly base = inject(ApiUrlService).gateApiUrl;
  private readonly auth = inject(AuthService);

  private headers(): HttpHeaders {
    let h = new HttpHeaders();
    const site = this.auth.getActiveSiteId?.();
    const client = this.auth.getActiveClientId?.();
    if (site) h = h.set('X-Site-Id', site);
    if (client) h = h.set('X-Client-Id', client);
    return h;
  }

  /** The latest record of every device and location, newest first. */
  latest(): Observable<DeviceSnapshot[]> {
    return this.http.get<any>(`${this.base}/gate/devices/events`, { headers: this.headers() }).pipe(map((r) => (Array.isArray(r?.items) ? r.items : Array.isArray(r) ? r : []).map(mapSnapshot)));
  }

  /** The record of that device and location just before `beforeMs`, or undefined when there is none. */
  before(deviceId: string, location: string, beforeMs: number): Observable<DeviceSnapshot | undefined> {
    const params = new HttpParams().set('deviceId', deviceId).set('location', location).set('to', new Date(beforeMs - 1).toISOString());
    return this.http
      .get<any>(`${this.base}/gate/devices/events`, { headers: this.headers(), params })
      .pipe(map((r) => {
        const list: any[] = Array.isArray(r?.items) ? r.items : Array.isArray(r) ? r : [];
        return list.length ? mapSnapshot(list[0]) : undefined;
      }));
  }
}
