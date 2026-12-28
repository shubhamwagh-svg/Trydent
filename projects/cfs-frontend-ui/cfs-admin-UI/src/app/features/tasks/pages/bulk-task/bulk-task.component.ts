import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { Subscription, catchError, forkJoin, from, map, mergeMap, of } from 'rxjs';
import { EquipmentStore } from 'app/features/yard-map/components/equipment-master/equipment.store';
import { YardMapService, dropSlots, footOf } from 'app/features/yard-map/yard-map.service';
import { LocalizationService } from 'core/services/localization.service';
import { TranslatePipe } from 'shared/pipes';
import { readCsv, readXlsx } from 'shared/utility/xlsx';
import { ContainerSearch, Found, isGatedOut } from '../../container-search';
import { PageHeaderComponent } from '../../dialogs/task-header';
import { BulkTaskResult, NewTask } from '../../task-api';
import { TaskNotifier } from '../../task-notifier';
import { PRIORITIES, TPriority, TType, TaskRef, TaskStore, typeName } from '../../task-store';
import { TaskPrefs } from '../../task-prefs';
import { BULK_SIZES, BULK_TYPES, CONTAINER_TYPES, Key, RawRow, buildTaskTemplate, kindOf, parseTaskRows, placeOf, priorityOf, sizeOf, startOf, tidyNo, typeOf } from './bulk-tasks';

const GATES = ['GATE IN', 'GATE OUT'];
const CONTAINER_NO = /^[A-Z]{4}\d{7}$/;
const CLOSED = ['Completed', 'Failed', 'Cancelled'];

/** What kind of problem a row has: the groups counted in the preview. */
type Problem = 'missing' | 'duplicate' | 'container' | 'location' | 'other';
type Filter = 'all' | 'valid' | 'invalid' | Problem;

/** What the server knows about a container: its inventory record (none = not in the yard) and a task still open for it. */
interface Known { hit?: Found; openTask?: string }

/** One container of the file; type ... remarks: the file's value, else the one chosen on screen. */
interface Row {
  line: number;
  container: string;
  size?: string;
  /** Container type for the API (DRY, REEFER ...) and as shown. */
  kind?: { value: string; label: string };
  type?: TType;
  source: string;
  dest: string;
  /** Epoch ms; NaN = none. */
  start: number;
  priority?: TPriority;
  remarks: string;
  /** The file's own text, shown when it could not be read. */
  raw: RawRow;
  hit?: Found;
  checking: boolean;
  errors: { kind: Problem; text: string }[];
  warning: string;
}

/**
 * Tasks > Create Task > Bulk upload: upload an Excel / CSV file, every row is validated, the preview shows the counts and
 * each row's problem (correct it here or upload again), then confirm and create one task per ticked container. Only
 * container number, size and type are required in the file; its other cells, when empty, take the value chosen here. Tasks
 * go out as one array in planned date / time order, earliest first (TaskStore.addBulk).
 */
@Component({
  selector: 'app-bulk-task',
  standalone: true,
  imports: [PageHeaderComponent, RouterLink, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    `
      :host { display: block; }
      .card { border: 1px solid #e2e8f0; border-radius: 16px; background: #fff; padding: 18px; }
      .lbl { display: block; margin-bottom: 4px; font-size: 13px; font-weight: 600; color: #1e293b; }
      .ctl { width: 100%; height: 40px; border: 1px solid #cbd5e1; border-radius: 8px; background-color: #fff; padding: 0 12px; font-size: 14px; color: #0f172a; }
      td .ctl { height: 32px; min-width: 96px; padding: 0 6px; font-size: 13px; }
      :host-context(.dark) .card { background: #0b1324; border-color: #1e293b; }
      :host-context(.dark) .lbl { color: #cbd5e1; }
      :host-context(.dark) .ctl { background-color: #111a2e; border-color: #475569; color: #e2e8f0; }
      .btn { display: inline-flex; height: 40px; cursor: pointer; align-items: center; gap: 6px; border-radius: 8px; padding: 0 16px; font-size: 14px; font-weight: 600; }
      .btn:disabled, .btn.off { cursor: not-allowed; opacity: 0.55; }
      th, td { padding: 8px 12px; white-space: nowrap; }
    `,
  ],
  template: `
    <div class="task-page flex flex-col gap-3">
      <app-page-header [title]="'TASKS.BULK_TITLE' | translate" />

      <!-- Step-wise progress bar: 1. Upload → 2. Details → 3. Preview → 4. Confirm / Done -->
      <ol class="flex flex-wrap items-center gap-2 text-xs font-bold" data-bt-stepper>
        @for (s of steps; track s; let i = $index) {
          <li class="flex items-center gap-2" [attr.aria-current]="step() === i ? 'step' : null">
            <button
              type="button"
              class="flex items-center gap-1.5 rounded-full px-3.5 py-1.5 transition"
              [class]="step() === i ? 'bg-brand text-white shadow-sm' : step() > i ? 'bg-emerald-100 text-emerald-800 hover:bg-emerald-200 cursor-pointer' : canOpenStep(i) ? 'bg-slate-100 text-slate-700 hover:bg-slate-200 cursor-pointer dark:bg-slate-800 dark:text-slate-200' : 'bg-slate-100 text-slate-400 cursor-not-allowed dark:bg-slate-800'"
              [disabled]="!canOpenStep(i) || saving()"
              (click)="goStep(i)"
            >
              @if (step() > i) {<span class="material-icons text-sm">check</span>}
              <span>{{ i + 1 }}. {{ s | translate }}</span>
            </button>
            @if (i < steps.length - 1) {<span class="material-icons text-base text-slate-400">chevron_right</span>}
          </li>
        }
      </ol>

      @switch (step()) {
        <!-- STEP 1: Download Template & Upload File -->
        @case (0) {
          <section class="flex flex-col gap-3" data-bt-step="0">
            <div class="grid gap-3 md:grid-cols-2">
              <div class="card">
                <p class="text-[11px] font-bold uppercase tracking-wide text-slate-400">{{ 'INVENTORY.STEP_1' | translate }}</p>
                <p class="text-sm font-bold text-slate-900 dark:text-white">{{ 'INVENTORY.DOWNLOAD_TEMPLATE_TITLE' | translate }}</p>
                <p class="mt-1 text-xs text-slate-500 dark:text-slate-400">{{ 'TASKS.BULK_TEMPLATE_HINT' | translate }}</p>
                <button type="button" class="btn mt-3 border border-blue-600 text-blue-700 hover:bg-blue-50 dark:text-sky-400 dark:hover:bg-slate-800" (click)="downloadTemplate()">
                  <span class="material-icons text-lg">download</span>{{ 'INVENTORY.DOWNLOAD_TEMPLATE' | translate }}
                </button>
              </div>
              <div class="card">
                <p class="text-[11px] font-bold uppercase tracking-wide text-slate-400">{{ 'INVENTORY.STEP_2' | translate }}</p>
                <p class="text-sm font-bold text-slate-900 dark:text-white">{{ 'INVENTORY.UPLOAD_FILLED_TITLE' | translate }}</p>
                <p class="mt-1 text-xs text-slate-500 dark:text-slate-400">{{ fileName() || ('TASKS.BULK_FILE_HINT' | translate) }}</p>
                <label class="btn mt-3 bg-brand text-white hover:bg-brand-dark" [class.off]="saving()">
                  <span class="material-icons text-lg">upload_file</span>{{ (fileName() ? 'TASKS.BULK_REUPLOAD' : 'INVENTORY.UPLOAD_EXCEL') | translate }}
                  <input type="file" class="sr-only" accept=".xlsx,.csv" [disabled]="saving()" (change)="onFile($event)" />
                </label>
              </div>
            </div>
            @if (fileError()) {<p role="alert" class="rounded-lg border border-red-300 bg-red-50 px-3 py-2 text-sm font-semibold text-red-700">{{ fileError() }}</p>}
            @if (rows().length) {
              <div class="flex flex-wrap items-center gap-2 rounded-xl border border-emerald-200 bg-emerald-50 px-4 py-3 text-sm font-semibold text-emerald-800 dark:border-emerald-900 dark:bg-emerald-950/30 dark:text-emerald-300">
                <span class="material-icons text-lg">check_circle</span>
                <span>{{ fileName() }} loaded — {{ rows().length }} {{ rows().length === 1 ? 'row' : 'rows' }} ready.</span>
                @if (checking()) {<span class="ml-auto text-xs font-semibold text-emerald-700 dark:text-emerald-400">{{ 'TASKS.BULK_CHECKING' | translate }}</span>}
              </div>
            }
            <div class="card flex items-center justify-end gap-2 !py-3">
              <button type="button" class="btn bg-brand text-white hover:bg-brand-dark" data-bt-next [disabled]="!rows().length" (click)="goStep(1)">
                {{ 'COMMON.NEXT' | translate }}: {{ steps[1] | translate }}<span class="material-icons text-lg">arrow_forward</span>
              </button>
            </div>
          </section>
        }

        <!-- STEP 2: Common Default Details -->
        @case (1) {
          <section class="card flex flex-col gap-4" data-bt-step="1">
            <div>
              <h2 class="text-base font-extrabold text-[#0f2851] dark:text-white">{{ 'TASKS.BULK_DETAILS' | translate }}</h2>
              <p class="mt-1 text-xs text-slate-500 dark:text-slate-400">{{ 'TASKS.BULK_DETAILS_HINT' | translate }}</p>
            </div>
            <fieldset class="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-4" [disabled]="locked()">
              @if (prefs.shows('bulk', 'type')) {
                <div><label class="lbl" for="bt-type">{{ 'TASKS.TASK_TYPE' | translate }}</label>
                  <select id="bt-type" class="ctl" (change)="type.set(val($event))">
                    <option value="">{{ 'TASKS.SELECT_TASK_TYPE' | translate }}</option>
                    @for (t of types; track t.value) {<option [value]="t.value" [selected]="t.value === type()">{{ t.label }}</option>}
                  </select></div>
              }
              @if (prefs.shows('bulk', 'dest')) {
                <div><label class="lbl" for="bt-dest">{{ 'TASKS.BULK_DESTINATION' | translate }}</label>
                  <select id="bt-dest" class="ctl" (change)="dest.set(val($event))">
                    <option value="">{{ 'TASKS.BULK_SELECT_DESTINATION' | translate }}</option>
                    @for (b of blocks(); track b) {<option [value]="b" [selected]="b === dest()">{{ 'TASKS.BULK_BLOCK' | translate: { block: b } }}</option>}
                    @for (g of gates; track g) {<option [value]="g" [selected]="g === dest()">{{ g }}</option>}
                  </select></div>
              }
              @if (prefs.shows('bulk', 'start')) {
                <div><label class="lbl" for="bt-start">{{ 'TASKS.BULK_PLANNED' | translate }}</label>
                  <input id="bt-start" type="datetime-local" class="ctl" [value]="start()" (input)="start.set(val($event))" /></div>
              }
              @if (prefs.shows('bulk', 'priority')) {
                <div><label class="lbl" for="bt-priority">{{ 'COMMON.PRIORITY' | translate }}</label>
                  <select id="bt-priority" class="ctl" (change)="priority.set(val($event))">
                    @for (p of priorities; track p) {<option [value]="p" [selected]="p === priority()">{{ p }}</option>}
                  </select></div>
              }
              @if (prefs.shows('bulk', 'operator')) {
                <div><label class="lbl" for="bt-operator">{{ 'TABLE.OPERATOR' | translate }}</label>
                  <select id="bt-operator" class="ctl" (change)="operator.set(val($event))">
                    <option value="">{{ 'TASKS.STATUS_UNASSIGNED' | translate }}</option>
                    @for (o of operators(); track $index) {<option [value]="o" [selected]="o === operator()">{{ o }}</option>}
                  </select></div>
              }
              @if (prefs.shows('bulk', 'equipment')) {
                <div><label class="lbl" for="bt-equipment">{{ 'TABLE.EQUIPMENT' | translate }}</label>
                  <select id="bt-equipment" class="ctl" (change)="equipment.set(val($event))">
                    <option value="">{{ 'TASKS.STATUS_UNASSIGNED' | translate }}</option>
                    @for (e of equipmentList(); track $index) {<option [value]="e.id" [selected]="e.id === equipment()">{{ e.id }}{{ e.type ? ' · ' + e.type : '' }}</option>}
                  </select></div>
              }
              @if (prefs.shows('bulk', 'reference')) {
                <div><label class="lbl" for="bt-reference">{{ 'TASKS.BULK_REFERENCE' | translate }}</label>
                  <input id="bt-reference" class="ctl" maxlength="100" [value]="reference()" (input)="reference.set(val($event))" /></div>
              }
              @if (prefs.shows('bulk', 'remarks')) {
                <div><label class="lbl" for="bt-remarks">{{ 'TASKS.BULK_REMARKS' | translate }}</label>
                  <input id="bt-remarks" class="ctl" maxlength="500" [value]="remarks()" (input)="remarks.set(val($event))" /></div>
              }
            </fieldset>
            <div class="flex flex-wrap items-center justify-between gap-2 border-t border-slate-200 pt-4 dark:border-slate-800">
              <button type="button" class="btn border border-slate-300 bg-white text-slate-700 hover:bg-slate-50 dark:border-slate-600 dark:bg-slate-900 dark:text-slate-200" (click)="goStep(0)">
                <span class="material-icons text-lg">arrow_back</span>{{ 'COMMON.BACK' | translate }}
              </button>
              <button type="button" class="btn bg-brand text-white hover:bg-brand-dark" data-bt-next (click)="goStep(2)">
                {{ 'COMMON.NEXT' | translate }}: {{ steps[2] | translate }}<span class="material-icons text-lg">arrow_forward</span>
              </button>
            </div>
          </section>
        }

        <!-- STEP 3: Preview, Filter & Inline Corrections -->
        @case (2) {
          <section class="card !p-0" data-bt-step="2">
            <div class="flex flex-wrap items-center gap-2 p-4">
              @for (f of filters(); track f.id) {
                <button type="button" class="cursor-pointer rounded-full border px-3 py-1 text-xs font-bold" (click)="filter.set(f.id)" [attr.aria-pressed]="filter() === f.id"
                  [class]="(filter() === f.id ? 'border-brand ring-1 ring-brand ' : 'border-transparent ') + f.tone">{{ f.label | translate }}: {{ f.count }}</button>
              }
              @if (checking()) {<span class="text-xs font-semibold text-slate-500" role="status">{{ 'TASKS.BULK_CHECKING' | translate }}</span>}
            </div>
            <div class="overflow-x-auto">
              <table class="w-full text-left text-[13px] text-slate-800 dark:text-slate-200">
                <thead class="bg-slate-100 font-bold text-[#0f2851] dark:bg-slate-800/60 dark:text-slate-100">
                  <tr>
                    <th><input type="checkbox" [checked]="allTicked()" [disabled]="locked() || !ready().length" (change)="tickAll($any($event.target).checked)" [attr.aria-label]="'TASKS.BULK_SELECT_ALL' | translate" /></th>
                    <th>{{ 'FILTER.ROW' | translate }}</th><th>{{ 'TABLE.CONTAINER_NO' | translate }}</th><th>{{ 'TASKS.SIZE' | translate }}</th><th>{{ 'TASKS.CONTAINER_TYPE' | translate }}</th><th>{{ 'TASKS.TASK_TYPE' | translate }}</th>
                    <th>{{ 'TASKS.BULK_SOURCE' | translate }}</th><th>{{ 'TASKS.BULK_DESTINATION' | translate }}</th><th>{{ 'TASKS.BULK_PLANNED' | translate }}</th><th>{{ 'COMMON.PRIORITY' | translate }}</th><th>{{ 'TASKS.BULK_REMARKS' | translate }}</th>
                    <th>{{ 'COMMON.STATUS' | translate }}</th><th></th>
                  </tr>
                </thead>
                <tbody>
                  @for (r of shown(); track r.line) {
                    <tr class="border-t border-slate-200 dark:border-slate-700" [class]="r.errors.length ? 'bg-red-50/60 dark:bg-red-950/20' : ''">
                      <td><input type="checkbox" [checked]="ticked(r)" [disabled]="locked() || !canCreate(r)" (change)="tick(r.line, $any($event.target).checked)" [attr.aria-label]="r.container" /></td>
                      <td class="text-slate-500">{{ r.line }}</td>
                      @if (editing() === r.line && !locked()) {
                        <td><input class="ctl font-mono uppercase" [value]="r.container" (change)="edit(r.line, 'container', val($event))" [attr.aria-label]="'TABLE.CONTAINER_NO' | translate" /></td>
                        <td><select class="ctl" (change)="edit(r.line, 'size', val($event))" [attr.aria-label]="'TASKS.SIZE' | translate"><option value=""></option>@for (s of sizes; track s) {<option [value]="s" [selected]="s === r.size">{{ s }}</option>}</select></td>
                        <td><select class="ctl" (change)="edit(r.line, 'kind', val($event))" [attr.aria-label]="'TASKS.CONTAINER_TYPE' | translate"><option value=""></option>@for (k of kinds; track k.value) {<option [value]="k.label" [selected]="k.value === r.kind?.value">{{ k.label }}</option>}</select></td>
                        <td><select class="ctl" (change)="edit(r.line, 'type', val($event))" [attr.aria-label]="'TASKS.TASK_TYPE' | translate"><option value=""></option>@for (t of types; track t.value) {<option [value]="t.label" [selected]="t.value === r.type">{{ t.label }}</option>}</select></td>
                        <td><input class="ctl uppercase" [value]="r.source" (change)="edit(r.line, 'source', val($event))" [attr.aria-label]="'TASKS.BULK_SOURCE' | translate" /></td>
                        <td><input class="ctl uppercase" [value]="r.dest" (change)="edit(r.line, 'dest', val($event))" [attr.aria-label]="'TASKS.BULK_DESTINATION' | translate" /></td>
                        <td><input type="datetime-local" class="ctl" [value]="localValue(r.start)" (change)="edit(r.line, 'start', val($event))" [attr.aria-label]="'TASKS.BULK_PLANNED' | translate" /></td>
                        <td><select class="ctl" (change)="edit(r.line, 'priority', val($event))" [attr.aria-label]="'COMMON.PRIORITY' | translate">@if (!r.priority) {<option value=""></option>}@for (p of priorities; track p) {<option [value]="p" [selected]="p === r.priority">{{ p }}</option>}</select></td>
                        <td><input class="ctl" [value]="r.remarks" (change)="edit(r.line, 'remarks', val($event))" [attr.aria-label]="'TASKS.BULK_REMARKS' | translate" /></td>
                      } @else {
                        <td class="font-mono font-bold">{{ r.container || '—' }}</td>
                        <td>{{ r.size || r.raw.size || '—' }}</td>
                        <td>{{ r.kind?.label || r.raw.kind || '—' }}</td>
                        <td>{{ r.type ? typeLabel(r.type) : r.raw.type || '—' }}</td>
                        <td>{{ r.source || '—' }}</td><td>{{ r.dest || '—' }}</td>
                        <td>{{ when(r.start) || r.raw.start || '—' }}</td>
                        <td>{{ r.priority || r.raw.priority || '—' }}</td>
                        <td class="max-w-[200px] truncate" [title]="r.remarks">{{ r.remarks || '—' }}</td>
                      }
                      <td class="min-w-[220px] !whitespace-normal font-semibold">
                        @if (results().get(r.line); as res) {
                          <span [class]="res.ok ? 'text-emerald-600' : 'text-red-600'">{{ res.ok ? ('TASKS.BULK_CREATED' | translate: { id: res.taskId }) : res.error }}</span>
                        } @else if (r.errors.length) {
                          <span class="text-red-600">{{ errorText(r) }}</span>
                        } @else if (r.checking) {
                          <span class="text-slate-500">{{ 'TASKS.BULK_CHECKING' | translate }}</span>
                        } @else {
                          <span class="text-emerald-600">{{ 'TASKS.BULK_VALID' | translate }}</span>
                          @if (r.warning) {<span class="block text-xs text-amber-700">{{ r.warning }}</span>}
                        }
                      </td>
                      <td>
                        @if (!locked() && !results().get(r.line)?.ok) {
                          <button type="button" class="cursor-pointer text-blue-700 dark:text-sky-400" (click)="editing.set(editing() === r.line ? 0 : r.line)" [title]="(editing() === r.line ? 'COMMON.CLOSE' : 'COMMON.EDIT') | translate" [attr.aria-label]="(editing() === r.line ? 'COMMON.CLOSE' : 'COMMON.EDIT') | translate">
                            <span class="material-icons text-lg">{{ editing() === r.line ? 'check' : 'edit' }}</span>
                          </button>
                        }
                      </td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
            <div class="flex flex-wrap items-center justify-between gap-3 border-t border-slate-200 p-4 dark:border-slate-800">
              <button type="button" class="btn border border-slate-300 bg-white text-slate-700 hover:bg-slate-50 dark:border-slate-600 dark:bg-slate-900 dark:text-slate-200" (click)="goStep(1)">
                <span class="material-icons text-lg">arrow_back</span>{{ 'COMMON.BACK' | translate }}
              </button>
              <div class="flex flex-wrap items-center gap-3">
                @if (detailsError()) {<span role="status" class="text-sm font-semibold text-red-700 dark:text-red-400">{{ detailsError() | translate }}</span>}
                <button type="button" class="btn bg-brand text-white hover:bg-brand-dark" data-bt-continue [disabled]="checking() || !selected().length || !!detailsError()" (click)="confirm()">
                  {{ 'TASKS.BULK_CONTINUE' | translate: { count: selected().length } }}<span class="material-icons text-lg">arrow_forward</span>
                </button>
              </div>
            </div>
          </section>
        }

        <!-- STEP 4: Confirm & Create / Final Results -->
        @case (3) {
          <section class="card flex flex-col gap-4" data-bt-step="3">
            @if (confirming()) {
              <div role="alertdialog" aria-labelledby="bt-confirm" class="flex flex-col gap-3 rounded-xl border border-blue-300 bg-blue-50 p-5 dark:border-blue-900 dark:bg-blue-950/40">
                <div class="text-sm text-slate-800 dark:text-slate-200">
                  <p id="bt-confirm" class="text-base font-extrabold">{{ 'TASKS.BULK_CONFIRM_TITLE' | translate: { count: selected().length } }}</p>
                  <p class="mt-1">{{ 'TASKS.BULK_CONFIRM_TEXT' | translate: { types: typeCounts(), when: plannedText() } }}</p>
                  @if (leftOut()) {<p class="mt-1 font-semibold text-red-700 dark:text-red-400">{{ 'TASKS.BULK_LEFT_OUT' | translate: { count: leftOut() } }}</p>}
                </div>
                <div class="flex flex-wrap items-center justify-between gap-2 pt-2">
                  <button type="button" class="btn border border-slate-300 bg-white text-slate-700" [disabled]="saving()" (click)="confirming.set(false); goStep(2)">
                    <span class="material-icons text-lg">arrow_back</span>{{ 'COMMON.BACK' | translate }}
                  </button>
                  <button type="button" class="btn bg-brand text-white hover:bg-brand-dark" data-bt-create [disabled]="saving()" (click)="create()">
                    <span class="material-icons text-lg" [class.animate-spin]="saving()">{{ saving() ? 'autorenew' : 'playlist_add' }}</span>
                    {{ saving() ? ('TASKS.BULK_CREATING' | translate: { done: progress(), total: selected().length }) : ('TASKS.BULK_CREATE' | translate) }}
                  </button>
                </div>
              </div>
            } @else {
              <div class="flex flex-wrap items-center justify-between gap-3">
                <div>
                  <h2 class="text-base font-extrabold text-[#0f2851] dark:text-white">{{ 'TASKS.BULK_STEP_DONE' | translate }}</h2>
                  <p class="text-xs text-slate-500 dark:text-slate-400">{{ createdCount() }} created · {{ failedCount() }} failed</p>
                </div>
                <div class="flex flex-wrap gap-2">
                  <button type="button" class="btn border border-slate-300 bg-white text-slate-700 dark:border-slate-600 dark:bg-slate-900 dark:text-slate-200" (click)="goStep(2)">
                    <span class="material-icons text-lg">arrow_back</span>{{ 'TASKS.BULK_STEP_PREVIEW' | translate }}
                  </button>
                  <button type="button" class="btn border border-slate-300 bg-white text-slate-700 dark:border-slate-600 dark:bg-slate-900 dark:text-slate-200" (click)="startOver()">
                    <span class="material-icons text-lg">upload_file</span>New Upload
                  </button>
                  <a routerLink="/tasks" class="btn bg-brand text-white hover:bg-brand-dark">{{ 'TASKS.BULK_VIEW_TASKS' | translate }}</a>
                </div>
              </div>
              <div class="overflow-x-auto">
                <table class="w-full text-left text-[13px] text-slate-800 dark:text-slate-200">
                  <thead class="bg-slate-100 font-bold text-[#0f2851] dark:bg-slate-800/60 dark:text-slate-100">
                    <tr><th>{{ 'FILTER.ROW' | translate }}</th><th>{{ 'TABLE.CONTAINER_NO' | translate }}</th><th>{{ 'TASKS.TASK_TYPE' | translate }}</th><th>{{ 'COMMON.STATUS' | translate }}</th></tr>
                  </thead>
                  <tbody>
                    @for (r of resultRows(); track r.line) {
                      @let res = results().get(r.line)!;
                      <tr class="border-t border-slate-200 dark:border-slate-700">
                        <td class="text-slate-500">{{ r.line }}</td>
                        <td class="font-mono font-bold">{{ r.container || '—' }}</td>
                        <td>{{ r.type ? typeLabel(r.type) : '—' }}</td>
                        <td class="font-semibold">
                          <span [class]="res.ok ? 'text-emerald-600' : 'text-red-600'">{{ res.ok ? ('TASKS.BULK_CREATED' | translate: { id: res.taskId }) : res.error }}</span>
                        </td>
                      </tr>
                    }
                  </tbody>
                </table>
              </div>
            }
          </section>
        }
      }
    </div>
  `,
})
export class BulkTaskComponent {
  private readonly store = inject(TaskStore);
  private readonly ref = inject(TaskRef);
  private readonly search = inject(ContainerSearch);
  private readonly yard = inject(YardMapService);
  private readonly notifier = inject(TaskNotifier);
  private readonly i18n = inject(LocalizationService);
  readonly prefs = inject(TaskPrefs);
  private readonly destroyRef = inject(DestroyRef);

  readonly steps = ['TASKS.BULK_STEP_UPLOAD', 'TASKS.BULK_DETAILS', 'TASKS.BULK_STEP_PREVIEW', 'TASKS.BULK_STEP_CONFIRM'];
  readonly types = BULK_TYPES;
  readonly sizes = BULK_SIZES;
  readonly priorities = PRIORITIES;
  readonly gates = GATES;
  readonly kinds = CONTAINER_TYPES;
  readonly typeLabel = typeName;
  readonly operators = this.ref.operators;
  readonly equipmentList = inject(EquipmentStore).registered;
  private readonly slotNames = computed(() => new Set(this.yard.slots().map((s) => (s.name || s.code || '').trim().toUpperCase()).filter(Boolean)));
  readonly blocks = computed(() => [...new Set([...this.slotNames()].map((n) => n.split('-')[0]))].sort((a, b) => a.localeCompare(b, undefined, { numeric: true })));

  // Chosen on screen: used for every cell the file leaves empty (operator, equipment, reference: for every task).
  readonly type = signal('');
  readonly dest = signal('');
  readonly start = signal('');
  readonly priority = signal('Medium');
  readonly operator = signal('');
  readonly equipment = signal('');
  readonly reference = signal('');
  readonly remarks = signal('');
  /** What the selected rows still need, in the file or on screen (translation key); '' when complete. */
  readonly detailsError = computed(() => {
    const rows = this.selected();
    return rows.some((r) => !r.type) ? 'TASKS.BULK_ERR_TYPE_MISSING'
      : rows.some((r) => !r.dest) ? 'TASKS.BULK_ERR_DEST_MISSING'
      : rows.some((r) => Number.isNaN(r.start)) ? 'TASKS.BULK_ERR_START_MISSING'
      : rows.some((r) => r.start < Date.now() - 60_000) ? 'TASKS.BULK_ERR_START_PAST'
      : '';
  });
  /** "Import 3, Export 2" and the planned times, for the confirmation. */
  readonly typeCounts = computed(() => BULK_TYPES.map((t) => ({ t, n: this.selected().filter((r) => r.type === t.value).length })).filter((x) => x.n).map((x) => `${x.t.label} ${x.n}`).join(', '));
  readonly plannedText = computed(() => [...new Set([this.selected()[0], this.selected().at(-1)].map((r) => this.when(r?.start)))].join(' – '));

  readonly fileName = signal('');
  readonly fileError = signal('');
  private file?: File;
  private uploadedAt = '';
  private readonly raw = signal<RawRow[]>([]);
  /** Per container; missing = still being looked up. */
  private readonly known = signal(new Map<string, Known>());
  private readonly unticked = signal(new Set<number>());
  readonly results = signal(new Map<number, BulkTaskResult>());
  /** Row being corrected (0 = none). */
  readonly editing = signal(0);
  readonly filter = signal<Filter>('all');
  readonly confirming = signal(false);
  readonly saving = signal(false);
  readonly progress = signal(0);
  private lookups = new Subscription();

  readonly rows = computed<Row[]>(() => {
    const first = new Map<string, number>();
    return this.raw().map((r) => {
      const errors: Row['errors'] = [];
      const t = (key: string, p: Record<string, string | number> = {}) => this.i18n.translate(`TASKS.BULK_ERR_${key}`, p);
      const err = (kind: Problem, key: string, p: Record<string, string | number> = {}) => errors.push({ kind, text: t(key, p) });

      const valid = CONTAINER_NO.test(r.container);
      const known = this.known().get(r.container);
      const earlier = r.container ? first.get(r.container) : undefined;
      if (!r.container) err('missing', 'CONTAINER_MISSING');
      else if (!valid) err('other', 'CONTAINER');
      else if (earlier) err('duplicate', 'DUPLICATE', { row: earlier });
      else if (known && !known.hit) err('container', 'NOT_IN_YARD');
      else if (known?.hit?.hold) err('other', 'HOLD');
      // Not for a row created here: its own new task is the open one.
      if (valid && !earlier && known?.openTask && !this.results().get(r.line)) err('duplicate', 'OPEN_TASK', { id: known.openTask });
      if (r.container && !earlier) first.set(r.container, r.line);

      const size = sizeOf(r.size);
      if (!size) err(r.size ? 'other' : 'missing', r.size ? 'SIZE' : 'SIZE_MISSING');
      const kind = kindOf(r.kind);
      if (!kind) err(r.kind ? 'other' : 'missing', r.kind ? 'KIND' : 'KIND_MISSING');

      // A value in the file has to be right; one missing in both places is asked for before Confirm (detailsError).
      const type = typeOf(r.type || this.type());
      if (r.type && !type) err('other', 'TYPE');
      const priority = priorityOf(r.priority || this.priority());
      if (!priority) err('other', 'PRIORITY');
      const source = placeOf(r.source) || known?.hit?.location || '';
      if (r.source && !this.knownPlace(source)) err('location', 'PLACE', { place: source });
      // An export leaves the yard: GATE OUT unless another destination is given.
      const dest = placeOf(r.dest || this.dest()) || (type === 'Pickup' ? 'GATE OUT' : '');
      if (r.dest && !this.knownPlace(dest)) err('location', 'PLACE', { place: dest });
      const start = startOf(r.start || this.start());
      if (r.start && Number.isNaN(start)) err('other', 'START');
      else if (r.start && start < Date.now() - 60_000) err('other', 'START_PAST');

      const recorded = footOf(known?.hit?.sizeType);
      const warning = size && recorded && recorded !== footOf(size) ? t('SIZE_DIFFERS', { size: known!.hit!.sizeType }) : '';
      return { line: r.line, container: r.container, size, kind, type, source, dest, start, priority, remarks: r.remarks || this.remarks().trim(), raw: r, hit: known?.hit, checking: valid && !known, errors, warning };
    });
  });
  readonly checking = computed(() => this.rows().some((r) => r.checking));
  /** Rows that can be created: no problem and not created already (a failed one can be tried again). */
  readonly ready = computed(() => this.rows().filter((r) => this.canCreate(r)));
  /** The ticked ones in the order they are created: earliest planned first, the file's order when equal. */
  readonly selected = computed(() => this.ready().filter((r) => !this.unticked().has(r.line)).sort((a, b) => (a.start || 0) - (b.start || 0) || a.line - b.line));
  readonly leftOut = computed(() => this.rows().filter((r) => !this.results().get(r.line)?.ok).length - this.selected().length);
  readonly allTicked = computed(() => !!this.ready().length && this.selected().length === this.ready().length);
  /** Nothing can be changed while confirming or creating. */
  readonly locked = computed(() => this.confirming() || this.saving());
  readonly step = signal<0 | 1 | 2 | 3>(0);
  readonly resultRows = computed(() => this.rows().filter((r) => this.results().has(r.line)));
  readonly createdCount = computed(() => this.resultRows().filter((r) => this.results().get(r.line)?.ok).length);
  readonly failedCount = computed(() => this.resultRows().filter((r) => !this.results().get(r.line)?.ok).length);
  canOpenStep(i: number): boolean {
    if (i === 0) return true;
    if (i === 1 || i === 2) return !!this.rows().length;
    return this.confirming() || this.results().size > 0;
  }
  goStep(i: number): void {
    if (!this.canOpenStep(i) || this.saving()) return;
    if (i < 3) this.confirming.set(false);
    this.step.set(i as 0 | 1 | 2 | 3);
  }
  startOver(): void {
    this.lookups.unsubscribe();
    this.lookups = new Subscription();
    this.file = undefined;
    this.fileName.set('');
    this.fileError.set('');
    this.raw.set([]);
    this.known.set(new Map());
    this.unticked.set(new Set());
    this.results.set(new Map());
    this.editing.set(0);
    this.filter.set('all');
    this.confirming.set(false);
    this.step.set(0);
  }

  readonly filters = computed(() => {
    const red = 'bg-red-50 text-red-700 dark:bg-red-950/40 dark:text-red-300';
    const list: { id: Filter; label: string; tone: string }[] = [
      { id: 'all', label: 'TASKS.BULK_TOTAL', tone: 'bg-slate-100 text-slate-700 dark:bg-slate-800 dark:text-slate-200' },
      { id: 'valid', label: 'TASKS.BULK_VALID', tone: 'bg-emerald-50 text-emerald-700 dark:bg-emerald-950/40 dark:text-emerald-300' },
      { id: 'invalid', label: 'TASKS.BULK_INVALID', tone: red },
      { id: 'duplicate', label: 'TASKS.BULK_DUPLICATES', tone: red },
      { id: 'container', label: 'TASKS.BULK_MISSING_CONTAINERS', tone: red },
      { id: 'location', label: 'TASKS.BULK_BAD_LOCATIONS', tone: red },
      { id: 'missing', label: 'TASKS.BULK_MISSING_DATA', tone: red },
    ];
    return list.map((f) => ({ ...f, count: this.rows().filter((r) => this.matches(r, f.id)).length }));
  });
  /** The rows of the chosen count; the row being corrected stays until it is closed. */
  readonly shown = computed(() => this.rows().filter((r) => r.line === this.editing() || this.matches(r, this.filter())));
  private matches(r: Row, f: Filter): boolean {
    if (f === 'all') return true;
    if (f === 'valid') return !r.errors.length && !r.checking;
    return f === 'invalid' ? !!r.errors.length : r.errors.some((e) => e.kind === f);
  }

  val(e: Event): string {
    return (e.target as HTMLInputElement).value;
  }
  errorText(r: Row): string {
    return r.errors.map((e) => e.text).join('; ');
  }
  when(ms: number | undefined): string {
    return ms == null || Number.isNaN(ms) ? '' : new Date(ms).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', hour12: false });
  }
  /** Value of a datetime-local box. */
  localValue(ms: number): string {
    return Number.isNaN(ms) ? '' : new Date(ms - new Date(ms).getTimezoneOffset() * 60_000).toISOString().slice(0, 16);
  }
  canCreate(r: Row): boolean {
    return !r.errors.length && !r.checking && !this.results().get(r.line)?.ok;
  }
  ticked(r: Row): boolean {
    return this.canCreate(r) && !this.unticked().has(r.line);
  }
  tick(line: number, on: boolean): void {
    this.unticked.update((s) => {
      const n = new Set(s);
      if (on) n.delete(line);
      else n.add(line);
      return n;
    });
  }
  tickAll(on: boolean): void {
    this.unticked.set(new Set(on ? [] : this.ready().map((r) => r.line)));
  }
  /** A correction typed in the preview: the row is validated again. */
  edit(line: number, key: Key, value: string): void {
    const v = key === 'container' ? tidyNo(value) : value.trim();
    this.raw.update((l) => l.map((r) => (r.line === line ? { ...r, [key]: v } : r)));
    // Its earlier failure belongs to the old values.
    this.results.update((m) => new Map([...m].filter(([n]) => n !== line)));
    if (key === 'container' && !this.known().has(v)) this.lookUp([v]);
  }

  /** A gate, a block, or a Yard Map slot with or without its tier. Anything is taken while the map is not loaded. */
  private knownPlace(place: string): boolean {
    const slots = this.slotNames();
    if (place === 'GATE' || GATES.includes(place) || !slots.size || this.blocks().includes(place)) return true;
    const at = dropSlots(place);
    return !!at && (at.tier ?? 0) <= 3 && at.names.every((n) => slots.has(n));
  }

  downloadTemplate(): void {
    const url = URL.createObjectURL(new Blob([buildTaskTemplate() as BlobPart], { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' }));
    const a = document.createElement('a');
    a.href = url;
    a.download = 'bulk-tasks-template.xlsx';
    a.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }

  onFile(e: Event): void {
    const box = e.target as HTMLInputElement;
    const file = box.files?.[0];
    box.value = ''; // the same file can be picked again after a fix
    if (file) void this.load(file);
  }
  async load(file: File): Promise<void> {
    this.lookups.unsubscribe();
    this.lookups = new Subscription();
    this.file = file;
    this.uploadedAt = new Date().toISOString();
    this.fileName.set(file.name);
    this.fileError.set('');
    this.raw.set([]);
    this.known.set(new Map());
    this.unticked.set(new Set());
    this.results.set(new Map());
    this.editing.set(0);
    this.filter.set('all');
    this.confirming.set(false);
    this.step.set(0);
    try {
      const sheet = /\.csv$/i.test(file.name) ? readCsv(await file.text()) : await readXlsx(new Uint8Array(await file.arrayBuffer()));
      if (this.file !== file) return; // another file was picked meanwhile
      const rows = parseTaskRows(sheet);
      if (!rows.length) return this.fileError.set(this.i18n.translate('TASKS.BULK_EMPTY_FILE'));
      this.raw.set(rows);
      this.lookUp(rows.map((r) => r.container));
    } catch (err: any) {
      if (this.file === file) this.fileError.set(/Container Number/.test(err?.message) ? err.message : this.i18n.translate('TASKS.BULK_READ_ERROR'));
    }
  }
  /** Each container's inventory record (location, size, hold) and its open task, 4 containers at a time. */
  private lookUp(numbers: string[]): void {
    const list = [...new Set(numbers.filter((no) => CONTAINER_NO.test(no)))];
    this.lookups.add(
      from(list)
        .pipe(
          mergeMap(
            (no) =>
              forkJoin({
                hits: this.search.search(no),
                tasks: this.store.historyOf(no).pipe(catchError(() => of([]))), // the server checks again on create
              }).pipe(map(({ hits, tasks }) => ({ no, hit: hits.find((h) => h.no === no && !isGatedOut(h)), openTask: tasks.find((t) => !CLOSED.includes(t.status))?.id }))),
            4,
          ),
          takeUntilDestroyed(this.destroyRef),
        )
        .subscribe(({ no, hit, openTask }) => this.known.update((m) => new Map(m).set(no, { hit, openTask }))),
    );
  }

  confirm(): void {
    if (this.checking() || !this.selected().length || this.detailsError()) return;
    this.editing.set(0);
    this.confirming.set(true);
    this.step.set(3);
  }

  async create(): Promise<void> {
    const rows = this.selected();
    if (!this.confirming() || !rows.length || this.saving()) return;
    this.saving.set(true);
    this.progress.set(0);
    const operator = this.operator();
    const equipment = this.equipment();
    const items = rows.map((r): { rowNo: number; task: NewTask } => ({
      rowNo: r.line,
      task: {
        type: r.type!, priority: r.priority!, status: operator ? 'Assigned' : 'Unassigned', container: r.container,
        containerSize: r.size, containerIso: r.hit?.isoCode, source: r.source, dest: r.dest,
        category: { movementCategory: '', specialHandling: '', ...r.hit?.category, containerType: r.kind!.value },
        equipment, equipmentId: this.ref.equipmentId(equipment), operator: operator || 'Unassigned', operatorId: this.ref.operatorId(operator),
        plannedStart: r.start, ...(this.reference().trim() ? { reference: this.reference().trim() } : {}), ...(r.remarks ? { notes: r.remarks } : {}),
      },
    }));
    // For the server's audit record: the file itself, when it was uploaded and the rows refused here with their errors.
    const upload = {
      fileName: this.fileName(),
      fileContent: await base64(this.file!),
      uploadedAt: this.uploadedAt,
      totalRecords: this.rows().length,
      rejected: this.rows().filter((r) => r.errors.length).map((r) => ({ rowNo: r.line, containerNo: r.container, errors: r.errors.map((e) => e.text) })),
    };
    // Not stopped when the page is left: every task asked for is still created.
    this.store.addBulk(items, upload, (n) => this.progress.set(n)).subscribe((all) => {
      this.results.update((m) => new Map([...m, ...all.map((x) => [x.rowNo, x] as const)]));
      this.saving.set(false);
      this.confirming.set(false);
      this.step.set(3);
      const ok = all.filter((x) => x.ok).length;
      this.notifier.show(this.i18n.translate('TASKS.BULK_DONE', { ok, total: all.length }), ok === all.length ? 'success' : ok ? 'warning' : 'error');
    });
  }
}

/** A file's content as base64 text ('' when it can no longer be read, e.g. it was deleted). */
async function base64(file: File): Promise<string> {
  try {
    const bytes = new Uint8Array(await file.arrayBuffer());
    let s = '';
    for (let i = 0; i < bytes.length; i += 8192) s += String.fromCharCode(...bytes.subarray(i, i + 8192));
    return btoa(s);
  } catch {
    return '';
  }
}
