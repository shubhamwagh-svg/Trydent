import { PRIORITY_BADGE_CLS, typeName } from 'app/features/tasks/task-models';
import { ChangeDetectionStrategy, Component, HostListener, computed, DestroyRef, effect, inject, input, signal, untracked } from '@angular/core';
import { TaskNotifier, ToastKind } from '../../task-notifier';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Observable, Subject, Subscription, catchError, debounceTime, distinctUntilChanged, finalize, forkJoin, map, of, switchMap } from 'rxjs';
import { ContainerSearch, Found } from '../../container-search';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { slotLabel } from 'app/features/yard-map/yard-map.service';
import { EquipmentStore } from 'app/features/yard-map/components/equipment-master/equipment.store';
import { DateRangePickerComponent } from 'shared/components/molecules/date-picker/date-range-picker.component';
import { DropdownComponent } from 'shared/components/molecules/dropdown/dropdown.component';
import { TaskBoardComponent } from '../board/board.component';
import { PageHeaderComponent, TaskActionsComponent } from '../../dialogs/task-header';
import { PaginationComponent } from 'shared/components/molecules/pagination/pagination.component';
import { StatusBadgeComponent } from 'shared/components/atoms/status-badge/status-badge.component';
import { AssignDialogComponent, CancelDialogComponent } from '../../dialogs/task-dialogs';
import { TaskHistoryComponent } from '../../dialogs/task-history';
import { TranslatePipe } from 'shared/pipes';
import { LocalizationService } from 'app/core/services/localization.service';
import { PRIORITIES, STATUS_GROUPS, TStatus, TType, Task, TaskRef, TaskStore, apiError, areaOf, orderChain, taskLines } from '../../task-store';
import { TaskApi, TaskQuery, statusOut } from '../../task-api';
import { TaskPrefs } from '../../task-prefs';
import { rangeEndMs, rangeStartMs } from 'shared/utility/date-filter.util';

interface Filters {
  type: string;
  priority: string;
  status: string;
  operator: string;
  source: string;
  equipment: string;
  container: string;
  location: string;
  from: string; // yyyy-mm-dd
  to: string;
  sla: string;
  q: string; // live toolbar search
}
const EMPTY: Filters = { type: 'All', priority: 'All', status: 'All', operator: 'All', source: 'All', equipment: 'All', container: '', location: 'All', from: '', to: '', sla: 'All', q: '' };
/**
 * Filter choices = what the backend stores (TaskEnums.cs):
 * - Type: PICKUP (shown as Export), DROP (Import), REHANDLE, EMPTY. Nothing creates CASCADING; an old one counts as a Rehandle,
 *   as in the By Task Type chart.
 * - Status: four groups (STATUS_GROUPS). CANCELLED is never returned by GET /tasks; FAILED comes from the Error card.
 * - SLA: ON_TRACK, AT_RISK (due within the hour), OVERDUE. IN_TIME is never set; it would count as On Track.
 */
const TYPE_FILTER: Record<string, TType[]> = { Drop: ['Drop'], Pickup: ['Pickup', 'Export'], Rehandle: ['Rehandle'], Cascading: ['Cascading'], Empty: ['Empty'] };
const statusesOf = (f: string): TStatus[] => STATUS_GROUPS[f] ?? [f as TStatus];
const SLA_FILTER: Record<string, Task['sla'][]> = { 'On Track': ['On Track', 'In Time'], 'At Risk': ['At Risk'], Overdue: ['Overdue'] };
/** Start of a yyyy-mm-dd day in local time (new Date('yyyy-mm-dd') is midnight UTC, 05:30 in India). */
const dayStart = (d: string, plus = 0): number => { const [y, m, n] = d.split('-').map(Number); return new Date(y, m - 1, n + plus).getTime(); };

const PRIORITY_CLS: Record<string, string> = { High: 'bg-red-400 text-white', Medium: 'bg-amber-400 text-white', Low: 'bg-sky-400 text-white' };
const STATUS_CLS: Record<string, string> = {
  'In Progress': 'bg-sky-400 text-white', 'Arrived at Pickup': 'bg-indigo-400 text-white', 'Pickup Done': 'bg-teal-500 text-white', Assigned: 'bg-emerald-500 text-white', Waiting: 'bg-orange-400 text-white', 'On Hold': 'bg-yellow-300 text-slate-800',
  Review: 'bg-purple-500 text-white', Completed: 'bg-slate-400 text-white', Failed: 'bg-red-400 text-white', Unassigned: 'bg-slate-200 text-slate-700', Cancelled: 'bg-slate-300 text-slate-600',
};
/** Plain coloured text (no badge) for Priority and Status, like the Cascading column. */
const PRIORITY_TXT: Record<string, string> = { High: 'text-red-600', Medium: 'text-amber-600', Low: 'text-sky-600' };
const STATUS_TXT: Record<string, string> = {
  'In Progress': 'text-sky-600', 'Arrived at Pickup': 'text-indigo-600', 'Pickup Done': 'text-teal-600', Assigned: 'text-emerald-600', Waiting: 'text-orange-500', 'On Hold': 'text-yellow-600',
  Review: 'text-purple-600', Completed: 'text-slate-500', Failed: 'text-red-600', Unassigned: 'text-slate-600 dark:text-slate-300', Cancelled: 'text-slate-400',
};
const SLA_CLS: Record<string, string> = { 'On Track': 'bg-emerald-200 text-emerald-800', 'In Time': 'bg-emerald-200 text-emerald-800', 'At Risk': 'bg-amber-300 text-amber-900', Overdue: 'bg-red-400 text-white' };

const fmt = (ms: number) => (ms ? new Date(ms).toLocaleString('en-GB', { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit', hour12: false }).replace(',', '') : '—');

@Component({
  selector: 'app-task-list',
  standalone: true,
  imports: [FormsModule, RouterLink, TaskHistoryComponent, AssignDialogComponent, CancelDialogComponent, DropdownComponent, DateRangePickerComponent, PageHeaderComponent, TaskActionsComponent, TaskBoardComponent, PaginationComponent, StatusBadgeComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    `
      :host {
        display: block;
      }
      .lbl {
        display: block;
        margin-bottom: 4px;
        font-size: 12px;
        font-weight: 600;
        color: #334155;
      }
      .ctl {
        width: 100%;
        height: 36px;
        border: 1px solid #cbd5e1;
        border-radius: 8px;
        background-color: #fff;
        padding: 0 10px;
        font-size: 13px;
        color: #0f172a;
      }
      :host-context(.dark) .ctl,
      :host-context(.dark) .lbl {
        background-color: #111a2e;
        border-color: #334155;
        color: #e2e8f0;
      }
      .btn {
        height: 36px;
        border: 1px solid #cbd5e1;
        border-radius: 8px;
        background: #fff;
        padding: 0 14px;
        font-size: 13px;
        font-weight: 600;
        color: #0f172a;
        cursor: pointer;
      }
      :host-context(.dark) .btn {
        background: #111a2e;
        border-color: #334155;
        color: #e2e8f0;
      }
      .chip {
        display: inline-block;
        border-radius: 999px;
        padding: 1px 10px;
        font-size: 12px;
        font-weight: 600;
        white-space: nowrap;
      }
      .menu {
        position: absolute;
        right: 0;
        top: 40px;
        z-index: 30;
        min-width: 190px;
        border: 1px solid #e2e8f0;
        border-radius: 10px;
        background: #fff;
        padding: 4px;
        box-shadow: 0 10px 25px rgba(0, 0, 0, 0.12);
      }
      .menu.row-menu {
        position: fixed;
        right: auto;
        z-index: 50;
      }
      :host-context(.dark) .menu {
        background: #111a2e;
        border-color: #1e293b;
      }
      .menu button {
        display: block;
        width: 100%;
        border-radius: 6px;
        padding: 7px 10px;
        text-align: left;
        font-size: 13px;
        cursor: pointer;
      }
      .menu button:hover:not(:disabled) {
        background: #f1f5f9;
      }
      :host-context(.dark) .menu button:hover:not(:disabled) {
        background: #1e293b;
      }
      .menu button:disabled {
        opacity: 0.4;
        cursor: not-allowed;
      }
      .task-loading-bar {
        animation: taskLoading 1.1s ease-in-out infinite;
      }
      @keyframes taskLoading {
        from {
          transform: translateX(-100%);
        }
        to {
          transform: translateX(300%);
        }
      }
      th {
        white-space: nowrap;
      }
      table th,
      table td {
        border: 1px solid #e2e8f0;
      }
      :host-context(.dark) table th,
      :host-context(.dark) table td {
        border-color: #334155;
      }
    `,
  ],
  template: `
    <div class="flex flex-col gap-3" [class.task-page]="!embedded()" (click)="menu.set('')">

      <!-- Header -->
      @if (embedded()) {
        @if (showTitle()) {
        <header class="flex min-h-11 items-center justify-between gap-2">
          <h2 class="text-xl font-extrabold tracking-tight text-[#0f2851] dark:text-white">{{ 'TASKS.TASK_LIST' | translate }}</h2>
        </header>
        }
      } @else {
        <app-page-header [title]="(fixedStatus === 'Review' ? 'TASKS.REVIEW_TITLE' : 'TASKS.TASK_LIST_GRID_TITLE') | translate">
          <app-task-actions />
        </app-page-header>
      }

      <section class="t-card overflow-visible rounded-xl border border-slate-200 bg-white dark:border-slate-800 dark:bg-[#111a2e]">
        @if (loading()) {
          <div class="h-0.5 w-full overflow-hidden rounded-t-xl bg-brand/15" role="progressbar" data-task-loading [attr.aria-label]="'COMMON.LOADING' | translate">
            <div class="task-loading-bar h-full w-1/3 bg-brand"></div>
          </div>
        }
        <!-- Toolbar: search left; Active filter chips + Filters / Clear right (same as Gate Events) -->
        <div class="flex flex-wrap items-center justify-between gap-3 border-b border-slate-100 px-4 py-3 dark:border-slate-800">
          <div class="relative flex min-w-[260px] max-w-lg flex-1 items-center">
            <span class="material-icons-outlined pointer-events-none absolute left-3 text-base text-slate-400">search</span>
            <input type="text" [ngModel]="applied().q" (ngModelChange)="onSearch($event)" [placeholder]="'TASKS.SEARCH_LIST_PLACEHOLDER' | translate"
              class="h-9 w-full rounded-xl border border-slate-200 bg-slate-50/70 px-3 py-1.5 pl-9 pr-8 text-xs font-medium text-slate-800 outline-none transition-all focus:border-brand focus:bg-white focus:ring-2 focus:ring-brand/20 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200" />
            @if (applied().q) {<button type="button" class="absolute right-2.5 cursor-pointer text-xs text-slate-400 hover:text-slate-600" (click)="onSearch('')" [attr.aria-label]="'TASKS.CLEAR_SEARCH' | translate">✕</button>}
          </div>

          <div class="flex flex-wrap items-center gap-2" (click)="$event.stopPropagation()">
            @for (chip of activeChips(); track chip.key) {
              <button type="button" [attr.data-filter-chip]="chip.key" (click)="clearChip(chip.key)" [title]="'FILTER.CLEAR' | translate"
                class="flex h-9 cursor-pointer items-center gap-1.5 rounded-xl border border-brand/30 bg-brand/10 px-3 text-xs font-bold text-brand hover:bg-brand/15 dark:border-blue-500/40 dark:bg-blue-950/50 dark:text-blue-300">
                <span>{{ chip.label }}</span>
                <span aria-hidden="true">✕</span>
              </button>
            }
            @if (!fixedStatus) {
              <button type="button" data-completed-toggle (click)="toggleCompleted()" [attr.aria-pressed]="applied().status === 'Completed'"
                class="flex h-9 cursor-pointer items-center gap-1.5 rounded-xl border px-3 text-xs font-semibold transition-all"
                [class]="applied().status === 'Completed' ? 'border-emerald-600 bg-emerald-600 text-white shadow-sm' : 'border-emerald-200 bg-emerald-50 text-emerald-700 hover:bg-emerald-100 dark:border-emerald-900 dark:bg-emerald-950/40 dark:text-emerald-300'">
                <span class="material-icons-outlined text-base">task_alt</span>
                <span>{{ 'TASKS.STATUS_COMPLETED' | translate }}</span>
              </button>
            }
            <button type="button" (click)="filtersOpen.set(!showFilters())" [attr.aria-expanded]="showFilters()"
              class="flex h-9 cursor-pointer items-center gap-2 rounded-xl border px-3 text-xs font-semibold transition-all"
              [class]="showFilters() || activeFilterCount() > 0 ? 'border-brand bg-brand/10 text-brand' : 'border-slate-200 text-slate-600 dark:border-slate-700 dark:text-slate-300'">
              <svg class="h-4 w-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M22 3H2l8 9.46V19l4 2v-8.54L22 3z" /></svg>
              <span>{{ 'COMMON.FILTERS' | translate }}</span>
              @if (activeFilterCount() > 0) {<span class="rounded-full bg-brand px-1.5 text-[10px] font-bold text-white">{{ activeFilterCount() }}</span>}
              <svg class="h-3 w-3 transition-transform" [class.rotate-180]="showFilters()" viewBox="0 0 20 20" fill="currentColor"><path d="M5 7l5 6 5-6z" /></svg>
            </button>
            @if (activeFilterCount() > 0 || applied().q) {
              <button type="button" (click)="reset()" [title]="'FILTER.CLEAR_ALL' | translate" [attr.aria-label]="'FILTER.CLEAR_ALL' | translate"
                class="flex h-9 cursor-pointer items-center gap-1.5 rounded-xl border border-rose-200 bg-rose-50 px-3 text-xs font-semibold text-rose-700 hover:bg-rose-100">
                <svg class="h-3.5 w-3.5" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round"><path d="M18 6 6 18M6 6l12 12" /></svg>
                <span>{{ 'COMMON.CLEAR' | translate }}</span>
              </button>
            }
          </div>
        </div>

        <!-- Collapsible filter panel (existing task filter fields) -->
        @if (showFilters()) {
          <div class="border-b border-slate-100 bg-slate-50/60 px-4 py-4 dark:border-slate-800 dark:bg-[#0f172a]">
            <div class="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
              @for (f of selects(); track f.key) {
                <div>
                  <label class="mb-1 block text-[11px] font-bold uppercase tracking-wider text-slate-500">{{ f.label }}</label>
                  <app-dropdown [options]="f.options" [value]="draft()[f.key]" (valueChange)="setDraft(f.key, $event)" [fullWidth]="true" size="sm" />
                </div>
              }
              <div>
                <label class="mb-1 block text-[11px] font-bold uppercase tracking-wider text-slate-500">{{ 'TABLE.CONTAINER_NO' | translate }}</label>
                <div class="relative">
                  <input type="text" [placeholder]="'TASKS.SEARCH_CONTAINER' | translate" autocomplete="off" [ngModel]="draft().container"
                    (ngModelChange)="onContainerType($event)" (focus)="cOpen.set(true)" (blur)="closeSuggestions()" (keydown.enter)="cOpen.set(false); search()"
                    class="h-9 w-full rounded-xl border border-slate-200 bg-white px-3 text-xs font-medium outline-none focus:border-brand focus:ring-2 focus:ring-brand/20 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200" />
                  @if (cOpen() && draft().container.trim() && cHits().length) {
                    <ul class="absolute left-0 right-0 top-10 z-40 max-h-60 overflow-y-auto rounded-xl border border-slate-200 bg-white py-1 shadow-xl dark:border-slate-700 dark:bg-[#111a2e]" role="listbox">
                      @for (h of cHits(); track h.no) {
                        <li role="option" tabindex="0" class="flex cursor-pointer items-center justify-between gap-2 px-3 py-1.5 text-xs hover:bg-slate-50 dark:hover:bg-slate-800" (mousedown)="pickContainer(h.no)">
                          <span><b>{{ h.no }}</b><span class="ml-1.5 text-slate-500">{{ h.sizeType }}</span></span>
                          <span class="rounded-full px-1.5 text-[10px] font-bold" [class]="h.gate ? 'bg-emerald-100 text-emerald-800' : 'bg-sky-100 text-sky-800'">{{ h.gate?.status || ('TASKS.YARD' | translate) }}</span>
                        </li>
                      }
                    </ul>
                  }
                </div>
              </div>
              <div>
                <label class="mb-1 block text-[11px] font-bold uppercase tracking-wider text-slate-500">{{ 'TASKS.DUE_TIME' | translate }}</label>
                <app-date-range-picker [from]="draft().from" [to]="draft().to" (fromChange)="setDraft('from', $event)" (toChange)="setDraft('to', $event)" />
              </div>
            </div>
            <div class="mt-4 flex justify-end gap-2">
              <button type="button" (click)="reset()" class="h-9 cursor-pointer rounded-xl border border-slate-200 bg-white px-4 text-xs font-semibold text-slate-600 hover:bg-slate-50">{{ 'COMMON.RESET' | translate }}</button>
              <button type="button" (click)="search()" class="h-9 cursor-pointer rounded-xl bg-brand px-4 text-xs font-bold text-white hover:bg-brand-dark">{{ 'COMMON.APPLY' | translate }}</button>
            </div>
          </div>
        }

        @if (view() === 'list') {
        <div class="overflow-x-auto">
          <table class="w-full text-left text-[13px] text-slate-800 dark:text-slate-200">
            <thead class="bg-slate-100 text-[13px] font-bold text-[#0f2851] dark:bg-slate-800/60 dark:text-slate-100">
              <tr>
                @if (fixedStatus === 'Review') {<th class="px-3 py-3">{{ 'TASKS.STATUS_REVIEW' | translate }}</th>}
                <th class="px-3 py-3">{{ 'TASKS.TASK_ID' | translate }}</th><th class="px-2 py-3">{{ 'TASKS.CASCADING' | translate }}</th>@if (shows('type')) {<th class="px-2 py-3">{{ 'TABLE.TYPE' | translate }}</th>}@if (shows('priority')) {<th class="px-2 py-3">{{ 'TABLE.PRIORITY' | translate }}</th>}@if (shows('status')) {<th class="px-2 py-3">{{ 'TABLE.STATUS' | translate }}</th>}
                @if (shows('container')) {<th class="px-2 py-3">{{ 'TABLE.CONTAINER_NO' | translate }}</th>}@if (shows('source')) {<th class="px-2 py-3">{{ 'TASKS.SOURCE' | translate }}</th>}@if (shows('dest')) {<th class="px-2 py-3">{{ 'TASKS.DESTINATION' | translate }}</th>}@if (shows('equipment')) {<th class="px-2 py-3">{{ 'TABLE.EQUIPMENT' | translate }}</th>}
                @if (shows('operator')) {<th class="px-2 py-3">{{ 'TABLE.OPERATOR' | translate }}</th>}@if (shows('due')) {<th class="px-2 py-3">{{ 'TASKS.DUE_TIME' | translate }}</th>}@if (shows('sla')) {<th class="px-2 py-3">{{ 'TABLE.SLA' | translate }}</th>}@if (shows('created')) {<th class="px-2 py-3">{{ 'COMMON.CREATED' | translate }}</th>}@if (shows('updated')) {<th class="px-2 py-3">{{ 'COMMON.UPDATED' | translate }}</th>}@if (shows('actions')) {<th class="px-2 py-3 text-center">{{ 'COMMON.ACTIONS' | translate }}</th>}
              </tr>
            </thead>
            <tbody>
              @for (l of lines(); track l.t.id) {
                @let t = l.t;
                <!-- A cascading task shows its Main task only; a click opens it with its Sub tasks -->
                <tr class="cursor-pointer" [class]="hoverGroup() === l.gi ? 'bg-sky-50 dark:bg-sky-950/40' : l.gi % 2 ? 'bg-slate-50 dark:bg-slate-800/30' : 'bg-white dark:bg-transparent'"
                  (mouseenter)="hoverGroup.set(l.gi)" (mouseleave)="hoverGroup.set(-1)" (click)="viewTask(t)">
                  <!-- Review tab: the supervisor confirms the drop the yard has not reported -->
                  @if (fixedStatus === 'Review') {<td class="px-3 py-2.5 whitespace-nowrap" (click)="$event.stopPropagation()">@if (t.status === 'Review') {<button type="button" class="btn !bg-emerald-600 !text-white disabled:cursor-wait disabled:opacity-60" [disabled]="completing() === t.id" (click)="markCompleted(t)">{{ 'TASKS.MARK_COMPLETED' | translate }}</button>}</td>}
                  <td class="px-3 py-2.5"><a [routerLink]="['/tasks', t.id]" (click)="$event.stopPropagation()" class="font-medium text-blue-700 hover:underline dark:text-sky-400">{{ t.id }}</a></td>
                  <td class="whitespace-nowrap px-2 py-2.5 font-semibold" [class]="l.role ? 'text-violet-600' : 'text-slate-400'">@if (l.role) {{{ 'TASKS.MAIN' | translate }} <span class="ml-1 rounded-full bg-amber-100 px-2 py-0.5 text-[11px] text-amber-800">{{ 'TASKS.PLUS_SUB' | translate: { count: l.ids.length - 1 } }}</span>} @else {—}</td>
                  @if (shows('type')) {<td class="px-2 py-2.5">{{ typeName(t.type) }}</td>}
                  @if (shows('priority')) {<td class="px-2 py-2.5 whitespace-nowrap"><span [class]="pBadge[t.priority]">{{ priorityKey(t.priority) | translate }}</span></td>}
                  @if (shows('status')) {<td class="px-2 py-2.5 whitespace-nowrap"><app-status-badge [status]="t.status" [label]="statusKey(t.status) | translate" /></td>}
                  @if (shows('container')) {<td class="px-2 py-2.5">{{ t.container }}</td>}
                  @if (shows('source')) {<td class="px-2 py-2.5">{{ slot(t.source, t.containerSize) }}</td>}
                  @if (shows('dest')) {<td class="px-2 py-2.5">{{ slot(t.dest, t.containerSize) || '—' }}</td>}
                  @if (shows('equipment')) {<td class="px-2 py-2.5">{{ t.equipment }}</td>}
                  @if (shows('operator')) {<td class="px-2 py-2.5">{{ l.op }}</td>}
                  @if (shows('due')) {<td class="px-2 py-2.5 whitespace-nowrap">{{ fmt(t.due) }}</td>}
                  @if (shows('sla')) {<td class="px-2 py-2.5"><span class="chip" [class]="slaCls[t.sla]">{{ slaKey(t.sla) | translate }}</span></td>}
                  @if (shows('created')) {<td class="px-2 py-2.5 whitespace-nowrap">{{ fmt(t.created) }}</td>}
                  @if (shows('updated')) {<td class="px-2 py-2.5 whitespace-nowrap">{{ fmt(t.updated ?? t.created) }}</td>}
                  @if (shows('actions')) {
                  <td class="relative px-2 py-2.5 text-center" (click)="$event.stopPropagation()">
                    <button class="rounded p-1 hover:bg-slate-200 dark:hover:bg-slate-700" (click)="toggleRowMenu('row-' + t.id, $event)" [attr.aria-label]="'COMMON.ROW_ACTIONS' | translate"><span class="material-icons text-lg">more_vert</span></button>
                    @if (menu() === 'row-' + t.id) {
                      <div class="menu row-menu" [style.top.px]="rowPos().top" [style.left.px]="rowPos().left">
                        <button (click)="viewTask(t)">{{ 'COMMON.VIEW_DETAILS' | translate }}</button>
                        <button (click)="openHistory(t)">{{ 'TASKS.VIEW_HISTORY' | translate }}</button>
                        <button (click)="openAssign(l.ids)">{{ (l.op === 'Unassigned' ? (l.ids.length > 1 ? 'TASKS.ASSIGN_WHOLE_CASCADE' : 'TASKS.ASSIGN') : (l.ids.length > 1 ? 'TASKS.REASSIGN_WHOLE_CASCADE' : 'TASKS.REASSIGN')) | translate }}</button>
                        <button [disabled]="t.status === 'Completed'" (click)="cancelTasks(openIds(t))">{{ 'TASKS.CANCEL_TASK' | translate }}</button>
                      </div>
                    }
                  </td>
                  }
                </tr>
              } @empty {
                <tr><td colspan="20" class="py-12 text-center text-slate-500">{{ 'TASKS.NO_TASKS_MATCH' | translate }}</td></tr>
              }
            </tbody>
          </table>
        </div>

        <!-- Same pager as Gate Events: GET /tasks?page=N&pageSize=10 first; a new Rows per page asks again from page 1 -->
        <app-pagination [totalItems]="total()" [currentPage]="page()" [pageSize]="pageSize()" [pageSizeOptions]="sizes"
          [itemLabel]="'TASKS.ITEMS_LABEL' | translate" (pageChange)="go($event)" (pageSizeChange)="setSize($event)" />
        } @else {
          <div class="p-4"><app-task-board [tasks]="filtered()" /></div>
        }
      </section>

      @if (historyOf()) {
        <app-task-history [container]="historyOf()" (closed)="historyOf.set('')" />
      }

      <!-- Screen 11 dialogs -->
      @if (assignIds().length) {
        <div class="fixed inset-0 z-[1000] flex items-center justify-center bg-slate-900/40 backdrop-blur-sm" (click)="assignIds.set([])">
          <div (click)="$event.stopPropagation()" class="w-full max-w-md">
            <app-assign-dialog [count]="assignIds().length > 1 ? assignIds().length : 0" [initial]="assignIds().length === 1 ? opOf(assignIds()[0]) : ''" (confirmed)="confirmAssign($event)" (closed)="assignIds.set([])" />
          </div>
        </div>
      }
      @if (cancelIds().length) {
        <div class="fixed inset-0 z-[1000] flex items-center justify-center bg-slate-900/40 backdrop-blur-sm" (click)="cancelIds.set([])">
          <div (click)="$event.stopPropagation()" class="w-full max-w-md">
            <app-cancel-dialog [count]="cancelIds().length" (confirmed)="confirmCancel()" (closed)="cancelIds.set([])" />
          </div>
        </div>
      }
    </div>
  `,
})
export class TaskListComponent {
  readonly typeName = typeName;
  readonly slot = slotLabel;
  private readonly notifier = inject(TaskNotifier);
  private readonly store = inject(TaskStore);
  private readonly i18n = inject(LocalizationService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly containers = inject(ContainerSearch);

  private readonly ref = inject(TaskRef);
  readonly operators = this.ref.operators;
  readonly sizes = [10, 15, 50, 100];
  private readonly prefs = inject(TaskPrefs);
  shows = (k: string) => this.prefs.shows('columns', k);
  /** Dropdown filter fields (existing task filters), rendered in the Gate-Events-style panel. */
  private readonly registered = inject(EquipmentStore);
  /** Tasks already loaded (reading store.latest() here would load every task just to open the filters). */
  private readonly loaded = computed(() => [...this.store.everyTask(), ...this.rows()]);
  /** `first`, then the lists' own values and any other one a loaded task has (e.g. an operator since removed). */
  private merge(first: string[], known: string[], used: string[]): string[] {
    const rest = [...new Set([...known, ...used])].filter((v) => v && !first.includes(v));
    return [...first, ...rest.sort((a, b) => a.localeCompare(b, undefined, { numeric: true }))];
  }
  private readonly equipmentIds = computed(() => this.merge(['Unassigned'], this.registered.registered().map((m) => m.id), this.loaded().map((t) => t.equipment)));
  private readonly operatorNames = computed(() => this.merge(['Unassigned'], this.ref.operators(), this.loaded().map((t) => t.operator)));
  /** The yard's blocks, the gate, and other places tasks use (temporary areas...). */
  private readonly areas = computed(() => {
    const blocks = this.ref.blocks();
    const all = [...blocks, ...this.merge(['GATE'], [], this.loaded().flatMap((t) => [areaOf(t.source), areaOf(t.dest)])).filter((a) => !blocks.includes(a))];
    return all.map((a) => ({ value: a, label: a === 'GATE' ? this.i18n.translate('TASKS.GATE') : blocks.includes(a) || /^[A-Z]$/.test(a) ? `${this.i18n.translate('YARD.BLOCK')} ${a}` : a })).sort((a, b) => Number(!blocks.includes(a.value)) - Number(!blocks.includes(b.value)));
  });
  /** Review tab (route data): the list holds this status only, and the Status filter is not offered. '' = every task. */
  readonly fixedStatus: string = this.route.snapshot.data['status'] ?? '';
  private readonly blank: Filters = { ...EMPTY, status: this.fixedStatus || 'All' };
  readonly selects = computed<{ key: keyof Filters; label: string; options: { value: string; label: string }[] }[]>(() => [
    { key: 'type', label: this.i18n.translate('TASKS.TASK_TYPE'), options: this.opts(Object.keys(TYPE_FILTER)) },
    { key: 'priority', label: this.i18n.translate('COMMON.PRIORITY'), options: this.opts(PRIORITIES, (v) => this.i18n.translate(this.priorityKey(v))) },
    { key: 'status', label: this.i18n.translate('COMMON.STATUS'), options: this.opts([...new Set([...Object.keys(STATUS_GROUPS), this.applied().status])].filter((s) => s !== 'All'), (v) => this.i18n.translate(this.statusKey(v))) },
    { key: 'operator', label: this.i18n.translate('TASKS.ASSIGNED_OPERATOR'), options: this.opts(this.operatorNames(), (v) => v === 'Unassigned' ? this.i18n.translate('TASKS.UNASSIGNED') : v) },
    { key: 'source', label: this.i18n.translate('TASKS.SOURCE'), options: [{ value: 'All', label: this.i18n.translate('COMMON.ALL') }, ...this.areas()] },
    { key: 'equipment', label: this.i18n.translate('TABLE.EQUIPMENT'), options: this.opts(this.equipmentIds(), (v) => v === 'Unassigned' ? this.i18n.translate('TASKS.UNASSIGNED') : v) },
    { key: 'location', label: this.i18n.translate('TASKS.SOURCE_OR_DEST'), options: [{ value: 'All', label: this.i18n.translate('COMMON.ALL') }, ...this.areas()] },
    { key: 'sla', label: this.i18n.translate('TABLE.SLA'), options: this.opts(Object.keys(SLA_FILTER), (v) => this.i18n.translate(this.slaKey(v))) },
  ].filter((x) => x.key !== 'status' || !this.fixedStatus) as { key: keyof Filters; label: string; options: { value: string; label: string }[] }[]);
  readonly pCls = PRIORITY_CLS;
  readonly pBadge = PRIORITY_BADGE_CLS;
  readonly stCls = STATUS_CLS;
  readonly pTxt = PRIORITY_TXT;
  readonly stTxt = STATUS_TXT;
  readonly slaCls = SLA_CLS;
  readonly fmt = fmt;

  readonly embedded = input(false);
  /** Embedded: its own "Task List" heading; off when the page header already says it (Workbench with visuals hidden). */
  readonly showTitle = input(true);
  readonly view = signal<'list' | 'board'>(this.route.snapshot.data['view'] ?? 'list');
  readonly filtersOpen = signal(false);
  readonly showFilters = computed(() => this.filtersOpen()); // never auto-expands; only the Filters button opens it
  readonly draft = signal<Filters>({ ...this.blank });
  readonly applied = signal<Filters>({ ...this.blank });
  readonly page = signal(1);
  readonly pageSize = signal(10);
  readonly selected = signal<Set<string>>(new Set());
  readonly menu = signal('');
  readonly assignIds = signal<string[]>([]);
  readonly cancelIds = signal<string[]>([]);
  /** Container whose task history drawer is open ('' = closed). */
  readonly historyOf = signal('');
  openHistory(t: Task): void {
    this.menu.set('');
    this.historyOf.set(t.container);
  }

  readonly filtered = computed(() => {
    const f = this.applied();
    const c = f.container.trim().toLowerCase();
    const q = f.q.trim().toLowerCase();
    const from = (f.from ? rangeStartMs(f.from) : undefined) ?? 0;
    const to = (f.to ? rangeEndMs(f.to) : undefined) ?? Infinity;
    return this.store.latest().filter(
      (t) =>
        (f.type === 'All' || (TYPE_FILTER[f.type] ?? [f.type]).includes(t.type)) &&
        (f.priority === 'All' || t.priority === f.priority) &&
        (f.status === 'All' || statusesOf(f.status).includes(t.status)) &&
        (f.operator === 'All' || t.operator === f.operator) &&
        (f.source === 'All' || areaOf(t.source) === f.source) &&
        (f.equipment === 'All' || t.equipment === f.equipment) &&
        (!c || t.container.toLowerCase().includes(c)) &&
        (!q || t.container.toLowerCase().includes(q) || t.id.toLowerCase().includes(q) || t.operator.toLowerCase().includes(q)) &&
        (f.location === 'All' || areaOf(t.source) === f.location || areaOf(t.dest) === f.location) &&
        ((!f.from && !f.to) || (t.due > 0 && t.due >= from && t.due <= to)) && // a task without a due time has no place in a range
        (f.sla === 'All' || (SLA_FILTER[f.sla] ?? []).includes(t.sla)),
    );
  });
  /**
   * List view: the table asks the server for one page (GET /tasks?view=latest&page=N&pageSize=10), filters included,
   * instead of loading every task. Only the board and Equipment = Unassigned (no such API filter) use the full list.
   */
  readonly serverMode = computed(() => this.view() === 'list' && this.applied().equipment !== 'Unassigned');
  private readonly api = inject(TaskApi);
  private readonly serverRows = signal<Task[]>([]);
  private readonly serverTotal = signal(0);
  readonly loading = signal(false);
  private readonly tick = signal(0);
  private pageSub?: Subscription;
  private readonly loadPage = effect(() => {
    this.store.changed();
    if (!this.serverMode()) return untracked(() => this.store.freshen());
    const f = this.applied();
    const [page, size] = [this.page(), this.pageSize()];
    this.tick();
    untracked(() => {
      this.pageSub?.unsubscribe();
      this.loading.set(true);
      this.pageSub = this.readPage(f, page, size).pipe(
        switchMap((r) => (this.fixedStatus ? of(r) : this.withMains(r.items).pipe(map((items) => ({ ...r, items }))))),
        finalize(() => this.loading.set(false)),
      ).subscribe({
        next: (r) => (this.serverRows.set(r.items), this.serverTotal.set(r.total || r.items.length)),
        error: (e) => this.say(apiError(e, this.i18n.translate('TASKS.UNABLE_TO_LOAD_TASKS')), 'error'),
      });
    });
  });
  /**
   * One page for the filters. The API takes one status per call: for In Progress the first rows of each of its statuses
   * are read (as many as reach this page) and joined, last changed first.
   */
  private readPage(f: Filters, page: number, size: number): Observable<{ items: Task[]; total: number }> {
    const q = this.queryOf(f);
    const statuses = f.status === 'All' ? [undefined] : statusesOf(f.status).map(statusOut);
    if (statuses.length === 1) return this.api.listPage({ ...q, status: statuses[0], page, pageSize: size });
    const need = page * size;
    const per = Math.min(need, 100); // the server's largest page
    const calls = statuses.flatMap((status) => Array.from({ length: Math.ceil(need / per) }, (_, i) => this.api.listPage({ ...q, status, page: i + 1, pageSize: per }).pipe(map((r) => ({ ...r, first: !i })))));
    return forkJoin(calls).pipe(map((l) => ({
      items: l.flatMap((r) => r.items).sort((a, b) => (b.updated ?? b.created ?? 0) - (a.updated ?? a.created ?? 0)).slice(need - size, need),
      total: l.reduce((n, r) => n + (r.first ? r.total : 0), 0),
    })));
  }
  readonly total = computed(() => (this.serverMode() ? this.serverTotal() : this.filtered().length));
  readonly pageCount = computed(() => Math.max(1, Math.ceil(this.total() / this.pageSize())));
  readonly rows = computed(() => (this.serverMode() ? this.serverRows() : this.filtered().slice((this.page() - 1) * this.pageSize(), this.page() * this.pageSize())));
  /**
   * Table lines: a cascading task shows as its Main task only (its Sub tasks are on the Main task's own page). `gi` is the
   * row's number, for the alternating colour and the hover.
   */
  readonly lines = computed(() =>
    // Server-paged list: the rows bring their own Sub tasks (reading store.tasks() would load every task, 100 per call).
    taskLines(this.fixedStatus ? this.onlyFixed(this.rows()) : this.rows(), this.serverMode() ? [] : this.store.tasks())
      .filter((l) => l.role !== 'Sub')
      .map((l, gi) => ({ ...l, gi })),
  );
  /** A cascading task is cancelled as a whole: its Sub tasks are not in the list to cancel one by one. */
  openIds(t: Task): string[] {
    const open = [t, ...(t.subTasks ?? [])].filter((x) => !['Completed', 'Cancelled'].includes(x.status)).map((x) => x.id);
    return open.length ? open : [t.id];
  }
  /**
   * The server also lists Sub tasks as rows of their own. One whose Main task is not on this page (another page, or the
   * filter matches only the Sub task) is replaced by its Main task, shown once.
   * ponytail: such a page can have fewer rows than its size and a Main task can show on two pages; gone once GET /tasks
   * returns Main tasks only.
   */
  private withMains(rows: Task[]): Observable<Task[]> {
    const onPage = new Set(rows.flatMap((t) => t.subTasks?.map((s) => s.id) ?? []));
    const alone = rows.filter((t) => t.groupId && !t.subTasks?.length && !onPage.has(t.id));
    if (!alone.length) return of(rows);
    const groups = [...new Set(alone.map((t) => t.groupId!))];
    return forkJoin(groups.map((g) => this.api.group(g).pipe(
      switchMap((l) => { const main = orderChain(l).at(-1); return main && l.length > 1 && !alone.some((t) => t.id === main.id) ? this.api.getTask(main.id) : of(undefined); }),
      catchError(() => of(undefined)),
    ))).pipe(map((mains) => {
      const swap = new Map(groups.map((g, i) => [g, mains[i]]));
      const out = rows.map((t) => { const m = alone.includes(t) ? swap.get(t.groupId!) : undefined; return m?.subTasks?.length && m.status !== 'Cancelled' ? m : t; });
      return [...new Map(out.map((t) => [t.id, t])).values()];
    }));
  }
  /** Review tab: only the tasks in review themselves, not the other steps of their cascading task. */
  private onlyFixed(rows: Task[]): Task[] {
    const hits = rows.flatMap((t) => [t, ...(t.subTasks ?? [])]).filter((t) => t.status === this.fixedStatus);
    return [...new Map(hits.map((t) => [t.id, { ...t, subTasks: undefined }])).values()];
  }
  /** Task (gi) under the mouse: all its rows are highlighted together. */
  readonly hoverGroup = signal(-1);
  readonly allOnPageSelected = computed(() => this.rows().length > 0 && this.rows().every((t) => this.selected().has(t.id)));
  readonly selectedIds = computed(() => [...this.selected()]);

  constructor() {
    inject(DestroyRef).onDestroy(() => this.pageSub?.unsubscribe());
    // Loaded once when opened; no timed re-checks. A task event from the backend (SignalR) reloads the page on screen only.
    this.store.watchLive('paged').pipe(takeUntilDestroyed(inject(DestroyRef))).subscribe();
    this.cTyped
      .pipe(debounceTime(250), distinctUntilChanged(), switchMap((q) => this.containers.search(q)), takeUntilDestroyed(inject(DestroyRef)))
      .subscribe((hits) => this.cHits.set(hits));
    // Drill-down links from the workbench: ?status=&type=&priority=&sla=&q=
    this.route.queryParamMap.pipe(takeUntilDestroyed(inject(DestroyRef))).subscribe((q) => {
      const f = { ...this.blank };
      if (!this.fixedStatus && q.get('status') && q.get('status') !== 'All') f.status = q.get('status')!;
      if (q.get('type')) f.type = q.get('type')!;
      if (q.get('priority')) f.priority = q.get('priority')!;
      if (q.get('sla')) f.sla = q.get('sla')!;
      if (q.get('q')) f.q = q.get('q')!;
      this.draft.set(f);
      this.applied.set({ ...f });
      this.page.set(1);
    });
  }

  @HostListener('document:keydown.escape') onEsc(): void {
    this.menu.set('');
    this.assignIds.set([]);
  }

  private opts(list: string[], labelFn?: (v: string) => string): { value: string; label: string }[] {
    return [{ value: 'All', label: this.i18n.translate('COMMON.ALL') }, ...list.map((v) => ({ value: v, label: labelFn ? labelFn(v) : typeName(v) }))];
  }

  priorityKey(priority: string): string {
    switch (priority) {
      case 'High': return 'COMMON.HIGH';
      case 'Medium': return 'COMMON.MEDIUM';
      case 'Low': return 'COMMON.LOW';
      default: return priority;
    }
  }

  statusKey(status: string): string {
    switch (status) {
      case 'Unassigned': return 'TASKS.STATUS_UNASSIGNED';
      case 'Assigned': return 'TASKS.STATUS_ASSIGNED';
      case 'In Progress': return 'TASKS.STATUS_IN_PROGRESS';
      case 'Arrived at Pickup': return 'TASKS.STATUS_ARRIVED_PICKUP';
      case 'Pickup Done': return 'TASKS.STATUS_PICKUP_DONE';
      case 'Waiting': return 'TASKS.STATUS_WAITING';
      case 'On Hold': return 'TASKS.STATUS_ON_HOLD';
      case 'Review': return 'TASKS.STATUS_REVIEW';
      case 'Completed': return 'TASKS.STATUS_COMPLETED';
      case 'Failed': return 'TASKS.STATUS_FAILED';
      case 'Cancelled': return 'TASKS.STATUS_CANCELLED';
      default: return status;
    }
  }

  slaKey(sla: string): string {
    switch (sla) {
      case 'On Time': return 'TASKS.SLA_ON_TIME';
      case 'On Track': return 'TASKS.ON_TRACK';
      case 'In Time': return 'TASKS.SLA_IN_TIME';
      case 'At Risk': return 'TASKS.SLA_AT_RISK';
      case 'Overdue': return 'TASKS.SLA_OVERDUE';
      default: return sla;
    }
  }
  readonly cOpen = signal(false);
  readonly cHits = signal<Found[]>([]);
  private readonly cTyped = new Subject<string>();
  onContainerType(v: string): void {
    this.setDraft('container', v);
    this.cOpen.set(true);
    this.cTyped.next(v);
  }
  pickContainer(no: string): void {
    this.setDraft('container', no);
    this.cOpen.set(false);
  }
  closeSuggestions(): void {
    setTimeout(() => this.cOpen.set(false), 120);
  }
  setDraft(key: keyof Filters, value: string): void {
    this.draft.update((d) => ({ ...d, [key]: value }));
  }
  onSearch(q: string): void {
    this.applied.update((f) => ({ ...f, q }));
    this.page.set(1);
  }
  /** Active filter chips rendered in the toolbar (matching Gate Events). */
  readonly activeChips = computed<{ key: string; label: string }[]>(() => {
    const f = this.applied();
    const chips: { key: string; label: string }[] = [];
    if (f.status !== this.blank.status && f.status !== 'All') chips.push({ key: 'status', label: `${this.i18n.translate('COMMON.STATUS')}: ${this.i18n.translate(this.statusKey(f.status))}` });
    if (f.type !== 'All') chips.push({ key: 'type', label: `${this.i18n.translate('TABLE.TYPE')}: ${typeName(f.type)}` });
    if (f.priority !== 'All') chips.push({ key: 'priority', label: `${this.i18n.translate('COMMON.PRIORITY')}: ${this.i18n.translate(this.priorityKey(f.priority))}` });
    if (f.sla !== 'All') chips.push({ key: 'sla', label: `${this.i18n.translate('TABLE.SLA')}: ${this.i18n.translate(this.slaKey(f.sla))}` });
    if (f.operator !== 'All') chips.push({ key: 'operator', label: `${this.i18n.translate('TABLE.OPERATOR')}: ${f.operator}` });
    if (f.equipment !== 'All') chips.push({ key: 'equipment', label: `${this.i18n.translate('TABLE.EQUIPMENT')}: ${f.equipment}` });
    if (f.source !== 'All') chips.push({ key: 'source', label: `${this.i18n.translate('TASKS.SOURCE')}: ${f.source}` });
    if (f.location !== 'All') chips.push({ key: 'location', label: `${this.i18n.translate('TASKS.SOURCE_OR_DEST')}: ${f.location}` });
    if (f.container.trim()) chips.push({ key: 'container', label: `${this.i18n.translate('TABLE.CONTAINER_NO')}: ${f.container.trim()}` });
    if (f.from || f.to) chips.push({ key: 'due', label: `${this.i18n.translate('TASKS.DUE_TIME')}: ${f.from || '…'} → ${f.to || '…'}` });
    return chips;
  });

  toggleCompleted(): void {
    const nextStatus = this.applied().status === 'Completed' ? 'All' : 'Completed';
    this.draft.update((d) => ({ ...d, status: nextStatus }));
    this.applied.update((f) => ({ ...f, status: nextStatus }));
    this.page.set(1);
    if (this.embedded()) {
      void this.router.navigate([], { queryParams: { status: nextStatus === 'All' ? null : nextStatus }, queryParamsHandling: 'merge' });
    }
  }

  clearChip(key: string): void {
    const next = { ...this.applied() };
    if (key === 'due') {
      next.from = '';
      next.to = '';
    } else if (key === 'container') {
      next.container = '';
    } else if (key in next) {
      (next as any)[key] = key === 'status' ? this.blank.status : 'All';
    }
    this.draft.set({ ...next });
    this.applied.set(next);
    this.page.set(1);
    if (this.embedded() && ['status', 'type', 'priority', 'sla'].includes(key)) {
      const qp: Record<string, string | null> = { [key]: null };
      void this.router.navigate([], { queryParams: qp, queryParamsHandling: 'merge' });
    }
  }

  /** Number of panel filters applied (search box not counted). */
  readonly activeFilterCount = computed(() => {
    const f = this.applied();
    return (
      (['type', 'priority', 'status', 'operator', 'source', 'equipment', 'location', 'sla'] as const).filter((k) => f[k] !== this.blank[k]).length +
      (f.container.trim() ? 1 : 0) +
      (f.from || f.to ? 1 : 0)
    );
  });

  toggleMenu(name: string): void {
    this.menu.set(this.menu() === name ? '' : name);
  }
  readonly rowPos = signal({ top: 0, left: 0 });
  /** Row menu is fixed-positioned so the table's scroll area never clips it; opens upward near the bottom of the screen. */
  toggleRowMenu(name: string, e: Event): void {
    const r = (e.currentTarget as HTMLElement).getBoundingClientRect();
    const want = { top: r.bottom + 170 > window.innerHeight ? r.top - 4 - 150 : r.bottom + 4, left: Math.max(8, r.right - 190) };
    // A transformed/filtered ancestor becomes the containing block of `fixed`: make the position relative to it.
    for (let a = (e.currentTarget as HTMLElement).parentElement; a; a = a.parentElement) {
      const s = getComputedStyle(a);
      if (s.transform !== 'none' || s.filter !== 'none' || s.perspective !== 'none' || /transform|filter|perspective/.test(s.willChange) || /paint|layout/.test(s.contain)) {
        const b = a.getBoundingClientRect();
        want.top -= b.top + a.clientTop;
        want.left -= b.left + a.clientLeft;
        break;
      }
    }
    this.rowPos.set(want);
    this.toggleMenu(name);
  }
  search(): void {
    this.applied.set({ ...this.draft() });
    this.page.set(1);
    this.selected.set(new Set());
  }
  reset(): void {
    this.draft.set({ ...this.blank });
    this.search();
    if (this.embedded()) {
      void this.router.navigate([], { queryParams: {} });
    }
  }
  go(p: number): void {
    this.page.set(Math.min(Math.max(p, 1), this.pageCount()));
  }
  setSize(n: number): void {
    this.pageSize.set(n);
    this.page.set(1);
  }
  toggle(id: string): void {
    const s = new Set(this.selected());
    s.has(id) ? s.delete(id) : s.add(id);
    this.selected.set(s);
  }
  toggleAll(checked: boolean): void {
    const s = new Set(this.selected());
    this.rows().forEach((t) => (checked ? s.add(t.id) : s.delete(t.id)));
    this.selected.set(s);
  }

  /** Task being completed from the Review tab ('' = none). */
  readonly completing = signal('');
  markCompleted(t: Task): void {
    if (this.completing()) return;
    this.completing.set(t.id);
    this.store.complete(t.id).pipe(finalize(() => this.completing.set(''))).subscribe({
      next: () => this.say(this.i18n.translate('TASKS.TASK_MARKED_COMPLETED', { id: t.id })),
      error: (e) => this.say(apiError(e), 'error'),
    });
  }

  openAssign(ids: string[]): void {
    this.menu.set('');
    this.assignIds.set(ids);
  }
  opOf(id: string): string {
    return (this.rows().find((t) => t.id === id) ?? this.store.everyTask().find((t) => t.id === id))?.operator ?? '';
  }
  confirmAssign(operator: string): void {
    const ids = this.assignIds();
    this.store.assign(ids, operator).subscribe({
      next: () => this.say(this.i18n.translate(ids.length > 1 ? 'TASKS.TASKS_ASSIGNED_TO' : 'TASKS.TASK_ASSIGNED_TO', { count: ids.length, operator })),
      error: (err) => this.say(apiError(err, this.i18n.translate('TASKS.ASSIGN_FAILED')), 'error'),
    });
    this.assignIds.set([]);
    this.selected.set(new Set());
  }
  bulkPriority(p: Task['priority']): void {
    const n = this.selected().size;
    this.store.update(this.selectedIds(), { priority: p }).subscribe({
      next: () => this.say(this.i18n.translate('TASKS.TASKS_PRIORITY_SET', { count: n, priority: this.i18n.translate(this.priorityKey(p)) })),
      error: (err) => this.say(apiError(err, this.i18n.translate('TASKS.PRIORITY_FAILED')), 'error'),
    });
    this.selected.set(new Set());
  }
  cancelTasks(ids: string[]): void {
    this.menu.set('');
    this.cancelIds.set(ids);
  }
  confirmCancel(): void {
    const ids = this.cancelIds();
    this.store.remove(ids).subscribe({
      next: () => this.say(this.i18n.translate('TASKS.TASKS_CANCELLED', { count: ids.length }), 'warning'),
      error: (err) => this.say(apiError(err, this.i18n.translate('TASKS.CANCEL_FAILED')), 'error'),
    });
    this.cancelIds.set([]);
    this.selected.set(new Set());
  }
  viewTask(t: Task): void {
    this.router.navigate(['/tasks', t.id]);
  }

  /** The filters as GET /tasks takes them (the status goes apart: one per call). */
  private queryOf(f: Filters): TaskQuery {
    // The API matches how a location starts: "A-" is block A and not block AB.
    const area = (a: string) => (a === 'All' ? undefined : this.ref.blocks().includes(a) ? `${a}-` : a);
    return {
      view: 'latest',
      type: f.type !== 'All' ? f.type.toUpperCase() : undefined,
      priority: f.priority !== 'All' ? f.priority.toUpperCase() : undefined,
      operatorId: f.operator !== 'All' && f.operator !== 'Unassigned' ? (this.ref.operatorId(f.operator) ?? f.operator) : undefined,
      unassigned: f.operator === 'Unassigned' || undefined,
      sourceBlock: area(f.source),
      locationBlock: area(f.location),
      equipmentId: f.equipment !== 'All' && f.equipment !== 'Unassigned' ? f.equipment : undefined,
      containerNo: f.container.trim() || undefined,
      q: f.q.trim() || undefined,
      dueFrom: f.from ? new Date(dayStart(f.from)).toISOString() : undefined,
      dueTo: f.to ? new Date(dayStart(f.to, 1) - 1).toISOString() : undefined,
      sla: f.sla !== 'All' ? f.sla.toUpperCase().replace(' ', '_') : undefined,
      sort: '-updatedAt',
    };
  }

  private say(msg: string, kind: ToastKind = 'success'): void {
    this.notifier.show(msg, kind);
  }
}
