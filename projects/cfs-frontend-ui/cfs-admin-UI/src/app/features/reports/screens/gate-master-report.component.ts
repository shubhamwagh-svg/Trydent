import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { LiveRefreshService } from 'core/services/live-refresh.service';
import { TranslatePipe } from 'shared/pipes';
import { RpPageComponent } from 'shared/components/organisms/rp/rp-page.component';
import { downloadCsv } from 'shared/components/organisms/rp/rp-export';
import { YardMapService } from '../../yard-map/yard-map.service';
import { GateMasterRecord, toGateRecord } from '../../yard-map/components/gate-master/gate-master.models';
import { DeviceSnapshot } from '../../equipment/sensor-master/device-events';
import { EquipmentLogsStore, isOutGate, logKey, placeName, recordChanges, when } from './equipment-logs';

interface GateRow extends GateMasterRecord {
  devices: number;
  on: number;
  total: number;
  lastAt: number;
}
interface GateLogRow {
  id: string;
  at: number;
  gate: string;
  device: string;
  on: number;
  total: number;
  changes: string[];
  first: boolean;
}

const gateOf = (location: string): 'IN' | 'OUT' => (isOutGate(location) ? 'OUT' : 'IN');

/**
 * Equipment & Assets > Gate Master: the yard's gates (api/yard/geofences, as Equipment > Gate Master) with the camera
 * devices at each gate, and the gate logs: every stored device record (GET /gate/devices/events), what changed in it.
 */
@Component({
  selector: 'app-report-gate-master',
  standalone: true,
  imports: [RpPageComponent, TranslatePipe, DecimalPipe],
  providers: [EquipmentLogsStore],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <rp-page [title]="'REPORTS.TAB_GATE_MASTER' | translate" [exportable]="true" (exported)="export()">
      <ng-container filters>
        <input class="rp-input" type="search" data-gm-search [placeholder]="'REPORTS.EQ_SEARCH_GATE' | translate" [attr.aria-label]="'REPORTS.EQ_SEARCH_GATE' | translate" [value]="q()" (input)="q.set($any($event.target).value)" />
        <select class="rp-select" data-gm-gate [attr.aria-label]="'REPORTS.EQ_GATE' | translate" [value]="gate()" (change)="gate.set($any($event.target).value)">
          <option value="">{{ 'REPORTS.EQ_ALL_GATES' | translate }}</option>
          <option value="IN">{{ 'NAV.GATE_IN' | translate }}</option>
          <option value="OUT">{{ 'NAV.GATE_OUT' | translate }}</option>
        </select>
        <button type="button" class="rp-btn" [disabled]="logs.loading()" (click)="reload()"><span class="material-icons text-base" [class.animate-spin]="logs.loading()">refresh</span> {{ 'COMMON.REFRESH' | translate }}</button>
      </ng-container>

      <section class="rp-card">
        <div class="rp-card-head"><h3 class="rp-card-title">{{ 'REPORTS.EQ_GATE_LIST' | translate }}</h3><span class="text-xs" style="color: var(--rp-muted)">{{ gates().length }}</span></div>
        <div class="rp-table-wrap">
          <table class="rp-table" data-gm-table>
            <thead><tr><th>{{ 'YARD.GATE_ID' | translate }}</th><th>{{ 'YARD.GATE_NAME' | translate }}</th><th>{{ 'GATE_EVENTS.FILTER_DIRECTION' | translate }}</th><th>{{ 'YARD.LOCATION_LAT_LNG' | translate }}</th><th>{{ 'COMMON.STATUS' | translate }}</th><th class="num">{{ 'REPORTS.EQ_DEVICES' | translate }}</th><th class="num">{{ 'REPORTS.EQ_CAMERAS_ON' | translate }}</th><th>{{ 'REPORTS.EQ_LAST_REPORT' | translate }}</th></tr></thead>
            <tbody>
              @for (g of gates(); track g.id) {
                <tr data-gm-row>
                  <td class="font-bold">{{ g.gateId }}</td><td>{{ g.name }}</td>
                  <td><span [class]="'rp-pill ' + (g.direction === 'IN' ? 'green' : 'red')">{{ (g.direction === 'IN' ? 'NAV.GATE_IN' : 'NAV.GATE_OUT') | translate }}</span></td>
                  <td class="font-mono text-[11px]">{{ g.lat | number: '1.6-6' }}, {{ g.lng | number: '1.6-6' }}</td>
                  <td><span class="rp-pill green">{{ 'STATUS.ACTIVE' | translate }}</span></td>
                  <td class="num">{{ g.devices }}</td>
                  <td class="num" [style.color]="g.total && g.on < g.total ? '#b3261e' : null">{{ g.total ? g.on + ' / ' + g.total : '—' }}</td>
                  <td>{{ when(g.lastAt) }}</td>
                </tr>
              } @empty {
                <tr><td colspan="8" style="color: var(--rp-muted)">{{ (gatesLoading() ? 'YARD.LOADING_GATES' : 'YARD.NO_GATES_FOUND') | translate }}</td></tr>
              }
            </tbody>
          </table>
        </div>
      </section>

      <section class="rp-card">
        <div class="rp-card-head">
          <h3 class="rp-card-title">{{ 'REPORTS.EQ_GATE_LOGS' | translate }}</h3>
          <span class="text-xs" style="color: var(--rp-muted)">{{ logRows().length }}</span>
        </div>
        <div class="rp-table-wrap">
          <table class="rp-table" data-gm-logs>
            <thead><tr><th>{{ 'TABLE.TIME' | translate }}</th><th>{{ 'REPORTS.EQ_GATE' | translate }}</th><th>{{ 'REPORTS.EQ_DEVICE' | translate }}</th><th class="num">{{ 'REPORTS.EQ_CAMERAS_ON' | translate }}</th><th>{{ 'REPORTS.EQ_CHANGES' | translate }}</th></tr></thead>
            <tbody>
              @if (logs.error()) {
                <tr><td colspan="5" style="color: #d93025" data-gm-error>{{ 'REPORTS.EQ_DEVICES_ERROR' | translate }}</td></tr>
              } @else {
                @for (r of logRows(); track r.id) {
                  <tr data-gm-log>
                    <td class="whitespace-nowrap">{{ when(r.at) }}</td><td>{{ r.gate }}</td><td class="font-mono text-[11px]">{{ r.device }}</td>
                    <td class="num" [style.color]="r.on < r.total ? '#b3261e' : null">{{ r.on }} / {{ r.total }}</td>
                    <td>{{ r.changes.length ? r.changes.join(', ') : ((r.first ? 'REPORTS.EQ_OLDEST_RECORD' : 'REPORTS.EQ_NO_CHANGE') | translate) }}</td>
                  </tr>
                } @empty {
                  <tr><td colspan="5" style="color: var(--rp-muted)">{{ (logs.loading() ? 'REPORTS.EQ_LOADING_DEVICES' : 'REPORTS.EQ_NO_LOGS') | translate }}</td></tr>
                }
              }
            </tbody>
          </table>
        </div>
        @if (canLoadOlder()) {
          <div class="mt-3 text-center"><button type="button" class="rp-btn" data-gm-older [disabled]="olderBusy()" (click)="loadOlder()">{{ (olderBusy() ? 'COMMON.LOADING' : 'REPORTS.EQ_LOAD_OLDER') | translate }}</button></div>
        }
      </section>
    </rp-page>
  `,
})
export class GateMasterReportComponent {
  private readonly yard = inject(YardMapService);
  public readonly logs = inject(EquipmentLogsStore);
  public readonly when = when;
  public readonly q = signal('');
  public readonly gate = signal<'' | 'IN' | 'OUT'>('');
  public readonly gatesLoading = signal(true);

  constructor() {
    this.reload();
    inject(LiveRefreshService)
      .watch()
      .subscribe((t) => {
        if (!t.yardOnly) this.reload();
      });
  }

  public reload(): void {
    this.gatesLoading.set(true);
    this.yard.loadGates().subscribe({ complete: () => this.gatesLoading.set(false), error: () => this.gatesLoading.set(false) });
    this.logs.load();
  }

  /** The devices at the gates the filter keeps. */
  private readonly devices = computed(() => this.logs.devices().filter((d) => !this.gate() || gateOf(d.location) === this.gate()));

  public readonly gates = computed<GateRow[]>(() => {
    const q = this.q().trim().toLowerCase();
    return this.yard
      .gates()
      .map(toGateRecord)
      .filter((g) => !this.gate() || g.direction === this.gate())
      .map((g) => {
        const at = this.logs.devices().filter((d) => gateOf(d.location) === g.direction);
        return { ...g, devices: at.length, on: at.reduce((a, d) => a + d.on, 0), total: at.reduce((a, d) => a + d.total, 0), lastAt: Math.max(0, ...at.map((d) => d.at)) };
      })
      .filter((g) => !q || [g.gateId, g.name].some((v) => v.toLowerCase().includes(q)))
      .sort((a, b) => a.direction.localeCompare(b.direction));
  });

  public readonly logRows = computed<GateLogRow[]>(() => {
    const q = this.q().trim().toLowerCase();
    const rows: GateLogRow[] = [];
    for (const d of this.devices()) {
      const list: DeviceSnapshot[] = this.logs.logs()[logKey(d)] ?? [];
      list.forEach((r, i) => rows.push({ id: `${logKey(d)}|${r.id}|${i}`, at: r.at, gate: placeName(r.location), device: r.deviceId, on: r.on, total: r.total, changes: recordChanges(r, list[i + 1]), first: i === list.length - 1 }));
    }
    return rows.filter((r) => !q || [r.gate, r.device, ...r.changes].some((v) => v.toLowerCase().includes(q))).sort((a, b) => b.at - a.at);
  });

  public readonly canLoadOlder = computed(() => this.devices().some((d) => !this.logs.done()[logKey(d)]) && !this.logs.loading() && !this.logs.error());
  public readonly olderBusy = computed(() => this.devices().some((d) => this.logs.busy()[logKey(d)]));
  public loadOlder(): void {
    for (const d of this.devices()) this.logs.loadOlder(logKey(d));
  }

  public export(): void {
    downloadCsv('gate-master', 'Gate Master', new Date().toLocaleDateString('en-GB'), [
      {
        title: 'Gate List',
        head: ['Gate ID', 'Gate Name', 'Direction', 'Latitude', 'Longitude', 'Status', 'Devices', 'Cameras On', 'Cameras Total', 'Last Report'],
        rows: this.gates().map((g) => [g.gateId, g.name, g.direction === 'IN' ? 'Gate In' : 'Gate Out', g.lat, g.lng, 'Active', g.devices, g.on, g.total, when(g.lastAt)]),
      },
      {
        title: 'Gate Logs',
        head: ['Time', 'Gate', 'Device', 'Cameras On', 'Cameras Total', 'Changes'],
        rows: this.logRows().map((r) => [when(r.at), r.gate, r.device, r.on, r.total, r.changes.join('; ') || (r.first ? 'Oldest record loaded' : 'No camera change')]),
      },
    ]);
  }
}
