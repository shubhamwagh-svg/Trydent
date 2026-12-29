import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { LiveRefreshService } from 'core/services/live-refresh.service';
import { TranslatePipe } from 'shared/pipes';
import { RpPageComponent } from 'shared/components/organisms/rp/rp-page.component';
import { downloadCsv } from 'shared/components/organisms/rp/rp-export';
import { CameraState, cameraHistory } from '../../equipment/sensor-master/device-events';
import { EquipmentLogsStore, STATE_PILL, isOutGate, logKey, placeName, span, when } from './equipment-logs';

const STATES: CameraState[] = ['Online', 'Offline', 'Disabled', 'Unknown'];

interface CameraRow {
  id: string;
  gate: string;
  out: boolean;
  device: string;
  cameraId: string;
  name: string;
  state: CameraState;
  status: string;
  lastCheck: number;
  lastChange: number;
  lastHeartbeat: number;
}
interface CameraLogRow {
  id: string;
  at: number;
  gate: string;
  device: string;
  camera: string;
  state: CameraState;
  status: string;
  lasted: string;
}

/**
 * Equipment & Assets > Sensor Master: every gate camera (GET /gate/devices/events, as Equipment > Sensor Master) and the
 * camera logs: each camera's state changes from the device's stored records, with how long each state lasted.
 */
@Component({
  selector: 'app-report-sensor-master',
  standalone: true,
  imports: [RpPageComponent, TranslatePipe],
  providers: [EquipmentLogsStore],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <rp-page [title]="'REPORTS.TAB_SENSOR_MASTER' | translate" [exportable]="true" (exported)="export()">
      <ng-container filters>
        <input class="rp-input" type="search" data-sm-search [placeholder]="'REPORTS.EQ_SEARCH_CAMERA' | translate" [attr.aria-label]="'REPORTS.EQ_SEARCH_CAMERA' | translate" [value]="q()" (input)="q.set($any($event.target).value)" />
        <select class="rp-select" data-sm-gate [attr.aria-label]="'REPORTS.EQ_GATE' | translate" [value]="gate()" (change)="gate.set($any($event.target).value)">
          <option value="">{{ 'REPORTS.EQ_ALL_GATES' | translate }}</option>
          <option value="IN">{{ 'NAV.GATE_IN' | translate }}</option>
          <option value="OUT">{{ 'NAV.GATE_OUT' | translate }}</option>
        </select>
        <select class="rp-select" data-sm-state [attr.aria-label]="'COMMON.STATUS' | translate" [value]="state()" (change)="state.set($any($event.target).value)">
          <option value="">{{ 'ALERTS.OPT_ALL_STATUSES' | translate }}</option>
          @for (s of states; track s) { <option [value]="s">{{ s }}</option> }
        </select>
        <button type="button" class="rp-btn" [disabled]="logs.loading()" (click)="logs.load()"><span class="material-icons text-base" [class.animate-spin]="logs.loading()">refresh</span> {{ 'COMMON.REFRESH' | translate }}</button>
      </ng-container>

      <section class="rp-card">
        <div class="rp-card-head"><h3 class="rp-card-title">{{ 'REPORTS.EQ_CAMERA_LIST' | translate }}</h3><span class="text-xs" style="color: var(--rp-muted)">{{ cameras().length }} {{ 'COMMON.OF' | translate }} {{ allCameras().length }}</span></div>
        <div class="rp-table-wrap">
          <table class="rp-table" data-sm-table>
            <thead><tr><th>{{ 'REPORTS.EQ_GATE' | translate }}</th><th>{{ 'REPORTS.EQ_DEVICE' | translate }}</th><th>{{ 'REPORTS.EQ_CAMERA_ID' | translate }}</th><th>{{ 'REPORTS.EQ_CAMERA' | translate }}</th><th>{{ 'COMMON.STATUS' | translate }}</th><th>{{ 'REPORTS.EQ_LAST_CHECK' | translate }}</th><th>{{ 'REPORTS.EQ_LAST_CHANGE' | translate }}</th><th>{{ 'REPORTS.EQ_LAST_HEARTBEAT' | translate }}</th></tr></thead>
            <tbody>
              @if (logs.error() && !allCameras().length) {
                <tr><td colspan="8" style="color: #d93025" data-sm-error>{{ 'REPORTS.EQ_DEVICES_ERROR' | translate }}</td></tr>
              } @else {
                @for (c of cameras(); track c.id) {
                  <tr data-sm-row>
                    <td>{{ c.gate }}</td><td class="font-mono text-[11px]">{{ c.device }}</td><td class="font-mono text-[11px]">{{ c.cameraId }}</td><td class="font-bold">{{ c.name }}</td>
                    <td><span [class]="'rp-pill ' + pill[c.state]" [title]="c.status">{{ c.state }}</span></td>
                    <td class="whitespace-nowrap">{{ when(c.lastCheck) }}</td><td class="whitespace-nowrap">{{ when(c.lastChange) }}</td><td class="whitespace-nowrap">{{ when(c.lastHeartbeat) }}</td>
                  </tr>
                } @empty {
                  <tr><td colspan="8" style="color: var(--rp-muted)">{{ (logs.loading() ? 'REPORTS.EQ_LOADING_DEVICES' : 'REPORTS.EQ_NO_CAMERAS') | translate }}</td></tr>
                }
              }
            </tbody>
          </table>
        </div>
      </section>

      <section class="rp-card">
        <div class="rp-card-head"><h3 class="rp-card-title">{{ 'REPORTS.EQ_CAMERA_LOGS' | translate }}</h3><span class="text-xs" style="color: var(--rp-muted)">{{ logRows().length }}</span></div>
        <div class="rp-table-wrap">
          <table class="rp-table" data-sm-logs>
            <thead><tr><th>{{ 'TABLE.TIME' | translate }}</th><th>{{ 'REPORTS.EQ_GATE' | translate }}</th><th>{{ 'REPORTS.EQ_DEVICE' | translate }}</th><th>{{ 'REPORTS.EQ_CAMERA' | translate }}</th><th>{{ 'COMMON.STATUS' | translate }}</th><th>{{ 'REPORTS.EQ_LASTED' | translate }}</th></tr></thead>
            <tbody>
              @for (r of logRows(); track r.id) {
                <tr data-sm-log>
                  <td class="whitespace-nowrap">{{ when(r.at) }}</td><td>{{ r.gate }}</td><td class="font-mono text-[11px]">{{ r.device }}</td><td class="font-bold">{{ r.camera }}</td>
                  <td><span [class]="'rp-pill ' + pill[r.state]" [title]="r.status">{{ r.state }}</span></td><td>{{ r.lasted }}</td>
                </tr>
              } @empty {
                <tr><td colspan="6" style="color: var(--rp-muted)">{{ (logs.loading() ? 'REPORTS.EQ_LOADING_DEVICES' : 'REPORTS.EQ_NO_LOGS') | translate }}</td></tr>
              }
            </tbody>
          </table>
        </div>
        @if (canLoadOlder()) {
          <div class="mt-3 text-center"><button type="button" class="rp-btn" data-sm-older [disabled]="olderBusy()" (click)="loadOlder()">{{ (olderBusy() ? 'COMMON.LOADING' : 'REPORTS.EQ_LOAD_OLDER') | translate }}</button></div>
        }
      </section>
    </rp-page>
  `,
})
export class SensorMasterReportComponent {
  public readonly logs = inject(EquipmentLogsStore);
  public readonly when = when;
  public readonly pill = STATE_PILL;
  public readonly states = STATES;
  public readonly q = signal('');
  public readonly gate = signal<'' | 'IN' | 'OUT'>('');
  public readonly state = signal<'' | CameraState>('');

  constructor() {
    this.logs.load();
    inject(LiveRefreshService)
      .watch()
      .subscribe((t) => {
        if (!t.yardOnly) this.logs.load();
      });
  }

  private readonly devices = computed(() => this.logs.devices().filter((d) => !this.gate() || (isOutGate(d.location) ? 'OUT' : 'IN') === this.gate()));

  public readonly allCameras = computed<CameraRow[]>(() =>
    this.logs.devices().flatMap((d) =>
      d.cameras.map((c) => ({
        id: `${logKey(d)}|${c.id}`, gate: placeName(d.location), out: isOutGate(d.location), device: d.deviceId, cameraId: c.id, name: c.name || c.id,
        state: c.state, status: c.status, lastCheck: c.lastCheck, lastChange: c.lastChange, lastHeartbeat: c.lastHeartbeat,
      })),
    ),
  );

  private readonly match = (c: { gate: string; device: string; cameraId?: string; name?: string; camera?: string }): boolean => {
    const q = this.q().trim().toLowerCase();
    return !q || [c.gate, c.device, c.cameraId ?? '', c.name ?? '', c.camera ?? ''].some((v) => v.toLowerCase().includes(q));
  };

  public readonly cameras = computed(() =>
    this.allCameras().filter((c) => (!this.gate() || (c.out ? 'OUT' : 'IN') === this.gate()) && (!this.state() || c.state === this.state()) && this.match(c)),
  );

  public readonly logRows = computed<CameraLogRow[]>(() => {
    const rows: CameraLogRow[] = [];
    const now = Date.now();
    for (const d of this.devices()) {
      const records = this.logs.logs()[logKey(d)] ?? [];
      for (const c of d.cameras) {
        const h = cameraHistory(records, c.id);
        h.forEach((e, i) => rows.push({ id: `${logKey(d)}|${c.id}|${e.at}|${i}`, at: e.at, gate: placeName(d.location), device: d.deviceId, camera: c.name || c.id, state: e.state, status: e.status, lasted: span(e.at, i === 0 ? now : h[i - 1].at) }));
      }
    }
    return rows.filter((r) => (!this.state() || r.state === this.state()) && this.match(r)).sort((a, b) => b.at - a.at);
  });

  public readonly canLoadOlder = computed(() => this.devices().some((d) => !this.logs.done()[logKey(d)]) && !this.logs.loading() && !this.logs.error());
  public readonly olderBusy = computed(() => this.devices().some((d) => this.logs.busy()[logKey(d)]));
  public loadOlder(): void {
    for (const d of this.devices()) this.logs.loadOlder(logKey(d));
  }

  public export(): void {
    downloadCsv('sensor-master', 'Sensor Master', new Date().toLocaleDateString('en-GB'), [
      {
        title: 'Camera List',
        head: ['Gate', 'Device', 'Camera ID', 'Camera', 'Status', 'Status Sent', 'Last Check', 'Last Status Change', 'Last Heartbeat'],
        rows: this.cameras().map((c) => [c.gate, c.device, c.cameraId, c.name, c.state, c.status, when(c.lastCheck), when(c.lastChange), when(c.lastHeartbeat)]),
      },
      {
        title: 'Camera Logs',
        head: ['Time', 'Gate', 'Device', 'Camera', 'Status', 'Status Sent', 'Lasted'],
        rows: this.logRows().map((r) => [when(r.at), r.gate, r.device, r.camera, r.state, r.status, r.lasted]),
      },
    ]);
  }
}
