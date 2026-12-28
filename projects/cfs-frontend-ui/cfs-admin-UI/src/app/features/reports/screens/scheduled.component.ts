import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LocalizationService } from 'app/core/services/localization.service';
import { NotificationsFeedService } from 'app/core/services/notifications-feed.service';
import { TranslatePipe } from 'shared/pipes';
import { PaginationComponent } from 'shared/components/molecules/pagination/pagination.component';
import { CATALOG_DOMAINS, MOVED_REPORTS, ScheduledReport } from '../reports-demo.data';
import { savedReports } from '../custom-report';
import { DeliveryLogItem, DeliveryStatus, ReportsApiService, SchedulePayload } from '../reports-api.service';
import { downloadCsv } from 'shared/components/organisms/rp/rp-export';
import { RpPageComponent } from 'shared/components/organisms/rp/rp-page.component';

type Freq = ScheduledReport['frequency'];
type Draft = Omit<ScheduledReport, 'id' | 'lastRun' | 'nextRun' | 'active'>;

const STORE = 'rp.schedules';
const WEEKDAYS = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
const EMAIL = /^[^\s@,;]+@[^\s@,;]+\.[^\s@,;]+$/;

/** Every built report of the catalog, by domain: what "Inbuilt" can schedule. */
const INBUILT = CATALOG_DOMAINS.map((d) => ({ domain: d.title, reports: d.reports.filter((r) => r.built).map((r) => ({ key: `${d.id}/${r.key}`, name: r.tab })) })).filter((g) => g.reports.length);

const fmt = (d: Date): string =>
  `${String(d.getDate()).padStart(2, '0')} ${d.toLocaleString('en-GB', { month: 'short' })} ${d.getFullYear()}, ${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;

/** Formats 24h 'HH:mm' to 12h 'hh:mm AM/PM'. */
export function formatTime12h(hhmm: string): string {
  const [hs, ms] = (hhmm || '08:00').split(':');
  const h = Number(hs);
  const m = Number(ms);
  const safeH = Number.isFinite(h) ? h : 8;
  const safeM = Number.isFinite(m) ? m : 0;
  const period = safeH >= 12 ? 'PM' : 'AM';
  const h12 = safeH % 12 || 12;
  return `${String(h12).padStart(2, '0')}:${String(safeM).padStart(2, '0')} ${period}`;
}

const TIME_OPTIONS: { value: string; label: string }[] = Array.from({ length: 48 }, (_, i) => {
  const h = Math.floor(i / 2);
  const m = (i % 2) * 30;
  const value = `${String(h).padStart(2, '0')}:${String(m).padStart(2, '0')}`;
  return { value, label: formatTime12h(value) };
});

const MINUTE_OPTIONS: { value: string; label: string }[] = Array.from({ length: 12 }, (_, i) => {
  const m = String(i * 5).padStart(2, '0');
  return { value: `00:${m}`, label: `:${m}` };
});

/** Parses manual time input (12h AM/PM like '9:15 PM', '9am', 24h '14:30', or hourly ':22' / '22') to 'HH:mm'. */
export function parseTimeInput(raw: string, hourly = false): string | null {
  const s = (raw ?? '').trim().toUpperCase();
  if (!s) return null;
  if (hourly) {
    const m = /^(?:00)?:?(\d{1,2})$/.exec(s);
    if (!m) return null;
    const min = Number(m[1]);
    return min >= 0 && min <= 59 ? `00:${String(min).padStart(2, '0')}` : null;
  }
  const m12 = /^(\d{1,2})(?::(\d{2}))?\s*(AM|PM)$/.exec(s);
  if (m12) {
    let h = Number(m12[1]);
    const min = m12[2] ? Number(m12[2]) : 0;
    if (h < 1 || h > 12 || min < 0 || min > 59) return null;
    if (m12[3] === 'AM') h = h === 12 ? 0 : h;
    else h = h === 12 ? 12 : h + 12;
    return `${String(h).padStart(2, '0')}:${String(min).padStart(2, '0')}`;
  }
  const m24 = /^(\d{1,2}):(\d{2})$/.exec(s);
  if (m24) {
    const h = Number(m24[1]);
    const min = Number(m24[2]);
    if (h < 0 || h > 23 || min < 0 || min > 59) return null;
    return `${String(h).padStart(2, '0')}:${String(min).padStart(2, '0')}`;
  }
  return null;
}

/** The next time a schedule runs after `from`. */
export function nextRun(s: Pick<ScheduledReport, 'frequency' | 'time' | 'day'>, from = new Date()): Date {
  const [h, m] = s.time.split(':').map(Number);
  const d = new Date(from);
  d.setSeconds(0, 0);
  if (s.frequency === 'Hourly') {
    d.setMinutes(m);
    if (d <= from) d.setHours(d.getHours() + 1);
    return d;
  }
  d.setHours(h, m);
  if (s.frequency === 'Daily') {
    if (d <= from) d.setDate(d.getDate() + 1);
  } else if (s.frequency === 'Weekly') {
    d.setDate(d.getDate() + ((s.day - d.getDay() + 7) % 7));
    if (d <= from) d.setDate(d.getDate() + 7);
  } else {
    d.setDate(s.day);
    if (d <= from) d.setMonth(d.getMonth() + 1, s.day);
  }
  return d;
}

/**
 * Screen 7: Scheduled Reports Management. "Schedule Report" opens a two-step dialog: 1) Inbuilt (a catalog report) or
 * Custom (a Report Builder report), 2) which report, how often, when, format and recipients.
 * ponytail: schedules are kept in this browser (localStorage) until a schedule API exists; nothing is e-mailed yet.
 */
@Component({
  selector: 'app-report-scheduled',
  standalone: true,
  imports: [FormsModule, RouterLink, RpPageComponent, PaginationComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    .sd-back { position: fixed; inset: 0; z-index: 60; display: grid; place-items: center; padding: 16px; background: rgba(15, 23, 42, 0.45); }
    .sd { width: min(640px, 100%); max-height: calc(100dvh - 32px); overflow: auto; border-radius: 16px; background: var(--rp-surface, #fff); box-shadow: 0 20px 50px rgba(0, 0, 0, 0.3); }
    .sd-head { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 16px 20px; border-bottom: 1px solid var(--rp-line, #e2e8f0); }
    .sd-head h3 { font-size: 17px; font-weight: 800; }
    .sd-head small { display: block; color: var(--rp-muted, #64748b); font-size: 12px; font-weight: 600; }
    .sd-body { display: flex; flex-direction: column; gap: 14px; padding: 18px 20px; }
    .sd-foot { display: flex; justify-content: space-between; gap: 8px; padding: 14px 20px; border-top: 1px solid var(--rp-line, #e2e8f0); }
    .sd-kinds { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
    .sd-kind { display: flex; flex-direction: column; gap: 6px; padding: 16px; border: 2px solid var(--rp-line, #e2e8f0); border-radius: 14px; text-align: left; cursor: pointer; background: none; }
    .sd-kind:hover { border-color: var(--rp-accent, #1d78d8); }
    .sd-kind .material-icons-outlined { font-size: 30px; color: var(--rp-accent, #1d78d8); }
    .sd-kind b { font-size: 15px; }
    .sd-kind small { color: var(--rp-muted, #64748b); font-size: 12px; }
    .sd label { display: flex; flex-direction: column; gap: 5px; font-size: 12px; font-weight: 700; color: var(--rp-muted, #64748b); }
    .sd .row { display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: 12px; }
    .sd .rp-input, .sd .rp-select { width: 100%; }
    .sd .err { color: #e04848; font-size: 12px; font-weight: 600; }
    .sd-x { border: 0; background: none; cursor: pointer; color: var(--rp-muted, #64748b); }
    .sd-chips { display: flex; flex-wrap: wrap; gap: 6px; margin-bottom: 4px; }
    .sd-chip { display: inline-flex; align-items: center; gap: 4px; padding: 3px 4px 3px 10px; border-radius: 9999px; background: var(--rp-soft, #eff6ff); color: var(--rp-accent, #1d78d8); font-size: 12px; font-weight: 700; }
    .sd-chip button { display: flex; border: 0; background: none; color: inherit; cursor: pointer; border-radius: 9999px; }
    .sd-mail-row { display: flex; align-items: center; gap: 8px; }
    .sd-add-btn { display: inline-flex; align-items: center; justify-content: center; width: 38px; height: 38px; flex-shrink: 0; border-radius: 10px; border: 1px solid var(--rp-accent, #1d78d8); background: var(--rp-soft, #eff6ff); color: var(--rp-accent, #1d78d8); cursor: pointer; }
    .sd-add-btn:hover { background: var(--rp-accent, #1d78d8); color: #fff; }
    .sd-time-wrap { position: relative; }
    .sd-time-box { display: flex; align-items: center; width: 100%; height: 38px; border-radius: 10px; border: 1px solid var(--rp-line, #e2e8f0); background: var(--rp-surface, #fff); overflow: hidden; }
    .sd-time-box:hover, .sd-time-box:focus-within { border-color: var(--rp-accent, #1d78d8); }
    .sd-time-input { flex: 1 1 auto; min-width: 0; height: 100%; padding: 0 4px 0 10px; border: 0; outline: none; background: transparent; color: var(--rp-text, #0f172a); font-size: 13px; font-weight: 600; }
    .sd-time-toggle { display: inline-flex; align-items: center; justify-content: center; width: 32px; height: 100%; border: 0; background: none; color: var(--rp-muted, #64748b); cursor: pointer; flex-shrink: 0; }
    .sd-time-toggle:hover { color: var(--rp-accent, #1d78d8); }
    .sd-time-menu { position: absolute; left: 0; right: 0; top: calc(100% + 4px); z-index: 70; max-height: 220px; overflow-y: auto; padding: 4px; border-radius: 10px; border: 1px solid var(--rp-line, #e2e8f0); background: var(--rp-surface, #fff); box-shadow: 0 12px 28px rgba(15, 23, 42, 0.16); }
    .sd-time-opt { display: flex; align-items: center; justify-content: space-between; width: 100%; padding: 7px 10px; border: 0; border-radius: 7px; background: none; color: var(--rp-text, #0f172a); font-size: 13px; font-weight: 600; text-align: left; cursor: pointer; }
    .sd-time-opt:hover { background: var(--rp-soft, #eff6ff); color: var(--rp-accent, #1d78d8); }
    .sd-time-opt.on { background: var(--rp-accent, #1d78d8); color: #fff; }
    .dl-back { position: fixed; top: 64px; right: 0; bottom: 0; left: 0; z-index: 65; display: flex; justify-content: flex-end; background: rgba(15, 23, 42, 0.4); }
    .dl-drawer { width: min(680px, 100%); height: 100%; display: flex; flex-direction: column; background: var(--rp-surface, #fff); box-shadow: -12px 0 40px rgba(15, 23, 42, 0.25); }
    .dl-head { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 14px 18px; border-bottom: 1px solid var(--rp-line, #e2e8f0); flex-shrink: 0; }
    .dl-head h3 { font-size: 16px; font-weight: 800; }
    .dl-head small { display: block; color: var(--rp-muted, #64748b); font-size: 12px; font-weight: 600; }
    .dl-toolbar { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; padding: 10px 18px; border-bottom: 1px solid var(--rp-line, #e2e8f0); background: var(--rp-head, #f8fafc); flex-shrink: 0; }
    .dl-body { flex: 1 1 auto; min-height: 0; overflow-y: auto; padding: 14px 18px; display: flex; flex-direction: column; gap: 10px; }
    .dl-foot { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 12px 18px; border-top: 1px solid var(--rp-line, #e2e8f0); flex-shrink: 0; }
    .dl-item { border: 1px solid var(--rp-line, #e2e8f0); border-radius: 12px; padding: 12px; background: var(--rp-surface, #fff); display: flex; flex-direction: column; gap: 6px; }
    .dl-meta { display: flex; flex-wrap: wrap; gap: 8px; font-size: 11.5px; color: var(--rp-muted, #64748b); }
    .dl-recips { display: flex; flex-direction: column; gap: 4px; margin-top: 4px; padding-top: 6px; border-top: 1px dashed var(--rp-line, #e2e8f0); font-size: 12px; }
    .dl-recip { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; }
  `,
  template: `
    <rp-page [title]="'REPORTS.SCHEDULED_REPORTS' | translate" [heading]="true" backLink="/reports" [exportable]="true" (exported)="export()">
      <ng-container filters>
        <input class="rp-input" style="width: 220px" type="search" [placeholder]="'REPORTS.SEARCH_SCHEDULED_PLACEHOLDER' | translate" [ngModel]="query()" (ngModelChange)="query.set($event); page.set(1)" [attr.aria-label]="'REPORTS.SEARCH_SCHEDULED_ARIA' | translate" />
        <select class="rp-select" [attr.aria-label]="'REPORTS.STATUS_FILTER_ARIA' | translate" [ngModel]="status()" (ngModelChange)="status.set($event); page.set(1)">
          <option value="all">{{ 'REPORTS.FILTER_ALL' | translate }}</option><option value="active">{{ 'COMMON.ACTIVE' | translate }}</option><option value="paused">{{ 'REPORTS.PAUSED' | translate }}</option>
        </select>
        <button type="button" class="rp-btn" data-sd-open-logs (click)="openLogs()"><span class="material-icons-outlined">mail</span>Delivery Logs</button>
        <button type="button" class="rp-btn primary" (click)="open()"><span class="material-icons-outlined">add</span>{{ 'REPORTS.SCHEDULE_REPORT' | translate }}</button>
      </ng-container>

      <section class="rp-card">
        <div class="rp-card-head"><h3 class="rp-card-title">{{ rows().length }} {{ 'REPORTS.SCHEDULED_DISPATCHES' | translate }}</h3></div>
        <div class="rp-table-wrap">
          <table class="rp-table">
            <thead><tr><th>{{ 'REPORTS.COL_REPORT_NAME' | translate }}</th><th>{{ 'COMMON.TYPE' | translate }}</th><th>{{ 'REPORTS.COL_FREQUENCY' | translate }}</th><th>{{ 'REPORTS.FORMAT' | translate }}</th><th>{{ 'ALERTS.TAB_RECIPIENTS' | translate }}</th><th>{{ 'REPORTS.COL_LAST_RUN' | translate }}</th><th>{{ 'REPORTS.COL_NEXT_RUN' | translate }}</th><th>{{ 'COMMON.STATUS' | translate }}</th><th class="ctr">{{ 'COMMON.ACTIONS' | translate }}</th></tr></thead>
            <tbody>
              @for (s of paged(); track s.id) {
                <tr>
                  <td class="font-bold">{{ s.name }}</td><td>{{ s.kind }}</td><td>{{ when(s) }}</td><td>{{ s.format }}</td><td>{{ s.recipients }}</td><td>{{ s.lastRun }}</td><td>{{ s.active ? s.nextRun : '—' }}</td>
                  <td>
                    <button type="button" [class]="'rp-pill cursor-pointer ' + (s.active ? 'green' : 'gray')" (click)="toggle(s)" [title]="(s.active ? 'REPORTS.PAUSE_SCHEDULE' : 'REPORTS.RESUME_SCHEDULE') | translate">● {{ (s.active ? 'COMMON.ACTIVE' : 'REPORTS.PAUSED') | translate }}</button>
                  </td>
                  <td class="ctr">
                    <button type="button" class="rp-icon-btn" data-sd-row-logs title="Delivery Logs" (click)="openLogs(s)"><span class="material-icons-outlined">history</span></button>
                    <button type="button" class="rp-icon-btn" [title]="'COMMON.EDIT' | translate" (click)="open(s)"><span class="material-icons-outlined">edit</span></button>
                    <button type="button" class="rp-icon-btn danger" [title]="'COMMON.DELETE' | translate" (click)="remove(s)"><span class="material-icons-outlined">delete</span></button>
                    <button type="button" class="rp-icon-btn" [title]="'REPORTS.RUN_NOW' | translate" (click)="run(s)"><span class="material-icons-outlined">play_arrow</span></button>
                  </td>
                </tr>
              } @empty {
                <tr><td colspan="9" class="ctr">{{ (all().length ? 'REPORTS.NO_SCHEDULED_MATCH' : 'REPORTS.NO_SCHEDULED_YET') | translate }}</td></tr>
              }
            </tbody>
          </table>
        </div>
        <app-pagination [totalItems]="rows().length" [currentPage]="page()" [pageSize]="size()" [itemLabel]="'REPORTS.SCHEDULES_LOWER' | translate" (pageChange)="page.set($event)" (pageSizeChange)="size.set($event); page.set(1)" />
      </section>

      @if (draft(); as d) {
        <div class="sd-back" (click)="close()">
          <div class="sd" role="dialog" aria-modal="true" aria-labelledby="sd-title" (click)="$event.stopPropagation(); timeOpen.set(false)">
            <div class="sd-head">
              <h3 id="sd-title">{{ (editId() ? 'REPORTS.EDIT_SCHEDULE' : 'REPORTS.SCHEDULE_A_REPORT') | translate }}<small>{{ 'REPORTS.STEP_WORD' | translate }} {{ step() }} {{ 'COMMON.OF' | translate }} 2 · {{ (step() === 1 ? 'REPORTS.STEP1_CHOOSE_TYPE' : 'REPORTS.STEP2_CHOOSE_REPORT') | translate }}</small></h3>
              <button type="button" class="sd-x" (click)="close()" [attr.aria-label]="'COMMON.CLOSE' | translate"><span class="material-icons-outlined">close</span></button>
            </div>

            @if (step() === 1) {
              <div class="sd-body">
                <div class="sd-kinds">
                  <button type="button" class="sd-kind" (click)="pickKind('Inbuilt')">
                    <span class="material-icons-outlined">assessment</span><b>{{ 'REPORTS.INBUILT_REPORT' | translate }}</b><small>{{ 'REPORTS.INBUILT_DESC' | translate }}</small>
                  </button>
                  <button type="button" class="sd-kind" (click)="pickKind('Custom')">
                    <span class="material-icons-outlined">dashboard_customize</span><b>{{ 'REPORTS.CUSTOM_REPORT' | translate }}</b><small>{{ 'REPORTS.CUSTOM_DESC' | translate }}</small>
                  </button>
                </div>
              </div>
            } @else {
              <div class="sd-body">
                <label>{{ d.kind }} {{ 'REPORTS.REPORT_LOWER' | translate }}
                  @if (d.kind === 'Inbuilt') {
                    <select class="rp-select" [ngModel]="d.report" (ngModelChange)="pickReport($event)">
                      <option value="" disabled>{{ 'REPORTS.SELECT_A_REPORT' | translate }}</option>
                      @for (g of inbuilt; track g.domain) {
                        <optgroup [label]="g.domain">@for (r of g.reports; track r.key) {<option [value]="r.key">{{ r.name }}</option>}</optgroup>
                      }
                    </select>
                  } @else if (custom().length) {
                    <select class="rp-select" [ngModel]="d.report" (ngModelChange)="pickReport($event)">
                      <option value="" disabled>{{ 'REPORTS.SELECT_A_REPORT' | translate }}</option>
                      @for (r of custom(); track r.id) {<option [value]="r.id">{{ r.name }}</option>}
                    </select>
                  } @else {
                    <span class="err">{{ 'REPORTS.NO_SAVED_CUSTOM' | translate }} <a routerLink="/reports/builder">{{ 'REPORTS.BUILD_ONE_LINK' | translate }}</a>, {{ 'REPORTS.SCHEDULE_IT_HERE' | translate }}</span>
                  }
                </label>
                <label>{{ 'REPORTS.SCHEDULE_NAME' | translate }}<input class="rp-input" [ngModel]="d.name" (ngModelChange)="set({ name: $event })" [placeholder]="'REPORTS.SCHEDULE_NAME_PLACEHOLDER' | translate" /></label>
                <div class="row">
                  <label>{{ 'REPORTS.COL_FREQUENCY' | translate }}
                    <select class="rp-select" [ngModel]="d.frequency" (ngModelChange)="setFrequency($event)">
                      @for (f of freqs; track f) {<option [value]="f">{{ freqKey(f) | translate }}</option>}
                    </select>
                  </label>
                  @if (d.frequency === 'Weekly') {
                    <label>{{ 'REPORTS.DAY_LABEL' | translate }}<select class="rp-select" [ngModel]="d.day" (ngModelChange)="set({ day: +$event })">@for (w of weekdays; track $index) {<option [value]="$index">{{ w }}</option>}</select></label>
                  }
                  @if (d.frequency === 'Monthly') {
                    <label>{{ 'REPORTS.DAY_OF_MONTH' | translate }}<select class="rp-select" [ngModel]="d.day" (ngModelChange)="set({ day: +$event })">@for (n of monthDays; track n) {<option [value]="n">{{ n }}</option>}</select></label>
                  }
                  <div class="flex flex-col gap-[5px]" style="font-size: 12px; font-weight: 700; color: var(--rp-muted, #64748b)">
                    <span>{{ (d.frequency === 'Hourly' ? 'REPORTS.AT_MINUTE' : 'ALERTS.COL_TIME') | translate }}</span>
                    <div class="sd-time-wrap" (click)="$event.stopPropagation()">
                      <div class="sd-time-box">
                        <input
                          type="text"
                          class="sd-time-input"
                          data-sd-time-input
                          [ngModel]="timeText()"
                          (ngModelChange)="onTimeType($event)"
                          (focus)="timeOpen.set(true)"
                          (click)="timeOpen.set(true)"
                          (blur)="commitTime()"
                          (keydown.enter)="$event.preventDefault(); commitTime(); timeOpen.set(false)"
                          (keydown.escape)="timeOpen.set(false)"
                          [placeholder]="d.frequency === 'Hourly' ? ':00' : '08:00 AM'"
                          [attr.aria-label]="(d.frequency === 'Hourly' ? 'REPORTS.AT_MINUTE' : 'ALERTS.COL_TIME') | translate"
                          autocomplete="off"
                        />
                        <button type="button" class="sd-time-toggle" data-sd-time-btn (click)="timeOpen.set(!timeOpen())" [attr.aria-expanded]="timeOpen()" aria-haspopup="listbox" [attr.aria-label]="'ALERTS.COL_TIME' | translate">
                          <span class="material-icons-outlined" style="font-size: 18px">schedule</span>
                        </button>
                      </div>
                      @if (timeOpen()) {
                        <div class="sd-time-menu" role="listbox" data-sd-time-menu>
                          @for (opt of (d.frequency === 'Hourly' ? minuteOptions : timeOptions); track opt.value) {
                            <button type="button" role="option" class="sd-time-opt" [class.on]="isTimeSelected(d, opt.value)" [attr.aria-selected]="isTimeSelected(d, opt.value)" (mousedown)="$event.preventDefault()" (click)="pickTime(opt.value)">
                              <span>{{ opt.label }}</span>
                              @if (isTimeSelected(d, opt.value)) {<span class="material-icons-outlined" style="font-size: 16px">check</span>}
                            </button>
                          }
                        </div>
                      }
                    </div>
                  </div>
                  <label>{{ 'REPORTS.FORMAT' | translate }}<select class="rp-select" [ngModel]="d.format" (ngModelChange)="set({ format: $event })">@for (f of formats; track f) {<option [value]="f">{{ f }}</option>}</select></label>
                </div>
                <div class="flex flex-col gap-1.5">
                  <span style="font-size: 12px; font-weight: 700; color: var(--rp-muted, #64748b)">{{ 'ALERTS.TAB_RECIPIENTS' | translate }}</span>
                  @if (recipientList().length) {
                    <div class="sd-chips" data-sd-chips>
                      @for (m of recipientList(); track m) {
                        <span class="sd-chip">
                          {{ m }}
                          <button type="button" (click)="removeRecipient(m)" [attr.aria-label]="('COMMON.REMOVE' | translate) + ' ' + m"><span class="material-icons-outlined" style="font-size: 15px">close</span></button>
                        </span>
                      }
                    </div>
                  }
                  <div class="sd-mail-row">
                    <input #mailInput class="rp-input flex-1" type="email" [ngModel]="newRecipient()" (ngModelChange)="newRecipient.set($event); recipientError.set('')" (keydown.enter)="$event.preventDefault(); addRecipient(mailInput)" [placeholder]="recipientList().length ? 'Add another email…' : 'ops@company.com'" [attr.aria-label]="'REPORTS.RECIPIENT_EMAIL_ARIA' | translate" autocomplete="off" />
                    <button type="button" class="sd-add-btn" data-sd-add-mail (click)="addRecipient(mailInput)" [title]="'COMMON.ADD' | translate" [attr.aria-label]="'COMMON.ADD' | translate">
                      <span class="material-icons-outlined" style="font-size: 20px">add</span>
                    </button>
                  </div>
                  @if (recipientError()) {<span class="err">{{ recipientError() }}</span>}
                </div>
                @if (problem(); as p) {<span class="err">{{ p }}</span>} @else {<small class="rp-axis">{{ 'REPORTS.FIRST_RUN' | translate }}: {{ firstRun() }}</small>}
              </div>
            }

            <div class="sd-foot">
              <button type="button" class="rp-btn" (click)="step() === 1 || editId() ? close() : step.set(1)">{{ (step() === 1 || editId() ? 'COMMON.CANCEL' : 'COMMON.BACK') | translate }}</button>
              @if (step() === 2) {<button type="button" class="rp-btn primary" [disabled]="!!problem()" (click)="save()">{{ (editId() ? 'COMMON.SAVE_CHANGES' : 'REPORTS.SCHEDULE_BTN') | translate }}</button>}
            </div>
          </div>
        </div>
      }

      @if (logsOpen()) {
        <div class="dl-back" (click)="closeLogs()">
          <aside class="dl-drawer" role="dialog" aria-modal="true" aria-label="Email Delivery Logs" data-sd-logs-drawer (click)="$event.stopPropagation()">
            <div class="dl-head">
              <div>
                <h3>Email Delivery Logs</h3>
                <small>{{ logsTarget() ? logsTarget()!.name : 'All scheduled reports' }}</small>
              </div>
              <button type="button" class="sd-x" (click)="closeLogs()" [attr.aria-label]="'COMMON.CLOSE' | translate"><span class="material-icons-outlined">close</span></button>
            </div>
            <div class="dl-toolbar">
              <select class="rp-select" data-sd-log-status [ngModel]="logStatus()" (ngModelChange)="logStatus.set($event); loadLogs()" aria-label="Filter delivery log status">
                <option value="all">All statuses</option>
                <option value="SENT">SENT</option>
                <option value="PARTIAL">PARTIAL</option>
                <option value="FAILED">FAILED</option>
                <option value="PENDING">PENDING</option>
                <option value="SKIPPED">SKIPPED</option>
              </select>
              <button type="button" class="rp-btn" (click)="loadLogs()"><span class="material-icons-outlined">refresh</span>Refresh</button>
              <span class="ml-auto text-xs font-semibold" style="color: var(--rp-muted, #64748b)">{{ logs().length }} log{{ logs().length === 1 ? '' : 's' }}</span>
            </div>
            <div class="dl-body">
              @if (logsLoading()) {
                <p class="py-8 text-center text-xs" style="color: var(--rp-muted, #64748b)">Loading delivery logs…</p>
              } @else if (logsError()) {
                <p class="py-8 text-center text-xs font-semibold text-red-600">{{ logsError() }}</p>
              } @else {
                @for (log of logs(); track log.logId) {
                  <article class="dl-item" data-sd-log-item>
                    <div class="flex flex-wrap items-center justify-between gap-2">
                      <div class="min-w-0">
                        <b class="block truncate text-sm">{{ log.scheduleName }}</b>
                        <span class="text-[11px]" style="color: var(--rp-muted, #64748b)">{{ log.report }} · {{ log.format }} · {{ log.trigger }}</span>
                      </div>
                      <div class="flex items-center gap-1.5">
                        <span [class]="'rp-pill ' + logPill(log.status)">{{ log.status }}</span>
                        @if (log.status === 'FAILED' || log.status === 'PARTIAL') {
                          <button type="button" class="rp-btn !h-7 !px-2.5 !text-xs" data-sd-retry-log [disabled]="retryingLogId() === log.logId" (click)="retryLog(log)">
                            <span class="material-icons-outlined" style="font-size: 15px">replay</span>{{ retryingLogId() === log.logId ? 'Retrying…' : 'Retry' }}
                          </button>
                        }
                      </div>
                    </div>
                    <div class="dl-meta">
                      <span>Mail sent: <b>{{ log.mailSent ? 'Yes' : 'No' }}</b></span>
                      <span>Sent: <b>{{ log.sentCount }}</b></span>
                      <span>Failed: <b>{{ log.failedCount }}</b></span>
                      <span>Rows: <b>{{ log.rowCount }}</b></span>
                      <span>Duration: <b>{{ log.durationMs }} ms</b></span>
                      @if (log.startedAt) {<span>Started: {{ log.startedAt }}</span>}
                    </div>
                    @if (log.errorMessage) {
                      <p class="text-xs font-semibold text-red-600">{{ log.errorMessage }}</p>
                    }
                    @if (log.recipients.length) {
                      <div class="dl-recips">
                        @for (r of log.recipients; track r.email) {
                          <div class="dl-recip">
                            <span class="font-semibold">{{ r.email }}</span>
                            <span [class]="'rp-pill ' + logPill(r.status)">{{ r.status }}</span>
                            @if (r.errorMessage) {<span class="text-[11px] text-red-600">{{ r.errorMessage }}</span>}
                          </div>
                        }
                      </div>
                    }
                  </article>
                } @empty {
                  <p class="py-8 text-center text-xs" style="color: var(--rp-muted, #64748b)">No delivery logs found.</p>
                }
              }
            </div>
            <div class="dl-foot">
              <span class="text-[11px]" style="color: var(--rp-muted, #64748b)">Failed or partial runs also appear in the notification bell.</span>
              <button type="button" class="rp-btn" (click)="closeLogs()">{{ 'COMMON.CLOSE' | translate }}</button>
            </div>
          </aside>
        </div>
      }

      @if (toast()) {
        <div class="rp-toast" role="status"><span class="material-icons-outlined">check_circle</span>{{ toast() }}</div>
      }
    </rp-page>
  `,
})
export class ScheduledComponent {
  private readonly i18n = inject(LocalizationService);
  private readonly api = inject(ReportsApiService);
  private readonly bell = inject(NotificationsFeedService, { optional: true });
  private readonly notifiedFailures = new Set<string>();
  readonly inbuilt = INBUILT;
  readonly freqs: Freq[] = ['Hourly', 'Daily', 'Weekly', 'Monthly'];
  readonly formats: ScheduledReport['format'][] = ['CSV', 'Excel'];
  readonly weekdays = WEEKDAYS;
  readonly monthDays = Array.from({ length: 28 }, (_, i) => i + 1);

  public readonly all = signal<ScheduledReport[]>(this.load());
  public readonly query = signal('');
  public readonly status = signal<'all' | 'active' | 'paused'>('all');
  public readonly page = signal(1);
  public readonly size = signal(10);
  public readonly toast = signal('');

  /** The dialog: the schedule being added or edited (null = closed), its step and the edited row's id. */
  public readonly draft = signal<Draft | null>(null);
  public readonly step = signal<1 | 2>(1);
  public readonly editId = signal<number | null>(null);
  public readonly custom = signal(savedReports.list());
  public readonly newRecipient = signal('');
  public readonly recipientError = signal('');
  public readonly timeOpen = signal(false);
  public readonly timeText = signal('08:00 AM');
  public readonly timeOptions = TIME_OPTIONS;
  public readonly minuteOptions = MINUTE_OPTIONS;
  public readonly formatTime = formatTime12h;
  public readonly recipientList = computed(() =>
    (this.draft()?.recipients ?? '').split(/[,;]/).map((m) => m.trim()).filter(Boolean),
  );

  // Delivery Logs drawer state
  public readonly logsOpen = signal(false);
  public readonly logsTarget = signal<ScheduledReport | null>(null);
  public readonly logs = signal<DeliveryLogItem[]>([]);
  public readonly logsLoading = signal(false);
  public readonly logsError = signal('');
  public readonly logStatus = signal<'all' | DeliveryStatus>('all');
  public readonly retryingLogId = signal('');

  constructor() {
    effect(() => {
      try { localStorage.setItem(STORE, JSON.stringify(this.all())); } catch { /* storage blocked: kept for this visit */ }
    });
    this.loadFromServer();
  }

  private loadFromServer(): void {
    this.api.listSchedules({ page: 1, pageSize: 10 }).subscribe({
      next: (res) => {
        if (!res.items.length && this.all().length) return;
        this.all.set(res.items);
      },
      error: () => { /* keep localStorage cache when backend is unavailable */ },
    });
    this.api.deliveryLogs({ status: 'FAILED', page: 1, pageSize: 10 }).subscribe({
      next: (res) => this.notifyFailedLogs(res.items),
      error: () => { /* ignore silent background check errors */ },
    });
  }

  private notifyFailedLogs(items: DeliveryLogItem[]): void {
    if (!this.bell) return;
    for (const log of items) {
      if ((log.status !== 'FAILED' && log.status !== 'PARTIAL') || this.notifiedFailures.has(log.logId)) continue;
      this.notifiedFailures.add(log.logId);
      this.bell.addActivity(
        `Scheduled report ${log.status === 'FAILED' ? 'failed' : 'partially failed'}`,
        `${log.scheduleName}: ${log.failedCount} failed${log.errorMessage ? ' — ' + log.errorMessage : ''}`,
        { module: 'REPORTS', severity: log.status === 'FAILED' ? 'high' : 'medium', route: '/reports/scheduled' },
      );
    }
  }

  private load(): ScheduledReport[] {
    try { return (JSON.parse(localStorage.getItem(STORE) ?? '[]') as ScheduledReport[]).map((s) => ({ ...s, report: MOVED_REPORTS[s.report] ?? s.report, format: s.format === 'Excel' ? 'Excel' : 'CSV' })); } catch { return []; }
  }

  public readonly rows = computed(() => {
    const q = this.query().trim().toLowerCase();
    const st = this.status();
    return this.all().filter((s) => (!q || s.name.toLowerCase().includes(q) || s.recipients.toLowerCase().includes(q)) && (st === 'all' || (st === 'active') === s.active));
  });
  public readonly paged = computed(() => this.rows().slice((this.page() - 1) * this.size(), this.page() * this.size()));

  /** "Weekly, Monday 08:00" etc. */
  public when(s: Pick<ScheduledReport, 'frequency' | 'time' | 'day'>): string {
    if (s.frequency === 'Hourly') return `Hourly at :${s.time.slice(3)}`;
    if (s.frequency === 'Weekly') return `Weekly, ${WEEKDAYS[s.day]} ${s.time}`;
    if (s.frequency === 'Monthly') return `Monthly, day ${s.day} ${s.time}`;
    return `Daily ${s.time}`;
  }

  public open(s?: ScheduledReport): void {
    this.custom.set(savedReports.list());
    this.api.listCustom({ page: 1, pageSize: 100 }).subscribe({
      next: (res) => { if (res.items.length) this.custom.set(res.items); },
      error: () => { /* keep local custom reports */ },
    });
    this.editId.set(s?.id ?? null);
    this.step.set(s ? 2 : 1);
    this.newRecipient.set('');
    this.recipientError.set('');
    this.timeOpen.set(false);
    this.draft.set(
      s
        ? { name: s.name, kind: s.kind, report: s.report, frequency: s.frequency, time: s.time, day: s.day, format: s.format, recipients: s.recipients }
        : { name: '', kind: 'Inbuilt', report: '', frequency: 'Daily', time: '08:00', day: 1, format: 'CSV', recipients: '' },
    );
    const cur = this.draft()!;
    this.timeText.set(cur.frequency === 'Hourly' ? `:${cur.time.slice(3)}` : formatTime12h(cur.time));
  }
  public close(): void {
    this.newRecipient.set('');
    this.recipientError.set('');
    this.timeOpen.set(false);
    this.draft.set(null);
  }
  public isTimeSelected(d: Draft, value: string): boolean {
    return d.frequency === 'Hourly' ? d.time.slice(3) === value.slice(3) : d.time === value;
  }
  public setFrequency(frequency: Freq): void {
    this.set({ frequency, day: 1 });
    const d = this.draft();
    if (d) this.timeText.set(frequency === 'Hourly' ? `:${d.time.slice(3)}` : formatTime12h(d.time));
  }
  public onTimeType(raw: string): void {
    this.timeText.set(raw);
    const d = this.draft();
    if (!d) return;
    const parsed = parseTimeInput(raw, d.frequency === 'Hourly');
    if (parsed) this.set({ time: parsed });
  }
  public commitTime(): void {
    const d = this.draft();
    if (!d) return;
    const hourly = d.frequency === 'Hourly';
    const parsed = parseTimeInput(this.timeText(), hourly);
    const finalTime = parsed ?? d.time;
    this.set({ time: finalTime });
    this.timeText.set(hourly ? `:${finalTime.slice(3)}` : formatTime12h(finalTime));
  }
  public pickTime(value: string): void {
    const d = this.draft();
    this.set({ time: value });
    this.timeText.set(d?.frequency === 'Hourly' ? `:${value.slice(3)}` : formatTime12h(value));
    this.timeOpen.set(false);
  }
  public addRecipient(input?: HTMLInputElement): void {
    const raw = this.newRecipient().trim();
    if (!raw) {
      input?.focus();
      return;
    }
    const entered = raw.split(/[,;]/).map((m) => m.trim()).filter(Boolean);
    const bad = entered.find((m) => !EMAIL.test(m));
    if (bad) {
      this.recipientError.set(`"${bad}" ${this.i18n.translate('REPORTS.NOT_EMAIL_ERR')}`);
      return;
    }
    const merged = [...this.recipientList()];
    for (const m of entered) {
      if (!merged.some((x) => x.toLowerCase() === m.toLowerCase())) merged.push(m);
    }
    this.set({ recipients: merged.join(', ') });
    this.newRecipient.set('');
    this.recipientError.set('');
    input?.focus();
  }
  public removeRecipient(email: string): void {
    this.set({ recipients: this.recipientList().filter((m) => m !== email).join(', ') });
  }
  public set(patch: Partial<Draft>): void {
    this.draft.update((d) => (d ? { ...d, ...patch } : d));
  }
  public pickKind(kind: Draft['kind']): void {
    this.set({ kind, report: '', name: '' });
    this.step.set(2);
  }
  /** Picking a report fills the name (until the user typed their own). */
  public pickReport(report: string): void {
    const d = this.draft();
    if (!d) return;
    const names = [...INBUILT.flatMap((g) => g.reports.map((r) => [r.key, r.name])), ...this.custom().map((r) => [r.id, r.name])];
    const nameOf = (k: string) => names.find(([key]) => key === k)?.[1] ?? '';
    this.set({ report, name: !d.name || d.name === nameOf(d.report) ? nameOf(report) : d.name });
  }

  public freqKey(f: Freq): string {
    return `REPORTS.FREQ_${f.toUpperCase()}`;
  }

  /** What stops the schedule from being saved, or '' when it can be. */
  public readonly problem = computed(() => {
    const d = this.draft();
    if (!d) return '';
    if (!d.report) return this.i18n.translate('REPORTS.SELECT_REPORT_ERR');
    if (!d.name.trim()) return this.i18n.translate('REPORTS.GIVE_SCHEDULE_NAME');
    const mails = d.recipients.split(/[,;]/).map((m) => m.trim()).filter(Boolean);
    if (!mails.length) return this.i18n.translate('REPORTS.ADD_RECIPIENT_ERR');
    const bad = mails.find((m) => !EMAIL.test(m));
    return bad ? `"${bad}" ${this.i18n.translate('REPORTS.NOT_EMAIL_ERR')}` : '';
  });
  public readonly firstRun = computed(() => {
    const d = this.draft();
    return d ? fmt(nextRun(d)) : '';
  });

  private toPayload(d: Draft): SchedulePayload {
    return {
      name: d.name.trim(),
      kind: d.kind,
      report: d.report,
      frequency: d.frequency,
      time: d.time,
      day: d.day,
      timezone: 'Asia/Kolkata',
      format: d.format,
      recipients: d.recipients.split(/[,;]/).map((m) => m.trim()).filter(Boolean),
    };
  }

  public save(): void {
    const d = this.draft();
    if (!d) return;
    this.commitTime();
    if (this.newRecipient().trim()) {
      this.addRecipient();
      if (this.recipientError()) return;
    }
    const current = this.draft();
    if (!current || this.problem()) return;
    const recipients = current.recipients.split(/[,;]/).map((m) => m.trim()).filter(Boolean).join(', ');
    const row = { ...current, name: current.name.trim(), recipients, nextRun: fmt(nextRun(current)) };
    const id = this.editId();
    const existing = id ? this.all().find((x) => x.id === id) : undefined;
    const commitLocal = (saved?: ScheduledReport) => {
      if (id) this.all.update((l) => l.map((x) => (x.id === id ? (saved ?? { ...x, ...row }) : x)));
      else this.all.update((l) => [saved ?? { ...row, id: Date.now(), lastRun: '—', active: true }, ...l]);
      const finalName = saved?.name ?? row.name;
      const finalNext = saved?.nextRun ?? row.nextRun;
      this.say(id ? `${this.i18n.translate('REPORTS.SAVED_WORD')} "${finalName}".` : `${this.i18n.translate('REPORTS.SCHEDULED_WORD')} "${finalName}". ${this.i18n.translate('REPORTS.FIRST_RUN')} ${finalNext}.`);
      this.close();
    };
    const payload = this.toPayload(current);
    const req$ = existing?.serverId
      ? this.api.updateSchedule(existing.serverId, payload)
      : this.api.createSchedule(payload);
    req$.subscribe({
      next: (saved) => commitLocal(saved),
      error: () => commitLocal(),
    });
  }

  public toggle(s: ScheduledReport): void {
    const nextActive = !s.active;
    const applyLocal = (updated?: ScheduledReport) => {
      this.all.update((l) => l.map((x) => (x.id === s.id ? (updated ?? { ...x, active: nextActive, nextRun: fmt(nextRun(x)) }) : x)));
    };
    if (!s.serverId) return applyLocal();
    this.api.setScheduleStatus(s.serverId, nextActive).subscribe({
      next: (updated) => applyLocal(updated),
      error: () => applyLocal(),
    });
  }
  public remove(s: ScheduledReport): void {
    const applyLocal = () => {
      this.all.update((l) => l.filter((x) => x.id !== s.id));
      this.say(`${this.i18n.translate('REPORTS.DELETED_WORD')} "${s.name}".`);
    };
    if (!s.serverId) return applyLocal();
    this.api.deleteSchedule(s.serverId).subscribe({ next: applyLocal, error: applyLocal });
  }
  public run(s: ScheduledReport): void {
    const fallback = () => {
      this.all.update((l) => l.map((x) => (x.id === s.id ? { ...x, lastRun: fmt(new Date()) } : x)));
      this.say(`"${s.name}" ${this.i18n.translate('REPORTS.RUN_NOW_NOTE')}`);
    };
    if (!s.serverId) return fallback();
    this.api.runScheduleNow(s.serverId).subscribe({
      next: (res) => {
        this.all.update((l) => l.map((x) => (x.id === s.id ? { ...x, lastRun: fmt(new Date()), lastRunStatus: res.status || 'QUEUED' } : x)));
        this.say(`"${s.name}" queued (Log ID: ${res.logId}).`);
      },
      error: fallback,
    });
  }

  public openLogs(s?: ScheduledReport): void {
    this.logsTarget.set(s ?? null);
    this.logStatus.set('all');
    this.logsOpen.set(true);
    this.loadLogs();
  }
  public closeLogs(): void {
    this.logsOpen.set(false);
    this.logsTarget.set(null);
  }
  public loadLogs(): void {
    const target = this.logsTarget();
    const status = this.logStatus() === 'all' ? undefined : this.logStatus();
    this.logsLoading.set(true);
    this.logsError.set('');
    const req$ = target?.serverId
      ? this.api.scheduleLogs(target.serverId, { status, page: 1, pageSize: 25 })
      : this.api.deliveryLogs({ status, page: 1, pageSize: 25 });
    req$.subscribe({
      next: (res) => {
        this.logs.set(res.items);
        this.logsLoading.set(false);
        this.notifyFailedLogs(res.items);
      },
      error: () => {
        this.logs.set([]);
        this.logsLoading.set(false);
        this.logsError.set('Could not load delivery logs from the server.');
      },
    });
  }
  public retryLog(log: DeliveryLogItem): void {
    this.retryingLogId.set(log.logId);
    this.api.retryDeliveryLog(log.logId).subscribe({
      next: (res) => {
        this.retryingLogId.set('');
        this.say(`Retry queued for "${log.scheduleName}" (${res.status || 'PENDING'}).`);
        this.loadLogs();
      },
      error: () => {
        this.retryingLogId.set('');
        this.say(`Could not retry delivery log ${log.logId}.`);
      },
    });
  }
  public logPill(status: string): string {
    const s = (status || '').toUpperCase();
    if (s === 'SENT') return 'green';
    if (s === 'PARTIAL') return 'amber';
    if (s === 'FAILED') return 'red';
    if (s === 'PENDING' || s === 'QUEUED') return 'blue';
    return 'gray';
  }

  /** Exports every schedule that matches the current search and status filter, not just the visible page. */
  public export(): void {
    downloadCsv('scheduled-reports', this.i18n.translate('REPORTS.SCHEDULED_REPORTS'), this.i18n.translate('COMMON.ALL'), [
      {
        title: this.i18n.translate('REPORTS.SCHEDULED_REPORTS'),
        head: [
          this.i18n.translate('REPORTS.COL_REPORT_NAME'), this.i18n.translate('COMMON.TYPE'), this.i18n.translate('REPORTS.COL_FREQUENCY'),
          this.i18n.translate('REPORTS.FORMAT'), this.i18n.translate('ALERTS.TAB_RECIPIENTS'), this.i18n.translate('REPORTS.COL_LAST_RUN'),
          this.i18n.translate('REPORTS.COL_NEXT_RUN'), this.i18n.translate('COMMON.STATUS'),
        ],
        rows: this.rows().map((s) => [s.name, s.kind, this.when(s), s.format, s.recipients, s.lastRun, s.nextRun, this.i18n.translate(s.active ? 'COMMON.ACTIVE' : 'REPORTS.PAUSED')]),
      },
    ]);
  }

  private say(msg: string): void {
    this.toast.set(msg);
    setTimeout(() => this.toast.set(''), 2500);
  }
}
