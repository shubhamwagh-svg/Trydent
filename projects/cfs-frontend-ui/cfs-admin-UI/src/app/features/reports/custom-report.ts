import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { Observable, catchError, filter, forkJoin, map, of, take, timer } from 'rxjs';
import { ApiUrlService } from 'core/services/api.url.service';
import { LocalizationService } from 'app/core/services/localization.service';
import { GateEventService } from 'shared/services/gate-event.service';
import { InventoryApiService, pick, rowsOf, toInventoryItem } from 'shared/services/inventory-api.service';
import { currentLocationOf } from 'shared/types/inventory/inventory-view';
import { isVisitDeparture, parseAnyDate } from 'shared/utility/date-filter.util';
import { gateStatusLabel } from 'shared/utility/gate-status';
import { parseDwellSummary } from 'shared/utility/dwell-tiers';
import { TaskApi } from 'app/features/tasks/task-api';
import { typeName } from 'app/features/tasks/task-models';
import { mapYardEvent } from 'app/features/tasks/pages/yard-events/yard-events.component';
import { AlertsApi, moduleName } from 'app/features/alerts/alerts.api';
import { AlertTriggersApi } from 'app/features/admin/alert-triggers/alert-triggers.api';
import { CustomsHoldService } from 'app/features/customs/customs-hold.service';
import { EquipmentStore } from 'app/features/yard-map/components/equipment-master/equipment.store';
import { mapGatePass } from 'app/features/gate-events/gate-passes/gate-passes.component';
import { YardMapService } from 'app/features/yard-map/yard-map.service';
import { locationRecordsOf } from 'app/features/yard-map/components/location-master/location-master.component';
import { toGateRecord } from 'app/features/yard-map/components/gate-master/gate-master.models';
import { DeviceEventsApi } from 'app/features/equipment/sensor-master/device-events';
import { placeName } from './screens/equipment-logs';
import { actionWords } from './screens/audit-log-report.component';
import { ContainerEvents, addGateVisits, addYardDrops, containerHistories } from './screens/container-history-report.component';
import { exceptionRow } from './screens/gate-exceptions-report.component';

/** Custom Report Builder: the data a user can report on, and the pure logic (filter, sort, group, CSV) over it. */

export type Cell = string | number | null;
export type Row = Record<string, Cell>;
export type Kind = 'text' | 'number' | 'date';
export interface Field { key: string; label: string; kind: Kind }
export interface Source { id: SourceId; label: string; icon: string; blurb: string; dateKey: string; fields: Field[]; defaults: string[] }
export type SourceId =
  | 'gate' | 'executive-kpis' | 'inventory' | 'tasks' | 'yard'
  | 'yard-utilization' | 'location-list'
  | 'gate-passes' | 'alerts' | 'gate-exceptions' | 'holds'
  | 'equipment' | 'gate-master' | 'sensor-master'
  | 'container-history' | 'task-audit' | 'alert-settings-changes';

export type Op = 'contains' | 'is' | 'not' | 'empty' | 'gt' | 'lt' | 'after' | 'before';
export interface Rule { field: string; op: Op; value: string }
export type Period = 'all' | 'today' | '7d' | '30d';
export type Chart = 'none' | 'bar' | 'donut';

/** A saved report: everything the builder needs to run it again. */
export interface SavedReport {
  id: string;
  name: string;
  description: string;
  source: SourceId;
  cols: string[];
  rules: Rule[];
  period: Period;
  groupBy: string;
  groupBys?: string[];
  chart: Chart;
  sortBy: string;
  asc: boolean;
  format: 'csv' | 'xlsx';
  schedule: '' | 'Daily' | 'Weekly' | 'Monthly';
  recipients: string[];
  savedAt: number;
}

const f = (key: string, label: string, kind: Kind = 'text'): Field => ({ key, label, kind });

export const SOURCES: Source[] = [
  {
    id: 'gate', label: 'Gate Operations', icon: 'local_shipping', blurb: 'Exact Gate Operations table columns and gate events', dateKey: 'at',
    fields: [
      f('at', 'Created Date / Time', 'date'), f('cycle', 'Cycle'), f('direction', 'Direction'),
      f('truck', 'Truck Plate'), f('container', 'Container No'), f('size', 'Size'),
      f('ocrResult', 'OCR Result'), f('ocr', 'Confidence', 'number'), f('status', 'Status'), f('damage', 'Damage'),
    ],
    defaults: ['at', 'cycle', 'direction', 'truck', 'container', 'size', 'ocrResult', 'ocr', 'status', 'damage'],
  },
  {
    id: 'executive-kpis', label: 'Executive KPI Dashboard', icon: 'dashboard', blurb: 'Summary counts only: Gate In, Gate Out, In Yard, Dwell & Alerts', dateKey: '',
    fields: [f('metric', 'Metric'), f('value', 'Count / Value'), f('detail', 'Detail')],
    defaults: ['metric', 'value', 'detail'],
  },
  {
    id: 'inventory', label: 'Yard Inventory', icon: 'inventory_2', blurb: 'Containers in the yard: where, how long, holds', dateKey: 'gateIn',
    fields: [
      f('container', 'Container No.'), f('size', 'Size / Type'), f('iso', 'ISO Code'), f('cargo', 'Cargo (Import / Export / Empty)'),
      f('fullEmpty', 'Full / Empty'), f('yardStatus', 'Yard Status'), f('location', 'Current Location'), f('block', 'Block'),
      f('line', 'Shipping Line'), f('customer', 'Customer'), f('cha', 'CHA'), f('holds', 'Holds'), f('damage', 'Damage'),
      f('days', 'Days in Yard', 'number'), f('lastAction', 'Last Action'), f('gateIn', 'Gate In', 'date'), f('gateOut', 'Gate Out', 'date'),
    ],
    defaults: ['container', 'size', 'cargo', 'yardStatus', 'location', 'days'],
  },
  {
    id: 'tasks', label: 'Tasks', icon: 'assignment', blurb: 'Container moves: who, what, where and status', dateKey: 'created',
    fields: [
      f('id', 'Task ID'), f('type', 'Task Type'), f('priority', 'Priority'), f('status', 'Status'), f('container', 'Container No.'),
      f('source', 'From'), f('dest', 'To'), f('equipment', 'Equipment'), f('operator', 'Operator'), f('sla', 'SLA'),
      f('group', 'Cascading Group'), f('notes', 'Notes'),
      f('created', 'Created', 'date'), f('due', 'Due', 'date'), f('updated', 'Updated', 'date'), f('completed', 'Completed', 'date'),
    ],
    defaults: ['id', 'type', 'status', 'container', 'source', 'dest', 'operator'],
  },
  {
    id: 'yard', label: 'Yard Events', icon: 'sensors', blurb: "The stacker's pick and drop events", dateKey: 'at',
    fields: [
      f('at', 'Date & Time', 'date'), f('action', 'Pick / Drop'), f('type', 'Event Type'), f('container', 'Container No.'), f('size', 'Size'),
      f('spot', 'Spot'), f('tier', 'Tier'), f('device', 'Device'), f('sensor', 'Sensor'),
      f('confidence', 'OCR Confidence (%)', 'number'), f('distanceMm', 'Distance (mm)', 'number'),
    ],
    defaults: ['at', 'action', 'container', 'spot', 'device'],
  },
  {
    id: 'gate-passes', label: 'Gate Passes', icon: 'confirmation_number', blurb: 'Issued gate-in and gate-out passes', dateKey: 'createdAt',
    fields: [
      f('createdAt', 'Created At', 'date'), f('number', 'Pass No.'), f('gateType', 'Gate Type'), f('cycleType', 'Cycle Type'),
      f('container', 'Container No.'), f('size', 'Size'), f('cargoStatus', 'Cargo Status'), f('containerType', 'Container Type'),
      f('movementCategory', 'Movement'), f('specialHandling', 'Special Handling'), f('partnerCode', 'Partner Code'),
      f('sender', 'Sender'), f('receiver', 'Receiver'), f('status', 'Status'), f('updatedAt', 'Updated At', 'date'),
    ],
    defaults: ['createdAt', 'number', 'gateType', 'container', 'size', 'status'],
  },
  {
    id: 'alerts', label: 'Alerts & Exceptions', icon: 'warning_amber', blurb: 'All alerts and exceptions across every module', dateKey: 'raisedAt',
    fields: [
      f('raisedAt', 'Raised At', 'date'), f('id', 'Alert No.'), f('module', 'Module'), f('level', 'Severity'), f('status', 'Status'),
      f('title', 'Alert'), f('description', 'Description'), f('containerNo', 'Container No.'), f('taskId', 'Task ID'),
      f('visitId', 'Visit ID'), f('deviceId', 'Device ID'), f('equipmentId', 'Equipment ID'), f('operatorId', 'Operator'),
      f('location', 'Location'), f('assignedTo', 'Owner / Assigned To'), f('dueAt', 'Due', 'date'), f('actionTaken', 'Action Taken'),
      f('acknowledgedBy', 'Acknowledged By'), f('closedBy', 'Closed By'), f('closedAt', 'Closed At', 'date'), f('closureReason', 'Closure Reason'),
      f('escalationLevel', 'Escalation Level', 'number'), f('occurrenceCount', 'Occurrences', 'number'), f('code', 'Rule Code'),
    ],
    defaults: ['raisedAt', 'module', 'level', 'status', 'title', 'containerNo'],
  },
  {
    id: 'gate-exceptions', label: 'Gate Exceptions', icon: 'report_problem', blurb: 'Gate events flagged with OCR, document or damage exceptions', dateKey: 'at',
    fields: [
      f('at', 'Time', 'date'), f('container', 'Container No.'), f('truck', 'Truck No.'),
      f('confidence', 'Confidence (%)', 'number'), f('exceptions', 'Exceptions'), f('details', 'Details'),
      f('status', 'Status'), f('reviewedBy', 'Reviewed By'), f('reviewedAt', 'Reviewed At', 'date'),
    ],
    defaults: ['at', 'container', 'truck', 'confidence', 'exceptions', 'details', 'status', 'reviewedBy', 'reviewedAt'],
  },
  {
    id: 'holds', label: 'Customs Holds', icon: 'gavel', blurb: 'Active and released customs / special holds', dateKey: 'createdAt',
    fields: [
      f('createdAt', 'Placed At', 'date'), f('ref', 'Hold Ref.'), f('containerNo', 'Container No.'), f('type', 'Hold Type'), f('status', 'Status'),
      f('reason', 'Reason'), f('material', 'Material / Cargo'), f('notes', 'Notes'), f('size', 'Size'), f('line', 'Shipping Line'),
      f('location', 'Location'), f('cargo', 'Cargo'), f('createdBy', 'Placed By'),
      f('releasedAt', 'Released At', 'date'), f('releasedBy', 'Released By'), f('releaseNote', 'Release Note'),
    ],
    defaults: ['createdAt', 'ref', 'containerNo', 'type', 'status', 'reason'],
  },
  {
    id: 'yard-utilization', label: 'Yard Utilization', icon: 'donut_large', blurb: 'Occupied, empty and capacity per block', dateKey: '',
    fields: [
      f('block', 'Block'), f('occupied', 'Occupied', 'number'), f('empty', 'Empty', 'number'),
      f('capacity', 'Capacity', 'number'), f('utilizationPct', 'Utilization (%)', 'number'), f('slots', 'Slots', 'number'),
    ],
    defaults: ['block', 'occupied', 'empty', 'capacity', 'utilizationPct', 'slots'],
  },
  {
    id: 'location-list', label: 'Location List', icon: 'grid_on', blurb: 'Every yard slot with its status and containers', dateKey: '',
    fields: [
      f('location', 'Location'), f('fortySlot', '40 ft Slot'), f('block', 'Block'), f('bay', 'Bay'),
      f('stack', 'Stack'), f('row', 'Row'), f('tier', 'Tier'), f('capacity', 'Capacity'),
      f('status', 'Status'), f('containers', 'Containers'),
    ],
    defaults: ['location', 'fortySlot', 'block', 'bay', 'stack', 'row', 'tier', 'capacity', 'status', 'containers'],
  },
  {
    id: 'equipment', label: 'Equipment Register', icon: 'precision_manufacturing', blurb: 'Registered stackers, status, health and operators', dateKey: 'lastUpdate',
    fields: [
      f('equipmentId', 'Equipment ID'), f('type', 'Type'), f('makeModel', 'Make / Model'), f('status', 'Status'),
      f('health', 'Device Health'), f('healthNote', 'Health Note'), f('currentLocation', 'Current Location'),
      f('assignedOperator', 'Assigned Operator'), f('serialNumber', 'Serial No.'),
      f('batteryLevel', 'Battery (%)', 'number'), f('lastUpdate', 'Last Update', 'date'),
    ],
    defaults: ['equipmentId', 'type', 'status', 'health', 'currentLocation', 'assignedOperator'],
  },
  {
    id: 'gate-master', label: 'Gate Master', icon: 'sensor_occupied', blurb: 'Configured yard gates and their GPS locations', dateKey: '',
    fields: [
      f('gateId', 'Gate ID'), f('name', 'Gate Name'), f('direction', 'Direction'),
      f('latLng', 'Location (Lat, Lng)'), f('points', 'Corners', 'number'), f('status', 'Status'),
    ],
    defaults: ['gateId', 'name', 'direction', 'latLng', 'points', 'status'],
  },
  {
    id: 'sensor-master', label: 'Sensor Master', icon: 'videocam', blurb: 'Gate camera devices, states and heartbeats', dateKey: 'lastCheck',
    fields: [
      f('gate', 'Gate'), f('device', 'Device'), f('cameraId', 'Camera ID'), f('name', 'Camera'),
      f('state', 'Status'), f('status', 'Raw Status'), f('lastCheck', 'Last Check', 'date'), f('lastHeartbeat', 'Last Heartbeat', 'date'),
    ],
    defaults: ['gate', 'device', 'cameraId', 'name', 'state', 'lastCheck', 'lastHeartbeat'],
  },
  {
    id: 'container-history', label: 'Container History', icon: 'history', blurb: 'Gate-in, yard moves and gate-out steps per container', dateKey: 'at',
    fields: [
      f('at', 'Time', 'date'), f('container', 'Container No.'), f('status', 'Status'), f('seq', 'Step #', 'number'),
      f('action', 'Action'), f('badge', 'OCR / Badge'), f('path', 'From → To'), f('lastLocation', 'Last Location'),
      f('moves', 'Yard Moves', 'number'), f('by', 'Done By'),
    ],
    defaults: ['at', 'container', 'status', 'action', 'path', 'by'],
  },
  {
    id: 'task-audit', label: 'Task Audit', icon: 'fact_check', blurb: 'System & Audit log of task creations and updates', dateKey: 'at',
    fields: [f('at', 'Time', 'date'), f('taskId', 'Task ID'), f('action', 'Action'), f('by', 'Done By'), f('details', 'Details')],
    defaults: ['at', 'taskId', 'action', 'by', 'details'],
  },
  {
    id: 'alert-settings-changes', label: 'Alert Settings Changes', icon: 'admin_panel_settings', blurb: 'System & Audit log of alert rule and email changes', dateKey: 'at',
    fields: [f('at', 'Time', 'date'), f('module', 'Module'), f('code', 'Alert Code'), f('by', 'Changed By'), f('changes', 'What Changed')],
    defaults: ['at', 'module', 'code', 'by', 'changes'],
  },
];
export const sourceOf = (id: string): Source => SOURCES.find((s) => s.id === id) ?? SOURCES[0];

const ms = (v: unknown): number | null => parseAnyDate(v as string)?.getTime() ?? null;
const human = (v: unknown): string => String(v ?? '').replace(/_/g, ' ').toLowerCase().replace(/\b\w/g, (c) => c.toUpperCase());

/** Rows of one source. ponytail: the latest 200 records (one page) per source; page through when reports need more. */
@Injectable({ providedIn: 'root' })
export class ReportSources {
  private readonly http = inject(HttpClient);
  private readonly yardOps = inject(ApiUrlService).yardOpsApiUrl;
  private readonly i18n = inject(LocalizationService);
  private readonly gate = inject(GateEventService);
  private readonly inventory = inject(InventoryApiService);
  private readonly tasks = inject(TaskApi);
  private readonly alerts = inject(AlertsApi);
  private readonly alertTriggers = inject(AlertTriggersApi);
  private readonly holds = inject(CustomsHoldService);
  private readonly equipment = inject(EquipmentStore);
  private readonly yardMap = inject(YardMapService);
  private readonly deviceEvents = inject(DeviceEventsApi);

  /** Server's total record count reported by the most recent load(), without extra API calls. */
  readonly totalCount = signal<number | null>(null);

  load(id: SourceId, period: Period = 'all'): Observable<Row[]> {
    this.totalCount.set(null);
    const setTotal = (n: unknown, fallback: number): void => {
      const num = Number(n);
      this.totalCount.set(Number.isFinite(num) && num >= fallback ? num : fallback);
    };
    const fromIso = period !== 'all' ? new Date(periodStart(period)).toISOString() : undefined;
    switch (id) {
      case 'gate':
        return this.gate.getVisits({ page: 1, pageSize: 200, includeImages: false, ...(fromIso ? { eventFrom: fromIso } : {}) }).pipe(map((r: any) => {
          const items = r?.items ?? [];
          setTotal(r?.totalCount ?? r?.TotalCount, items.length);
          return items.map((v: any): Row => {
            const ev = v?.events?.[0] ?? v?.Events?.[0] ?? {};
            const out = isVisitDeparture(v);
            const confRaw = v?.containerConfidence ?? ev?.detectedContainerConfidence;
            const ocr = confRaw == null ? null : Math.round(Number(confRaw) > 1 ? Number(confRaw) : Number(confRaw) * 100);
            const container = v?.containerNumber || ev?.detectedContainerNumber || '';
            const ocrResult = ev?.detectedContainerNumber || container || '';
            return {
              at: ms(ev?.capturedAt ?? ev?.CapturedAt ?? v?.createdAt),
              cycle: out ? 'Gate Out' : 'Gate In',
              direction: out ? 'OUT' : 'IN',
              truck: v?.truckNumber || ev?.detectedTruckNumber || '',
              container,
              size: v?.containerSize ? `${v.containerSize}` : '',
              ocrResult,
              ocr,
              status: gateStatusLabel(v, /^pending$/i.test(String(v?.gateStatus ?? '')), out ? 'OUT' : 'IN'),
              damage: v?.damageFlag ? 'Yes' : 'No',
            };
          });
        }));
      case 'executive-kpis': {
        const counts$ = this.gate.getGateCounts().pipe(catchError(() => of(null)));
        const dwell$ = this.inventory.dwellSummary().pipe(catchError(() => of(null)));
        return forkJoin([counts$, dwell$]).pipe(map(([c, d]) => {
          const ds = parseDwellSummary(d);
          const rows: Row[] = [
            { metric: 'Total Gate Events', value: c?.totalCount ?? ((c?.totalGateIn ?? 0) + (c?.totalGateOut ?? 0)), detail: 'Gate In + Gate Out' },
            { metric: 'Gate In', value: c?.totalGateIn ?? 0, detail: c?.todayGateIn != null ? `${c.todayGateIn} today` : '' },
            { metric: 'Gate Out', value: c?.totalGateOut ?? 0, detail: c?.todayGateOut != null ? `${c.todayGateOut} today` : '' },
            { metric: 'Today Gate In', value: c?.todayGateIn ?? 0, detail: 'Today' },
            { metric: 'Today Gate Out', value: c?.todayGateOut ?? 0, detail: 'Today' },
            { metric: 'In Yard', value: ds.inYard ?? '—', detail: 'Gate In, no Gate Out yet' },
            { metric: 'Avg Dwell Time', value: ds.avgDwellValue != null ? `${ds.avgDwellValue} ${ds.avgDwellUnit}` : '—', detail: ds.inYard != null ? `${ds.inYard} in yard` : '' },
            { metric: 'Active Alerts', value: c?.activeAlert ?? 0, detail: 'Open alerts' },
          ];
          setTotal(rows.length, rows.length);
          return rows;
        }));
      }
      case 'inventory':
        return this.inventory.containers({ page: 1, pageSize: 200, ...(fromIso ? { gateInFrom: fromIso } : {}) }).pipe(map((r) => {
          const raw = rowsOf(r);
          setTotal(pick(r, 'total', 'totalCount'), raw.length);
          return raw.map(toInventoryItem).map((c): Row => ({
          container: c.containerNo, size: c.sizeType, iso: c.isoCode ?? '', cargo: c.cargoType ?? '', fullEmpty: c.fullEmpty,
          yardStatus: c.yardStatus, location: currentLocationOf(c), block: c.block, line: c.line, customer: c.customerName ?? '',
          cha: c.cha ?? '', holds: c.holds === '-' ? '' : c.holds, damage: c.warningText ?? '', days: c.daysInYard,
          lastAction: c.lastAction ?? '', gateIn: ms(c.arrivalDate), gateOut: ms(c.gateOutDate),
          }));
        }));
      case 'tasks':
        return this.tasks.listPage({ view: 'latest', sort: '-updatedAt', page: 1, pageSize: 200 }).pipe(map((r) => {
          setTotal(r.total, r.items.length);
          return r.items.map((t): Row => ({
          id: t.id, type: typeName(t.type), priority: t.priority, status: t.status, container: t.container, source: t.source, dest: t.dest,
          equipment: t.equipment, operator: t.operator, sla: t.sla, group: t.groupId ?? '', notes: t.notes ?? '',
          created: t.created || null, due: t.due || null, updated: t.updated || null, completed: t.completedAt || null,
          }));
        }));
      case 'yard':
        return this.tasks.yardEvents(1, 200).pipe(map((r) => {
          setTotal(r.total, r.items.length);
          return r.items.map(mapYardEvent).map((e): Row => ({
          at: ms(e.at), action: e.status === 'PICK' || e.pickup ? 'Pick' : e.status === 'DROP' || e.drop ? 'Drop' : human(e.status),
          type: e.type, container: e.container, size: e.size, spot: e.spot, tier: e.tier,
          device: e.device, sensor: e.sensor, confidence: e.confidence, distanceMm: e.distanceMm,
          }));
        }));
      case 'gate-passes':
        return this.gate.getAllGatePasses().pipe(map((items) => {
          setTotal(items.length, items.length);
          return items.map(mapGatePass).map((p): Row => ({
          createdAt: ms(p.createdAt), number: p.number, gateType: human(p.gateType), cycleType: human(p.cycleType),
          container: p.container, size: p.size, cargoStatus: p.cargoStatus, containerType: p.containerType,
          movementCategory: p.movementCategory, specialHandling: p.specialHandling, partnerCode: p.partnerCode,
          sender: p.sender, receiver: p.receiver, status: human(p.status), updatedAt: ms(p.updatedAt),
          }));
        }));
      case 'alerts':
        return this.alerts.list({ page: 1, pageSize: 200 }).pipe(map((r) => {
          setTotal(r.total, r.items.length);
          return r.items.map((a): Row => ({
          raisedAt: ms(a.raisedAt || a.occurredAt), id: a.id, module: moduleName(a.module), level: human(a.level), status: human(a.status),
          title: a.title, description: a.description, containerNo: a.containerNo, taskId: a.taskId, visitId: a.visitId,
          deviceId: a.deviceId, equipmentId: a.equipmentId, operatorId: a.operatorId, location: a.location,
          assignedTo: a.assignedTo, dueAt: ms(a.dueAt), actionTaken: a.actionTaken,
          acknowledgedBy: a.acknowledgedBy, closedBy: a.closedBy, closedAt: ms(a.closedAt),
          closureReason: a.closureReason, escalationLevel: a.escalationLevel, occurrenceCount: a.occurrenceCount, code: a.code,
          }));
        }));
      case 'gate-exceptions':
        return this.gate.getVisits({ page: 1, pageSize: 200, includeImages: false, ...(fromIso ? { eventFrom: fromIso } : {}) }).pipe(map((r: any) => {
          const items = (r?.items ?? []).map(exceptionRow).filter((x: any) => x.issues.length > 0);
          setTotal(items.length, items.length);
          return items.map((x: any): Row => ({
            at: ms(x.at),
            container: x.container,
            truck: x.truck,
            confidence: x.confidence,
            exceptions: x.issues.map((i: any) => i.title || i.label || i.code || '').filter(Boolean).join(', '),
            details: x.issues.map((i: any) => i.detail || i.message || '').filter(Boolean).join('; '),
            status: x.status,
            reviewedBy: x.reviewedBy,
            reviewedAt: ms(x.reviewedAt),
          }));
        }));
      case 'holds':
        return this.holds.list({ page: 1, pageSize: 200 }).pipe(map((r) => {
          setTotal(r.total, r.items.length);
          return r.items.map((h): Row => ({
          createdAt: ms(h.createdAt), ref: h.ref, containerNo: h.containerNo, type: h.type, status: h.status,
          reason: h.reason, material: h.material, notes: h.notes, size: h.size ?? '', line: h.line ?? '',
          location: h.location ?? '', cargo: h.cargo ?? '', createdBy: h.createdBy,
          releasedAt: ms(h.releasedAt), releasedBy: h.releasedBy ?? '', releaseNote: h.releaseNote ?? '',
          }));
        }));
      case 'yard-utilization': {
        this.yardMap.loadDrops();
        return timer(0, 150).pipe(
          filter((n) => n >= 65 || (!this.yardMap.parkingSpotsLoading() && this.yardMap.eventDropsState() !== 'loading')),
          take(1),
          map(() => {
            const by = new Map<string, { used: number; cap: number; slots: number }>();
            for (const s of this.yardMap.placedSlots()) {
              if (!s.block) continue;
              const t = by.get(s.block) ?? { used: 0, cap: 0, slots: 0 };
              const cap = s.maxTiers ?? 3;
              t.used += Math.min(cap, s.tiers?.length ?? 0);
              t.cap += cap;
              t.slots += 1;
              by.set(s.block, t);
            }
            const rows: Row[] = [...by.entries()]
              .sort(([a], [b]) => a.localeCompare(b, undefined, { numeric: true }))
              .map(([block, t]) => ({
                block,
                occupied: t.used,
                empty: Math.max(0, t.cap - t.used),
                capacity: t.cap,
                utilizationPct: t.cap ? Math.round((t.used / t.cap) * 100) : 0,
                slots: t.slots,
              }));
            setTotal(rows.length, rows.length);
            return rows;
          }),
        );
      }
      case 'location-list': {
        this.yardMap.loadDrops();
        return timer(0, 150).pipe(
          filter((n) => n >= 65 || (!this.yardMap.parkingSpotsLoading() && this.yardMap.eventDropsState() !== 'loading')),
          take(1),
          map(() => {
            const recs = locationRecordsOf(this.yardMap.placedSlots()).sort((a, b) => a.location.localeCompare(b.location, undefined, { numeric: true }));
            const rows: Row[] = recs.map((r) => ({
              location: r.location,
              fortySlot: r.fortySlot ?? '—',
              block: r.block,
              bay: r.bay,
              stack: String(r.stack ?? '—'),
              row: r.row,
              tier: r.tier,
              capacity: r.capacity,
              status: r.status,
              containers: r.tierUse?.filter((t) => t.no).map((t) => `${t.name}: ${t.no}`).join(', ') || r.assignedContainer || '—',
            }));
            setTotal(rows.length, rows.length);
            return rows;
          }),
        );
      }
      case 'equipment':
        return this.equipment.page(1, 200).pipe(map((r) => {
          setTotal(r.total, r.items.length);
          return r.items.map((e): Row => ({
          equipmentId: e.equipmentId, type: e.type, makeModel: e.makeModel, status: e.status,
          health: e.health ?? 'Unknown', healthNote: e.healthNote ?? '', currentLocation: e.currentLocation,
          assignedOperator: e.assignedOperator ?? '', serialNumber: e.serialNumber ?? '',
          batteryLevel: e.batteryLevel ?? null, lastUpdate: ms(e.lastUpdate),
          }));
        }));
      case 'gate-master':
        return this.yardMap.loadGates().pipe(map((gates) => {
          const rows: Row[] = gates.map(toGateRecord).map((g) => ({
            gateId: g.gateId,
            name: g.name,
            direction: g.direction === 'IN' ? 'Gate In' : 'Gate Out',
            latLng: `${g.lat.toFixed(6)}, ${g.lng.toFixed(6)}`,
            points: g.points,
            status: 'Active',
          }));
          setTotal(rows.length, rows.length);
          return rows;
        }));
      case 'sensor-master':
        return this.deviceEvents.latest().pipe(map((devices) => {
          const rows: Row[] = devices.flatMap((d) =>
            d.cameras.map((c): Row => ({
              gate: placeName(d.location),
              device: d.deviceId,
              cameraId: c.id,
              name: c.name || c.id,
              state: c.state,
              status: c.status,
              lastCheck: d.at || null,
              lastHeartbeat: (c as any).lastHeartbeat || d.at || null,
            })),
          );
          setTotal(rows.length, rows.length);
          return rows;
        }));
      case 'container-history': {
        const tr = (k: string) => this.i18n.translate(k);
        const g$ = this.gate.getVisits({ page: 1, pageSize: 200, includeImages: false }).pipe(map((r: any) => r?.items ?? []), catchError(() => of([])));
        const y$ = this.tasks.yardEvents(1, 100).pipe(map((r) => r.items ?? []), catchError(() => of([])));
        return forkJoin([g$, y$]).pipe(map(([visits, events]) => {
          const by = new Map<string, ContainerEvents>();
          addGateVisits(by, visits);
          addYardDrops(by, events);
          const rows = containerHistories(by, tr).flatMap((h) => h.steps.map((s): Row => ({
            at: s.t || null, container: h.no, status: tr(h.departed ? 'REPORTS.AU_DEPARTED' : 'REPORTS.AU_IN_YARD'),
            seq: s.seq, action: s.title, badge: s.badge ?? '', path: s.path,
            lastLocation: h.location, moves: h.moves, by: s.by || '',
          })));
          setTotal(rows.length, rows.length);
          return rows;
        }));
      }
      case 'task-audit': {
        const params = new HttpParams().set('entity', 'task').set('Page', 1).set('PageSize', 100);
        return this.http.get<any>(`${this.yardOps}/audit`, { params }).pipe(map((r) => {
          const items: any[] = Array.isArray(r) ? r : (r?.items ?? r?.Items ?? []);
          setTotal(r?.totalCount ?? r?.TotalCount, items.length);
          return items.map((a): Row => ({
            at: ms(a?.performedAt ?? a?.timestamp ?? a?.createdAt),
            taskId: a?.taskId ?? '',
            action: actionWords(String(a?.action ?? '')),
            by: a?.performedBy ?? '',
            details: a?.details ?? a?.detail ?? '',
          }));
        }));
      }
      case 'alert-settings-changes':
        return this.alertTriggers.history(undefined, 1, 100).pipe(map((items) => {
          setTotal(items.length, items.length);
          return items.map((h): Row => ({
          at: ms(h.at), module: h.module === '*' ? 'All modules' : moduleName(h.module),
          code: h.code, by: h.by, changes: h.changes.join(', '),
          }));
        }));
    }
  }
}

export const OPS: Record<Kind, { op: Op; label: string }[]> = {
  text: [{ op: 'contains', label: 'contains' }, { op: 'is', label: 'is' }, { op: 'not', label: 'is not' }, { op: 'empty', label: 'is empty' }],
  number: [{ op: 'is', label: '=' }, { op: 'gt', label: 'more than' }, { op: 'lt', label: 'less than' }, { op: 'empty', label: 'is empty' }],
  date: [{ op: 'after', label: 'on or after' }, { op: 'before', label: 'on or before' }, { op: 'empty', label: 'is empty' }],
};

const DAY = 86_400_000;
export function periodStart(p: Period, now = Date.now()): number {
  const midnight = new Date(now).setHours(0, 0, 0, 0);
  return p === 'today' ? midnight : p === '7d' ? midnight - 6 * DAY : p === '30d' ? midnight - 29 * DAY : -Infinity;
}

/** Keeps the rows that match the period (on the source's date) and every rule. */
export function applyFilters(rows: Row[], src: Source, rules: Rule[], period: Period, now = Date.now()): Row[] {
  const from = periodStart(period, now);
  const kind = (k: string) => src.fields.find((x) => x.key === k)?.kind ?? 'text';
  const ok = (r: Row, rule: Rule): boolean => {
    const v = r[rule.field];
    if (rule.op === 'empty') return v == null || v === '';
    const want = String(rule.value ?? '').trim();
    if (!want) return true; // an unfinished condition does not hide rows
    if (kind(rule.field) === 'date') {
      const at = typeof v === 'number' ? v : null;
      const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(want);
      const day = m ? new Date(+m[1], +m[2] - 1, +m[3]).getTime() : new Date(want).setHours(0, 0, 0, 0);
      if (at == null || isNaN(day)) return false;
      return rule.op === 'after' ? at >= day : at < day + DAY;
    }
    if (kind(rule.field) === 'number') {
      const n = Number(v), w = Number(want);
      if (v == null || v === '' || isNaN(n) || isNaN(w)) return false;
      return rule.op === 'gt' ? n > w : rule.op === 'lt' ? n < w : n === w;
    }
    const s = String(v ?? '').toLowerCase(), w = want.toLowerCase();
    return rule.op === 'is' ? s === w : rule.op === 'not' ? s !== w : s.includes(w);
  };
  return rows.filter((r) => {
    if (period !== 'all' && src.dateKey) {
      const at = r[src.dateKey];
      if (typeof at !== 'number' || at < from) return false;
    }
    return rules.every((rule) => ok(r, rule));
  });
}

export function sortRows(rows: Row[], key: string, asc: boolean): Row[] {
  if (!key) return rows;
  const dir = asc ? 1 : -1;
  return [...rows].sort((a, b) => {
    const x = a[key], y = b[key];
    if (x == null || x === '') return 1; // blanks last
    if (y == null || y === '') return -1;
    return (typeof x === 'number' && typeof y === 'number' ? x - y : String(x).localeCompare(String(y), undefined, { numeric: true })) * dir;
  });
}

/** Records per value of `key` (or combination of keys), biggest first (blanks as "(blank)"). */
export function groupCounts(rows: Row[], key: string | string[]): { label: string; count: number }[] {
  const keys = (Array.isArray(key) ? key : [key]).filter(Boolean);
  if (!keys.length) return [];
  const m = new Map<string, number>();
  for (const r of rows) {
    const label = keys.map((k) => (r[k] == null || r[k] === '' ? '(blank)' : String(r[k]))).join(' · ');
    m.set(label, (m.get(label) ?? 0) + 1);
  }
  return [...m].map(([label, count]) => ({ label, count })).sort((a, b) => b.count - a.count);
}

export function cellText(v: Cell, kind: Kind): string {
  if (v == null || v === '') return '—';
  if (kind === 'date' && typeof v === 'number') return new Date(v).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', hour12: false }).replace(',', '');
  return String(v);
}

export function toCsv(rows: Row[], fields: Field[]): string {
  const esc = (s: string) => `"${s.replace(/"/g, '""')}"`;
  return [fields.map((x) => esc(x.label)), ...rows.map((r) => fields.map((x) => esc(cellText(r[x.key], x.kind) === '—' ? '' : cellText(r[x.key], x.kind))))].map((l) => l.join(',')).join('\n');
}

const STORE = 'custom-reports-v1';
/** Saved reports, in this browser. ponytail: per browser; save them on the server when a report API exists. */
export const savedReports = {
  list(): SavedReport[] {
    try { return JSON.parse(localStorage.getItem(STORE) ?? '[]'); } catch { return []; }
  },
  write(list: SavedReport[]): void {
    try { localStorage.setItem(STORE, JSON.stringify(list)); } catch { /* storage blocked: kept for this visit only */ }
  },
};
