import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Subscription } from 'rxjs';
import { LocalizationService } from 'app/core/services/localization.service';
import { TranslatePipe } from 'shared/pipes';
import { RpPageComponent } from 'shared/components/organisms/rp/rp-page.component';
import { downloadExcel } from 'shared/components/organisms/rp/rp-export';
import {
  Chart, Field, OPS, Period, ReportSources, Row, Rule, SOURCES, SavedReport, SourceId,
  applyFilters, cellText, groupCounts, savedReports, sortRows, sourceOf, toCsv,
} from '../custom-report';
import { CustomReportPayload, CustomReportQueryRequest, ReportsApiService } from '../reports-api.service';
import { CATALOG_DOMAINS, CatalogDomain, DomainReport } from '../reports-demo.data';

/** Maps each built Catalog sub-report key to its live Custom Report source (and optional pre-filter rule). */
const SUB_SOURCE: Record<string, { source: SourceId; rule?: Rule }> = {
  executive: { source: 'executive-kpis' },
  'gate-operations': { source: 'gate' },
  'yard-utilization': { source: 'yard-utilization' },
  'location-list': { source: 'location-list' },
  'movement-trend': { source: 'yard' },
  'task-list': { source: 'tasks' },
  'equipment-register': { source: 'equipment' },
  'gate-master': { source: 'gate-master' },
  'sensor-master': { source: 'sensor-master' },
  'gate-passes': { source: 'gate-passes' },
  'gate-pass-list': { source: 'gate-passes' },
  'dwell-aging': { source: 'inventory' },
  'customs-cha': { source: 'holds' },
  alerts: { source: 'alerts' },
  'gate-exceptions': { source: 'gate-exceptions' },
  'task-exceptions': { source: 'tasks' },
  'yard-exceptions': { source: 'alerts', rule: { field: 'module', op: 'is', value: 'Yard' } },
  'operator-exceptions': { source: 'alerts', rule: { field: 'module', op: 'is', value: 'Operator' } },
  'hold-exceptions': { source: 'alerts', rule: { field: 'module', op: 'is', value: 'Holds' } },
  'inventory-exceptions': { source: 'alerts', rule: { field: 'module', op: 'is', value: 'Inventory' } },
  'device-exceptions': { source: 'alerts', rule: { field: 'module', op: 'is', value: 'Devices' } },
  'security-exceptions': { source: 'alerts', rule: { field: 'module', op: 'is', value: 'Security' } },
  'container-history': { source: 'container-history' },
  'task-audit': { source: 'task-audit' },
  'alert-settings-changes': { source: 'alert-settings-changes' },
};

const STEPS = [
  { title: 'REPORTS.STEP_COLUMNS_TITLE', hint: 'REPORTS.STEP_COLUMNS_HINT' },
  { title: 'REPORTS.STEP_FILTERS_TITLE', hint: 'REPORTS.STEP_FILTERS_HINT' },
  { title: 'REPORTS.STEP_SUMMARY_TITLE', hint: 'REPORTS.STEP_SUMMARY_HINT' },
  { title: 'REPORTS.STEP_SAVE_TITLE', hint: 'REPORTS.STEP_SAVE_HINT' },
];
const PERIODS: { id: Period; label: string }[] = [
  { id: 'all', label: 'REPORTS.PERIOD_ALL' }, { id: 'today', label: 'REPORTS.PERIOD_TODAY' }, { id: '7d', label: 'REPORTS.PERIOD_7D' }, { id: '30d', label: 'REPORTS.PERIOD_30D' },
];
const COLORS = ['#1d78d8', '#16aa69', '#f0a000', '#7c4dd8', '#e04848', '#29a3e8', '#f07a2a', '#6b7c93'];
const PREVIEW_ROWS = 200;

/**
 * Custom Report Builder: pick a data source, choose and order columns, filter, group with a chart, then save the report
 * to run again or download. The live preview on the right uses the real data (latest 200 records of the source).
 */
@Component({
  selector: 'app-report-builder',
  standalone: true,
  imports: [FormsModule, RpPageComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    `
      .cr-intro { margin-top: -6px; color: var(--rp-muted); font-size: 13px; }
      .cr-layout { display: grid; gap: 16px; grid-template-columns: minmax(0, 1fr); align-items: stretch; }
      @media (min-width: 1200px) {
        .cr-layout { grid-template-columns: minmax(380px, 440px) minmax(0, 1fr); height: calc(100dvh - 265px); min-height: 460px; }
      }
      .cr-left, .cr-preview { display: flex; flex-direction: column; height: 100%; min-height: 0; overflow: hidden; }
      .cr-step-body { flex: 1 1 auto; min-height: 0; overflow-y: auto; padding-right: 4px; }
      .cr-preview-body { flex: 1 1 auto; min-height: 0; overflow: auto; }

      .cr-stepper { display: flex; align-items: center; gap: 6px; flex-wrap: nowrap; overflow-x: auto; margin: 0 auto; }
      .cr-step { display: inline-flex; align-items: center; gap: 6px; padding: 5px 10px 5px 6px; border-radius: 9999px; font-size: 12px; font-weight: 700; color: var(--rp-muted); cursor: pointer; background: var(--rp-surface); border: 1px solid var(--rp-line); white-space: nowrap; transition: border-color 0.15s, background 0.15s; }
      .cr-step:hover:not(:disabled) { border-color: var(--rp-accent); background: var(--rp-soft); }
      .cr-step:disabled { opacity: 0.45; cursor: default; }
      .cr-step .dot { display: inline-flex; width: 22px; height: 22px; align-items: center; justify-content: center; border-radius: 9999px; background: var(--rp-head); border: 1px solid var(--rp-line); font-size: 11px; font-weight: 800; color: var(--rp-muted); flex-shrink: 0; }
      .cr-step.done { border-color: #16aa69; color: #0b7a47; }
      .cr-step.done .dot { background: #16aa69; border-color: #16aa69; color: #fff; }
      .cr-step.on { color: var(--rp-accent); border-color: var(--rp-accent); background: var(--rp-soft); }
      .cr-step.on .dot { background: var(--rp-accent); border-color: var(--rp-accent); color: #fff; }
      .cr-step-sep { color: var(--rp-line); font-size: 14px; flex-shrink: 0; }

      .cr-catalog-bar { display: flex; flex-direction: column; gap: 8px; padding: 10px 14px; }
      .cr-domains { display: grid; grid-template-columns: repeat(5, minmax(0, 1fr)); gap: 6px; }
      @media (max-width: 1100px) { .cr-domains { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
      @media (max-width: 640px) { .cr-domains { grid-template-columns: repeat(2, minmax(0, 1fr)); } }
      .cr-dom { display: inline-flex; align-items: center; justify-content: center; gap: 6px; height: 34px; padding: 0 10px; border-radius: 10px; border: 1px solid var(--rp-line); background: var(--rp-surface); color: var(--rp-text-2); font-size: 12px; font-weight: 700; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; cursor: pointer; transition: all 0.15s; }
      .cr-dom:hover { border-color: var(--rp-accent); background: var(--rp-soft); color: var(--rp-accent); }
      .cr-dom.on { background: var(--rp-accent); border-color: var(--rp-accent); color: #fff; }
      .cr-dom .material-icons-outlined { font-size: 17px; }
      .cr-subs { display: flex; flex-wrap: wrap; gap: 6px; align-items: center; padding-top: 8px; border-top: 1px dashed var(--rp-line); }
      .cr-sub-btn { display: inline-flex; align-items: center; gap: 6px; height: 30px; padding: 0 12px; border-radius: 9999px; border: 1px solid var(--rp-line); background: var(--rp-head); color: var(--rp-text-2); font-size: 12px; font-weight: 600; cursor: pointer; transition: all 0.15s; }
      .cr-sub-btn:hover:not(:disabled) { border-color: var(--rp-accent); color: var(--rp-accent); background: var(--rp-soft); }
      .cr-sub-btn.on { border-color: var(--rp-accent); background: var(--rp-soft); color: var(--rp-accent); font-weight: 800; box-shadow: 0 0 0 2px var(--rp-soft); }
      .cr-sub-btn:disabled { opacity: 0.45; cursor: not-allowed; }
      .cr-soon { font-size: 9px; font-weight: 800; text-transform: uppercase; letter-spacing: 0.04em; padding: 1px 5px; border-radius: 9999px; background: var(--rp-line); color: var(--rp-muted); }

      .cr-q { font-size: 16px; font-weight: 800; color: var(--rp-text); }
      .cr-sub { margin: 2px 0 14px; font-size: 12px; color: var(--rp-muted); }
      .cr-label { display: block; margin-bottom: 6px; font-size: 11px; font-weight: 800; text-transform: uppercase; letter-spacing: 0.05em; color: var(--rp-muted); }

      .cr-src { display: flex; gap: 12px; align-items: flex-start; width: 100%; padding: 14px; border: 1.5px solid var(--rp-line); border-radius: 14px; background: var(--rp-surface); text-align: left; cursor: pointer; transition: border-color 0.15s, box-shadow 0.15s; }
      .cr-src:hover { border-color: var(--rp-accent); }
      .cr-src.on { border-color: var(--rp-accent); box-shadow: 0 0 0 3px var(--rp-soft); }
      .cr-ic { display: flex; flex-shrink: 0; width: 40px; height: 40px; align-items: center; justify-content: center; border-radius: 12px; background: var(--rp-soft); color: var(--rp-accent); }
      .cr-src b { display: block; font-size: 14px; color: var(--rp-text); }
      .cr-src span.t { display: block; margin-top: 2px; font-size: 12px; color: var(--rp-muted); }
      .cr-check { margin-left: auto; color: var(--rp-accent); }

      .cr-field { display: flex; align-items: center; gap: 8px; padding: 7px 10px; border-radius: 9px; font-size: 13px; cursor: pointer; }
      .cr-field:hover { background: var(--rp-soft); }
      .cr-chosen { display: flex; align-items: center; gap: 6px; padding: 7px 8px; border: 1px solid var(--rp-line); border-radius: 10px; background: var(--rp-head); font-size: 12.5px; font-weight: 700; }
      .cr-chosen .n { display: flex; width: 20px; height: 20px; align-items: center; justify-content: center; border-radius: 6px; background: var(--rp-surface); color: var(--rp-muted); font-size: 10.5px; }
      .cr-mini { display: inline-flex; width: 26px; height: 26px; align-items: center; justify-content: center; border-radius: 7px; border: 0; background: none; color: var(--rp-muted); cursor: pointer; }
      .cr-mini:hover:not(:disabled) { background: var(--rp-surface); color: var(--rp-accent); }
      .cr-mini:disabled { opacity: 0.3; cursor: default; }
      .cr-mini .material-icons-outlined { font-size: 17px; }

      .cr-seg { display: inline-flex; flex-wrap: wrap; gap: 4px; padding: 3px; border-radius: 11px; background: var(--rp-head); border: 1px solid var(--rp-line); }
      .cr-seg button { display: inline-flex; align-items: center; gap: 5px; height: 30px; padding: 0 12px; border-radius: 8px; border: 0; background: none; font-size: 12px; font-weight: 700; color: var(--rp-muted); cursor: pointer; }
      .cr-seg button.on { background: var(--rp-surface); color: var(--rp-accent); box-shadow: var(--rp-shadow); }
      .cr-seg .material-icons-outlined { font-size: 16px; }

      .cr-rule { display: flex; flex-direction: column; gap: 6px; padding: 10px; border: 1px solid var(--rp-line); border-radius: 10px; background: var(--rp-head); }
      .cr-rule-row { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 6px; align-items: center; }
      .cr-rule-vals { display: grid; grid-template-columns: minmax(0, 0.9fr) minmax(0, 1.3fr); gap: 6px; align-items: center; }
      .cr-rule .rp-select, .cr-rule .rp-input { width: 100%; min-width: 0; background: var(--rp-surface); }
      .cr-active-filters { display: flex; flex-wrap: wrap; align-items: center; gap: 6px; margin-bottom: 10px; padding: 8px 10px; border: 1px solid var(--rp-line); border-radius: 10px; background: var(--rp-head); }
      .cr-group-box { max-height: 180px; overflow-y: auto; padding: 6px; border: 1px solid var(--rp-line); border-radius: 10px; background: var(--rp-surface); }
      .cr-chip { display: inline-flex; align-items: center; gap: 4px; padding: 3px 4px 3px 10px; border-radius: 9999px; background: var(--rp-soft); color: var(--rp-accent); font-size: 12px; font-weight: 700; }
      .cr-chip button { display: flex; border: 0; background: none; color: inherit; cursor: pointer; border-radius: 9999px; }

      .cr-foot { display: flex; flex-shrink: 0; align-items: center; gap: 8px; margin-top: 12px; padding-top: 12px; border-top: 1px solid var(--rp-line); background: var(--rp-surface); }

      .cr-empty { display: flex; flex-direction: column; align-items: center; gap: 8px; padding: 56px 16px; text-align: center; color: var(--rp-muted); }
      .cr-empty .material-icons-outlined { font-size: 44px; color: var(--rp-line); }
      .cr-bar { height: 10px; border-radius: 9999px; background: var(--rp-head); overflow: hidden; }
      .cr-bar i { display: block; height: 100%; border-radius: inherit; }
      .cr-donut { width: 132px; height: 132px; border-radius: 9999px; flex-shrink: 0; -webkit-mask: radial-gradient(circle, transparent 54%, #000 55%); mask: radial-gradient(circle, transparent 54%, #000 55%); }
      .cr-saved { display: flex; flex-direction: column; padding: 14px; border: 1px solid var(--rp-line); border-radius: 14px; background: var(--rp-surface); }
      .cr-saved.on { border-color: var(--rp-accent); box-shadow: 0 0 0 3px var(--rp-soft); }
      .cr-saved small { color: var(--rp-muted); font-size: 11.5px; }
      .cr-saved .cr-ic { width: 34px; height: 34px; border-radius: 10px; }
      .cr-tabs { display: inline-flex; align-items: center; gap: 4px; padding: 3px; border-radius: 11px; background: var(--rp-head); border: 1px solid var(--rp-line); }
      .cr-tab { display: inline-flex; align-items: center; gap: 6px; height: 32px; padding: 0 12px; border-radius: 8px; border: 0; background: none; font-size: 12.5px; font-weight: 700; color: var(--rp-muted); white-space: nowrap; cursor: pointer; transition: all 0.15s; }
      .cr-tab:hover { color: var(--rp-accent); }
      .cr-tab.on { background: var(--rp-surface); color: var(--rp-accent); box-shadow: var(--rp-shadow); }
      .cr-tab-count { display: inline-flex; min-width: 20px; height: 18px; padding: 0 5px; align-items: center; justify-content: center; border-radius: 9999px; background: var(--rp-soft); color: var(--rp-accent); font-size: 10.5px; font-weight: 800; }
    `,
  ],
  template: `
    <rp-page [title]="'REPORTS.BUILDER_TITLE' | translate" [heading]="true" backLink="/reports">
      <!-- 1-2-3-4 stepper aligned on the exact same row as the Custom Report Builder title -->
      @if (activeTab() === 'build') {
        <ol headTabs class="cr-stepper" [attr.aria-label]="'REPORTS.BUILDER_STEPS_ARIA' | translate">
          @for (s of steps; track s.title; let i = $index; let last = $last) {
            <li class="flex items-center gap-1.5">
              <button type="button" class="cr-step" [class.on]="step() === i + 1" [class.done]="step() > i + 1" [disabled]="!source()" (click)="step.set(i + 1)" [attr.aria-current]="step() === i + 1 ? 'step' : null">
                <span class="dot">@if (step() > i + 1) {<span class="material-icons-outlined" style="font-size: 14px">check</span>} @else {{{ i + 1 }}}</span>
                <span>{{ s.title | translate }}</span>
              </button>
              @if (!last) {<span class="cr-step-sep" aria-hidden="true">›</span>}
            </li>
          }
        </ol>
      }

      <!-- Two top-level tabs: Build Report & My Reports -->
      <div filters class="cr-tabs" role="tablist" data-cr-tabs aria-label="Custom report views">
        <button type="button" role="tab" class="cr-tab" [class.on]="activeTab() === 'build'" [attr.aria-selected]="activeTab() === 'build'" data-cr-tab-build (click)="activeTab.set('build')">
          <span class="material-icons-outlined" style="font-size: 17px">tune</span>
          <span>Build Report</span>
        </button>
        <button type="button" role="tab" class="cr-tab" [class.on]="activeTab() === 'saved'" [attr.aria-selected]="activeTab() === 'saved'" data-cr-tab-saved (click)="activeTab.set('saved')">
          <span class="material-icons-outlined" style="font-size: 17px">folder_open</span>
          <span>{{ 'REPORTS.MY_REPORTS' | translate }}</span>
          <span class="cr-tab-count">{{ saved().length }}</span>
        </button>
      </div>

      @if (activeTab() === 'saved') {
        <!-- Tab 2: My Reports (all saved reports in a dedicated, manageable view) -->
        @if (viewingReport(); as vr) {
          <section class="rp-card" data-cr-viewed-panel>
            <div class="rp-card-head flex-wrap gap-3">
              <div class="flex min-w-0 items-center gap-2.5">
                <button type="button" class="rp-icon-btn" (click)="closeViewed()" [attr.aria-label]="'COMMON.BACK' | translate" [title]="'COMMON.BACK' | translate">
                  <span class="material-icons-outlined">arrow_back</span>
                </button>
                <div class="min-w-0">
                  <h3 class="rp-card-title truncate">{{ vr.name }}</h3>
                  <p class="text-xs" style="color: var(--rp-muted)">{{ src(vr.source).label }} · {{ viewedFields().length }} {{ 'REPORTS.COLUMNS_LOWER' | translate }}{{ vr.description ? ' · ' + vr.description : '' }}</p>
                </div>
              </div>
              <div class="flex shrink-0 flex-wrap items-center gap-2">
                @if (!viewLoading() && !viewError()) {
                  <span class="rp-pill blue whitespace-nowrap">{{ viewTotal().toLocaleString() }} {{ 'REPORTS.RECORDS_LOWER' | translate }}</span>
                }
                <button type="button" class="rp-btn" data-cr-viewed-edit (click)="open(vr)"><span class="material-icons-outlined">edit</span>{{ 'COMMON.EDIT' | translate }}</button>
                <button type="button" class="rp-btn primary" (click)="download(vr)"><span class="material-icons-outlined">download</span>{{ 'COMMON.DOWNLOAD' | translate }}</button>
              </div>
            </div>

            @if (viewLoading()) {
              <div class="cr-empty"><span class="material-icons-outlined animate-spin">progress_activity</span><span class="text-xs">{{ 'REPORTS.LOADING_PREFIX' | translate }} {{ src(vr.source).label }}…</span></div>
            } @else if (viewError()) {
              <div class="cr-empty"><span class="material-icons-outlined">cloud_off</span><b>{{ 'REPORTS.COULD_NOT_LOAD_DATA' | translate }}</b><button type="button" class="rp-btn" (click)="viewSaved(vr)">{{ 'COMMON.TRY_AGAIN' | translate }}</button></div>
            } @else {
              @if (viewedGroups().length) {
                <div class="mb-4 rounded-xl border p-4" style="border-color: var(--rp-line)">
                  <div class="mb-2 flex items-center justify-between"><b class="text-sm">{{ 'REPORTS.BY_PREFIX' | translate }} {{ viewedGroupLabel() }}</b><span class="text-xs" style="color: var(--rp-muted)">{{ viewedGroups().length }} {{ 'REPORTS.GROUPS_LOWER' | translate }}</span></div>
                  <ul class="flex flex-col gap-2 text-xs">
                    @for (g of viewedGroups().slice(0, 8); track g.label; let i = $index) {
                      <li class="grid items-center gap-3" style="grid-template-columns: minmax(90px, 160px) 1fr 70px">
                        <span class="truncate font-semibold">{{ g.label }}</span>
                        <div class="cr-bar"><i [style.width.%]="g.count / viewedGroups()[0].count * 100" [style.background]="color(i)"></i></div>
                        <span class="text-right"><b>{{ g.count }}</b></span>
                      </li>
                    }
                  </ul>
                </div>
              }
              <div class="rp-table-wrap overflow-auto" style="max-height: calc(100dvh - 280px)">
                <table class="rp-table">
                  <thead class="sticky top-0"><tr>@for (c of viewedFields(); track c.key) {<th>{{ c.label }}</th>}</tr></thead>
                  <tbody>
                    @for (r of viewRows().slice(0, previewRows); track $index) {
                      <tr>@for (c of viewedFields(); track c.key) {<td [class.num]="c.kind === 'number'">{{ text(r, c) }}</td>}</tr>
                    } @empty {
                      <tr><td [attr.colspan]="viewedFields().length || 1" class="ctr" style="color: var(--rp-muted); padding: 28px">{{ 'REPORTS.NO_RECORDS_MATCH' | translate }}</td></tr>
                    }
                  </tbody>
                </table>
              </div>
            }
          </section>
        } @else {
          <section class="rp-card" data-cr-saved-panel>
            <div class="rp-card-head">
              <div>
                <h3 class="rp-card-title">{{ 'REPORTS.MY_REPORTS' | translate }}</h3>
                <p class="text-xs" style="color: var(--rp-muted)">{{ saved().length }} saved {{ saved().length === 1 ? 'report' : 'reports' }}</p>
              </div>
              <button type="button" class="rp-btn primary" (click)="startNew()"><span class="material-icons-outlined">add</span>{{ 'REPORTS.NEW_REPORT' | translate }}</button>
            </div>
            @if (saved().length) {
              <div class="grid gap-3 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4">
                @for (r of saved(); track r.id) {
                  <div class="cr-saved" [class.on]="r.id === editingId()">
                    <div class="flex items-start gap-2.5">
                      <span class="cr-ic"><span class="material-icons-outlined">{{ src(r.source).icon }}</span></span>
                      <div class="min-w-0 flex-1">
                        <b class="block truncate text-sm">{{ r.name }}</b>
                        <small class="block truncate">{{ src(r.source).label }} · {{ r.cols.length }} {{ 'REPORTS.COLUMNS_LOWER' | translate }}{{ r.schedule ? ' · ' + r.schedule : '' }}</small>
                      </div>
                    </div>
                    @if (r.description) {<small class="mt-2 line-clamp-2">{{ r.description }}</small>}
                    <div class="mt-3 flex flex-wrap items-center gap-1.5">
                      <button type="button" class="rp-btn !h-8 !px-3" data-cr-view-btn (click)="viewSaved(r)"><span class="material-icons-outlined">visibility</span>{{ 'COMMON.OPEN' | translate }}</button>
                      <button type="button" class="rp-btn !h-8 !px-3" data-cr-edit-btn (click)="open(r)"><span class="material-icons-outlined">edit</span>{{ 'COMMON.EDIT' | translate }}</button>
                      <button type="button" class="rp-btn !h-8 !px-2.5" (click)="download(r)" [title]="'COMMON.DOWNLOAD' | translate" [attr.aria-label]="('COMMON.DOWNLOAD' | translate) + ' ' + r.name"><span class="material-icons-outlined">download</span></button>
                      <button type="button" class="rp-icon-btn ml-auto" [attr.aria-label]="('COMMON.DELETE' | translate) + ' ' + r.name" [title]="'COMMON.DELETE' | translate" (click)="remove(r)"><span class="material-icons-outlined">delete</span></button>
                    </div>
                  </div>
                }
              </div>
            } @else {
              <div class="cr-empty">
                <span class="material-icons-outlined">folder_open</span>
                <b>No saved reports yet</b>
                <span class="text-xs">Build a report in the Build Report tab and save it here to open or download anytime.</span>
                <button type="button" class="rp-btn primary mt-2" (click)="startNew()"><span class="material-icons-outlined">add</span>{{ 'REPORTS.NEW_REPORT' | translate }}</button>
              </div>
            }
          </section>
        }
      } @else {
      <!-- Tab 1: Report Types (exact catalog domains) & their sub-report types -->
      <section class="rp-card cr-catalog-bar" data-cr-domains>
        <div class="cr-domains" role="tablist" [attr.aria-label]="'REPORTS.TAB_ALL_REPORTS' | translate">
          @for (d of domains; track d.id) {
            <button type="button" role="tab" class="cr-dom" [class.on]="activeDomain() === d.id" [attr.aria-selected]="activeDomain() === d.id" (click)="pickDomain(d.id)">
              <span class="material-icons-outlined">{{ d.icon }}</span><span>{{ d.title }}</span>
            </button>
          }
        </div>
        @if (selectedDomain(); as dom) {
          <div class="cr-subs" data-cr-subs>
            <span class="text-[11px] font-bold uppercase tracking-wider" style="color: var(--rp-muted)">{{ dom.title }}:</span>
            @for (rep of dom.reports; track rep.key) {
              @let live = canPickSub(rep);
              <button type="button" class="cr-sub-btn" [class.on]="activeSubReport() === rep.key" [disabled]="!live" (click)="pickSubReport(dom, rep)">
                <span>{{ rep.tab }}</span>
                @if (!live) {<span class="cr-soon">Soon</span>}
              </button>
            }
          </div>
        }
      </section>

      <div class="cr-layout">
        <!-- Left: scrollable step content with fixed Back / Next footer -->
        <section class="rp-card cr-left">
          <div class="cr-step-body">

          @if (!source()) {
            <div class="cr-empty">
              <span class="material-icons-outlined">dashboard_customize</span>
              <b>{{ 'REPORTS.EMPTY_PREVIEW_TITLE' | translate }}</b>
              <span class="text-xs">{{ 'REPORTS.SUB_PICK_SOURCE' | translate }}</span>
            </div>
          } @else {
          @switch (step()) {
            @case (1) {
              <h3 class="cr-q">{{ 'REPORTS.Q_WHICH_COLUMNS' | translate }}</h3>
              <p class="cr-sub">{{ 'REPORTS.SUB_TICK_COLUMNS' | translate }}</p>
              <span class="cr-label">{{ 'REPORTS.SELECTED' | translate }} ({{ cols().length }})</span>
              <div class="flex flex-col gap-1.5">
                @for (c of chosen(); track c.key; let i = $index, first = $first, last = $last) {
                  <div class="cr-chosen">
                    <span class="n">{{ i + 1 }}</span><span class="min-w-0 flex-1 truncate">{{ c.label }}</span>
                    <button type="button" class="cr-mini" [disabled]="first" (click)="move(i, -1)" [attr.aria-label]="('REPORTS.MOVE' | translate) + ' ' + c.label + ' ' + ('REPORTS.UP_LOWER' | translate)"><span class="material-icons-outlined">arrow_upward</span></button>
                    <button type="button" class="cr-mini" [disabled]="last" (click)="move(i, 1)" [attr.aria-label]="('REPORTS.MOVE' | translate) + ' ' + c.label + ' ' + ('REPORTS.DOWN_LOWER' | translate)"><span class="material-icons-outlined">arrow_downward</span></button>
                    <button type="button" class="cr-mini" (click)="toggleCol(c.key)" [attr.aria-label]="('COMMON.REMOVE' | translate) + ' ' + c.label"><span class="material-icons-outlined">close</span></button>
                  </div>
                } @empty {<p class="text-xs" style="color: var(--rp-muted)">{{ 'REPORTS.NO_COLUMNS_YET' | translate }}</p>}
              </div>
              <div class="mt-4 flex items-center justify-between gap-2">
                <span class="cr-label !mb-0">{{ 'REPORTS.ALL_FIELDS' | translate }}</span>
                <span class="flex gap-2 text-xs font-bold"><button type="button" class="hover:underline" style="color: var(--rp-accent)" (click)="selectAll(true)">{{ 'COMMON.SELECT_ALL' | translate }}</button><button type="button" class="hover:underline" style="color: var(--rp-muted)" (click)="selectAll(false)">{{ 'COMMON.CLEAR' | translate }}</button></span>
              </div>
              <div class="mt-1 grid grid-cols-1 sm:grid-cols-2">
                @for (x of fields(); track x.key) {
                  <label class="cr-field"><input type="checkbox" [checked]="cols().includes(x.key)" (change)="toggleCol(x.key)" />{{ x.label }}</label>
                }
              </div>
            }

            @case (2) {
              <h3 class="cr-q">{{ 'REPORTS.Q_WHICH_RECORDS' | translate }}</h3>
              <p class="cr-sub">{{ 'REPORTS.SUB_CHOOSE_PERIOD' | translate }}</p>
              @if (dateLabel()) {
                <span class="cr-label">{{ 'REPORTS.TIME_PERIOD' | translate }} · {{ dateLabel() }}</span>
                <div class="cr-seg" data-cr-periods>
                  @for (p of periods; track p.id) {<button type="button" [class.on]="period() === p.id" (click)="setPeriod(p.id)">{{ p.label | translate }}</button>}
                </div>
              } @else {
                <span class="cr-label">{{ 'REPORTS.TIME_PERIOD' | translate }}</span>
                <p class="text-xs" style="color: var(--rp-muted)">This report has no date field; all records are included.</p>
              }
              <div class="mt-5 flex items-center justify-between gap-2">
                <span class="cr-label !mb-0">{{ 'REPORTS.CONDITIONS' | translate }}</span>
                @if (activeRules().length) {
                  <span class="text-[11px] font-bold" style="color: var(--rp-accent)">{{ activeRules().length }} active</span>
                }
              </div>
              <div class="mt-2 flex flex-col gap-2" data-cr-rules>
                @for (r of rules(); track $index; let i = $index) {
                  <div class="cr-rule" data-cr-rule>
                    <div class="cr-rule-row">
                      <select class="rp-select" [ngModel]="r.field" (ngModelChange)="setRule(i, { field: $event, op: opsFor($event)[0].op, value: '' })" [attr.aria-label]="'REPORTS.FIELD' | translate">
                        @for (x of fields(); track x.key) {<option [value]="x.key">{{ x.label }}</option>}
                      </select>
                      <button type="button" class="cr-mini" (click)="removeRule(i)" [attr.aria-label]="'REPORTS.REMOVE_CONDITION' | translate"><span class="material-icons-outlined">delete</span></button>
                    </div>
                    <div class="cr-rule-vals">
                      <select class="rp-select" [ngModel]="r.op" (ngModelChange)="setRule(i, { op: $event })" [attr.aria-label]="'REPORTS.CONDITION' | translate">
                        @for (o of opsFor(r.field); track o.op) {<option [value]="o.op">{{ o.label }}</option>}
                      </select>
                      @if (r.op === 'empty') {
                        <span class="text-xs italic" style="color: var(--rp-muted)">Matches blank values</span>
                      } @else {
                        <input class="rp-input" [type]="kindOf(r.field) === 'date' ? 'date' : kindOf(r.field) === 'number' ? 'number' : 'text'" [ngModel]="r.value" (ngModelChange)="setRule(i, { value: $event == null ? '' : $event + '' })" [attr.list]="kindOf(r.field) === 'text' ? 'cr-values-' + i : null" [placeholder]="'REPORTS.VALUE' | translate" [attr.aria-label]="'REPORTS.VALUE' | translate" />
                        <datalist [id]="'cr-values-' + i">@for (v of valuesOf(r.field); track v) {<option [value]="v"></option>}</datalist>
                      }
                    </div>
                  </div>
                } @empty {<p class="text-xs" style="color: var(--rp-muted)">{{ 'REPORTS.NO_CONDITIONS_HINT' | translate }}</p>}
              </div>
              <button type="button" class="rp-btn mt-3" data-cr-add-rule (click)="addRule()"><span class="material-icons-outlined">add</span>{{ 'REPORTS.ADD_CONDITION' | translate }}</button>
            }

            @case (3) {
              <h3 class="cr-q">{{ 'REPORTS.Q_SUMMARISED' | translate }}</h3>
              <p class="cr-sub">{{ 'REPORTS.SUB_GROUP_RECORDS' | translate }}</p>
              <div class="flex items-center justify-between gap-2">
                <span class="cr-label !mb-0">{{ 'REPORTS.GROUP_BY' | translate }}@if (groupBys().length) { ({{ groupBys().length }})}</span>
                @if (groupBys().length) {
                  <button type="button" class="text-xs font-bold hover:underline" style="color: var(--rp-muted)" (click)="groupBys.set([])">{{ 'COMMON.CLEAR' | translate }}</button>
                }
              </div>
              @if (groupBys().length) {
                <div class="mt-2 flex flex-wrap gap-1.5" data-cr-group-chips>
                  @for (k of groupBys(); track k; let i = $index) {
                    <span class="cr-chip">
                      {{ i + 1 }}. {{ fieldLabel(k) }}
                      <button type="button" (click)="toggleGroup(k)" [attr.aria-label]="('COMMON.REMOVE' | translate) + ' ' + fieldLabel(k)"><span class="material-icons-outlined" style="font-size: 14px">close</span></button>
                    </span>
                  }
                </div>
              } @else {
                <p class="mt-1 text-xs" style="color: var(--rp-muted)">{{ 'REPORTS.NO_GROUPING' | translate }}</p>
              }
              <div class="cr-group-box mt-2 grid grid-cols-1 sm:grid-cols-2" data-cr-group-options>
                @for (x of groupable(); track x.key) {
                  <label class="cr-field"><input type="checkbox" [checked]="groupBys().includes(x.key)" (change)="toggleGroup(x.key)" />{{ x.label }}</label>
                }
              </div>
              @if (groupBys().length) {
                <span class="cr-label mt-5">{{ 'REPORTS.CHART' | translate }}</span>
                <div class="cr-seg">
                  @for (c of charts; track c.id) {<button type="button" [class.on]="chart() === c.id" (click)="chart.set(c.id)"><span class="material-icons-outlined">{{ c.icon }}</span>{{ c.label | translate }}</button>}
                </div>
              }
              <span class="cr-label mt-5">{{ 'REPORTS.SORT_RECORDS_BY' | translate }}</span>
              <div class="flex gap-2">
                <select class="rp-select flex-1" [ngModel]="sortBy()" (ngModelChange)="sortBy.set($event)" [attr.aria-label]="'REPORTS.SORT_BY' | translate">
                  <option value="">{{ 'REPORTS.DEFAULT_ORDER' | translate }}</option>
                  @for (x of chosen(); track x.key) {<option [value]="x.key">{{ x.label }}</option>}
                </select>
                <div class="cr-seg">
                  <button type="button" [class.on]="asc()" (click)="asc.set(true)" [title]="'REPORTS.ASCENDING' | translate"><span class="material-icons-outlined">north</span>A–Z</button>
                  <button type="button" [class.on]="!asc()" (click)="asc.set(false)" [title]="'REPORTS.DESCENDING' | translate"><span class="material-icons-outlined">south</span>Z–A</button>
                </div>
              </div>
            }

            @case (4) {
              <h3 class="cr-q">{{ 'REPORTS.Q_SAVE_REPORT' | translate }}</h3>
              <p class="cr-sub">{{ 'REPORTS.SUB_SAVE_NAME' | translate }}</p>
              <label class="cr-label" for="cr-name">{{ 'REPORTS.REPORT_NAME_REQ' | translate }}</label>
              <input id="cr-name" class="rp-input w-full" [ngModel]="name()" (ngModelChange)="name.set($event)" [placeholder]="'REPORTS.REPORT_NAME_PLACEHOLDER' | translate" maxlength="80" autocomplete="off" />
              @if (nameError()) {<p class="mt-1 text-xs font-semibold text-red-600">{{ nameError() }}</p>}
              <label class="cr-label mt-4" for="cr-desc">{{ 'COMMON.DESCRIPTION' | translate }}</label>
              <textarea id="cr-desc" class="rp-input w-full" rows="2" [ngModel]="description()" (ngModelChange)="description.set($event)" [placeholder]="'REPORTS.REPORT_DESC_PLACEHOLDER' | translate" maxlength="200"></textarea>

              <span class="cr-label mt-4">{{ 'REPORTS.FILE_FORMAT' | translate }}</span>
              <div class="cr-seg">
                @for (x of formats; track x.id) {<button type="button" [class.on]="format() === x.id" (click)="format.set(x.id)">{{ x.label }}</button>}
              </div>

              <span class="cr-label mt-4">{{ 'REPORTS.SEND_AUTOMATICALLY' | translate }}</span>
              <div class="cr-seg">
                @for (x of schedules; track x.id) {<button type="button" [class.on]="schedule() === x.id" (click)="schedule.set(x.id)">{{ x.label | translate }}</button>}
              </div>
              @if (schedule()) {
                <div class="mt-3 flex flex-wrap gap-1.5">
                  @for (r of recipients(); track r) {<span class="cr-chip">{{ r }}<button type="button" (click)="dropRecipient(r)" [attr.aria-label]="('COMMON.REMOVE' | translate) + ' ' + r"><span class="material-icons-outlined" style="font-size: 15px">close</span></button></span>}
                </div>
                <div class="mt-2 flex gap-2">
                  <input class="rp-input flex-1" type="email" [ngModel]="newRecipient()" (ngModelChange)="newRecipient.set($event)" (keydown.enter)="addRecipient()" [placeholder]="'REPORTS.ADD_EMAIL_PLACEHOLDER' | translate" [attr.aria-label]="'REPORTS.RECIPIENT_EMAIL_ARIA' | translate" autocomplete="off" />
                  <button type="button" class="rp-btn" (click)="addRecipient()">{{ 'COMMON.ADD' | translate }}</button>
                </div>
                <p class="mt-1 text-[11px]" style="color: var(--rp-muted)">{{ 'REPORTS.SCHEDULE_SAVED_NOTE' | translate }}</p>
              }
            }
          }
          }

          </div>

          <div class="cr-foot">
            @if (step() > 1) {<button type="button" class="rp-btn" (click)="step.set(step() - 1)"><span class="material-icons-outlined">arrow_back</span>{{ 'COMMON.BACK' | translate }}</button>}
            <span class="flex-1"></span>
            @if (step() < 4) {
              <button type="button" class="rp-btn primary" [disabled]="!canNext()" (click)="step.set(step() + 1)">{{ 'COMMON.NEXT' | translate }}: {{ steps[step()].title | translate }}<span class="material-icons-outlined">arrow_forward</span></button>
            } @else {
              <button type="button" class="rp-btn" [disabled]="!cols().length" (click)="downloadCurrent()"><span class="material-icons-outlined">download</span>{{ 'COMMON.DOWNLOAD' | translate }}</button>
              <button type="button" class="rp-btn accent" [disabled]="!cols().length" (click)="save()"><span class="material-icons-outlined">save</span>{{ (editingId() ? 'REPORTS.UPDATE_REPORT' : 'REPORTS.SAVE_REPORT') | translate }}</button>
            }
          </div>
        </section>

        <!-- Right: live preview (fixed header + scrollable table body) -->
        <section class="rp-card cr-preview" aria-live="polite">
          <div class="rp-card-head shrink-0 flex items-start justify-between gap-3">
            <div class="flex min-w-0 flex-1 flex-wrap items-baseline gap-x-2.5 gap-y-0.5">
              <h3 class="rp-card-title shrink-0">{{ name() || ('REPORTS.LIVE_PREVIEW' | translate) }}</h3>
              @if (source()) {<span class="text-xs" style="color: var(--rp-muted)">{{ src(source()!).label }} · {{ periodLabel() | translate }}{{ activeRules().length ? ' · ' + activeRules().length + ' ' + ((activeRules().length > 1 ? 'REPORTS.CONDITIONS_LOWER' : 'REPORTS.CONDITION_LOWER') | translate) : '' }}</span>}
              @if (source() && !loading() && !loadError() && cols().length && totalCount() > shownCount()) {
                <span class="text-[11px]" style="color: var(--rp-muted)">· {{ 'REPORTS.SHOWING_FIRST' | translate }} {{ shownCount() }} {{ 'COMMON.OF' | translate }} {{ totalCount().toLocaleString() }} {{ 'REPORTS.RECORDS_DOWNLOAD_ALL' | translate }}</span>
              }
            </div>
            @if (source() && !loading()) {
              <div class="ml-auto flex shrink-0 items-center gap-2 self-start">
                <span class="rp-pill blue whitespace-nowrap" data-cr-total>{{ totalCount().toLocaleString() }} {{ (hasActiveFilters() ? 'matching ' : '') + ('REPORTS.RECORDS_LOWER' | translate) }}</span>
              </div>
            }
          </div>

          @if (source() && !loading() && hasActiveFilters()) {
            <div class="cr-active-filters" data-cr-active-filters>
              <span class="text-[11px] font-extrabold uppercase tracking-wider" style="color: var(--rp-muted)">Active filters:</span>
              @if (period() !== 'all' && dateLabel()) {
                <span class="cr-chip">
                  {{ dateLabel() }}: {{ periodLabel() | translate }}
                  <button type="button" (click)="setPeriod('all')" aria-label="Clear time period"><span class="material-icons-outlined" style="font-size: 14px">close</span></button>
                </span>
              }
              @for (item of activeRuleEntries(); track item.index) {
                <span class="cr-chip">
                  {{ ruleSummary(item.rule) }}
                  <button type="button" (click)="removeRule(item.index)" [attr.aria-label]="'REPORTS.REMOVE_CONDITION' | translate"><span class="material-icons-outlined" style="font-size: 14px">close</span></button>
                </span>
              }
              <button type="button" class="ml-auto text-xs font-bold hover:underline" style="color: var(--rp-muted)" (click)="clearFilters()">{{ 'COMMON.CLEAR' | translate }}</button>
            </div>
          }

          <div class="cr-preview-body">

          @if (!source()) {
            <div class="cr-empty"><span class="material-icons-outlined">insert_chart</span><b>{{ 'REPORTS.EMPTY_PREVIEW_TITLE' | translate }}</b><span class="text-xs">{{ 'REPORTS.EMPTY_PREVIEW_SUB' | translate }}</span></div>
          } @else if (loading()) {
            <div class="cr-empty"><span class="material-icons-outlined animate-spin">progress_activity</span><span class="text-xs">{{ 'REPORTS.LOADING_PREFIX' | translate }} {{ src(source()!).label }}…</span></div>
          } @else if (loadError()) {
            <div class="cr-empty"><span class="material-icons-outlined">cloud_off</span><b>{{ 'REPORTS.COULD_NOT_LOAD_DATA' | translate }}</b><button type="button" class="rp-btn" (click)="reload()">{{ 'COMMON.TRY_AGAIN' | translate }}</button></div>
          } @else {
            @if (groups().length) {
              <!-- Summary: chart and counts per group -->
              <div class="mb-4 rounded-xl border p-4" style="border-color: var(--rp-line)">
                <div class="mb-3 flex items-center justify-between"><b class="text-sm">{{ 'REPORTS.BY_PREFIX' | translate }} {{ groupLabel() }}</b><span class="text-xs" style="color: var(--rp-muted)">{{ groups().length }} {{ 'REPORTS.GROUPS_LOWER' | translate }}</span></div>
                @if (chart() === 'donut') {
                  <div class="flex flex-wrap items-center gap-6">
                    <div class="cr-donut" [style.background]="donut()" role="img" [attr.aria-label]="('REPORTS.DONUT_CHART_BY' | translate) + ' ' + groupLabel()"></div>
                    <ul class="flex min-w-[180px] flex-1 flex-col gap-1.5 text-xs">
                      @for (g of topGroups(); track g.label; let i = $index) {
                        <li class="flex items-center gap-2"><i class="h-2.5 w-2.5 shrink-0 rounded-full" [style.background]="color(i)"></i><span class="flex-1 truncate">{{ g.label }}</span><b>{{ g.count }}</b><span class="w-10 text-right" style="color: var(--rp-muted)">{{ pct(g.count) }}%</span></li>
                      }
                    </ul>
                  </div>
                } @else {
                  <ul class="flex flex-col gap-2 text-xs">
                    @for (g of topGroups(); track g.label; let i = $index) {
                      <li class="grid items-center gap-3" style="grid-template-columns: minmax(90px, 160px) 1fr 70px">
                        <span class="truncate font-semibold">{{ g.label }}</span>
                        @if (chart() === 'bar') {<div class="cr-bar"><i [style.width.%]="g.count / groups()[0].count * 100" [style.background]="color(i)"></i></div>} @else {<span></span>}
                        <span class="text-right"><b>{{ g.count }}</b> <span style="color: var(--rp-muted)">{{ pct(g.count) }}%</span></span>
                      </li>
                    }
                  </ul>
                }
                @if (groups().length > topGroups().length) {<p class="mt-2 text-[11px]" style="color: var(--rp-muted)">{{ 'REPORTS.TOP_GROUPS_PREFIX' | translate }} {{ topGroups().length }} {{ 'COMMON.OF' | translate }} {{ groups().length }} {{ 'REPORTS.GROUPS_SHOWN' | translate }}</p>}
              </div>
            }

            @if (!cols().length) {
              <div class="cr-empty"><span class="material-icons-outlined">view_column</span><span class="text-xs">{{ 'REPORTS.CHOOSE_ONE_COLUMN' | translate }}</span></div>
            } @else {
              <div class="rp-table-wrap overflow-auto">
                <table class="rp-table">
                  <thead class="sticky top-0"><tr>@for (c of chosen(); track c.key) {<th>{{ c.label }}</th>}</tr></thead>
                  <tbody>
                    @for (r of result().slice(0, previewRows); track $index) {
                      <tr>@for (c of chosen(); track c.key) {<td [class.num]="c.kind === 'number'">{{ text(r, c) }}</td>}</tr>
                    } @empty {
                      <tr><td [attr.colspan]="chosen().length" class="ctr" style="color: var(--rp-muted); padding: 28px">{{ 'REPORTS.NO_RECORDS_MATCH' | translate }}</td></tr>
                    }
                  </tbody>
                </table>
              </div>
            }
          }
          </div>
        </section>
      </div>
      }

      @if (toast()) {<div class="rp-toast" role="status"><span class="material-icons-outlined">check_circle</span>{{ toast() }}</div>}
    </rp-page>
  `,
})
export class BuilderComponent {
  private readonly data = inject(ReportSources);
  private readonly api = inject(ReportsApiService);
  private readonly i18n = inject(LocalizationService);
  readonly steps = STEPS;
  readonly domains = CATALOG_DOMAINS;
  readonly sources = SOURCES;
  readonly periods = PERIODS;
  readonly activeDomain = signal<string>('');
  readonly activeSubReport = signal<string>('');
  readonly selectedDomain = computed<CatalogDomain | undefined>(() => this.domains.find((d) => d.id === this.activeDomain()));

  canPickSub = (rep: DomainReport): boolean => rep.built && !!SUB_SOURCE[rep.key];
  pickDomain(id: string): void {
    this.activeDomain.set(this.activeDomain() === id ? '' : id);
  }
  pickSubReport(dom: CatalogDomain, rep: DomainReport): void {
    const mapped = SUB_SOURCE[rep.key];
    if (!mapped) return;
    this.activeDomain.set(dom.id);
    this.activeSubReport.set(rep.key);
    this.pick(mapped.source);
    this.rules.set(mapped.rule ? [{ ...mapped.rule }] : []);
  }
  readonly previewRows = PREVIEW_ROWS;
  readonly charts: { id: Chart; label: string; icon: string }[] = [
    { id: 'bar', label: 'REPORTS.CHART_BAR', icon: 'bar_chart' }, { id: 'donut', label: 'REPORTS.CHART_DONUT', icon: 'donut_large' }, { id: 'none', label: 'REPORTS.CHART_TABLE_ONLY', icon: 'table_rows' },
  ];
  readonly formats = [{ id: 'csv', label: 'CSV' }, { id: 'xlsx', label: 'Excel' }] as const;
  readonly schedules = [{ id: '', label: 'COMMON.NO' }, { id: 'Daily', label: 'REPORTS.FREQ_DAILY' }, { id: 'Weekly', label: 'REPORTS.FREQ_WEEKLY' }, { id: 'Monthly', label: 'REPORTS.FREQ_MONTHLY' }] as const;

  readonly activeTab = signal<'build' | 'saved'>('build');
  readonly step = signal(1);
  readonly source = signal<SourceId | null>(null);
  readonly cols = signal<string[]>([]);
  readonly rules = signal<Rule[]>([]);
  readonly period = signal<Period>('all');
  readonly groupBys = signal<string[]>([]);
  readonly chart = signal<Chart>('bar');
  readonly sortBy = signal('');
  readonly asc = signal(true);
  readonly name = signal('');
  readonly description = signal('');
  readonly format = signal<SavedReport['format']>('csv');
  readonly schedule = signal<SavedReport['schedule']>('');
  readonly recipients = signal<string[]>([]);
  readonly newRecipient = signal('');
  readonly nameError = signal('');
  readonly editingId = signal('');
  readonly saved = signal<SavedReport[]>(savedReports.list());
  readonly toast = signal('');

  readonly rows = signal<Row[]>([]);
  readonly serverTotal = signal<number | null>(null);
  readonly loading = signal(false);
  readonly loadError = signal(false);
  private sub?: Subscription;

  // Inline viewer state for opening a saved report directly inside the My Reports tab
  readonly viewingReport = signal<SavedReport | null>(null);
  readonly viewRows = signal<Row[]>([]);
  readonly viewTotal = signal(0);
  readonly viewLoading = signal(false);
  readonly viewError = signal(false);
  private viewSub?: Subscription;
  readonly viewedFields = computed<Field[]>(() => {
    const r = this.viewingReport();
    if (!r) return [];
    const s = sourceOf(r.source);
    return r.cols.map((k) => s.fields.find((x) => x.key === k)).filter((x): x is Field => !!x);
  });
  readonly viewedGroups = computed(() => {
    const r = this.viewingReport();
    if (!r) return [];
    const gbs = r.groupBys?.length ? r.groupBys : r.groupBy ? [r.groupBy] : [];
    return gbs.length ? groupCounts(this.viewRows(), gbs) : [];
  });
  readonly viewedGroupLabel = computed(() => {
    const r = this.viewingReport();
    if (!r) return '';
    const s = sourceOf(r.source);
    const gbs = r.groupBys?.length ? r.groupBys : r.groupBy ? [r.groupBy] : [];
    return gbs.map((k) => s.fields.find((f) => f.key === k)?.label ?? k).join(' · ');
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => {
      this.sub?.unsubscribe();
      this.viewSub?.unsubscribe();
    });
    this.loadSavedFromServer();
  }

  private loadSavedFromServer(): void {
    this.api.listCustom({ page: 1, pageSize: 100 }).subscribe({
      next: (res) => {
        if (!res.items.length && this.saved().length) return;
        this.saved.set(res.items);
        savedReports.write(res.items);
      },
      error: () => { /* keep localStorage cache when backend is unavailable */ },
    });
  }

  readonly src = sourceOf;
  readonly fields = computed<Field[]>(() => (this.source() ? sourceOf(this.source()!).fields : []));
  readonly chosen = computed(() => this.cols().map((k) => this.fields().find((x) => x.key === k)).filter((x): x is Field => !!x));
  readonly groupable = computed(() => this.fields().filter((x) => x.kind === 'text'));
  readonly result = computed(() => {
    if (!this.source()) return [];
    const s = sourceOf(this.source()!);
    return sortRows(applyFilters(this.rows(), s, this.rules(), this.period()), this.sortBy(), this.asc());
  });
  readonly activeRuleEntries = computed(() =>
    this.rules()
      .map((rule, index) => ({ rule, index }))
      .filter(({ rule }) => rule.op === 'empty' || String(rule.value ?? '').trim() !== ''),
  );
  readonly activeRules = computed(() => this.activeRuleEntries().map((x) => x.rule));
  readonly hasActiveFilters = computed(() => (this.period() !== 'all' && !!this.dateLabel()) || this.activeRules().length > 0);
  /** Whole count from the API (when no client-side rule filters it), else the filtered preview count. */
  readonly totalCount = computed(() => {
    const srv = this.serverTotal();
    if (srv !== null && srv >= this.result().length) return srv;
    const apiTotal = this.data.totalCount();
    const serverScoped = this.source() === 'gate' || this.source() === 'gate-exceptions' || this.source() === 'inventory';
    if (!this.activeRules().length && (this.period() === 'all' || serverScoped) && apiTotal !== null && apiTotal >= this.result().length) return apiTotal;
    return this.result().length;
  });
  readonly shownCount = computed(() => Math.min(this.result().length, this.previewRows));
  readonly groupLabel = computed(() => this.groupBys().map((k) => this.fieldLabel(k)).join(' · '));
  readonly groups = computed(() => (this.groupBys().length ? groupCounts(this.result(), this.groupBys()) : []));
  readonly topGroups = computed(() => this.groups().slice(0, 8));
  readonly donut = computed(() => {
    const total = this.result().length || 1;
    let acc = 0;
    const parts = this.topGroups().map((g, i) => `${this.color(i)} ${(acc / total) * 360}deg ${((acc += g.count) / total) * 360}deg`);
    return `conic-gradient(${[...parts, `var(--rp-line) ${(acc / total) * 360}deg 360deg`].join(', ')})`;
  });
  readonly dateLabel = computed(() => (this.source() ? this.fieldLabel(sourceOf(this.source()!).dateKey) : ''));
  readonly periodLabel = computed(() => PERIODS.find((p) => p.id === this.period())!.label);

  color = (i: number) => COLORS[i % COLORS.length];
  pct = (n: number) => (this.result().length ? Math.round((n / this.result().length) * 100) : 0);
  fieldLabel = (k: string) => this.fields().find((x) => x.key === k)?.label ?? k;
  kindOf = (k: string) => this.fields().find((x) => x.key === k)?.kind ?? 'text';
  opsFor = (k: string) => OPS[this.kindOf(k)];
  text = (r: Row, f: Field) => cellText(r[f.key], f.kind);
  /** Suggestions for a text condition: the values in the data. */
  valuesOf = (k: string) => [...new Set(this.rows().map((r) => r[k]).filter((v) => v != null && v !== '').map(String))].slice(0, 30);
  canNext = () => (this.step() === 1 ? !!this.source() && this.cols().length > 0 : true);

  pick(id: SourceId): void {
    if (this.source() === id) return;
    const s = sourceOf(id);
    this.source.set(id);
    this.cols.set(s.fields.map((x) => x.key));
    this.rules.set([]);
    this.groupBys.set([]);
    this.sortBy.set('');
    this.reload();
  }
  setPeriod(p: Period): void {
    if (this.period() === p) return;
    this.period.set(p);
    const id = this.source();
    if (id === 'gate' || id === 'gate-exceptions' || id === 'inventory') {
      this.reload();
    }
  }
  clearFilters(): void {
    const needsReload = this.period() !== 'all' && (this.source() === 'gate' || this.source() === 'gate-exceptions' || this.source() === 'inventory');
    this.period.set('all');
    this.rules.set([]);
    if (needsReload) this.reload();
  }
  ruleSummary(r: Rule): string {
    const label = this.fieldLabel(r.field);
    const opLabel = this.opsFor(r.field).find((o) => o.op === r.op)?.label ?? r.op;
    return r.op === 'empty' ? `${label} ${opLabel}` : `${label} ${opLabel} ${String(r.value ?? '').trim()}`;
  }

  reload(): void {
    const id = this.source();
    if (!id) return;
    this.loading.set(true);
    this.loadError.set(false);
    this.serverTotal.set(null);
    this.sub?.unsubscribe();
    const p = this.period();
    const qBody: CustomReportQueryRequest = {
      source: id,
      cols: this.cols(),
      period: p,
      rules: this.activeRules(),
      groupBys: [...this.groupBys()],
      sortBy: this.sortBy() || undefined,
      asc: this.asc(),
      page: 1,
      pageSize: this.previewRows,
    };
    const fallback = () => {
      const req$ = p !== 'all' && (id === 'gate' || id === 'gate-exceptions' || id === 'inventory')
        ? this.data.load(id, p)
        : this.data.load(id);
      this.sub = req$.subscribe({
        next: (rows) => { this.rows.set(rows); this.loading.set(false); },
        error: () => { this.rows.set([]); this.loading.set(false); this.loadError.set(true); },
      });
    };
    this.sub = this.api.queryCustom(qBody).subscribe({
      next: (res) => {
        this.rows.set(res.items);
        this.serverTotal.set(res.totalCount);
        this.loading.set(false);
      },
      error: () => fallback(),
    });
  }

  toggleGroup(k: string): void {
    this.groupBys.update((l) => (l.includes(k) ? l.filter((x) => x !== k) : [...l, k]));
  }
  toggleCol(k: string): void {
    this.cols.update((l) => (l.includes(k) ? l.filter((x) => x !== k) : [...l, k]));
    if (!this.cols().includes(this.sortBy())) this.sortBy.set('');
  }
  selectAll(on: boolean): void {
    this.cols.set(on ? this.fields().map((x) => x.key) : []);
    if (!on) this.sortBy.set('');
  }
  move(i: number, by: -1 | 1): void {
    this.cols.update((l) => {
      const n = [...l];
      [n[i], n[i + by]] = [n[i + by], n[i]];
      return n;
    });
  }

  addRule(): void {
    const first = this.fields().find((x) => x.kind === 'text') ?? this.fields()[0];
    if (!first) return;
    this.rules.update((l) => [...l, { field: first.key, op: OPS[first.kind][0].op, value: '' }]);
  }
  setRule(i: number, patch: Partial<Rule>): void {
    const next = patch.value !== undefined ? { ...patch, value: patch.value == null ? '' : String(patch.value) } : patch;
    this.rules.update((l) => l.map((r, j) => (j === i ? { ...r, ...next } : r)));
  }
  removeRule(i: number): void {
    this.rules.update((l) => l.filter((_, j) => j !== i));
  }

  addRecipient(): void {
    const v = this.newRecipient().trim();
    if (!/^\S+@\S+\.\S+$/.test(v)) return this.say(this.i18n.translate('REPORTS.VALID_EMAIL_ERROR'));
    this.recipients.update((l) => (l.includes(v) ? l : [...l, v]));
    this.newRecipient.set('');
  }
  dropRecipient(r: string): void {
    this.recipients.update((l) => l.filter((x) => x !== r));
  }

  private buildPayload(name: string): CustomReportPayload {
    return {
      name,
      description: this.description().trim(),
      source: this.source()!,
      cols: [...this.cols()],
      period: this.period(),
      rules: this.rules().map((x) => ({ ...x })),
      groupBys: [...this.groupBys()],
      chart: this.chart(),
      sortBy: this.sortBy(),
      asc: this.asc(),
      format: this.format(),
      schedule: this.schedule(),
      recipients: [...this.recipients()],
    };
  }

  save(): void {
    const name = this.name().trim();
    if (!name) return void this.nameError.set(this.i18n.translate('REPORTS.GIVE_REPORT_NAME'));
    if (this.saved().some((r) => r.name.toLowerCase() === name.toLowerCase() && r.id !== this.editingId())) return void this.nameError.set(this.i18n.translate('REPORTS.DUPLICATE_REPORT_NAME'));
    this.nameError.set('');
    const updating = !!this.editingId();
    const localReport: SavedReport = {
      id: this.editingId() || `r${Date.now()}`, name, description: this.description().trim(), source: this.source()!, cols: this.cols(), rules: this.rules(),
      period: this.period(), groupBy: this.groupBys()[0] ?? '', groupBys: [...this.groupBys()], chart: this.chart(), sortBy: this.sortBy(), asc: this.asc(), format: this.format(),
      schedule: this.schedule(), recipients: this.recipients(), savedAt: Date.now(),
    };
    const commit = (report: SavedReport) => {
      this.saved.update((l) => (updating ? l.map((r) => (r.id === this.editingId() || r.id === report.id ? report : r)) : [report, ...l]));
      savedReports.write(this.saved());
      this.editingId.set(report.id);
      this.say(updating ? `"${name}" ${this.i18n.translate('REPORTS.UPDATED_LOWER')}.` : `"${name}" ${this.i18n.translate('REPORTS.SAVED_TO_MY_REPORTS')}`);
    };
    const payload = this.buildPayload(name);
    const req$ = updating ? this.api.updateCustom(this.editingId(), payload) : this.api.createCustom(payload);
    req$.subscribe({
      next: (saved) => commit(saved?.id ? saved : localReport),
      error: () => commit(localReport),
    });
  }
  viewSaved(r: SavedReport): void {
    this.viewingReport.set(r);
    this.viewLoading.set(true);
    this.viewError.set(false);
    this.viewRows.set([]);
    this.viewTotal.set(0);
    this.viewSub?.unsubscribe();
    const s = sourceOf(r.source);
    const activeRules = r.rules.filter((x) => x.op === 'empty' || String(x.value ?? '').trim() !== '');
    const gbs = r.groupBys?.length ? [...r.groupBys] : r.groupBy ? [r.groupBy] : [];
    const fallback = () => {
      this.viewSub = this.data.load(r.source, r.period).subscribe({
        next: (rows) => {
          const filtered = sortRows(applyFilters(rows, s, r.rules, r.period), r.sortBy, r.asc);
          this.viewRows.set(filtered);
          this.viewTotal.set(filtered.length);
          this.viewLoading.set(false);
        },
        error: () => {
          this.viewLoading.set(false);
          this.viewError.set(true);
        },
      });
    };
    this.viewSub = this.api.queryCustom({
      source: r.source,
      cols: [...r.cols],
      period: r.period,
      rules: activeRules,
      groupBys: gbs,
      sortBy: r.sortBy || undefined,
      asc: r.asc,
      page: 1,
      pageSize: this.previewRows,
    }).subscribe({
      next: (res) => {
        this.viewRows.set(res.items);
        this.viewTotal.set(res.totalCount);
        this.viewLoading.set(false);
      },
      error: () => fallback(),
    });
  }
  closeViewed(): void {
    this.viewSub?.unsubscribe();
    this.viewingReport.set(null);
  }
  open(r: SavedReport): void {
    this.viewingReport.set(null);
    this.activeTab.set('build');
    this.editingId.set(r.id);
    const periodChanged = this.period() !== r.period;
    this.period.set(r.period);
    if (this.source() !== r.source || (periodChanged && (r.source === 'gate' || r.source === 'gate-exceptions' || r.source === 'inventory'))) {
      this.source.set(r.source);
      this.reload();
    }
    this.cols.set([...r.cols]);
    this.rules.set(r.rules.map((x) => ({ ...x })));
    this.groupBys.set(r.groupBys?.length ? [...r.groupBys] : r.groupBy ? [r.groupBy] : []);
    this.chart.set(r.chart);
    this.sortBy.set(r.sortBy);
    this.asc.set(r.asc);
    this.name.set(r.name);
    this.description.set(r.description);
    this.format.set(r.format === 'xlsx' ? 'xlsx' : 'csv');
    this.schedule.set(r.schedule);
    this.recipients.set([...r.recipients]);
    this.nameError.set('');
    this.step.set(1);
  }
  startNew(): void {
    this.activeTab.set('build');
    this.editingId.set('');
    this.source.set(null);
    this.activeSubReport.set('');
    this.rows.set([]);
    this.cols.set([]);
    this.rules.set([]);
    this.groupBys.set([]);
    this.sortBy.set('');
    this.name.set('');
    this.description.set('');
    this.schedule.set('');
    this.recipients.set([]);
    this.step.set(1);
  }
  remove(r: SavedReport): void {
    if (!confirm(`${this.i18n.translate('REPORTS.DELETE_REPORT_CONFIRM')} "${r.name}"?`)) return;
    const finish = () => {
      this.saved.update((l) => l.filter((x) => x.id !== r.id));
      savedReports.write(this.saved());
      if (this.editingId() === r.id) this.editingId.set('');
      if (this.viewingReport()?.id === r.id) this.viewingReport.set(null);
      this.say(`"${r.name}" ${this.i18n.translate('REPORTS.DELETED_LOWER')}.`);
    };
    this.api.deleteCustom(r.id).subscribe({ next: finish, error: finish });
  }

  /** Downloads what the preview shows (server export with client fallback). */
  downloadCurrent(): void {
    const title = this.name().trim() || `${sourceOf(this.source()!).label} ${this.i18n.translate('REPORTS.REPORT_LOWER')}`;
    const fmt = this.format();
    const slug = title.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '') || 'report';
    this.api.exportCustom({
      source: this.source()!,
      cols: [...this.cols()],
      period: this.period(),
      rules: this.activeRules(),
      groupBys: [...this.groupBys()],
      sortBy: this.sortBy() || undefined,
      asc: this.asc(),
      format: fmt,
      fileName: slug,
    }).subscribe({
      next: (blob) => this.saveBlob(blob, `${slug}.${fmt === 'xlsx' ? 'xlsx' : 'csv'}`),
      error: () => this.file(title, this.result(), this.chosen(), fmt, this.i18n.translate(this.periodLabel())),
    });
  }
  /** Runs a saved report on fresh data and downloads it (server export with client fallback). */
  download(r: SavedReport): void {
    const s = sourceOf(r.source);
    const fmt: SavedReport['format'] = r.format === 'xlsx' ? 'xlsx' : 'csv';
    const slug = r.name.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '') || 'report';
    this.say(`${this.i18n.translate('REPORTS.PREPARING_PREFIX')} "${r.name}"…`);
    this.api.exportCustom({
      source: r.source,
      cols: [...r.cols],
      period: r.period,
      rules: r.rules.filter((x) => x.op === 'empty' || String(x.value ?? '').trim() !== ''),
      groupBys: r.groupBys?.length ? [...r.groupBys] : r.groupBy ? [r.groupBy] : [],
      sortBy: r.sortBy || undefined,
      asc: r.asc,
      format: fmt,
      fileName: slug,
    }).subscribe({
      next: (blob) => this.saveBlob(blob, `${slug}.${fmt === 'xlsx' ? 'xlsx' : 'csv'}`),
      error: () => {
        this.data.load(r.source, r.period).subscribe({
          next: (rows) => {
            const fields = r.cols.map((k) => s.fields.find((x) => x.key === k)).filter((x): x is Field => !!x);
            const range = this.i18n.translate(PERIODS.find((p) => p.id === r.period)?.label ?? 'REPORTS.PERIOD_ALL');
            this.file(r.name, sortRows(applyFilters(rows, s, r.rules, r.period), r.sortBy, r.asc), fields, fmt, range);
          },
          error: () => this.say(`"${r.name}" ${this.i18n.translate('REPORTS.PREPARE_FAILED_SUFFIX')}`),
        });
      },
    });
  }
  private saveBlob(blob: Blob, fileName: string): void {
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = fileName;
    a.click();
    URL.revokeObjectURL(a.href);
    this.say(this.i18n.translate('REPORTS.REPORT_DOWNLOADED'));
  }
  private file(name: string, rows: Row[], fields: Field[], format: SavedReport['format'], range: string): void {
    const slug = name.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '') || 'report';
    if (format === 'xlsx') {
      downloadExcel(slug, name, range, [{
        title: name,
        head: fields.map((f) => f.label),
        rows: rows.map((r) => fields.map((f) => {
          const text = cellText(r[f.key], f.kind);
          return text === '—' ? '' : text;
        })),
      }]);
    } else {
      const a = document.createElement('a');
      a.href = URL.createObjectURL(new Blob(['\uFEFF' + toCsv(rows, fields)], { type: 'text/csv;charset=utf-8' }));
      a.download = `${slug}.csv`;
      a.click();
      URL.revokeObjectURL(a.href);
    }
    this.say(this.i18n.translate('REPORTS.REPORT_DOWNLOADED'));
  }
  say(msg: string): void {
    this.toast.set(msg);
    setTimeout(() => this.toast.set(''), 2800);
  }
}
