import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { EMPTY, Subscription, catchError, expand, interval, of, startWith, take, tap } from 'rxjs';
import { CameraState, DeviceEventsApi, DeviceSnapshot, cameraHistory } from './device-events';
import { REACH_STACKERS, SensorHealth, SensorStatus, StackerDevice, StackerDeviceKind, minutesAgo } from './sensor-master.data';

type View = 'gate' | 'stacker';

const KIND_ICON: Record<StackerDeviceKind, string> = {
  'Inclination Sensor': 'architecture', 'Edge Box': 'memory', Camera: 'videocam', GPS: 'gps_fixed', 'Proximity Sensor': 'sensors', 'IO Master': 'hub',
};

/**
 * Equipment > Sensor Master: the gate cameras, live from the edge devices (GET /gate/devices/events), with each
 * camera's status history; and the health of the Sany reach stacker's sensors (sample data until its API exists).
 */
@Component({
  selector: 'app-sensor-master',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="relative w-full rounded-2xl border border-slate-200/90 bg-white p-5 shadow-xs md:p-6 dark:border-slate-800 dark:bg-[#111a2e]">
      <!-- Gate Cameras / Reach Stacker Sensor Health: page links like Gate Events > Inbound (Truck Queue, Exception Arrivals, ...) -->
      <nav class="mb-4 flex flex-wrap items-center gap-1 border-b border-slate-200 dark:border-slate-800" aria-label="Sensor Master pages">
        @for (t of tabs; track t.id) {
          <a [routerLink]="t.link" [attr.aria-current]="view() === t.id ? 'page' : null"
            class="-mb-px flex items-center gap-1.5 border-b-2 px-4 py-2.5 text-xs font-bold transition-colors"
            [class]="view() === t.id ? 'border-brand text-brand dark:text-blue-300' : 'border-transparent text-slate-500 hover:text-slate-800 dark:hover:text-white'">
            <span>{{ t.label }}</span>
            <!-- Demo mark: sample data until the device health API is connected (Gate Cameras is live) -->
            @if (t.id === 'stacker') {
            <span class="rounded-full border border-dashed border-current px-1.5 text-[9px] font-extrabold uppercase opacity-80" title="Sample data: live device health is not available yet">Demo</span>
            }
          </a>
        }
      </nav>

      @if (view() === 'gate') {
        <!-- Gate cameras, live: GET /gate/devices/events, one card per edge device and gate; a row opens its history -->
        <div class="mb-3 flex flex-wrap items-center justify-between gap-2">
          <p class="text-xs text-slate-500 dark:text-slate-400">Click a camera to see its status history.</p>
          <button type="button" (click)="reload()" [disabled]="loading()"
            class="inline-flex items-center gap-1.5 rounded-lg border border-slate-200 px-3 py-1.5 text-xs font-bold text-slate-700 hover:bg-slate-50 disabled:opacity-50 dark:border-slate-700 dark:text-slate-200 dark:hover:bg-slate-800">
            <span class="material-icons text-sm" [class.animate-spin]="loading()">refresh</span>Refresh
          </button>
        </div>
        @if (error() && !devices().length) {
          <div class="rounded-xl border border-rose-200 bg-rose-50 px-4 py-6 text-center text-sm text-rose-700 dark:border-rose-900 dark:bg-rose-950/30 dark:text-rose-300" role="alert">
            Could not load the camera status. <button type="button" class="font-bold underline" (click)="reload()">Try again</button>
          </div>
        } @else if (!devices().length) {
          <div class="rounded-xl border border-slate-200 px-4 py-10 text-center text-sm text-slate-500 dark:border-slate-800" role="status">
            {{ loading() ? 'Loading camera status…' : 'No camera status received from the gate devices yet.' }}
          </div>
        }
        <div class="grid items-start gap-4" [class]="open() ? 'lg:grid-cols-[minmax(0,1fr)_340px]' : ''">
        <div class="grid gap-4" [class]="open() ? '' : 'xl:grid-cols-2'">
          @for (d of devices(); track d.deviceId + '|' + d.location) {
            <section class="overflow-hidden rounded-2xl border border-slate-200/80 dark:border-slate-800" [attr.aria-label]="place(d.location) + ' cameras'">
              <header class="flex flex-wrap items-center justify-between gap-2 border-b border-slate-200 bg-[#f4f7fb] px-4 py-3 dark:border-slate-800 dark:bg-[#17233d]">
                <span class="inline-flex items-center gap-1.5 text-sm font-bold text-slate-800 dark:text-slate-100">
                  <span class="material-icons text-base" [class]="/OUT/i.test(d.location) ? 'text-rose-600' : 'text-emerald-600'">{{ /OUT/i.test(d.location) ? 'logout' : 'login' }}</span>{{ place(d.location) }}
                  <span class="font-mono text-[10px] font-semibold text-slate-500">{{ d.deviceId }}</span>
                </span>
                <span class="flex items-center gap-2 text-[11px] font-bold">
                  <span class="rounded-full bg-emerald-50 px-2 py-0.5 text-emerald-700 dark:bg-emerald-950/40 dark:text-emerald-300">{{ d.on }} on</span>
                  <span class="rounded-full px-2 py-0.5" [class]="d.off ? 'bg-rose-50 text-rose-700 dark:bg-rose-950/40 dark:text-rose-300' : 'bg-slate-100 text-slate-500 dark:bg-slate-800'">{{ d.off }} off</span>
                  <span class="text-slate-500">of {{ d.total }}</span>
                </span>
              </header>
              <div class="overflow-x-auto">
                <table class="w-full border-collapse text-left text-xs">
                  <thead>
                    <tr class="border-b border-slate-100 text-[11px] font-bold text-slate-600 dark:border-slate-800 dark:text-slate-300">
                      <th class="px-4 py-2.5">Camera</th><th class="px-4 py-2.5">Status</th>
                      <th class="px-4 py-2.5">Last heartbeat</th><th class="px-4 py-2.5">Status since</th>
                    </tr>
                  </thead>
                  <tbody class="divide-y divide-slate-100 dark:divide-slate-800">
                    @for (cam of d.cameras; track cam.id) {
                      <tr class="cursor-pointer hover:bg-slate-50/80 dark:hover:bg-slate-800/40" tabindex="0" role="button"
                        [class.bg-blue-50]="isOpen(d, cam.id)" [attr.aria-label]="'History of ' + cam.name"
                        (click)="openHistory(d, cam.id)" (keydown.enter)="openHistory(d, cam.id)">
                        <td class="px-4 py-3">
                          <div class="font-bold text-slate-900 dark:text-white">{{ cam.name }}</div>
                          <div class="font-mono text-[10px] text-slate-500">{{ cam.id }}</div>
                        </td>
                        <td class="px-4 py-3"><span class="inline-flex items-center gap-1.5 rounded-full px-2 py-0.5 text-[11px] font-bold" [class]="camTone(cam.state)" [title]="cam.status"><span class="h-1.5 w-1.5 rounded-full" [class]="camDot(cam.state)"></span>{{ cam.state === 'Unknown' ? (cam.status || 'Unknown') : cam.state }}</span></td>
                        <td class="whitespace-nowrap px-4 py-3 text-slate-600 dark:text-slate-300" [title]="when(cam.lastHeartbeat)">{{ since(cam.lastHeartbeat) }}</td>
                        <td class="whitespace-nowrap px-4 py-3 text-slate-600 dark:text-slate-300" [title]="when(cam.lastChange)">{{ since(cam.lastChange) }}</td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
              <div class="border-t border-slate-100 px-4 py-2 text-[10px] text-slate-500 dark:border-slate-800">Reported {{ when(d.at) }}</div>
            </section>
          }
        </div>

        <!-- Logs of the clicked camera: its status changes, newest first -->
        @if (open(); as o) {
          <aside class="overflow-hidden rounded-2xl border border-slate-200 bg-white lg:sticky lg:top-20 dark:border-slate-800 dark:bg-[#111a2e]" aria-label="Camera history">
            <header class="flex items-start justify-between gap-2 border-b border-slate-100 px-4 py-3 dark:border-slate-800">
              <div>
                <h3 class="flex items-center gap-1.5 text-sm font-bold text-[#0f2851] dark:text-white"><span class="material-icons-outlined text-[18px] text-slate-400">history</span>Logs · {{ o.name }}</h3>
                <p class="mt-0.5 text-[11px] text-slate-500">{{ place(o.location) }} · <span class="font-mono">{{ o.deviceId }}</span></p>
              </div>
              <button type="button" (click)="closeHistory()" class="rounded-lg p-1 text-slate-500 hover:bg-slate-100 dark:hover:bg-slate-800" aria-label="Close history"><span class="material-icons text-lg">close</span></button>
            </header>
            <ol class="relative mx-4 my-4 ml-6 flex flex-col gap-4 border-l border-slate-200 pl-5 dark:border-slate-700">
              @for (h of history(); track h.at; let i = $index) {
                <li class="relative text-xs" [attr.data-state]="h.state">
                  <span class="absolute top-0.5 -left-[27px] h-3 w-3 rounded-full ring-4 ring-white dark:ring-[#111a2e]" [class]="camDot(h.state)"></span>
                  <p class="font-bold text-slate-800 dark:text-slate-100"><span class="log-state">{{ h.state === 'Unknown' ? (h.status || 'Unknown') : h.state }}</span>@if (i === 0) {<span class="ml-1.5 font-normal text-slate-400">now</span>}</p>
                  <p class="log-time text-slate-500 dark:text-slate-400">{{ when(h.at) }}</p>
                  <p class="text-[11px] text-slate-400">{{ i === 0 ? 'For ' : 'Lasted ' }}{{ lasted(i) }} · {{ h.on }} of {{ h.total }} cameras on at the gate</p>
                </li>
              } @empty {
                <li class="text-xs text-slate-400">{{ historyLoading() ? 'Loading history…' : 'No records yet.' }}</li>
              }
            </ol>
            <div class="flex items-center justify-between gap-2 border-t border-slate-100 px-4 py-2.5 text-xs dark:border-slate-800">
              <span class="text-slate-500" role="status">{{ historyLoading() ? 'Loading history…' : historyError() ? 'Could not load older records.' : historyDone() ? 'No older records.' : '' }}</span>
              @if (!historyDone() && !historyLoading()) {
                <button type="button" (click)="loadOlder()" class="font-bold text-brand hover:underline">Load older</button>
              }
            </div>
          </aside>
        }
        </div>
      } @else {
        <!-- Reach stacker sensors; the picker shows once more than one machine has them -->
        @if (stackers.length > 1) {
        <div class="mb-4 flex flex-wrap items-center gap-2">
          <label for="sm-stacker" class="text-xs font-bold text-slate-600 dark:text-slate-300">Reach stacker</label>
          <select id="sm-stacker" [value]="stackerId()" (change)="stackerId.set($any($event.target).value)"
            class="h-9 rounded-xl border border-slate-200 bg-white px-3 text-xs font-semibold text-slate-800 outline-none focus:border-brand dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200">
            <option value="">All reach stackers</option>
            @for (s of stackers; track s.id) {<option [value]="s.id">{{ s.name }}</option>}
          </select>
        </div>
        }
        <div class="grid gap-4">
          @for (s of shownStackers(); track s.id) {
            <section class="overflow-hidden rounded-2xl border border-slate-200/80 dark:border-slate-800" [attr.aria-label]="s.name">
              <header class="flex flex-wrap items-center justify-between gap-2 border-b border-slate-200 bg-[#f4f7fb] px-4 py-3 dark:border-slate-800 dark:bg-[#17233d]">
                <span class="inline-flex items-center gap-1.5 text-sm font-bold text-slate-800 dark:text-slate-100">
                  <span class="material-icons-outlined text-base text-brand">precision_manufacturing</span>{{ s.name }}
                </span>
                <span class="rounded-full px-2 py-0.5 text-[11px] font-bold" [class]="healthPill(worst(s.devices))">{{ worst(s.devices) }}</span>
              </header>
              <div class="overflow-x-auto">
                <table class="w-full border-collapse text-left text-xs">
                  <thead>
                    <tr class="border-b border-slate-100 text-[11px] font-bold text-slate-600 dark:border-slate-800 dark:text-slate-300">
                      <th class="px-4 py-2.5">Sensor</th><th class="px-4 py-2.5">Type</th><th class="px-4 py-2.5">Reading</th>
                      <th class="px-4 py-2.5">Status</th><th class="px-4 py-2.5">Health</th><th class="px-4 py-2.5">Last seen</th>
                    </tr>
                  </thead>
                  <tbody class="divide-y divide-slate-100 dark:divide-slate-800">
                    @for (d of s.devices; track d.id) {
                      <tr class="hover:bg-slate-50/80 dark:hover:bg-slate-800/40">
                        <td class="px-4 py-3"><div class="font-bold text-slate-900 dark:text-white">{{ d.name }}</div></td>
                        <td class="px-4 py-3"><span class="inline-flex items-center gap-1 text-slate-700 dark:text-slate-300"><span class="material-icons-outlined text-sm text-slate-400">{{ icon(d.kind) }}</span>{{ d.kind }}</span></td>
                        <td class="whitespace-nowrap px-4 py-3 font-mono text-[11px] text-slate-800 dark:text-slate-200">{{ d.reading }}</td>
                        <td class="px-4 py-3"><span class="inline-flex items-center gap-1.5 rounded-full px-2 py-0.5 text-[11px] font-bold" [class]="statusTone(d.status)"><span class="h-1.5 w-1.5 rounded-full" [class]="statusDot(d.status)"></span>{{ d.status }}</span></td>
                        <td class="px-4 py-3" [title]="d.note"><span class="font-bold" [class]="healthTone(d.health)">{{ d.health }}</span><div class="text-[10px] text-slate-500">{{ d.note }}</div></td>
                        <td class="whitespace-nowrap px-4 py-3 text-slate-600 dark:text-slate-300">{{ ago(d.lastSeenMin) }}</td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
            </section>
          }
        </div>
      }
    </div>
  `,
})
export class SensorMasterComponent {
  /** Each page has its own address: /equipment/sensors (Gate Cameras) and /equipment/sensors/stackers. */
  readonly tabs: { id: View; label: string; link: string }[] = [
    { id: 'gate', label: 'Gate Cameras', link: '/equipment/sensors' },
    { id: 'stacker', label: 'Reach Stacker Sensor Health', link: '/equipment/sensors/stackers' },
  ];
  /** The page this route shows (route data `view`; Gate Cameras by default). */
  readonly view = signal<View>(inject(ActivatedRoute, { optional: true })?.snapshot?.data?.['view'] === 'stacker' ? 'stacker' : 'gate');

  // ---- Gate Cameras: live from GET /gate/devices/events, refreshed every 30 s while the page is open
  private readonly api = inject(DeviceEventsApi);
  private readonly destroyRef = inject(DestroyRef);
  readonly devices = signal<DeviceSnapshot[]>([]);
  readonly loading = signal(false);
  readonly error = signal(false);

  constructor() {
    this.destroyRef.onDestroy(() => {
      this.loadSub?.unsubscribe();
      this.historySub?.unsubscribe();
    });
    if (this.view() !== 'gate') return;
    interval(30_000).pipe(startWith(0), takeUntilDestroyed()).subscribe(() => this.reload());
  }
  private loadSub?: Subscription;
  reload(): void {
    this.loadSub?.unsubscribe();
    this.loading.set(true);
    this.loadSub = this.api.latest().subscribe({
      next: (list) => {
        // Gate In before Gate Out, then by device
        this.devices.set([...list].sort((a, b) => Number(/OUT/i.test(a.location)) - Number(/OUT/i.test(b.location)) || a.location.localeCompare(b.location) || a.deviceId.localeCompare(b.deviceId)));
        this.error.set(false);
        this.loading.set(false);
      },
      error: () => {
        this.error.set(true); // a failed refresh keeps what is shown
        this.loading.set(false);
      },
    });
  }

  // ---- History of one camera: the device's stored records (one per status change), read back 10 at a time
  readonly open = signal<{ deviceId: string; location: string; cameraId: string; name: string } | null>(null);
  private readonly records = signal<DeviceSnapshot[]>([]);
  readonly history = computed(() => (this.open() ? cameraHistory(this.records(), this.open()!.cameraId) : []));
  readonly historyLoading = signal(false);
  readonly historyError = signal(false);
  readonly historyDone = signal(false);
  private historySub?: Subscription;

  isOpen(d: DeviceSnapshot, cameraId: string): boolean {
    const o = this.open();
    return !!o && o.deviceId === d.deviceId && o.location === d.location && o.cameraId === cameraId;
  }
  openHistory(d: DeviceSnapshot, cameraId: string): void {
    if (this.isOpen(d, cameraId)) return;
    this.historySub?.unsubscribe();
    const cam = d.cameras.find((c) => c.id === cameraId);
    this.open.set({ deviceId: d.deviceId, location: d.location, cameraId, name: cam?.name || cameraId });
    this.records.set([d]);
    this.historyDone.set(false);
    this.historyError.set(false);
    this.loadOlder();
  }
  closeHistory(): void {
    this.historySub?.unsubscribe();
    this.open.set(null);
    this.records.set([]);
    this.historyLoading.set(false);
  }
  /** Up to 10 more records, older than the oldest one loaded. */
  loadOlder(): void {
    const o = this.open();
    const oldest = this.records().at(-1);
    if (!o || !oldest || this.historyLoading()) return;
    this.historyLoading.set(true);
    this.historyError.set(false);
    const step = (at: number) => this.api.before(o.deviceId, o.location, at);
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

  /** GATE_IN -> Gate In. */
  place(location: string): string {
    return location.replace(/[_-]+/g, ' ').toLowerCase().replace(/\b\w/g, (ch) => ch.toUpperCase());
  }
  when(t: number): string {
    return t ? new Date(t).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', second: '2-digit', hour12: false }) : '—';
  }
  /** How long the camera stayed in the state of history entry i (the newest: until now). */
  lasted(i: number): string {
    const list = this.history();
    const end = i === 0 ? Date.now() : list[i - 1]?.at;
    const min = Math.max(0, Math.round(((end ?? 0) - (list[i]?.at ?? 0)) / 60_000));
    if (min < 60) return `${min} min`;
    if (min < 1440) return `${Math.floor(min / 60)}h ${min % 60}m`;
    return `${Math.floor(min / 1440)}d ${Math.floor((min % 1440) / 60)}h`;
  }
  since(t: number): string {
    return t ? minutesAgo(Math.max(0, Math.floor((Date.now() - t) / 60_000))) : '—';
  }
  camTone(s: CameraState): string {
    return s === 'Online' ? 'bg-emerald-50 text-emerald-700 dark:bg-emerald-950/40 dark:text-emerald-300' : s === 'Offline' ? 'bg-rose-50 text-rose-700 dark:bg-rose-950/40 dark:text-rose-300' : 'bg-slate-100 text-slate-600 dark:bg-slate-800 dark:text-slate-300';
  }
  camDot(s: CameraState): string {
    return s === 'Online' ? 'bg-emerald-500' : s === 'Offline' ? 'bg-rose-500' : 'bg-slate-400';
  }
  readonly stackers = REACH_STACKERS;
  /** '' = every reach stacker. */
  readonly stackerId = signal('');
  readonly shownStackers = computed(() => (this.stackerId() ? this.stackers.filter((s) => s.id === this.stackerId()) : this.stackers));

  readonly ago = minutesAgo;
  icon(k: StackerDeviceKind): string {
    return KIND_ICON[k];
  }
  /** The machine's overall health: its worst device. */
  worst(devices: StackerDevice[]): SensorHealth {
    return devices.some((d) => d.health === 'Critical') ? 'Critical' : devices.some((d) => d.health === 'Warning') ? 'Warning' : 'Good';
  }
  statusTone(s: SensorStatus): string {
    return s === 'Online' ? 'bg-emerald-50 text-emerald-700 dark:bg-emerald-950/40 dark:text-emerald-300' : s === 'Degraded' ? 'bg-amber-50 text-amber-700 dark:bg-amber-950/40 dark:text-amber-300' : 'bg-rose-50 text-rose-700 dark:bg-rose-950/40 dark:text-rose-300';
  }
  statusDot(s: SensorStatus): string {
    return s === 'Online' ? 'bg-emerald-500' : s === 'Degraded' ? 'bg-amber-500' : 'bg-rose-500';
  }
  healthTone(h: SensorHealth): string {
    return h === 'Good' ? 'text-emerald-600' : h === 'Warning' ? 'text-amber-600' : 'text-rose-600';
  }
  healthPill(h: SensorHealth): string {
    return h === 'Good' ? 'bg-emerald-50 text-emerald-700 dark:bg-emerald-950/40 dark:text-emerald-300' : h === 'Warning' ? 'bg-amber-50 text-amber-700 dark:bg-amber-950/40 dark:text-amber-300' : 'bg-rose-50 text-rose-700 dark:bg-rose-950/40 dark:text-rose-300';
  }
}
