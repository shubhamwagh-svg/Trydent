import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, output, signal } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { EMPTY, Subscription, auditTime, catchError, expand, filter, of, take, tap } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslatePipe } from 'shared/pipes';
import { TaskRealtimeEvents } from 'app/features/tasks/task-realtime-events';
import { CameraState, DeviceEventsApi, DeviceSnapshot, cameraHistory } from 'app/features/equipment/sensor-master/device-events';
import { minutesAgo } from 'app/features/equipment/sensor-master/sensor-master.data';
import { YardMapService } from '../../yard-map.service';
import { GateMasterRecord, toGateRecord } from './gate-master.models';

/**
 * Gate Master: the yard's real gates, one Gate In and one Gate Out, from api/yard/geofences (the gates drawn on the
 * Yard Map). Clicking a gate opens its live edge-device cameras (GET /gate/devices/events) and each camera's status history.
 */
@Component({
  selector: 'app-gate-master',
  standalone: true,
  imports: [DecimalPipe, TranslatePipe],
  templateUrl: './gate-master.component.html',
  styleUrls: ['./gate-master.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GateMasterComponent {
  public readonly back = output<void>();
  public readonly viewOnMap = output<GateMasterRecord>();

  private readonly yard = inject(YardMapService);
  private readonly deviceApi = inject(DeviceEventsApi);
  private readonly destroyRef = inject(DestroyRef);

  public readonly loading = signal(true);

  /** IN first, then OUT. */
  public readonly gates = computed<GateMasterRecord[]>(() =>
    this.yard
      .gates()
      .map(toGateRecord)
      .sort((a, b) => a.direction.localeCompare(b.direction)),
  );

  /** Selected gate whose cameras are shown below the table. */
  public readonly selectedGate = signal<GateMasterRecord | null>(null);
  public readonly devices = signal<DeviceSnapshot[]>([]);
  public readonly devicesLoading = signal(false);
  public readonly devicesError = signal(false);
  private devicesSub?: Subscription;

  public readonly filteredDevices = computed<DeviceSnapshot[]>(() => {
    const g = this.selectedGate();
    if (!g) return [];
    const wantOut = g.direction === 'OUT';
    return this.devices()
      .filter((d) => /OUT/i.test(d.location) === wantOut)
      .sort((a, b) => a.location.localeCompare(b.location) || a.deviceId.localeCompare(b.deviceId));
  });

  // Camera status history panel
  public readonly openCam = signal<{ deviceId: string; location: string; cameraId: string; name: string } | null>(null);
  private readonly records = signal<DeviceSnapshot[]>([]);
  public readonly history = computed(() => (this.openCam() ? cameraHistory(this.records(), this.openCam()!.cameraId) : []));
  public readonly historyLoading = signal(false);
  public readonly historyError = signal(false);
  public readonly historyDone = signal(false);
  private historySub?: Subscription;

  constructor() {
    this.destroyRef.onDestroy(() => {
      this.devicesSub?.unsubscribe();
      this.historySub?.unsubscribe();
    });
    this.yard.loadGates().subscribe({ complete: () => this.loading.set(false), error: () => this.loading.set(false) });
    const liveEvents = inject(TaskRealtimeEvents);
    liveEvents.gateEvents$
      .pipe(
        filter((e) => liveEvents.isCurrent(e)),
        auditTime(250),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe(() => {
        if (this.selectedGate()) this.reloadDevices();
      });
  }

  public onGateClick(gate: GateMasterRecord): void {
    this.viewOnMap.emit(gate);
  }

  public toggleGateCameras(gate: GateMasterRecord): void {
    if (this.selectedGate()?.id === gate.id) {
      this.closeCameras();
      return;
    }
    this.closeHistory();
    this.selectedGate.set(gate);
    this.reloadDevices();
  }

  public closeCameras(): void {
    this.closeHistory();
    this.selectedGate.set(null);
  }

  public reloadDevices(): void {
    this.devicesSub?.unsubscribe();
    this.devicesLoading.set(true);
    this.devicesSub = this.deviceApi.latest().subscribe({
      next: (list) => {
        this.devices.set(list);
        this.devicesError.set(false);
        this.devicesLoading.set(false);
      },
      error: () => {
        this.devicesError.set(true);
        this.devicesLoading.set(false);
      },
    });
  }

  public isCamOpen(d: DeviceSnapshot, cameraId: string): boolean {
    const o = this.openCam();
    return !!o && o.deviceId === d.deviceId && o.location === d.location && o.cameraId === cameraId;
  }

  public openHistory(d: DeviceSnapshot, cameraId: string): void {
    if (this.isCamOpen(d, cameraId)) return;
    this.historySub?.unsubscribe();
    const cam = d.cameras.find((c) => c.id === cameraId);
    this.openCam.set({ deviceId: d.deviceId, location: d.location, cameraId, name: cam?.name || cameraId });
    this.records.set([d]);
    this.historyDone.set(false);
    this.historyError.set(false);
    this.loadOlder();
  }

  public closeHistory(): void {
    this.historySub?.unsubscribe();
    this.openCam.set(null);
    this.records.set([]);
    this.historyLoading.set(false);
  }

  public loadOlder(): void {
    const o = this.openCam();
    const oldest = this.records().at(-1);
    if (!o || !oldest || this.historyLoading()) return;
    this.historyLoading.set(true);
    this.historyError.set(false);
    const step = (at: number) => this.deviceApi.before(o.deviceId, o.location, at);
    this.historySub = step(oldest.at)
      .pipe(
        expand((r) => (r ? step(r.at) : EMPTY)),
        take(10),
        tap((r) => {
          if (r) this.records.update((l) => (l.some((x) => x.id === r.id) ? l : [...l, r]));
          else this.historyDone.set(true);
        }),
        catchError(() => {
          this.historyError.set(true);
          return of(undefined);
        }),
      )
      .subscribe({ complete: () => this.historyLoading.set(false) });
  }

  public place(location: string): string {
    return location.replace(/[_-]+/g, ' ').toLowerCase().replace(/\b\w/g, (ch) => ch.toUpperCase());
  }

  public when(t: number): string {
    return t ? new Date(t).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', second: '2-digit', hour12: false }) : '—';
  }

  public lasted(i: number): string {
    const list = this.history();
    const end = i === 0 ? Date.now() : list[i - 1]?.at;
    const min = Math.max(0, Math.round(((end ?? 0) - (list[i]?.at ?? 0)) / 60_000));
    if (min < 60) return `${min} min`;
    if (min < 1440) return `${Math.floor(min / 60)}h ${min % 60}m`;
    return `${Math.floor(min / 1440)}d ${Math.floor((min % 1440) / 60)}h`;
  }

  public since(t: number): string {
    return t ? minutesAgo(Math.max(0, Math.floor((Date.now() - t) / 60_000))) : '—';
  }

  public camTone(s: CameraState): string {
    return s === 'Online'
      ? 'bg-emerald-50 text-emerald-700 dark:bg-emerald-950/40 dark:text-emerald-300'
      : s === 'Offline'
        ? 'bg-rose-50 text-rose-700 dark:bg-rose-950/40 dark:text-rose-300'
        : 'bg-slate-100 text-slate-600 dark:bg-slate-800 dark:text-slate-300';
  }

  public camDot(s: CameraState): string {
    return s === 'Online' ? 'bg-emerald-500' : s === 'Offline' ? 'bg-rose-500' : 'bg-slate-400';
  }
}
