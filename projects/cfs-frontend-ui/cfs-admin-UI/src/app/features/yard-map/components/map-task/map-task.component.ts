import { ChangeDetectionStrategy, Component, HostListener, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { Observable, Subject, catchError, finalize, forkJoin, map, mergeMap, of } from 'rxjs';
import { LocalizationService } from 'core/services/localization.service';
import { TranslatePipe } from 'shared/pipes';
import { ContainerSearch, Found } from '../../../tasks/container-search';
import { LinkedTaskItem, LinkedTasksRequest, TaskApi, containerTypeOf } from '../../../tasks/task-api';
import { TaskNotifier } from '../../../tasks/task-notifier';
import { Alt, TPriority, TType, Task, TaskRef, TaskStore, apiError } from '../../../tasks/task-store';
import { ParkingSlot } from '../../yard-map.models';
import { EquipmentStore } from '../equipment-master/equipment.store';
import { Box, blockerOf, boxesOf, destError, destinations, tidyDest, workOrder } from './map-task';

/** Types of the main task; the API's value is the upper-case one (the server reads an unknown word as a Rehandle). */
const TYPES: { value: TType; label: string }[] = [
  { value: 'Pickup', label: 'INVENTORY.EXPORT' },
  { value: 'Drop', label: 'INVENTORY.IMPORT' },
  { value: 'Rehandle', label: 'TASKS.TYPE_REHANDLE' },
  { value: 'Empty', label: 'INVENTORY.EMPTY' },
];
const CLOSED = ['Completed', 'Failed', 'Cancelled'];

/** What was read about one container: its record with the AI's slots, and the task it already has. */
interface Info { found?: Found; openTask?: string }

/**
 * Yard Map > Create Task, after the slots are selected: the containers on them as one job, a main task and its sub tasks
 * (POST /tasks/linked), or one normal task when there is a single container.
 */
@Component({
  selector: 'app-map-task',
  standalone: true,
  imports: [TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [`
    .ctl { width: 100%; height: 36px; border: 1px solid #cbd5e1; border-radius: 8px; padding: 0 10px; font-size: 13px; background: #fff; color: #0f172a; }
    :host-context(.dark) .ctl { background: #111a2e; border-color: #334155; color: #e2e8f0; }
    .lbl { display: block; margin-bottom: 3px; font-size: 11px; font-weight: 700; color: #475569; }
    :host-context(.dark) .lbl { color: #94a3b8; }
    .ico { display: inline-flex; height: 28px; width: 28px; align-items: center; justify-content: center; border-radius: 6px; color: #475569; cursor: pointer; }
    .ico:hover:not(:disabled) { background: #e2e8f0; }
    .ico:disabled { opacity: .3; cursor: default; }
  `],
  template: `
    <div class="fixed inset-0 z-[2100] flex items-center justify-center bg-slate-900/50 p-3 backdrop-blur-sm">
      <div role="dialog" aria-modal="true" aria-labelledby="mt-title" class="flex max-h-full w-full max-w-5xl flex-col rounded-2xl border border-slate-200 bg-white text-slate-800 shadow-2xl dark:border-slate-700 dark:bg-[#0b1324] dark:text-slate-100">
        <div class="flex items-start justify-between gap-3 border-b border-slate-200 px-5 py-3 dark:border-slate-800">
          <div>
            <h2 id="mt-title" class="text-lg font-black text-[#0f2851] dark:text-white">{{ 'YARD.MAP_TASK_TITLE' | translate }}</h2>
            <p class="text-xs text-slate-500 dark:text-slate-400">{{ 'YARD.MAP_TASK_HINT' | translate }}</p>
          </div>
          <button type="button" class="ico" [disabled]="saving()" (click)="closed.emit()" [attr.aria-label]="'COMMON.CLOSE' | translate"><span class="material-icons text-xl">close</span></button>
        </div>

        <div class="overflow-y-auto px-5 py-4">
          <div class="grid grid-cols-2 gap-3 lg:grid-cols-5">
            <div><label class="lbl" for="mt-type">{{ 'TASKS.TASK_TYPE' | translate }}</label>
              <select id="mt-type" class="ctl" (change)="setType(val($event))">@for (t of types; track t.value) {<option [value]="t.value" [selected]="t.value === type()">{{ t.label | translate }}</option>}</select></div>
            <div><label class="lbl" for="mt-priority">{{ 'COMMON.PRIORITY' | translate }}</label>
              <select id="mt-priority" class="ctl" (change)="priority.set($any(val($event)))">@for (p of priorities; track p.value) {<option [value]="p.value" [selected]="p.value === priority()">{{ p.label | translate }}</option>}</select></div>
            <div><label class="lbl" for="mt-operator">{{ 'TABLE.OPERATOR' | translate }}</label>
              <select id="mt-operator" class="ctl" (change)="operator.set(val($event))"><option value="">{{ 'TASKS.STATUS_UNASSIGNED' | translate }}</option>@for (o of operators(); track $index) {<option [value]="o">{{ o }}</option>}</select></div>
            <div><label class="lbl" for="mt-equipment">{{ 'TABLE.EQUIPMENT' | translate }}</label>
              <select id="mt-equipment" class="ctl" (change)="equipment.set(val($event))"><option value="">{{ 'TASKS.STATUS_UNASSIGNED' | translate }}</option>@for (e of equipmentList(); track $index) {<option [value]="e.id">{{ e.id }}{{ e.type ? ' · ' + e.type : '' }}</option>}</select></div>
            <div><label class="lbl" for="mt-remarks">{{ 'TASKS.BULK_REMARKS' | translate }}</label>
              <input id="mt-remarks" class="ctl" maxlength="500" (input)="remarks.set(val($event))" /></div>
          </div>

          <div class="mt-4 overflow-x-auto rounded-lg border border-slate-200 dark:border-slate-700">
            <table class="w-full text-left text-[13px]">
              <thead class="bg-slate-100 font-bold text-[#0f2851] dark:bg-slate-800 dark:text-slate-100">
                <tr><th class="px-3 py-2">{{ 'INVENTORY.TASK' | translate }}</th><th class="px-3 py-2">{{ 'COMMON.CONTAINER_NO' | translate }}</th><th class="px-3 py-2">{{ 'YARD.MAP_TASK_FROM' | translate }}</th><th class="px-3 py-2">{{ 'YARD.MAP_TASK_DEST' | translate }}</th><th class="px-3 py-2"></th></tr>
              </thead>
              <tbody>
                @for (l of lines(); track l.box.no) {
                  <tr class="border-t border-slate-200 align-top dark:border-slate-700" [class]="l.main ? 'bg-violet-50 dark:bg-violet-950/30' : ''">
                    <td class="whitespace-nowrap px-3 py-2.5 font-bold" [class]="l.main ? 'text-violet-700 dark:text-violet-300' : 'text-amber-700 dark:text-amber-400'">{{ l.main ? ('TASKS.MAIN' | translate) : ('TASKS.SUB' | translate) + ' ' + (l.at + 1) }}</td>
                    <td class="px-3 py-2.5"><b class="whitespace-nowrap">{{ l.box.no }}</b> <span class="ml-1.5 whitespace-nowrap text-xs text-slate-500">{{ l.box.size }} ft</span>
                      @for (e of l.errors; track e) {<p class="text-xs font-semibold text-red-600 dark:text-red-400">{{ e }}</p>}</td>
                    <td class="whitespace-nowrap px-3 py-2.5">{{ l.box.location }}</td>
                    <td class="px-3 py-2">
                      <input class="ctl uppercase" style="min-width: 150px" maxlength="50" autocomplete="off" [value]="l.dest" (change)="setDest(l.box.no, val($event))"
                        [placeholder]="(l.loading ? 'YARD.MAP_TASK_AI_LOADING' : 'YARD.MAP_TASK_DEST_PLACEHOLDER') | translate" [attr.aria-label]="('YARD.MAP_TASK_DEST' | translate) + ' ' + l.box.no" [attr.aria-invalid]="!!l.destErr" />
                      @if (l.destErr) {<p class="mt-0.5 text-xs font-semibold text-red-600 dark:text-red-400">{{ l.destErr | translate }}</p>}
                      @if (l.options.length) {
                        <div class="mt-1 flex flex-wrap gap-1" role="group" [attr.aria-label]="'YARD.MAP_TASK_AI_SLOTS' | translate">
                          @for (o of l.options; track o.slot) {
                            <button type="button" class="cursor-pointer rounded-full border px-2 py-0.5 text-[11px] font-semibold" [title]="o.tags.join(' · ')" [attr.aria-pressed]="o.slot === l.dest"
                              [class]="o.slot === l.dest ? 'border-blue-600 bg-blue-600 text-white' : 'border-slate-300 text-slate-600 hover:bg-slate-100 dark:border-slate-600 dark:text-slate-300 dark:hover:bg-slate-800'"
                              (click)="setDest(l.box.no, o.slot)">AI {{ o.slot }} · {{ o.score }}%</button>
                          }
                        </div>
                      } @else if (!l.loading && !l.dest) {<p class="mt-0.5 text-[11px] text-slate-500">{{ 'YARD.MAP_TASK_NO_AI' | translate }}</p>}
                    </td>
                    <td class="whitespace-nowrap px-2 py-2 text-right">
                      @if (!l.main) {
                        <button type="button" class="ico" [disabled]="l.at === 0" (click)="move(l.at, -1)" [title]="'YARD.MAP_TASK_EARLIER' | translate" [attr.aria-label]="('YARD.MAP_TASK_EARLIER' | translate) + ' ' + l.box.no"><span class="material-icons text-lg">arrow_upward</span></button>
                        <button type="button" class="ico" [disabled]="l.at >= rows().length - 2" (click)="move(l.at, 1)" [title]="'YARD.MAP_TASK_LATER' | translate" [attr.aria-label]="('YARD.MAP_TASK_LATER' | translate) + ' ' + l.box.no"><span class="material-icons text-lg">arrow_downward</span></button>
                        <button type="button" class="ico" (click)="makeMain(l.box.no)" [title]="'YARD.MAP_TASK_MAKE_MAIN' | translate" [attr.aria-label]="('YARD.MAP_TASK_MAKE_MAIN' | translate) + ' ' + l.box.no"><span class="material-icons text-lg">star_outline</span></button>
                      }
                      <button type="button" class="ico" [disabled]="rows().length === 1" (click)="drop(l.box.no)" [title]="'COMMON.REMOVE' | translate" [attr.aria-label]="('COMMON.REMOVE' | translate) + ' ' + l.box.no"><span class="material-icons text-lg">close</span></button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          @if (noDest()) {
            <p class="mt-2 flex items-start gap-1.5 rounded-lg bg-amber-50 px-3 py-2 text-xs text-amber-900 dark:bg-amber-950/40 dark:text-amber-200"><span class="material-icons text-base">info</span>{{ 'YARD.MAP_TASK_NO_DEST_NOTE' | translate: { count: noDest() } }}</p>
          }
          @if (error()) {<p role="alert" class="mt-2 text-sm font-semibold text-red-600 dark:text-red-400">{{ error() }}</p>}
        </div>

        <div class="flex items-center justify-end gap-3 border-t border-slate-200 px-5 py-3 dark:border-slate-800">
          @if (checking()) {<span class="mr-auto text-xs font-semibold text-slate-500" role="status">{{ 'YARD.MAP_TASK_CHECKING' | translate }}</span>}
          <button type="button" class="h-9 cursor-pointer rounded-lg border border-slate-300 px-4 text-sm font-semibold disabled:opacity-50 dark:border-slate-600" [disabled]="saving()" (click)="closed.emit()">{{ 'COMMON.BACK' | translate }}</button>
          <button type="button" class="h-9 cursor-pointer rounded-lg bg-brand px-5 text-sm font-bold text-white hover:bg-brand-dark disabled:cursor-not-allowed disabled:opacity-50" [disabled]="!ready()" (click)="create()">{{ (rows().length > 1 ? 'TASKS.CREATE_LINKED_TASKS' : 'TASKS.CREATE_TASK') | translate }}</button>
        </div>
      </div>
    </div>
  `,
})
export class MapTaskComponent implements OnInit {
  /** The selected slots, in the order they were clicked. */
  readonly slots = input.required<ParkingSlot[]>();
  /** Every slot of the yard (what stands on a destination, and which slots exist). */
  readonly yard = input.required<ParkingSlot[]>();
  /** Closed without creating: the selection stays on the map. */
  readonly closed = output<void>();
  readonly created = output<void>();

  private readonly i18n = inject(LocalizationService);
  private readonly search = inject(ContainerSearch);
  private readonly api = inject(TaskApi);
  private readonly store = inject(TaskStore);
  private readonly ref = inject(TaskRef);
  private readonly notifier = inject(TaskNotifier);
  private readonly router = inject(Router);

  readonly types = TYPES;
  readonly priorities: { value: TPriority; label: string }[] = [{ value: 'High', label: 'COMMON.HIGH' }, { value: 'Medium', label: 'COMMON.MEDIUM' }, { value: 'Low', label: 'COMMON.LOW' }];
  readonly operators = this.ref.operators;
  readonly equipmentList = inject(EquipmentStore).registered;
  readonly type = signal<TType>('Pickup');
  readonly priority = signal<TPriority>('Medium');
  readonly operator = signal('');
  readonly equipment = signal('');
  readonly remarks = signal('');
  readonly saving = signal(false);
  readonly error = signal('');

  /** The containers in work order, the main one last. */
  readonly rows = signal<Box[]>([]);
  private readonly typed = signal<ReadonlyMap<string, string>>(new Map());
  /** By container and task type: the AI answers per type. */
  private readonly info = signal<ReadonlyMap<string, Info>>(new Map());
  private readonly boxes = computed(() => boxesOf(this.yard()));
  private readonly slotNames = computed(() => new Set(this.yard().map((s) => s.name.trim().toUpperCase().replace(/^([A-Z0-9]+-\d+-[A-Z])-\d+$/, '$1'))));

  private typeOf = (no: string): TType => (this.rows().at(-1)?.no === no ? this.type() : 'Rehandle');
  private infoOf = (no: string): Info | undefined => this.info().get(`${no}|${this.typeOf(no)}`);
  /** The AI's slots for a container: its own, else the buffer slots the AI gave it while planning the one under it. */
  private optionsOf = (no: string): Alt[] => {
    const main = this.rows().at(-1)?.no === no;
    if (main && this.type() === 'Pickup') return [];
    const own = this.infoOf(no)?.found;
    const buffer = [...this.info().values()].flatMap((i) => i.found?.cascade?.steps ?? []).filter((s) => s.containerNo === no).flatMap((s) => s.options);
    const all = [own?.suggested, ...(own?.alternatives ?? []), ...buffer].filter((a): a is Alt => !!a?.slot && !/gate/i.test(a.slot));
    return [...new Map(all.reverse().map((a) => [a.slot, a])).values()].reverse();
  };
  private readonly dests = computed(() => {
    const typed = new Map(this.typed());
    const main = this.rows().at(-1)?.no;
    if (main && !typed.has(main) && this.type() === 'Pickup') typed.set(main, 'GATE OUT');
    return destinations(this.rows(), typed, this.optionsOf, this.boxes(), this.slotNames());
  });

  /** Table lines: the main container on top, then the subs in work order. */
  readonly lines = computed(() => {
    const rows = this.rows();
    const all = rows.map((box, at) => {
      const i = this.infoOf(box.no);
      const on = blockerOf(at, rows, this.boxes());
      const dest = this.dests().get(box.no) ?? '';
      const errors = [
        on && this.i18n.translate(on.inTask ? 'YARD.MAP_TASK_ERR_UNDER' : 'YARD.MAP_TASK_ERR_UNDER_OTHER', { no: on.no }),
        i?.found?.hold && this.i18n.translate('YARD.MAP_TASK_ERR_HOLD', { hold: i.found.hold }),
        i?.found?.gatedOut && this.i18n.translate('YARD.MAP_TASK_ERR_OUT'),
        i?.openTask && this.i18n.translate('YARD.MAP_TASK_ERR_OPEN', { id: i.openTask }),
      ].filter((e): e is string => !!e);
      return { box, at, main: at === rows.length - 1, loading: !i, errors, dest, destErr: destError(dest, at, rows, this.dests(), this.boxes(), this.slotNames()), options: this.optionsOf(box.no).slice(0, 3).map((o) => ({ ...o, slot: tidyDest(o.slot) })) };
    });
    return [...all.slice(-1), ...all.slice(0, -1)];
  });
  readonly checking = computed(() => this.lines().some((l) => l.loading));
  readonly noDest = computed(() => (this.checking() ? 0 : this.lines().filter((l) => !l.dest).length));
  readonly ready = computed(() => this.rows().length > 0 && !this.saving() && !this.checking() && this.lines().every((l) => !l.errors.length && !l.destErr));

  private readonly ask = new Subject<{ no: string; type: TType }>();
  private readonly asked = new Set<string>();

  constructor() {
    // Three containers at a time: each one is several calls.
    this.ask.pipe(mergeMap((a) => this.read(a.no, a.type).pipe(map((i) => ({ a, i }))), 3), takeUntilDestroyed())
      .subscribe(({ a, i }) => this.info.update((m) => new Map(m).set(`${a.no}|${a.type}`, i)));
  }

  ngOnInit(): void {
    this.rows.set(workOrder(boxesOf(this.slots()), this.slots()[0]));
    this.load();
  }

  @HostListener('document:keydown.escape') onEsc(): void {
    if (!this.saving()) this.closed.emit();
  }

  val = (e: Event): string => (e.target as HTMLInputElement).value;

  private read(no: string, type: TType): Observable<Info> {
    return forkJoin({
      found: this.search.lookup(no, { taskType: type }).pipe(catchError(() => of(undefined))),
      tasks: this.api.containerTasks(no).pipe(catchError(() => of([] as Task[]))),
    }).pipe(map(({ found, tasks }) => ({ found, openTask: tasks.find((t) => !CLOSED.includes(t.status))?.id })));
  }
  /** Reads what is not known yet for the containers as they are now (main / sub). */
  private load(): void {
    for (const r of [...this.rows()].reverse()) {
      const type = this.typeOf(r.no);
      const key = `${r.no}|${type}`;
      if (this.asked.has(key)) continue;
      this.asked.add(key);
      this.ask.next({ no: r.no, type });
    }
  }

  setType(t: string): void {
    this.type.set(t as TType);
    this.load();
  }
  setDest(no: string, v: string): void {
    this.typed.update((m) => new Map(m).set(no, tidyDest(v)));
  }
  move(at: number, by: number): void {
    const rows = [...this.rows()];
    [rows[at], rows[at + by]] = [rows[at + by], rows[at]];
    this.rows.set(rows);
  }
  makeMain(no: string): void {
    const kept = boxesOf(this.slots()).filter((b) => this.rows().some((r) => r.no === b.no));
    this.rows.set(workOrder(kept, this.slots()[0], no));
    this.load();
  }
  drop(no: string): void {
    this.rows.update((l) => l.filter((r) => r.no !== no));
    this.load(); // the last one left is the main now
  }

  /** Body of POST /tasks/linked: the subs in work order as Rehandles, then the main container's own task. */
  linkedBody(): LinkedTasksRequest {
    const rows = this.rows();
    return {
      TargetContainerNo: rows[rows.length - 1].no,
      Tasks: rows.map((r): LinkedTaskItem => {
        const f = this.infoOf(r.no)?.found;
        const dest = this.dests().get(r.no);
        const kind = f?.category?.containerType || containerTypeOf(f?.isoCode, `${r.size}`);
        return {
          Type: this.typeOf(r.no).toUpperCase(),
          Priority: this.priority().toUpperCase(),
          ContainerNo: r.no,
          ContainerSize: `${r.size}FT`,
          ...(kind ? { ContainerType: kind } : {}),
          ...(f?.isoCode ? { IsoCode: f.isoCode } : {}),
          Source: r.location,
          ...(dest ? { Destination: dest } : {}),
          ...(this.operator() ? { OperatorId: this.ref.operatorId(this.operator()) ?? this.operator() } : {}),
          ...(this.equipment() ? { EquipmentId: this.equipment() } : {}),
          ...(this.remarks().trim() ? { Notes: this.remarks().trim() } : {}),
        };
      }),
    };
  }

  create(): void {
    if (!this.ready()) return;
    this.saving.set(true);
    this.error.set('');
    // Not stopped when the page is left: the server creates it either way.
    (this.rows().length > 1 ? this.store.addLinked(this.linkedBody()) : this.addOne()).pipe(finalize(() => this.saving.set(false))).subscribe({
      next: (tasks) => {
        const main = this.rows().at(-1)!.no;
        const id = (tasks.find((t) => t.container === main) ?? tasks.at(-1))?.id ?? '';
        const subs = this.rows().length - 1;
        this.notifier.show(this.i18n.translate(subs ? 'YARD.MAP_TASK_CREATED_LINKED' : 'TASKS.TASK_CREATED_ID', { id, subs }));
        this.created.emit();
        void this.router.navigate(['/tasks/list']);
      },
      // No answer or a server error: the tasks may exist, so a blind retry could create them twice.
      error: (e) => this.error.set(e?.status === 0 || e?.status >= 500 ? this.i18n.translate('YARD.MAP_TASK_UNSURE') : apiError(e, this.i18n.translate('TASKS.LINKED_TASKS_CREATE_ERROR'))),
    });
  }
  private addOne(): Observable<Task[]> {
    const r = this.rows()[0];
    const f = this.infoOf(r.no)?.found;
    const [operator, equipment] = [this.operator(), this.equipment()];
    return this.store.add({
      type: this.type(), priority: this.priority(), status: operator ? 'Assigned' : 'Unassigned', container: r.no, containerSize: `${r.size}FT`, containerIso: f?.isoCode, category: f?.category,
      source: r.location, dest: this.dests().get(r.no), operator: operator || 'Unassigned', operatorId: this.ref.operatorId(operator), equipment, equipmentId: this.ref.equipmentId(equipment),
      ...(this.remarks().trim() ? { notes: this.remarks().trim() } : {}),
    });
  }
}
