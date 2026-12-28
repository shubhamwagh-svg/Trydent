import { PRIORITY_BADGE_CLS, typeName } from 'app/features/tasks/task-models';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, linkedSignal, signal } from '@angular/core';
import { slotLabel } from 'app/features/yard-map/yard-map.service';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { LocalizationService } from 'app/core/services/localization.service';
import { TranslatePipe } from 'shared/pipes';
import { StatusBadgeComponent } from 'shared/components/atoms/status-badge/status-badge.component';
import { PaginationComponent } from 'shared/components/molecules/pagination/pagination.component';
import { PRIORITIES, STATUSES, Task, TYPES, chainOrder, taskLines } from 'app/features/tasks/task-store';
import { OperatorStore, STATUS_ICON, OpTab, hhmm } from '../operator.store';
import { OperatorPrefs } from '../operator-prefs';
import { activeTask } from '../active-task';

const SELECT =
  'h-9 rounded-xl border border-slate-200 bg-white px-3 text-xs font-bold text-slate-700 focus:border-brand focus:outline-none focus:ring-2 focus:ring-brand/20 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200 cursor-pointer';

/** Screen 03: assigned tasks as a list (default) or Kanban cards, with the same search + Filters bar as the other pages. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'op-tasks',
  imports: [RouterLink, TranslatePipe, PaginationComponent, StatusBadgeComponent],
  template: `
    <!-- Tabs: Assigned (has an operator, not finished), Unassigned, Completed, All, Review (?tab=unassigned|completed|all|review) -->
    <!-- Back to the Stacker Operator home, in one row with the tabs -->
    <div class="tabrow">
      <a class="op-back" routerLink="/stacker-operator" [attr.aria-label]="'COMMON.BACK' | translate" [title]="'COMMON.BACK' | translate"><span class="material-icons">arrow_back</span></a>
      <nav class="tabs" role="tablist">
        @for (b of tabs; track b.key) {
          <a role="tab" [class.on]="tab() === b.key" [attr.aria-selected]="tab() === b.key" routerLink="." [queryParams]="{ tab: b.key }">
            <span class="material-icons">{{ b.icon }}</span><span>{{ b.label | translate }}</span>
            @if (tabCount(b.key) !== null) { <span class="tab-cnt" data-tab-count>{{ tabCount(b.key) }}</span> }
          </a>
        }
      </nav>
    </div>

    <!-- Filter bar (same pattern as the Tasks page) -->
    <section class="op-card fbar">
      <div class="flex flex-wrap items-center justify-between gap-2.5">
        <!-- Wide, easy-to-see search: takes the free width of the row -->
        <div class="relative min-w-[320px] flex-[2_1_420px]">
          <span class="material-icons-outlined pointer-events-none absolute left-3.5 top-1/2 -translate-y-1/2 text-[22px] text-slate-500">search</span>
          <input type="search" [value]="search()" (input)="search.set($any($event.target).value)" [placeholder]="'OPERATOR.SEARCH_TASKS_PLACEHOLDER' | translate" [attr.aria-label]="'OPERATOR.SEARCH_TASKS_ARIA' | translate"
            class="tsearch h-12 w-full rounded-xl border-2 border-slate-300 bg-white pl-11 pr-4 text-[15px] font-semibold text-slate-900 placeholder-slate-500 focus:outline-none dark:border-slate-600 dark:bg-slate-800 dark:text-white dark:placeholder-slate-400" />
        </div>
        <div class="flex flex-wrap items-center gap-2">
          @if (open()) {
            <select [class]="sel" [value]="priority()" (change)="priority.set($any($event.target).value)" [attr.aria-label]="'TASKS.PRIORITY' | translate">
              <option value="">{{ 'TASKS.PRIORITY' | translate }}: {{ 'COMMON.ALL' | translate }}</option>@for (p of priorities; track p) { <option [value]="p">{{ priorityKey(p) | translate }}</option> }
            </select>
            <select [class]="sel" [value]="status()" (change)="status.set($any($event.target).value)" [attr.aria-label]="'COMMON.STATUS' | translate">
              <option value="">{{ 'COMMON.STATUS' | translate }}: {{ 'COMMON.ALL' | translate }}</option>@for (x of statuses; track x) { <option [value]="x">{{ statusKey(x) | translate }}</option> }
            </select>
            <select [class]="sel" [value]="type()" (change)="type.set($any($event.target).value)" [attr.aria-label]="'COMMON.CONTAINER_TYPE' | translate">
              <option value="">{{ 'COMMON.TYPE' | translate }}: {{ 'COMMON.ALL' | translate }}</option>@for (t of types; track t) { <option [value]="t">{{ typeName(t) }}</option> }
            </select>
            @if (activeCount() > 0) {
              <span class="rounded-full bg-blue-50 px-2.5 py-1 text-[11px] font-bold text-blue-700 dark:bg-blue-950/60 dark:text-blue-300">{{ activeCount() }} {{ 'COMMON.ACTIVE_LOWER' | translate }}</span>
              <button type="button" (click)="clear()" class="flex h-9 items-center gap-1 rounded-xl border border-slate-200 bg-white px-3 text-xs font-bold text-slate-700 hover:bg-slate-50 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-300 cursor-pointer" [title]="'COMMON.CLEAR_FILTERS' | translate">
                <span class="material-icons text-sm">refresh</span><span>{{ 'COMMON.CLEAR' | translate }}</span>
              </button>
            }
            <button type="button" (click)="open.set(false)" class="flex h-9 w-9 items-center justify-center rounded-xl border border-slate-200 bg-white text-slate-500 hover:bg-slate-50 dark:border-slate-700 dark:bg-slate-800 cursor-pointer" [attr.aria-label]="'COMMON.CLOSE_FILTERS' | translate" [title]="'COMMON.CLOSE_FILTERS' | translate"><span class="material-icons text-sm">close</span></button>
          } @else {
            <button type="button" (click)="open.set(true)" class="flex h-9 items-center gap-1.5 rounded-xl border border-slate-200 bg-white px-3.5 text-xs font-bold text-slate-700 shadow-xs hover:bg-slate-50 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200 cursor-pointer">
              <span class="material-icons-outlined text-sm text-blue-600">tune</span><span>{{ 'COMMON.FILTERS' | translate }}</span>
              @if (activeCount() > 0) { <span class="rounded-full bg-blue-600 px-1.5 text-[10px] text-white">{{ activeCount() }}</span> }
              <span class="material-icons text-sm text-slate-400">expand_more</span>
            </button>
          }
          <button type="button" (click)="s.refresh(); s.say(i18n.translate('OPERATOR.REFRESHING_TASK_LIST'), 'info')" class="flex h-9 w-9 items-center justify-center rounded-xl border border-slate-200 bg-white text-slate-500 hover:bg-slate-50 dark:border-slate-700 dark:bg-slate-800 cursor-pointer" [attr.aria-label]="'COMMON.REFRESH' | translate" [title]="'COMMON.REFRESH' | translate"><span class="material-icons text-sm" [class.spin]="s.loading()">refresh</span></button>
          <!-- View switch: symbols only -->
          <div class="seg" role="group" [attr.aria-label]="'TASKS.VIEW_ARIA' | translate">
            <button type="button" [class.on]="view() === 'kanban'" [attr.aria-pressed]="view() === 'kanban'" [attr.aria-label]="'TASKS.KANBAN_VIEW' | translate" [title]="'TASKS.KANBAN_VIEW' | translate" (click)="view.set('kanban')"><span class="material-icons">view_kanban</span></button>
            <button type="button" [class.on]="view() === 'list'" [attr.aria-pressed]="view() === 'list'" [attr.aria-label]="'TASKS.LIST_VIEW' | translate" [title]="'TASKS.LIST_VIEW' | translate" (click)="view.set('list')"><span class="material-icons">view_list</span></button>
          </div>
        </div>
      </div>
    </section>

    @if (view() === 'kanban') {
      <div class="op-grid m2 d3">
        @for (l of lines(); track l.t.id) {
          @let t = l.t;
          <!-- Only Start / Resume opens a task; the card itself does not -->
          <div [class]="'op-card task p-' + t.priority.toLowerCase() + (closed(t) ? ' done' : '')">
            <div class="op-row op-between">
              <b class="op-mono big">{{ t.container }}</b>
              <span [class]="pBadge[t.priority]">{{ priorityKey(t.priority) | translate }}</span>
            </div>
            <div class="op-row op-between">
              <span class="op-muted">{{ s.taskNo(t) }}@if (l.role) { &middot; {{ 'TASKS.MAIN' | translate }} <span class="sub-badge">{{ 'TASKS.PLUS_SUB' | translate:{ count: l.ids.length - 1 } }}</span>} &middot; {{ typeName(t.type) }}</span>
              <span class="op-chip orange"><span class="material-icons" style="font-size:14px">timer</span>{{ 'TASKS.DUE' | translate }} {{ time(l.open.due || t.due) }}</span>
            </div>
            <div class="route"><span>{{ slot(l.open.source, l.open.containerSize) }}</span><span class="material-icons">arrow_forward</span><span>{{ slot(l.open.dest, l.open.containerSize) || '—' }}</span></div>
            <div class="pos op-muted"><span>{{ l.open.equipment || t.equipment || ('OPERATOR.NO_EQUIPMENT' | translate) }}</span><span>{{ l.op || t.operator }}</span></div>
            <div class="op-row">
              <app-status-badge [status]="l.open.status" [label]="statusKey(l.open.status) | translate" />
              @if (l.role && l.open.id !== t.id) { <span class="op-muted">&middot; {{ s.stepName(l.open) }}</span> }
              @if (t.sla === 'Overdue') { <span class="op-chip red">{{ 'TASKS.SLA_OVERDUE' | translate }}</span> }
            </div>
            @if (go(l.open)) {
              <button type="button" class="op-btn block" [disabled]="!!s.waitingFor(l.open)" [class.green]="go(l.open) === 'Start'" (click)="begin(l.open)"><span class="material-icons">{{ go(l.open) === 'Resume' ? 'replay' : 'play_arrow' }}</span>{{ (go(l.open) === 'Start' ? 'TASKS.START' : 'OPERATOR.RESUME') | translate }}</button>
            } @else if ((l.open.status === 'Completed' || l.open.status === 'Review') && s.canOpen(l.open)) {
              <a class="op-btn ghost block" [routerLink]="link(l.open)"><span class="material-icons">visibility</span>{{ 'COMMON.OPEN' | translate }}</a>
            }
          </div>
        } @empty { <p class="op-muted">{{ (s.loading() ? 'COMMON.LOADING' : 'OPERATOR.NO_TASKS_MATCH') | translate }}</p> }
      </div>
    } @else {
      <div class="op-card tcard">
        <table class="gtable">
          <thead>
            <tr>@if (col('start')) {<th>{{ 'TASKS.START' | translate }}</th>}<th>{{ 'TASKS.COL_TASK_ID' | translate }}</th>@if (col('status')) {<th>{{ 'COMMON.STATUS' | translate }}</th>}@if (col('cascading')) {<th>{{ 'TASKS.CASCADING_WORD' | translate }}</th>}@if (col('container')) {<th>{{ 'COMMON.CONTAINER' | translate }}</th>}@if (col('type')) {<th>{{ 'COMMON.TYPE' | translate }}</th>}@if (col('priority')) {<th>{{ 'TASKS.PRIORITY' | translate }}</th>}@if (col('due')) {<th>{{ 'TASKS.DUE' | translate }}</th>}@if (col('source')) {<th>{{ 'TASKS.SOURCE' | translate }}</th>}@if (col('dest')) {<th>{{ 'TASKS.DESTINATION' | translate }}</th>}@if (col('equipment')) {<th>{{ 'TASKS.EQUIPMENT' | translate }}</th>}@if (col('operator')) {<th>{{ 'TASKS.OPERATOR' | translate }}</th>}@if (col('sla')) {<th>{{ 'TASKS.SLA' | translate }}</th>}@if (col('actions')) {<th>{{ 'COMMON.ACTIONS' | translate }}</th>}</tr>
          </thead>
          <tbody>
            @for (l of lines(); track l.t.id) {
              @let t = l.t;
              <!-- One row per task (like the Tasks module): a cascading task shows its Main row with +N Sub badge, and Start / Resume opens the active step where left off. -->
              <tr class="trow" [class.alt]="l.gi % 2" [class.hov]="hoverGroup() === l.gi" (mouseenter)="hoverGroup.set(l.gi)" (mouseleave)="hoverGroup.set(-1)">
                <!-- First column: Start (not started yet) or Resume (started, then left) — always targets l.open -->
                @if (col('start')) {<td (click)="$event.stopPropagation()">@if (go(l.open)) {<button type="button" class="startbtn" [disabled]="!!s.waitingFor(l.open)" [class.resume]="go(l.open) === 'Resume'" (click)="$event.preventDefault(); $event.stopPropagation(); begin(l.open)" [title]="s.waitingFor(l.open) ? (i18n.translate('OPERATOR.LOCKED_COMPLETE') + ' ' + s.stepName(s.waitingFor(l.open)!) + ' ' + i18n.translate('OPERATOR.FIRST_LOWER')) : i18n.translate(go(l.open) === 'Resume' ? 'OPERATOR.CONTINUE_HINT' : 'OPERATOR.START_HINT')"><span class="material-icons">{{ go(l.open) === 'Resume' ? 'replay' : 'play_arrow' }}</span>{{ (go(l.open) === 'Start' ? 'TASKS.START' : 'OPERATOR.RESUME') | translate }}</button>}
                  @else if ((l.open.status === 'Completed' || l.open.status === 'Review') && s.canOpen(l.open)) {<a class="startbtn open" [routerLink]="link(l.open)" [title]="(l.open.status === 'Review' ? 'COMMON.OPEN' : 'OPERATOR.VIEW_COMPLETED_TASK') | translate"><span class="material-icons">visibility</span>{{ 'COMMON.OPEN' | translate }}</a>}</td>}
                <td class="nowrap">{{ s.taskNo(t) }}</td>
                @if (col('status')) {<td class="nowrap"><app-status-badge [status]="l.open.status" [label]="statusKey(l.open.status) | translate" /></td>}
                @if (col('cascading')) {<td class="role nowrap" [class]="l.role ? 'main' : 'none'">
                  @if (l.subGroup && l.mainStep) {
                    <div class="chain-inline">
                      <button type="button" class="step-pill" [class]="l.subGroup.state" [title]="l.subGroup.title"
                        (click)="$event.stopPropagation(); openStep(l.subGroup.open)">{{ l.subGroup.label }}</button>
                      <span class="step-arr" aria-hidden="true">+</span>
                      <button type="button" class="step-pill" [class]="l.mainStep.state" [title]="l.mainStep.t.id + ' · ' + l.mainStep.t.status"
                        (click)="$event.stopPropagation(); openStep(l.mainStep.t)">Main</button>
                    </div>
                  } @else if (l.steps.length > 1) {
                    <div class="chain-inline">
                      @for (st of l.steps; track st.t.id; let last = $last) {
                        <button type="button" class="step-pill" [class]="st.state" [title]="st.t.id + ' · ' + st.t.status"
                          (click)="$event.stopPropagation(); openStep(st.t)">{{ st.label }}</button>
                        @if (!last) {<span class="step-arr" aria-hidden="true">→</span>}
                      }
                    </div>
                  } @else {—}
                </td>}
                @if (col('container')) {<td class="mono">{{ t.container }}</td>}
                @if (col('type')) {<td>{{ typeName(t.type) }}</td>}
                @if (col('priority')) {<td class="nowrap"><span [class]="pBadge[t.priority]">{{ priorityKey(t.priority) | translate }}</span></td>}
                @if (col('due')) {<td class="nowrap">{{ time(t.due) }}</td>}
                @if (col('source')) {<td class="nowrap">{{ slot(l.open.source, l.open.containerSize) }}</td>}
                @if (col('dest')) {<td class="nowrap">{{ slot(l.open.dest, l.open.containerSize) || '—' }}</td>}
                @if (col('equipment')) {<td>{{ l.open.equipment || t.equipment || '-' }}</td>}
                @if (col('operator')) {<td class="nowrap">{{ l.op }}</td>}
                @if (col('sla')) {<td [class]="'sla ' + t.sla.replace(' ', '')">{{ slaKey(t.sla) | translate }}</td>}
                @if (col('actions')) {
                <td (click)="$event.stopPropagation()">
                  @if (s.canOpen(l.open)) {
                  <a class="act" [routerLink]="link(l.open)" [title]="'OPERATOR.OPEN_TASK' | translate" [attr.aria-label]="'OPERATOR.OPEN_TASK' | translate"><span class="material-icons">open_in_new</span></a>
                  <a class="act" [routerLink]="link(l.open)" [queryParams]="{ tab: 'history' }" [title]="'OPERATOR.HISTORY_TITLE' | translate" [attr.aria-label]="'OPERATOR.HISTORY_TITLE' | translate"><span class="material-icons">history</span></a>
                  } @else {
                  <button type="button" class="act" (click)="s.deny(t)" [title]="('OPERATOR.ONLY_WORD' | translate) + ' ' + t.operator + ' ' + ('OPERATOR.CAN_OPEN_THIS_TASK' | translate)" [attr.aria-label]="'OPERATOR.NO_PERMISSION' | translate"><span class="material-icons">lock</span></button>
                  }
                </td>
                }
              </tr>
            } @empty { <tr><td colspan="20" class="empty">{{ (s.loading() ? 'COMMON.LOADING' : 'OPERATOR.NO_TASKS_MATCH') | translate }}</td></tr> }
          </tbody>
        </table>
      </div>
    }
    <!-- Same pager as the Task module: 10 tasks a page, both views -->
    @if (shownCount()) {
      <app-pagination class="mt-3 block" [totalItems]="shownCount()" [currentPage]="page()" [pageSize]="pageSize()" [pageSizeOptions]="sizes"
        [itemLabel]="'TASKS.ITEMS_LABEL' | translate" (pageChange)="wantedPage.set($event)" (pageSizeChange)="pageSize.set($event)" />
    }
  `,
  styles: `
    /* The tab buttons with live counts from GET /api/operators/me/task-counts: the open one solid blue, the others light with a border. */
    .tabrow { display: flex; align-items: center; gap: 8px; margin-bottom: 10px; }
    .tabrow .op-back { flex: none; }
    .tabs { flex: 1; min-width: 0; display: grid; grid-template-columns: repeat(5, minmax(0, 1fr)); gap: 8px; }
    .tabs a { display: flex; align-items: center; justify-content: center; gap: 6px; min-height: 40px; padding: 0 10px; border: 1px solid var(--line); border-radius: 10px; background: var(--inset); color: var(--head); font-size: 14px; font-weight: 700; text-decoration: none; white-space: nowrap; }
    .tabs a:hover { border-color: var(--blue); }
    .tabs a .material-icons { font-size: 19px; }
    .tabs a.on { background: #1d4ed8; border-color: #1d4ed8; color: #fff; }
    .tab-cnt { display: inline-flex; align-items: center; justify-content: center; min-width: 22px; height: 20px; padding: 0 6px; border-radius: 9999px; background: color-mix(in srgb, var(--blue) 12%, transparent); color: var(--blue); font-size: 11px; font-weight: 800; line-height: 1; }
    .tabs a.on .tab-cnt { background: rgba(255, 255, 255, .22); color: #fff; }
    @media (max-width: 640px) { .tabs { grid-template-columns: repeat(2, minmax(0, 1fr)); } }
    .fbar { padding: 12px; margin-bottom: 10px; position: relative; z-index: 5; } .count { margin: 0 0 10px; }
    .seg { display: inline-flex; border: 1px solid var(--line); border-radius: 12px; overflow: hidden; background: var(--card); }
    .seg button { display: grid; place-items: center; width: 40px; height: 36px; border: 0; background: transparent; color: var(--muted); cursor: pointer; }
    .seg button.on { background: var(--blue); color: #fff; }
    .p-high { --c: #dc2626; } .p-medium { --c: #d97706; } .p-low { --c: #0284c7; } .err { color: var(--red); margin-bottom: 10px; } .who { flex-basis: 100%; } .spin { animation: sp 1s linear infinite; } @keyframes sp { to { transform: rotate(360deg); } }

    /* kanban cards */
    .task { --c: var(--blue); display: grid; gap: 8px; text-decoration: none; color: inherit; border: 1.5px solid var(--c); background: color-mix(in srgb, var(--c) 7%, var(--card)); transition: transform .15s, box-shadow .15s; }
    .task:not(.done):hover { transform: translateY(-2px); box-shadow: 0 6px 18px -4px color-mix(in srgb, var(--c) 40%, transparent); }
    .task.done { opacity: .7; cursor: default; }
    .big { font-size: 16px; color: var(--head); }
    .route { display: flex; align-items: center; gap: 8px; background: var(--inset); border-radius: 10px; padding: 10px; font-weight: 600; flex-wrap: wrap; }
    .pos { display: flex; justify-content: space-between; font-size: 12px; padding: 0 4px; }
    .st { color: var(--muted); } .task .st { color: var(--c); }

    /* list: same structure as the Gate Events table */
    .tcard { padding: 0; overflow-x: auto; }
    .gtable { width: 100%; border-collapse: collapse; text-align: center; font-size: 12px; min-width: 1100px; }
    .gtable th { background: var(--inset); color: var(--head); font-size: 11px; font-weight: 700; letter-spacing: .06em; text-transform: uppercase; padding: 14px 12px; border-bottom: 1px solid var(--line); white-space: nowrap; }
    .gtable td { padding: 12px; border-top: 1px solid var(--line); } .nowrap { white-space: nowrap; } .mono { font-family: ui-monospace, Consolas, monospace; font-weight: 700; color: var(--head); white-space: nowrap; }
    .trow { transition: background .12s; } .trow.alt { background: color-mix(in srgb, var(--muted) 8%, transparent); }
    .trow.hov { background: color-mix(in srgb, var(--blue) 10%, transparent); }
    .empty { padding: 36px; color: var(--muted); }
    .gtable td { border: 1px solid var(--line); } .role { font-weight: 700; } .role.main { color: #7c3aed; } .role.sub { color: #d97706; } .role.none { color: var(--muted); }
    .sub-badge { display: inline-flex; margin-left: 4px; border-radius: 9999px; background: #fef3c7; color: #92400e; padding: 1px 8px; font-size: 11px; font-weight: 700; }
    .chain-inline { display: inline-flex; align-items: center; flex-wrap: nowrap; gap: 4px; white-space: nowrap; }
    .step-pill { cursor: pointer; border: 1px solid var(--line); border-radius: 6px; padding: 2px 7px; font-size: 11px; font-weight: 700; white-space: nowrap; background: var(--inset); color: var(--muted); }
    .step-pill:hover { border-color: var(--blue); color: var(--blue); }
    .step-pill.done { background: #ecfdf5; border-color: #a7f3d0; color: #047857; }
    .step-pill.active { background: #eff6ff; border-color: #93c5fd; color: #1d4ed8; }
    .step-arr { color: var(--muted); font-size: 11px; }
    .pill { display: inline-flex; border: 1px solid; border-radius: 6px; padding: 2px 10px; font-size: 11px; font-weight: 700; white-space: nowrap; }
    .pill.blue { color: #1d4ed8; background: #eff6ff; border-color: #bfdbfe; } .pill.green { color: #047857; background: #ecfdf5; border-color: #a7f3d0; }
    .pill.amber { color: #b45309; background: #fffbeb; border-color: #fde68a; } .pill.red { color: #be123c; background: #fff1f2; border-color: #fecdd3; } .pill.gray { color: #475569; background: #f1f5f9; border-color: #cbd5e1; }
    .sla { font-weight: 700; } .sla.OnTrack, .sla.InTime { color: #059669; } .sla.AtRisk { color: #b45309; } .sla.Overdue { color: #e11d48; }
    .act { cursor: pointer; display: inline-grid; place-items: center; width: 32px; height: 32px; margin: 0 2px; border: 1px solid var(--line); border-radius: 6px; color: var(--blue); background: var(--inset); text-decoration: none; }
    .startbtn { cursor: pointer; display: inline-flex; align-items: center; gap: 4px; height: 30px; padding: 0 12px; border: 0; border-radius: 8px; background: #12a150; color: #fff; font-size: 12px; font-weight: 700; white-space: nowrap; }
    .startbtn.resume { background: var(--blue); } .startbtn.open { background: #475569; text-decoration: none; } .startbtn:disabled { background: #cbd5e1; color: #475569; cursor: not-allowed; } .startbtn .material-icons { font-size: 16px; }
    .act:hover { border-color: var(--blue); } .act .material-icons { font-size: 18px; }
  `,
})
export class TasksComponent {
  readonly pBadge = PRIORITY_BADGE_CLS;
  readonly typeName = typeName;
  readonly slot = slotLabel;
  readonly s = inject(OperatorStore);
  private readonly router = inject(Router);
  readonly i18n = inject(LocalizationService);
  readonly sel = SELECT;
  readonly priorities = PRIORITIES;
  readonly statuses = STATUSES;
  readonly types = TYPES;
  readonly view = signal<'kanban' | 'list'>('list');
  private readonly prefs = inject(OperatorPrefs);
  /** List columns switched on in Settings (Task ID and Actions always show). */
  col = (k: string) => this.prefs.shows('columns', k);
  readonly open = signal(false);
  readonly search = signal('');
  readonly priority = signal('');
  readonly status = signal('');
  readonly type = signal('');
  readonly activeCount = computed(() => [this.search(), this.priority(), this.status(), this.type()].filter(Boolean).length);
  readonly tabs = [
    { key: 'assigned', label: 'TASKS.STATUS_ASSIGNED', icon: 'assignment' },
    { key: 'unassigned', label: 'TASKS.STATUS_UNASSIGNED', icon: 'assignment_late' },
    { key: 'completed', label: 'TASKS.STATUS_COMPLETED', icon: 'task_alt' },
    { key: 'all', label: 'TASKS.ALL_TASKS', icon: 'format_list_numbered' },
    { key: 'review', label: 'TASKS.STATUS_REVIEW', icon: 'rate_review' },
  ] as const;

  tabCount(key: OpTab): number | null {
    const loaded = this.s.list.totalsLoaded?.();
    if (loaded === false) return null;
    const totals = this.s.list.totals?.();
    return totals && typeof totals[key] === 'number' ? totals[key] : null;
  }

  priorityKey(p: string): string {
    return p === 'High' ? 'COMMON.HIGH' : p === 'Medium' ? 'COMMON.MEDIUM' : 'COMMON.LOW';
  }
  statusKey(st: string): string {
    const m: Record<string, string> = {
      Unassigned: 'TASKS.STATUS_UNASSIGNED', Assigned: 'TASKS.STATUS_ASSIGNED', 'In Progress': 'TASKS.STATUS_IN_PROGRESS',
      'Arrived at Pickup': 'TASKS.STATUS_ARRIVED_PICKUP', 'Pickup Done': 'TASKS.STATUS_PICKUP_DONE', Waiting: 'TASKS.STATUS_WAITING',
      'On Hold': 'TASKS.STATUS_ON_HOLD', Review: 'TASKS.STATUS_REVIEW', Completed: 'TASKS.STATUS_COMPLETED', Failed: 'TASKS.STATUS_FAILED', Cancelled: 'TASKS.STATUS_CANCELLED',
    };
    return m[st] ?? st;
  }
  slaKey(sla: string): string {
    return sla === 'On Track' ? 'TASKS.SLA_ON_TRACK' : sla === 'In Time' ? 'TASKS.SLA_IN_TIME' : sla === 'At Risk' ? 'TASKS.SLA_AT_RISK' : sla === 'Overdue' ? 'TASKS.SLA_OVERDUE' : sla;
  }
  private readonly query = toSignal(inject(ActivatedRoute).queryParamMap);
  /** ?tab= when given; otherwise Assigned when this operator has assigned tasks, else Unassigned. */
  readonly tab = computed<OpTab>(() => {
    const t = this.query()?.get('tab');
    if (t === 'assigned' || t === 'unassigned' || t === 'completed' || t === 'all' || t === 'review') return t;
    const counts = this.s.list.totals?.();
    if (counts && typeof counts.assigned === 'number' && counts.assigned > 0) return 'assigned';
    return this.s.list.mineRows().some((x) => this.s.canOpen(x) && !['Unassigned', 'Completed', 'Review', 'Cancelled'].includes(x.status)) ? 'assigned' : 'unassigned';
  });
  /**
   * Rows returned by the backend for this tab.
   * On Assigned (when not searching across tabs): strictly show ONLY open/started tasks assigned to or started by
   * the logged-in user — never Unassigned, Completed, Review, or another operator's tasks.
   */
  readonly shown = computed(() => {
    const rows = this.s.list.pageRows();
    if (this.search().trim() && this.tab() !== 'review') return rows;
    if (this.tab() === 'assigned') {
      const openStatuses = ['Assigned', 'In Progress', 'Arrived at Pickup', 'Pickup Done', 'Waiting', 'On Hold', 'Failed'];
      return rows.filter((t) => {
        const group = this.s.chainOf ? this.s.chainOf(t) : [t, ...(t.subTasks ?? [])];
        const isMine = group.some((x) => this.s.mine(x)) && this.s.canOpen(t);
        const hasOpenStep = group.some((x) => openStatuses.includes(x.status));
        return isMine && hasOpenStep;
      });
    }
    if (this.tab() === 'review') {
      return rows.filter((t) => {
        const group = this.s.chainOf ? this.s.chainOf(t) : [t, ...(t.subTasks ?? [])];
        return group.some((x) => this.s.mine(x)) && this.s.canOpen(t);
      });
    }
    return rows;
  });

  /** List view: a cascading task as Main with its Sub tasks under it (same as the admin Task List). */
  /**
   * One row per task (like the main Tasks module): a cascading task with 1 sub shows `Sub 1 → Main`, and with more than
   * 1 sub shows compact `Sub[N] + Main` (keeping the full step order inside the execution header).
   * `open` points directly to the step that is currently `In Progress` (else first unfinished Sub, then Main) so
   * Resume never jumps to Main while a Sub task is incomplete.
   */
  readonly lines = computed(() =>
    taskLines(this.shown())
      .filter((l) => l.role !== 'Sub')
      .map((l, gi) => {
        const ordered = l.t.subTasks?.length ? chainOrder(l.t).map((x) => this.s.task(x.id) ?? x) : [l.t];
        const inProgress = ordered.find((x) => ['In Progress', 'Arrived at Pickup', 'Pickup Done'].includes(x.status));
        const open = inProgress ?? ordered.find((x) => x.status !== 'Completed') ?? l.t;
        const steps = ordered.length > 1
          ? ordered.map((x, i) => ({
              t: x,
              label: x.id === l.t.id ? 'Main' : `Sub ${i + 1}`,
              state: x.status === 'Completed' ? 'done' : ['In Progress', 'Arrived at Pickup', 'Pickup Done', 'Review'].includes(x.status) ? 'active' : 'todo',
            }))
          : [];
        const subs = steps.filter((st) => st.t.id !== l.t.id);
        const mainStep = steps.find((st) => st.t.id === l.t.id) ?? null;
        const subGroup = subs.length > 1
          ? {
              label: `Sub[${subs.length}]`,
              state: subs.every((st) => st.state === 'done') ? 'done' : subs.some((st) => st.state === 'active') ? 'active' : 'todo',
              open: (subs.find((st) => st.state === 'active') ?? subs.find((st) => st.state !== 'done') ?? subs[0]).t,
              title: subs.map((st) => `${st.label}: ${st.t.id} · ${st.t.status}`).join('\n'),
            }
          : null;
        return { ...l, gi, open, steps, mainStep, subGroup };
      }),
  );
  readonly hoverGroup = signal(-1);
  /** Tasks of the tab on the server, a cascading group counted once. */
  readonly shownCount = computed(() => this.s.list.pageTotal());
  readonly sizes = [10, 15, 50, 100];
  readonly pageSize = signal(10);
  /** Page asked for: back to 1 when the tab, the search, a filter or the rows per page change (not on a live refresh). */
  readonly wantedPage = linkedSignal({
    source: () => [this.tab(), this.search(), this.priority(), this.status(), this.type(), this.pageSize()].join('|'),
    computation: () => 1,
  });
  /** Page shown: the last one when the list became shorter meanwhile. */
  readonly page = computed(() => Math.min(this.wantedPage(), Math.max(1, Math.ceil(this.shownCount() / this.pageSize()))));
  constructor() {
    const list = this.s.list;
    // One call per page (GET /tasks, page and pageSize), once typing in the search stops.
    let typing: ReturnType<typeof setTimeout> | undefined;
    let text = '';
    effect(() => {
      // Without ?tab= the tab depends on whether I have assigned tasks: wait for those.
      if (!this.query()?.get('tab') && !list.ready()) return;
      const v = { tab: this.tab(), text: this.search(), priority: this.priority(), status: this.status(), type: this.type(), page: this.wantedPage(), pageSize: this.pageSize() };
      clearTimeout(typing);
      if (v.text === text) return list.view.set(v);
      typing = setTimeout(() => (list.view.set(v), (text = v.text)), 300);
    });
    // The list became shorter meanwhile: its last page.
    effect(() => {
      if (!list.loading() && this.shownCount() && this.page() < this.wantedPage()) this.wantedPage.set(this.page());
    });
    inject(DestroyRef).onDestroy(() => (clearTimeout(typing), list.view.set(null)));
  }
  icon = (st: Task['status']) => STATUS_ICON[st];
  time = hhmm;
  /** Finished or cancelled tasks are greyed out but can still be opened for their scans and history. */
  closed = (t: Task) => ['Completed', 'Failed', 'Cancelled'].includes(t.status);
  link = (t: Task) => (this.s.canOpen(t) ? ['/stacker-operator', t.status === 'On Hold' ? 'blocked' : 'task', t.id] : null);
  /** Another operator's task: no link, a "no permission" message instead. */
  guard = (t: Task) => this.s.canOpen(t) || this.s.deny(t);
  tone = (st: Task['status']) => ({ Unassigned: 'gray', Assigned: 'blue', 'In Progress': 'amber', 'Arrived at Pickup': 'amber', 'Pickup Done': 'blue', Waiting: 'gray', 'On Hold': 'red', Review: 'blue', Completed: 'green', Failed: 'red', Cancelled: 'gray' })[st];

  /**
   * Button for a task this operator can work on: Start when not started yet (Unassigned, or Assigned and never begun),
   * Resume when it was started and left in between (In Progress, Arrived at Pickup, Pickup Done). None otherwise.
   */
  go(t: Task): 'Start' | 'Resume' | '' {
    if (!this.s.canOpen(t)) return ''; // e.g. a step of a cascading task another operator has taken
    if (t.status === 'Unassigned') return 'Start';
    if (!this.s.mine(t)) return '';
    // Assigned and already started here (Start pressed, then back / logout): Resume, like In Progress.
    if (t.status === 'Assigned') return activeTask(this.s.key()) === t.id ? 'Resume' : 'Start';
    return ['In Progress', 'Arrived at Pickup', 'Pickup Done'].includes(t.status) ? 'Resume' : '';
  }
  /** Opens a specific Sub / Main step immediately from the inline chain pills. */
  openStep(t: Task): void {
    if (!this.s.canOpen(t)) return this.s.deny(t);
    this.s.list.open?.(t.id);
    const locked = !!this.s.waitingFor(t);
    void this.router.navigate(['/stacker-operator/task', t.id], locked ? { queryParams: { view: 'locked' } } : undefined);
  }

  /** Start / Resume: pre-seeds the active step in memory and opens it right away (never jumping to Main while a Sub is unfinished). */
  begin(t: Task): void {
    if (this.go(t) === 'Resume') this.s.say(`${this.i18n.translate('OPERATOR.RESUMING_TASK')} ${t.id} (${t.container}) ${this.i18n.translate('OPERATOR.WHERE_YOU_LEFT')}`);
    this.s.list.open?.(t.id);
    void this.router.navigate(['/stacker-operator/task', t.id]);
  }

  clear(): void {
    this.s.say(this.i18n.translate('OPERATOR.FILTERS_CLEARED'), 'info');
    this.search.set('');
    this.priority.set('');
    this.status.set('');
    this.type.set('');
  }
}
