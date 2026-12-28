import { CommonModule } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { Subscription, auditTime, filter } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { TaskRealtimeEvents } from 'app/features/tasks/task-realtime-events';
import { EquipmentStore } from './equipment.store';
import { apiError } from 'app/features/tasks/task-store';
import {
  EquipmentRecord,
  DeviceHealth,
  EquipmentStatus,
  EquipmentType,
} from './equipment-master.models';
import {
  REACH_STACKERS,
  ReachStacker,
  SensorHealth,
  SensorStatus,
  StackerDeviceKind,
  minutesAgo,
} from 'app/features/equipment/sensor-master/sensor-master.data';

const SENSOR_KIND_ICON: Record<StackerDeviceKind, string> = {
  'Inclination Sensor': 'architecture',
  'Edge Box': 'memory',
  Camera: 'videocam',
  GPS: 'gps_fixed',
  'Proximity Sensor': 'sensors',
  'IO Master': 'hub',
};

import { PaginationComponent } from 'shared/components/molecules/pagination/pagination.component';
import { DeleteConfirmationModalComponent, SuccessNotificationModalComponent } from 'shared/components/molecules';
import { TranslatePipe } from 'shared/pipes';
import { LocalizationService } from 'app/core/services/localization.service';

type FilterTabKey =
  | 'All'
  | 'Reach Stackers'
  | 'RTGs'
  | 'Forklifts'
  | 'Tablets'
  | 'EdgeBox'
  | 'GPS Devices'
  | 'OCR Cameras';

@Component({
  selector: 'app-equipment-master',
  standalone: true,
  imports: [
    CommonModule,
    FormsModule,
    PaginationComponent,
    DeleteConfirmationModalComponent,
    SuccessNotificationModalComponent,
    TranslatePipe,
  ],
  templateUrl: './equipment-master.component.html',
  styleUrls: ['./equipment-master.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class EquipmentMasterComponent {
  public readonly viewOnMap = output<EquipmentRecord>();

  /** Admin > Equipment: a plain register, so the map-related columns and View on Map are hidden. */
  public readonly adminMode = input(false);


  // The page on screen: GET /equipment?Page=N&PageSize=10 (reloads on page / size change and after add / edit / delete).
  private readonly store = inject(EquipmentStore);
  private readonly i18n = inject(LocalizationService);
  public readonly equipmentList = signal<EquipmentRecord[]>([]);
  public readonly total = signal(0);
  private readonly liveTick = signal(0);
  private readonly liveEvents = inject(TaskRealtimeEvents);
  private readonly liveWatch = this.liveEvents.yardEvents$
    .pipe(
      filter((e) => this.liveEvents.isCurrent(e)),
      auditTime(250),
      takeUntilDestroyed(),
    )
    .subscribe(() => this.liveTick.update((n) => n + 1));
  private pageSub?: Subscription;
  private readonly unsub = inject(DestroyRef).onDestroy(() => this.pageSub?.unsubscribe());
  private readonly loadPage = effect(() => {
    const page = this.currentPage();
    const size = this.pageSize();
    this.store.changed();
    this.liveTick();
    untracked(() => {
      this.pageSub?.unsubscribe();
      this.pageSub = this.store.page(page, size).subscribe({
        next: (r) => (this.equipmentList.set(r.items), this.total.set(r.total)),
        error: (err) => this.showToast(apiError(err, this.i18n.translate('YARD.EQUIP_LOAD_FAILED'))),
      });
    });
  });

  // Delete Confirmation & Success State
  public readonly equipmentToDelete = signal<EquipmentRecord | null>(null);
  public readonly deleteSuccessItem = signal<{ name: string; type: string } | null>(null);

  // Selected filter tab
  public readonly selectedTab = signal<FilterTabKey>('All');

  // Sorting
  public readonly sortColumn = signal<keyof EquipmentRecord>('lastUpdate');
  public readonly sortDirection = signal<'asc' | 'desc'>('desc');

  // Pagination matching Gate Events
  public readonly currentPage = signal<number>(1);
  public readonly pageSize = signal<number>(10);
  public readonly pageSizeOptions = [10, 20, 50, 100];

  // Action popover state
  public readonly openActionId = signal<string | null>(null);

  // Expanded inline sensor health dropdown state (like Gate Master)
  public readonly expandedEquipId = signal<string | null>(null);
  public readonly openSensor = signal<{ equipId: string; sensorId: string; name: string; status: SensorStatus; note: string; at: number } | null>(null);
  public readonly stackers = REACH_STACKERS;

  // Toast feedback
  public readonly toastMessage = signal<string>('');

  // Add / Edit Modal State
  public readonly isModalOpen = signal<boolean>(false);
  public readonly editingId = signal<string | null>(null);
  public readonly modalEquipmentId = signal<string>('');
  public readonly modalType = signal<EquipmentType>('Reach Stacker');
  public readonly modalMakeModel = signal<string>('');
  public readonly modalStatus = signal<EquipmentStatus>('Active');
  public readonly modalCurrentLocation = signal<string>('A-01');
  public readonly modalOperator = signal<string>('');

  // Equipment Master shows only the Sany Reach Stacker machine(s).
  public readonly typeOptions: EquipmentType[] = ['Reach Stacker'];

  public readonly statusOptions: EquipmentStatus[] = ['Active', 'In Service', 'Maintenance', 'Offline'];

  // Category counts computed dynamically
  public readonly tabCounts = computed(() => {
    const list = this.equipmentList();
    return {
      all: list.length,
      reachStackers: list.filter((e) => e.type === 'Reach Stacker').length,
      rtgs: list.filter((e) => e.type === 'RTG').length,
      forklifts: list.filter((e) => e.type === 'Forklift').length,
      tablets: list.filter((e) => e.type === 'Tablet').length,
      edgeBox: list.filter((e) => e.type === 'EdgeBox').length,
      gpsDevices: list.filter((e) => e.type === 'GPS Device').length,
      ocrCameras: list.filter((e) => e.type === 'OCR Camera').length,
    };
  });

  // Filtered and sorted equipment: only Sany / Reach Stacker machines (excluding legacy RS-01 / RS-02).
  public readonly displayedEquipment = computed(() => {
    const tab = this.selectedTab();
    let list = this.equipmentList().filter(
      (e) => this.hasSensors(e) && !/^rs-?0?[12]$/i.test(e.equipmentId.trim()),
    );

    if (tab === 'Reach Stackers') list = list.filter((e) => e.type === 'Reach Stacker');
    else if (tab === 'RTGs') list = list.filter((e) => e.type === 'RTG');
    else if (tab === 'Forklifts') list = list.filter((e) => e.type === 'Forklift');
    else if (tab === 'Tablets') list = list.filter((e) => e.type === 'Tablet');
    else if (tab === 'EdgeBox') list = list.filter((e) => e.type === 'EdgeBox');
    else if (tab === 'GPS Devices') list = list.filter((e) => e.type === 'GPS Device');
    else if (tab === 'OCR Cameras') list = list.filter((e) => e.type === 'OCR Camera');

    const col = this.sortColumn();
    const dir = this.sortDirection();

    return [...list].sort((a, b) => {
      const valA = (a[col] ?? '').toString().toLowerCase();
      const valB = (b[col] ?? '').toString().toLowerCase();
      const cmp = valA.localeCompare(valB, undefined, { numeric: true });
      return dir === 'asc' ? cmp : -cmp;
    });
  });

  // The server already sent just this page; sorting applies within it.
  // ponytail: sort is per page; pass a sort param if the API gets one.
  public readonly paginatedEquipment = this.displayedEquipment;

  public selectTab(tab: FilterTabKey): void {
    this.selectedTab.set(tab);
    this.currentPage.set(1);
  }

  public healthClass(h?: DeviceHealth): string {
    const base = 'inline-flex items-center gap-1.5 rounded-full border px-2.5 py-0.5 text-[11px] font-bold ';
    return base + (h === 'Good' ? 'bg-emerald-50 border-emerald-200/70 text-emerald-700 dark:bg-emerald-950/40 dark:border-emerald-800 dark:text-emerald-300'
      : h === 'Warning' ? 'bg-amber-50 border-amber-200/70 text-amber-700 dark:bg-amber-950/40 dark:border-amber-800 dark:text-amber-300'
      : h === 'Critical' ? 'bg-rose-50 border-rose-200/70 text-rose-700 dark:bg-rose-950/40 dark:border-rose-800 dark:text-rose-300'
      : 'bg-slate-100 border-slate-200 text-slate-600 dark:bg-slate-800 dark:border-slate-700 dark:text-slate-300');
  }

  public healthIcon(h?: DeviceHealth): string {
    return h === 'Good' ? 'check_circle' : h === 'Warning' ? 'warning' : h === 'Critical' ? 'error' : 'help_outline';
  }

  public setSort(column: keyof EquipmentRecord): void {
    if (this.sortColumn() === column) {
      this.sortDirection.set(this.sortDirection() === 'asc' ? 'desc' : 'asc');
    } else {
      this.sortColumn.set(column);
      this.sortDirection.set('asc');
    }
    this.currentPage.set(1);
  }

  public setPage(page: number | string): void {
    if (typeof page !== 'number') return;
    this.currentPage.set(page);
  }

  public onPageSizeChange(newSize: any): void {
    this.pageSize.set(Number(newSize));
    this.currentPage.set(1);
  }

  public toggleActionMenu(id: string): void {
    if (this.openActionId() === id) {
      this.openActionId.set(null);
    } else {
      this.openActionId.set(id);
    }
  }

  public closeActionMenu(): void {
    this.openActionId.set(null);
  }

  public onViewOnMap(equip: EquipmentRecord): void {
    this.closeActionMenu();
    this.viewOnMap.emit(equip);
  }

  public openAddModal(): void {
    this.closeActionMenu();
    this.editingId.set(null);
    this.modalEquipmentId.set('');
    this.modalType.set('Reach Stacker');
    this.modalMakeModel.set('');
    this.modalStatus.set('Active');
    this.modalCurrentLocation.set('');
    this.modalOperator.set('');
    this.isModalOpen.set(true);
  }

  public editEquipment(equip: EquipmentRecord): void {
    this.closeActionMenu();
    this.editingId.set(equip.id);
    this.modalEquipmentId.set(equip.equipmentId);
    this.modalType.set(equip.type);
    this.modalMakeModel.set(equip.makeModel);
    this.modalStatus.set(equip.status);
    this.modalCurrentLocation.set(equip.currentLocation);
    this.modalOperator.set(equip.assignedOperator || '');
    this.isModalOpen.set(true);
  }

  public saveModal(): void {
    const rec: Partial<EquipmentRecord> = {
      equipmentId: this.modalEquipmentId(),
      type: this.modalType(),
      makeModel: this.modalMakeModel(),
      status: this.modalStatus(),
      currentLocation: this.modalCurrentLocation(),
      assignedOperator: this.modalOperator() || undefined,
    };
    const editing = this.editingId();
    const call = editing ? this.store.save(editing, rec) : this.store.add(rec);
    call.subscribe({
      next: () => {
        this.showToast(
          this.i18n.translate(editing ? 'YARD.EQUIP_UPDATED' : 'YARD.EQUIP_ADDED', { id: rec.equipmentId ?? '' })
        );
        this.isModalOpen.set(false);
      },
      error: (err) => this.showToast(apiError(err, this.i18n.translate('YARD.EQUIP_SAVE_FAILED'))),
    });
  }

  public deleteEquipment(id: string): void {
    this.closeActionMenu();
    const target = this.equipmentList().find((e) => e.id === id);
    if (target) {
      this.equipmentToDelete.set(target);
    }
  }

  public cancelDeleteEquipment(): void {
    this.equipmentToDelete.set(null);
  }

  public confirmDeleteEquipment(): void {
    const target = this.equipmentToDelete();
    if (!target) return;
    this.store.remove(target.id).subscribe({
      next: () => {
        this.equipmentToDelete.set(null);
        this.deleteSuccessItem.set({ name: target.equipmentId, type: this.i18n.translate('YARD.EQUIPMENT_SINGLE') });
      },
      error: (err) => {
        this.equipmentToDelete.set(null);
        this.showToast(apiError(err, this.i18n.translate('YARD.EQUIP_REMOVE_FAILED')));
      },
    });
  }

  public equipStatusKey(status: string): string {
    switch (status) {
      case 'Active': return 'STATUS.ACTIVE';
      case 'In Service': return 'YARD.STATUS_IN_SERVICE';
      case 'Maintenance': return 'YARD.STATUS_MAINTENANCE';
      default: return 'STATUS.OFFLINE';
    }
  }

  public healthKey(health?: string): string {
    switch (health) {
      case 'Good': return 'YARD.HEALTH_GOOD';
      case 'Warning': return 'YARD.HEALTH_WARNING';
      case 'Critical': return 'YARD.HEALTH_CRITICAL';
      default: return 'YARD.HEALTH_UNKNOWN';
    }
  }

  public hasSensors(equip: EquipmentRecord): boolean {
    return /reach\s*stacker|sany/i.test(`${equip.type} ${equip.makeModel}`);
  }

  public sensorsFor(equip: EquipmentRecord): ReachStacker | undefined {
    return this.hasSensors(equip) ? this.stackers[0] : undefined;
  }

  public toggleSensors(equip: EquipmentRecord): void {
    if (!this.hasSensors(equip)) return;
    if (this.expandedEquipId() === equip.id) {
      this.expandedEquipId.set(null);
      this.openSensor.set(null);
    } else {
      this.expandedEquipId.set(equip.id);
      this.openSensor.set(null);
    }
  }

  public isSensorOpen(equipId: string, sensorId: string): boolean {
    const o = this.openSensor();
    return !!o && o.equipId === equipId && o.sensorId === sensorId;
  }

  public openSensorHistory(equipId: string, d: ReachStacker['devices'][number]): void {
    if (this.isSensorOpen(equipId, d.id)) {
      this.openSensor.set(null);
      return;
    }
    const at = Date.now() - Math.max(0, d.lastSeenMin) * 60_000;
    this.openSensor.set({ equipId, sensorId: d.id, name: d.name, status: d.status, note: d.note, at });
  }

  public closeSensorHistory(): void {
    this.openSensor.set(null);
  }

  public sensorWhen(t: number): string {
    return t ? new Date(t).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', second: '2-digit', hour12: false }) : '—';
  }

  public sensorIcon(kind: StackerDeviceKind): string {
    return SENSOR_KIND_ICON[kind] ?? 'sensors';
  }

  public sensorStatusTone(s: SensorStatus): string {
    return s === 'Online'
      ? 'bg-emerald-50 text-emerald-700 dark:bg-emerald-950/40 dark:text-emerald-300'
      : s === 'Degraded'
        ? 'bg-amber-50 text-amber-700 dark:bg-amber-950/40 dark:text-amber-300'
        : 'bg-rose-50 text-rose-700 dark:bg-rose-950/40 dark:text-rose-300';
  }

  public sensorStatusDot(s: SensorStatus): string {
    return s === 'Online' ? 'bg-emerald-500' : s === 'Degraded' ? 'bg-amber-500' : 'bg-rose-500';
  }

  public sensorHealthTone(h: SensorHealth): string {
    return h === 'Good'
      ? 'text-emerald-700 dark:text-emerald-400'
      : h === 'Warning'
        ? 'text-amber-700 dark:text-amber-400'
        : 'text-rose-700 dark:text-rose-400';
  }

  public sensorHealthPill(h: SensorHealth): string {
    return h === 'Good'
      ? 'bg-emerald-50 text-emerald-700 dark:bg-emerald-950/40 dark:text-emerald-300'
      : h === 'Warning'
        ? 'bg-amber-50 text-amber-700 dark:bg-amber-950/40 dark:text-amber-300'
        : 'bg-rose-50 text-rose-700 dark:bg-rose-950/40 dark:text-rose-300';
  }

  public worstSensorHealth(s: ReachStacker): SensorHealth {
    if (s.devices.some((d) => d.health === 'Critical')) return 'Critical';
    if (s.devices.some((d) => d.health === 'Warning')) return 'Warning';
    return 'Good';
  }

  public ago(min: number): string {
    return minutesAgo(min);
  }

  private showToast(msg: string): void {
    this.toastMessage.set(msg);
    setTimeout(() => {
      this.toastMessage.set('');
    }, 3000);
  }
}
