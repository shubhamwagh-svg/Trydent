import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { LocalizationService } from 'core/services/localization.service';
import { TranslatePipe } from 'shared/pipes';
import { catchError, forkJoin, map, Observable, of, Subscription, switchMap } from 'rxjs';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { GateEventService } from 'shared/services/gate-event.service';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { MoveContainerModalComponent } from '../components/move-container-modal/move-container-modal.component';
import { RpPageComponent } from 'shared/components/organisms/rp/rp-page.component';
import { InventoryService } from 'shared/services/inventory.service';
import { InventoryApiService, rowsOf, toInventoryItem } from 'shared/services/inventory-api.service';
import { ContainerInventoryItem } from 'shared/types/inventory/inventory.interface';
import { conditionOf, fmtDateTime, isGateOut, lifecycleOf, locationCode, statusOf } from 'shared/types/inventory/inventory-view';
import { ALERT_ROWS, CUSTOMS_ROWS, DOC_TYPES, DocItem, Hold, profileOf } from '../inventory-detail.data';
import { InventoryDwellService } from '../inventory-dwell.service';
import { gateRowsOfAudit, movementSteps, withVisitDetails } from '../movement-history';
import { TaskApi } from 'app/features/tasks/task-api';
import { Task } from 'app/features/tasks/task-models';
import { InventoryStoreService } from '../inventory-store.service';
import { HighRiskContainersService } from '../high-risk-containers.service';
import { HighRiskModalComponent } from './high-risk-containers.component';
import { GatePassViewComponent } from 'app/features/gate-events/components/gate-pass-view/gate-pass-view.component';
import { knownOfInventory } from 'app/features/gate-events/components/gate-pass-doc/pass-known';
import { InventoryDialogsComponent } from '../dialogs/inventory-dialogs.component';
import { ContainerFormComponent, ContainerFormValue } from '../components/container-form/container-form.component';
import { saveError } from '../bulk/container-template';
import { AddInventoryFormData } from 'shared/types/inventory/inventory.interface';
import { auditTime, filter, merge } from 'rxjs';
import { TaskRealtimeEvents } from 'app/features/tasks/task-realtime-events';

const TABS = ['Overview', 'Gate Pass', 'Movement History', 'Documents', 'Customs / CHA', 'Holds', 'Photos', 'Alerts'] as const;
type Tab = (typeof TABS)[number];
const TONE: Record<string, string> = { green: '#16aa69', blue: '#1d78d8', red: '#e04848', amber: '#f0a000', gray: '#9aa5b5' };

interface ContainerPhoto { url: string; label: string; at: string; group: string }

const norm = (s: unknown): string => String(s ?? '').replace(/\s+/g, '').toUpperCase();
/** The gate events of a listed visit (GATE_IN / GATE_OUT), from the item's eventType or its events[]. */
const eventTypesOf = (v: any): string[] =>
  [v?.eventType ?? v?.EventType, ...((v?.events ?? v?.Events ?? []) as any[]).map((e) => e?.eventType ?? e?.EventType)]
    .filter((x): x is string => !!x)
    .map((x) => String(x).toUpperCase());

/** The images a gate visit holds for one container: per event (Gate In / Gate Out), per container and visit-wide. */
export function photosOfVisit(v: any, containerNo: string): ContainerPhoto[] {
  const no = norm(containerNo);
  const visitId = v.visitId ?? v.VisitId;
  const out: ContainerPhoto[] = [];
  const add = (img: any, group: string) => {
    const imgNo = norm(img.containerNumber ?? img.ContainerNumber);
    if (imgNo && imgNo !== no) return;
    let url = img.imageUrl ?? img.ImageUrl ?? img.s3Url ?? img.S3Url ?? img.image ?? img.Image ?? img.url ?? img.Url ?? '';
    const id = img.id ?? img.Id;
    if (!url && id && visitId) url = `${GateEventService.getResolvedGateBaseUrl()}/gate/visits/${encodeURIComponent(visitId)}/images/${encodeURIComponent(id)}`;
    if (!url) return;
    const at = img.capturedAt ?? img.CapturedAt ?? img.createdAt ?? '';
    out.push({ url, label: String(img.imageType ?? img.ImageType ?? 'Camera'), at: at ? fmtDateTime(at) : '', group });
  };
  for (const e of v.events ?? v.Events ?? []) {
    const type = String(e.eventType ?? e.EventType ?? '').toUpperCase();
    for (const img of e.images ?? e.Images ?? []) add(img, /OUT|EXIT/.test(type) && !/IN|ENTER/.test(type) ? 'Gate Out' : 'Gate In');
  }
  for (const c of v.containers ?? v.Containers ?? []) {
    if (norm(c.containerNumber ?? c.ContainerNumber) === no) for (const img of c.images ?? c.Images ?? []) add(img, 'Gate');
  }
  for (const img of v.images ?? v.Images ?? []) add(img, 'Gate');
  return out;
}

/** Screens 03-06 and 09: Container 360 view with Overview, Movement History, Holds, Documents and Photos tabs. */
/** True when PUT /inventory/containers/{no} is not deployed on this server (as opposed to an error from the API). */
export function editRouteMissing(err: any): boolean {
  if (err?.status === 405 || err?.status === 501) return true;
  if (err?.status !== 404) return false;
  const msg = String(err?.error?.message ?? err?.error?.title ?? (typeof err?.error === 'string' ? err.error : ''));
  return !msg || /resource not found|^not found$/i.test(msg.trim());
}

@Component({
  selector: 'app-container-detail',
  standalone: true,
  imports: [FormsModule, RpPageComponent, InventoryDialogsComponent, MoveContainerModalComponent, ContainerFormComponent, GatePassViewComponent, HighRiskModalComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: {
    '(document:keydown.escape)': 'closeLightbox()',
    '(document:keydown.arrowleft)': 'stepLightbox(-1)',
    '(document:keydown.arrowright)': 'stepLightbox(1)',
  },
  styles: [
    `
      /* Movement History > Summary */
      .mv-tiles, .mv-facts { display: grid; gap: 12px; margin: 0; }
      .mv-tiles { grid-template-columns: repeat(auto-fit, minmax(170px, 1fr)); margin-bottom: 14px; }
      .mv-facts { grid-template-columns: repeat(auto-fill, minmax(170px, 1fr)); margin-top: 12px; padding-top: 12px; border-top: 1px solid var(--rp-line); }
      .mv-tile, .mv-facts > div { display: flex; align-items: flex-start; gap: 10px; min-width: 0; }
      .mv-tile { padding: 12px 14px; border: 1px solid var(--rp-line); border-radius: 12px; }
      .mv-tile .material-icons-outlined, .mv-facts .material-icons-outlined { font-size: 18px; color: var(--rp-muted); }
      .mv-tile dt, .mv-facts dt { font-size: 11px; color: var(--rp-muted); }
      .mv-tile dd, .mv-facts dd { margin: 0; font-weight: 700; overflow-wrap: anywhere; }
      .mv-facts dd.missing { font-weight: 400; color: var(--rp-muted); }
      .mv-card { padding: 14px 16px; border: 1px solid var(--rp-line); border-left-width: 4px; border-radius: 12px; }
      .mv-path { margin: 2px 0 0; font-weight: 600; overflow-wrap: anywhere; }
      .mv-when { display: inline-flex; align-items: center; gap: 4px; font-size: 12px; font-weight: 700; white-space: nowrap; }
      .mv-when .material-icons-outlined { font-size: 16px; color: var(--rp-muted); }
      /* On-hold label and banner: red, so a held container is caught at a glance. */
      .hold-pill { display: inline-flex; align-items: center; gap: 4px; border-radius: 999px; background: #dc2626; color: #fff; padding: 3px 10px; font-size: 11px; font-weight: 900; letter-spacing: 0.06em; text-transform: uppercase; box-shadow: 0 0 0 3px rgb(220 38 38 / 0.18); animation: hold-pulse 2s ease-in-out infinite; }
      @keyframes hold-pulse { 50% { box-shadow: 0 0 0 6px rgb(220 38 38 / 0.08); } }
      @media (prefers-reduced-motion: reduce) { .hold-pill { animation: none; } }
      .hold-banner { border-radius: 14px; border: 1px solid #fecaca; border-left: 6px solid #dc2626; background: #fef2f2; color: #991b1b; padding: 14px 16px; }
      :host-context(.dark) .hold-banner { border-color: #7f1d1d; border-left-color: #ef4444; background: rgb(127 29 29 / 0.25); color: #fecaca; }
      .hold-banner-icon { display: grid; place-items: center; height: 44px; width: 44px; flex-shrink: 0; border-radius: 12px; background: #dc2626; color: #fff; }
      .hold-banner-row { display: flex; flex-wrap: wrap; align-items: center; gap: 4px 14px; border-radius: 10px; background: rgb(255 255 255 / 0.7); padding: 8px 10px; font-size: 12px; }
      :host-context(.dark) .hold-banner-row { background: rgb(0 0 0 / 0.2); }
      .hold-banner-type { border-radius: 6px; background: #fee2e2; padding: 1px 8px; font-size: 11px; font-weight: 800; color: #b91c1c; }
      :host-context(.dark) .hold-banner-type { background: rgb(220 38 38 / 0.3); color: #fecaca; }
      .hold-banner-btn { display: inline-flex; align-items: center; gap: 4px; height: 34px; cursor: pointer; border-radius: 10px; border: 1px solid #fca5a5; background: #fff; padding: 0 14px; font-size: 12px; font-weight: 800; color: #b91c1c; }
      .hold-banner-btn:hover { background: #fee2e2; }
      .hold-banner-btn.solid { border-color: #059669; background: #059669; color: #fff; }
      .hold-banner-btn.solid:hover { background: #047857; }
      /* Structured Summary & Overview cards */
      .cd-summary { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 10px; }
      @media (min-width: 768px) { .cd-summary { grid-template-columns: repeat(6, minmax(0, 1fr)); } }
      .cd-stat { display: flex; flex-direction: column; gap: 3px; padding: 10px 12px; border-radius: 12px; border: 1px solid var(--rp-line); background: var(--rp-head); min-width: 0; }
      .cd-stat dt { font-size: 10px; font-weight: 800; text-transform: uppercase; letter-spacing: 0.05em; color: var(--rp-muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
      .cd-stat dd { margin: 0; font-size: 14px; font-weight: 800; color: var(--rp-text); overflow-wrap: anywhere; }
      .cd-card-head { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding-bottom: 10px; margin-bottom: 4px; border-bottom: 1px solid var(--rp-line); }
      .cd-card-title { display: flex; align-items: center; gap: 8px; font-size: 13.5px; font-weight: 800; color: var(--rp-text); }
      .cd-card-ic { display: inline-flex; align-items: center; justify-content: center; width: 28px; height: 28px; border-radius: 8px; background: var(--rp-soft); color: var(--rp-accent); flex-shrink: 0; }
      .cd-card-ic .material-icons-outlined { font-size: 16px; }
      .cd-rows { display: flex; flex-direction: column; margin: 0; }
      .cd-row { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 9px 0; border-bottom: 1px dashed var(--rp-line); font-size: 12.5px; }
      .cd-row:last-child { border-bottom: 0; padding-bottom: 2px; }
      .cd-row dt { color: var(--rp-muted); font-weight: 600; flex-shrink: 0; display: inline-flex; align-items: center; gap: 4px; }
      .cd-row dd { margin: 0; font-weight: 700; color: var(--rp-text); text-align: right; overflow-wrap: anywhere; }
      .cd-loc-box { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 10px 12px; margin: 8px 0 4px; border-radius: 10px; background: var(--rp-soft); border: 1px solid color-mix(in srgb, var(--rp-accent) 22%, transparent); }
    `,
  ],
  template: `
    @if (c(); as c) {
      <rp-page [title]="c.containerNo" [heading]="true" backLink="/inventory" [backLabel]="'INVENTORY.BACK_TO_INVENTORY' | translate">
        <ng-container filters>
          @if (activeHolds().length) {
            <span class="hold-pill" data-hold-pill [title]="'INVENTORY.CONTAINER_ON_HOLD_TITLE' | translate"><span class="material-icons text-[14px]">lock</span>{{ holdLabel() }}</span>
          }
          @if (store.canManageHolds()) {
            <button type="button" data-top-create-hold class="flex h-9 items-center gap-1.5 rounded-xl bg-red-600 px-4 text-xs font-bold text-white shadow-sm ring-2 ring-red-600/20 transition-all hover:bg-red-700 active:scale-95 cursor-pointer" (click)="store.dialog.set({ kind: 'createHold', c })"><span class="material-icons text-base">lock</span>{{ 'CUSTOMS.CREATE_HOLD' | translate }}</button>
          }
          <button type="button" class="rp-btn" data-print-pass (click)="printPass.set(true)"><span class="material-icons-outlined">print</span>{{ 'GATE_PASS.PRINT_PASS' | translate }}</button>
          @if (printPass()) {<app-gate-pass-view [container]="c.containerNo" [known]="passKnown()" [direction]="status() === 'Gate-Out' ? 'out' : 'in'" [auto]="true" [both]="true" [allowBoth]="hasBothGateMoves()" (closed)="printPass.set(false)" />}
          <button type="button" class="rp-btn" (click)="createTask(c.containerNo)"><span class="material-icons-outlined">add_task</span>{{ 'TASKS.CREATE_TASK' | translate }}</button>
          <button type="button" data-detail-high-risk class="rp-btn" (click)="highRiskOpen.set(true)"
            [class]="highRisk.isHighRisk(c.containerNo) ? '!border-amber-300 !bg-amber-50 !text-amber-800 dark:!border-amber-800 dark:!bg-amber-950/50 dark:!text-amber-300' : '!border-rose-200 !text-rose-600 hover:!bg-rose-50 dark:!border-rose-900 dark:!text-rose-400'">
            <span class="material-icons-outlined">priority_high</span>{{ highRisk.isHighRisk(c.containerNo) ? 'High Risk' : 'Add to High Risk' }}
          </button>
        </ng-container>

        @if (store.isDemo()) {<div><span class="rp-demo">{{ 'INVENTORY.SAMPLE_CONTAINER_DATA' | translate }}</span></div>}

        <!-- On hold: a red banner first, so it cannot be missed -->
        @if (activeHolds().length) {
          <section class="hold-banner" role="alert" data-hold-banner>
            <div class="flex flex-wrap items-start gap-3">
              <span class="hold-banner-icon"><span class="material-icons text-2xl">lock</span></span>
              <div class="min-w-0 flex-1">
                <p class="text-sm font-black uppercase tracking-wide">{{ holdLabel() }}</p>
                <p class="text-xs font-semibold opacity-90">{{ (store.canManageHolds() ? 'INVENTORY.HOLD_BANNER_OFFICER' : 'INVENTORY.HOLD_BANNER_USER') | translate }}</p>
                <div class="mt-2 flex flex-col gap-2">
                  @for (h of activeHolds(); track h.ref) {
                    <div class="hold-banner-row" data-hold-banner-row>
                      <span class="font-mono font-bold">{{ h.ref }}</span>
                      <span class="hold-banner-type">{{ h.type }}</span>
                      <span><b>{{ 'CUSTOMS.REASON' | translate }}:</b> {{ h.reason }}</span>
                      @if (h.material) {<span><b>{{ 'INVENTORY.MATERIAL' | translate }}:</b> {{ h.material }}</span>}
                      @if (h.remarks) {<span><b>{{ 'INVENTORY.NOTES' | translate }}:</b> {{ h.remarks }}</span>}
                      <span class="opacity-80">{{ 'INVENTORY.HELD_BY_ON' | translate:{ by: h.createdBy, on: h.createdOn } }}</span>
                    </div>
                  }
                </div>
              </div>
              <div class="flex shrink-0 flex-wrap gap-2">
                <button type="button" class="hold-banner-btn" (click)="tab.set('Holds')">{{ 'INVENTORY.VIEW_HOLDS' | translate }}</button>
                @if (activeHolds().length === 1 && store.canManageHolds()) {
                  <button type="button" class="hold-banner-btn solid" data-banner-release (click)="store.dialog.set({ kind: 'releaseHold', c, hold: activeHolds()[0] })"><span class="material-icons text-sm">lock_open</span>{{ 'CUSTOMS.RELEASE' | translate }}</button>
                }
              </div>
            </div>
          </section>
        }
        @if (editNotice()) {
          <div class="flex items-start gap-2 rounded-xl border border-amber-300 bg-amber-50 px-4 py-2.5 text-xs font-semibold text-amber-800 dark:border-amber-800 dark:bg-amber-950/40 dark:text-amber-200" role="status" data-edit-notice>
            <span class="material-icons-outlined text-base">info</span>
            <span class="flex-1">{{ editNotice() }}</span>
            <button type="button" class="cursor-pointer" (click)="editNotice.set('')" [attr.aria-label]="'INVENTORY.DISMISS' | translate"><span class="material-icons-outlined text-base">close</span></button>
          </div>
        }

        <section class="rp-card !p-3">
          <dl class="cd-summary">
            @for (k of summary(); track k[0]) {
              <div class="cd-stat">
                <dt>{{ k[0] }}</dt>
                <dd>{{ k[1] }}</dd>
              </div>
            }
          </dl>
        </section>

        <div class="rp-tabs" role="tablist">
          @for (t of tabs; track t) {
            <button type="button" role="tab" [class.on]="tab() === t" (click)="tab.set(t)">{{ tabKey(t) | translate }}@if (t === 'Holds') { ({{ holds().length }})}</button>
          }
        </div>

        @switch (tab()) {
          @case ('Overview') {
            <section class="grid grid-cols-1 gap-4 lg:grid-cols-3">
              <!-- Card 1: Container Information -->
              <div class="rp-card flex flex-col">
                <div class="cd-card-head">
                  <h3 class="cd-card-title">
                    <span class="cd-card-ic"><span class="material-icons-outlined">inventory_2</span></span>
                    <span>{{ 'INVENTORY.CONTAINER_INFORMATION' | translate }}</span>
                  </h3>
                  <button type="button" data-edit class="rp-btn !h-7 !px-2.5 text-[11px]" (click)="openEdit()" [title]="'INVENTORY.EDIT_CONTAINER_TOOLTIP' | translate">
                    <span class="material-icons-outlined !text-sm">edit</span>{{ 'COMMON.EDIT' | translate }}
                  </button>
                </div>
                <dl class="cd-rows">
                  @for (r of info(); track r[0]) {
                    <div class="cd-row">
                      <dt>{{ r[0] }}@if (r[2]) {<span class="rp-demo" [title]="'INVENTORY.DEMO_TOOLTIP' | translate">{{ 'INVENTORY.DEMO' | translate }}</span>}</dt>
                      <dd>{{ r[1] }}</dd>
                    </div>
                  }
                </dl>
              </div>

              <!-- Card 2: Current Location -->
              <div class="rp-card flex flex-col">
                <div class="cd-card-head">
                  <h3 class="cd-card-title">
                    <span class="cd-card-ic"><span class="material-icons-outlined">location_on</span></span>
                    <span>{{ 'TABLE.CURRENT_LOCATION' | translate }}</span>
                  </h3>
                </div>
                <div class="cd-loc-box">
                  <span class="text-[11px] font-bold uppercase tracking-wider" style="color: var(--rp-muted)">{{ 'FILTER.BLOCK' | translate }}</span>
                  <span class="font-mono text-base font-black" style="color: var(--rp-accent)">{{ slot() }}</span>
                </div>
                <dl class="cd-rows">
                  <div class="cd-row">
                    <dt>{{ 'INVENTORY.BLOCK_ROW_BAY_TIER' | translate }}</dt>
                    <dd class="font-mono">{{ slotParts() }}</dd>
                  </div>
                  <div class="cd-row">
                    <dt>{{ 'INVENTORY.ZONE' | translate }}<span class="rp-demo" [title]="'INVENTORY.DEMO_TOOLTIP' | translate">{{ 'INVENTORY.DEMO' | translate }}</span></dt>
                    <dd>{{ profile().zone }}</dd>
                  </div>
                  <div class="cd-row">
                    <dt>{{ 'INVENTORY.TEMPERATURE' | translate }}<span class="rp-demo" [title]="'INVENTORY.DEMO_TOOLTIP' | translate">{{ 'INVENTORY.DEMO' | translate }}</span></dt>
                    <dd>{{ profile().temperature }}</dd>
                  </div>
                  <div class="cd-row">
                    <dt>{{ 'INVENTORY.POWER_CONNECTED' | translate }}<span class="rp-demo" [title]="'INVENTORY.DEMO_TOOLTIP' | translate">{{ 'INVENTORY.DEMO' | translate }}</span></dt>
                    <dd>{{ profile().power }}</dd>
                  </div>
                </dl>
              </div>

              <!-- Card 3: Status & Condition -->
              <div class="rp-card flex flex-col">
                <div class="cd-card-head">
                  <h3 class="cd-card-title">
                    <span class="cd-card-ic"><span class="material-icons-outlined">verified_user</span></span>
                    <span>{{ 'INVENTORY.STATUS_CONDITION' | translate }}</span>
                  </h3>
                </div>
                <dl class="cd-rows">
                  <div class="cd-row">
                    <dt>{{ 'COMMON.STATUS' | translate }}</dt>
                    <dd><span [class]="'rp-pill ' + yardPill().tone">{{ yardPill().text }}</span></dd>
                  </div>
                  <div class="cd-row">
                    <dt>{{ 'GATE_EVENTS.CONDITION' | translate }}</dt>
                    <dd><span [class]="'rp-pill ' + (condition() === 'Good' ? 'green' : 'red')">{{ condition() }}</span></dd>
                  </div>
                  <div class="cd-row">
                    <dt>{{ 'INVENTORY.HOLD_STATUS' | translate }}</dt>
                    <dd><span [class]="'rp-pill ' + (activeHolds().length ? 'red' : 'green')">{{ activeHolds().length ? ('INVENTORY.N_ACTIVE' | translate:{ count: activeHolds().length }) : ('INVENTORY.NO_HOLD' | translate) }}</span></dd>
                  </div>
                  @if (highRisk.get(c.containerNo); as hrItem) {
                    <div class="cd-row">
                      <dt>High Risk</dt>
                      <dd><span class="rp-pill amber">{{ hrItem.category }}</span></dd>
                    </div>
                  }
                  <div class="cd-row">
                    <dt>{{ 'INVENTORY.HAZARDOUS' | translate }}<span class="rp-demo" [title]="'INVENTORY.DEMO_TOOLTIP' | translate">{{ 'INVENTORY.DEMO' | translate }}</span></dt>
                    <dd>{{ 'COMMON.NO' | translate }}</dd>
                  </div>
                  <div class="cd-row">
                    <dt>{{ 'INVENTORY.REEFER' | translate }}<span class="rp-demo" [title]="'INVENTORY.DEMO_TOOLTIP' | translate">{{ 'INVENTORY.DEMO' | translate }}</span></dt>
                    <dd>{{ (profile().power === 'Yes' ? 'COMMON.YES' : 'COMMON.NO') | translate }}</dd>
                  </div>
                  <div class="cd-row">
                    <dt>{{ 'INVENTORY.LAST_MOVE' | translate }}</dt>
                    <dd>{{ c.lastUpdated }}</dd>
                  </div>
                </dl>
                @if (store.canManageHolds()) {
                  <div class="mt-auto pt-3 border-t" style="border-color: var(--rp-line)">
                    <button type="button" class="rp-btn w-full !justify-center" (click)="store.dialog.set({ kind: 'createHold', c })">
                      <span class="material-icons-outlined">add_circle_outline</span>{{ 'CUSTOMS.CREATE_HOLD' | translate }}
                    </button>
                  </div>
                }
              </div>
            </section>
          }

          @case ('Gate Pass') {
            <app-gate-pass-view [container]="c.containerNo" [known]="passKnown()" [direction]="status() === 'Gate-Out' ? 'out' : 'in'" [inline]="true" [both]="true" [allowBoth]="hasBothGateMoves()" />
          }

          @case ('Movement History') {
            <section class="rp-card">
              <div class="rp-card-head">
                <h3 class="rp-card-title">{{ 'INVENTORY.TAB_MOVEMENT_HISTORY' | translate }}</h3>
                <div class="flex items-center gap-2">
                  <div class="rp-tabs" style="border: 0">
                    <button type="button" [class.on]="moveView() === 'timeline'" (click)="moveView.set('timeline')">{{ 'INVENTORY.TIMELINE_VIEW' | translate }}</button>
                    <button type="button" [class.on]="moveView() === 'grid'" (click)="moveView.set('grid')">{{ 'INVENTORY.GRID_VIEW' | translate }}</button>
                    <button type="button" data-view="summary" [class.on]="moveView() === 'summary'" (click)="moveView.set('summary')">{{ 'INVENTORY.SUMMARY' | translate }}</button>
                  </div>
                </div>
              </div>

              @if (movesError() && !movesLoading()) {
                <p role="alert" class="mb-2 text-xs font-semibold" style="color: #b45309">{{ movesError() | translate }}</p>
              }
              @if (!steps().length) {
                <p class="py-6 text-center text-xs" style="color: var(--rp-muted)">{{ (movesLoading() ? 'INVENTORY.LOADING_MOVEMENTS' : 'INVENTORY.NO_MOVEMENTS') | translate }}</p>
              }
              @if (moveView() === 'summary') {
                @if (steps().length) {
                  <dl class="mv-tiles">
                    @for (k of moveSummary(); track k.label) {
                      <div class="mv-tile"><span class="material-icons-outlined" aria-hidden="true">{{ k.icon }}</span><div class="min-w-0"><dt>{{ k.label }}</dt><dd>{{ k.value }}</dd></div></div>
                    }
                  </dl>
                }
                <div class="flex flex-col gap-3">
                  @for (s of steps(); track s.seq) {
                    <article class="mv-card" [style.border-left-color]="tone[s.tone]">
                      <header class="flex flex-wrap items-start justify-between gap-x-4 gap-y-1">
                        <div class="min-w-0">
                          <h4 class="flex flex-wrap items-center gap-2 font-bold">{{ s.title }}@if (s.badge) {<span class="rp-pill green">{{ s.badge }}</span>}</h4>
                          <p class="mv-path">{{ s.path }}</p>
                        </div>
                        <time class="mv-when"><span class="material-icons-outlined" aria-hidden="true">schedule</span>{{ s.at }}</time>
                      </header>
                      <dl class="mv-facts">
                        @for (f of s.facts; track f.label) {
                          <div><span class="material-icons-outlined" aria-hidden="true">{{ f.icon }}</span><div class="min-w-0"><dt>{{ f.label }}</dt><dd [class.missing]="f.missing">{{ f.value }}</dd></div></div>
                        }
                      </dl>
                    </article>
                  }
                </div>
              } @else if (moveView() === 'timeline') {
                <ol class="flex flex-col">
                  @for (s of steps(); track s.seq; let last = $last) {
                    <li class="relative flex gap-3 pb-4">
                      @if (!last) {<span class="absolute left-[11px] top-6 h-full w-0.5" [style.background]="tone['green']"></span>}
                      <span class="z-10 flex h-6 w-6 shrink-0 items-center justify-center rounded-full text-[10px] font-black text-white" [style.background]="tone[s.tone]">{{ s.seq }}</span>
                      <div class="min-w-0 flex-1">
                        <div class="mv-line flex flex-wrap items-center gap-x-3 gap-y-1"><time style="color: var(--rp-muted)">{{ s.at }}</time><b>{{ s.title }}</b>@if (s.badge) {<span class="rp-pill green">{{ s.badge }}</span>}</div>
                        <div>{{ s.path }}</div>
                        <div style="color: var(--rp-muted)">{{ s.by }}</div>
                      </div>
                    </li>
                  }
                </ol>
              } @else {
                <div class="rp-table-wrap">
                  <table class="rp-table">
                    <thead><tr><th>{{ 'INVENTORY.SEQ_TIMESTAMP' | translate }}</th><th>{{ 'INVENTORY.MILESTONE_STAGE' | translate }}</th><th>{{ 'INVENTORY.LOCATION_TRANSITION' | translate }}</th><th>{{ 'INVENTORY.OPERATOR_TASK_VERIF' | translate }}</th></tr></thead>
                    <tbody>
                      @for (s of steps(); track s.seq) {
                        <tr><td><b>{{ s.seq }}.</b> {{ s.at }}</td><td class="font-bold">{{ s.title }}</td><td>{{ s.path }}</td><td>{{ s.by || '—' }}</td></tr>
                      }
                    </tbody>
                  </table>
                </div>
              }
            </section>
          }

          @case ('Documents') {
            <section class="rp-card">
              <div class="rp-card-head">
                <h3 class="rp-card-title">{{ 'INVENTORY.CONTAINER_DOCUMENTS' | translate }} <span class="rp-demo" [title]="'INVENTORY.DOCS_NOT_STORED' | translate">{{ 'INVENTORY.DEMO' | translate }}</span></h3>
                <div class="flex items-center gap-2">
                  <select class="rp-select" [attr.aria-label]="'INVENTORY.DOCUMENT_TYPE' | translate" [ngModel]="uploadType()" (ngModelChange)="uploadType.set($event)">@for (t of docTypes; track t) {<option>{{ t }}</option>}</select>
                  <label class="rp-btn primary cursor-pointer"><span class="material-icons-outlined">upload</span>{{ 'INVENTORY.UPLOAD_DOCUMENT' | translate }}<input type="file" class="sr-only" accept=".pdf,image/*" (change)="upload($event)" /></label>
                </div>
              </div>
              <div class="rp-table-wrap">
                <table class="rp-table">
                  <thead><tr><th>{{ 'INVENTORY.DOCUMENT_TYPE' | translate }}</th><th>{{ 'INVENTORY.FILE_NAME' | translate }}</th><th>{{ 'COMMON.DATE' | translate }}</th><th class="ctr">{{ 'COMMON.ACTIONS' | translate }}</th></tr></thead>
                  <tbody>
                    @for (d of docs(); track d.id) {
                      <tr>
                        <td><span class="material-icons-outlined align-middle text-base" style="color: var(--rp-accent)">description</span> {{ d.type }}</td><td class="font-mono">{{ d.file }}</td><td>{{ d.date }}</td>
                        <td class="ctr">
                          <button type="button" class="rp-icon-btn" [title]="'INVENTORY.PREVIEW' | translate" (click)="preview(d)"><span class="material-icons-outlined">visibility</span></button>
                          <button type="button" class="rp-icon-btn" [title]="'COMMON.DOWNLOAD' | translate" (click)="download(d)"><span class="material-icons-outlined">download</span></button>
                        </td>
                      </tr>
                    } @empty {
                      <tr><td colspan="4" class="ctr">{{ 'INVENTORY.NO_DOCS_ATTACHED' | translate }}</td></tr>
                    }
                  </tbody>
                </table>
              </div>
              @if (!store.hasBoe(c)) {<p class="mt-3 text-xs font-bold" style="color: #d93025">{{ 'INVENTORY.BOE_MISSING_WARNING' | translate }}</p>}
            </section>
          }

          @case ('Customs / CHA') {
            <section class="rp-card">
              <h3 class="rp-card-title mb-2">{{ 'INVENTORY.CUSTOMS_CHA_TITLE' | translate }} @if (!liveCustoms()) {<span class="rp-demo">{{ 'INVENTORY.DEMO' | translate }}</span>}</h3>
              <dl class="grid gap-2" style="grid-template-columns: 180px 1fr">
                @for (r of customs(); track r[0]) {<dt style="color: var(--rp-muted)">{{ r[0] }}</dt><dd class="font-bold">{{ r[1] }}</dd>}
              </dl>
            </section>
          }

          @case ('Holds') {
            <section class="rp-card">
              <div class="rp-card-head">
                <h3 class="rp-card-title">{{ 'INVENTORY.TAB_HOLDS' | translate }} ({{ holds().length }})</h3>
                @if (store.canManageHolds()) {<button type="button" class="rp-btn accent" (click)="store.dialog.set({ kind: 'createHold', c })"><span class="material-icons-outlined">add</span>{{ 'CUSTOMS.CREATE_HOLD' | translate }}</button>}
              </div>
              <div class="flex flex-col gap-3">
                @for (h of holds(); track h.ref) {
                  <article class="rounded-xl border p-3" style="border-color: var(--rp-line)">
                    <header class="flex items-center justify-between gap-2">
                      <div class="flex items-center gap-2"><span [class]="'rp-pill ' + (h.type.startsWith('Damage') ? 'amber' : 'red')">{{ h.type }}</span><span [class]="'rp-pill ' + (h.status === 'Active' ? 'red' : 'green')">{{ h.status }}</span></div>
                      @if (h.status === 'Active' && store.canManageHolds()) {<button type="button" class="rp-btn" (click)="store.dialog.set({ kind: 'releaseHold', c, hold: h })">{{ 'CUSTOMS.RELEASE' | translate }}</button>}
                    </header>
                    <dl class="mt-2 grid gap-1" style="grid-template-columns: 110px 1fr">
                      <dt style="color: var(--rp-muted)">{{ 'INVENTORY.HOLD_REF' | translate }}</dt><dd class="font-mono">{{ h.ref }}</dd>
                      <dt style="color: var(--rp-muted)">{{ 'CUSTOMS.REASON' | translate }}</dt><dd>{{ h.reason }}</dd>
                      @if (h.material) {<dt style="color: var(--rp-muted)">{{ 'INVENTORY.MATERIAL' | translate }}</dt><dd>{{ h.material }}</dd>}
                      @if (h.remarks) {<dt style="color: var(--rp-muted)">{{ 'INVENTORY.NOTES' | translate }}</dt><dd>{{ h.remarks }}</dd>}
                      <dt style="color: var(--rp-muted)">{{ 'INVENTORY.CREATED_BY' | translate }}</dt><dd>{{ h.createdBy }}</dd>
                      <dt style="color: var(--rp-muted)">{{ 'INVENTORY.CREATED_ON' | translate }}</dt><dd>{{ h.createdOn }}</dd>
                      @if (h.releasedOn) {<dt style="color: var(--rp-muted)">{{ 'INVENTORY.RELEASED_ON' | translate }}</dt><dd>{{ h.releasedOn }}</dd>}
                      @if (h.releasedBy) {<dt style="color: var(--rp-muted)">{{ 'INVENTORY.RELEASED_BY' | translate }}</dt><dd>{{ h.releasedBy }}</dd>}
                      @if (h.releaseNote) {<dt style="color: var(--rp-muted)">{{ 'CUSTOMS.RELEASE_NOTE' | translate }}</dt><dd>{{ h.releaseNote }}</dd>}
                    </dl>
                  </article>
                } @empty {
                  <p style="color: var(--rp-muted)">{{ 'INVENTORY.NO_HOLDS_CONTAINER' | translate }}</p>
                }
              </div>
              <p class="mt-3 text-xs" style="color: var(--rp-muted)">{{ 'INVENTORY.ACTIVE_HOLD_BLOCKS_NOTE' | translate }}</p>
            </section>
          }

          @case ('Photos') {
            <section class="rp-card">
              <div class="rp-card-head">
                <h3 class="rp-card-title">{{ 'INVENTORY.PHOTOS_INSPECTION' | translate }}</h3>
                <div class="flex items-center gap-3">
                  @if (photos().length) {<span class="text-[10px] font-medium text-slate-400">{{ 'GATE_EVENTS.CLICK_PREVIEW' | translate }}</span>}
                  <span class="rp-pill" [class.red]="condition() !== 'Good'" [class.green]="condition() === 'Good'" [title]="'INVENTORY.REPORTED_AT_GATE' | translate">{{ 'GATE_EVENTS.CONDITION' | translate }}: {{ condition() }}</span>
                </div>
              </div>
              @if (photosState() === 'loading') {
                <p class="py-8 text-center text-xs" style="color: var(--rp-muted)">{{ 'INVENTORY.LOADING_PHOTOS' | translate }}</p>
              } @else if (!photos().length) {
                <p class="py-8 text-center text-xs" style="color: var(--rp-muted)">{{ 'INVENTORY.NO_PHOTOS_CONTAINER' | translate }}</p>
              } @else {
                <div class="rp-tabs mb-3">
                  @for (g of photoGroups(); track g.name) {<button type="button" [class.on]="photoGroup() === g.name" (click)="photoGroup.set(g.name); photoIdx.set(0)">{{ g.name }} ({{ g.count }})</button>}
                </div>
                <div class="grid gap-3 md:grid-cols-[2fr_1fr]">
                  @if (photo(); as p) {
                    <button type="button" class="group relative flex h-64 cursor-pointer items-end overflow-hidden rounded-xl bg-slate-900 text-left" [attr.aria-label]="('INVENTORY.OPEN_FULL_PREVIEW' | translate) + ': ' + p.label" (click)="openLightbox(p)">
                      <img [src]="p.url" [alt]="p.label" decoding="async" class="absolute inset-0 h-full w-full object-contain transition-transform duration-300 group-hover:scale-[1.02]" />
                      <span class="absolute inset-0 bg-gradient-to-t from-black/50 via-transparent to-transparent opacity-0 transition-opacity group-hover:opacity-100"></span>
                      <span class="relative m-3 rounded bg-black/60 px-2 py-1 text-xs font-bold text-white">{{ p.at }}{{ p.at ? ' · ' : '' }}{{ p.label }}</span>
                    </button>
                  }
                  <div class="grid grid-cols-2 content-start gap-2">
                    @for (p of shownPhotos(); track p.url; let i = $index) {
                      <button type="button" class="relative h-[76px] overflow-hidden rounded-lg border" [style.border-color]="photoIdx() === i ? 'var(--rp-accent)' : 'var(--rp-line)'" [attr.aria-label]="('INVENTORY.OPEN_FULL_PREVIEW' | translate) + ': ' + p.label" (click)="photoIdx.set(i); openLightbox(p)">
                        <img [src]="p.url" [alt]="p.label" class="h-full w-full cursor-pointer object-cover transition-transform duration-300 hover:scale-105" loading="lazy" decoding="async" />
                      </button>
                    }
                  </div>
                </div>
              }
            </section>

            <!-- Full-size photo preview, same as Gate events -->
            @if (lightbox(); as lb) {
              <div class="lightbox-backdrop fixed inset-0 z-50 flex items-center justify-center bg-slate-950/85 p-4 backdrop-blur-md transition-all" (click)="closeLightbox()">
                <div class="lightbox-dialog relative flex max-h-[92vh] w-full max-w-5xl flex-col overflow-hidden rounded-2xl border border-slate-800 bg-slate-900 shadow-2xl" role="dialog" aria-modal="true" [attr.aria-label]="lb.title" (click)="$event.stopPropagation()">
                  <div class="lightbox-header flex items-center justify-between border-b border-slate-800 bg-slate-900/90 px-4 py-3 backdrop-blur-sm">
                    <div class="flex items-center gap-2">
                      <h3 class="text-sm font-bold text-white">{{ lb.title }}</h3>
                      <span class="text-[10px] text-slate-400">• {{ 'GATE_EVENTS.HIGH_RESOLUTION' | translate }}</span>
                      @if (lb.total > 1) {<span class="lightbox-count rounded-md bg-slate-800 px-1.5 py-0.5 text-[10px] font-semibold tabular-nums text-slate-300">{{ lb.index + 1 }} / {{ lb.total }}</span>}
                    </div>
                    <div class="flex items-center gap-2">
                      <a [href]="lb.url" target="_blank" download
                        class="flex h-7 items-center gap-1 rounded-lg border border-slate-700 bg-slate-800 px-2.5 text-xs font-semibold text-slate-300 transition-colors hover:bg-slate-700 hover:text-white"
                        [title]="'GATE_EVENTS.OPEN_FULL_SIZE' | translate"><span>{{ 'GATE_EVENTS.FULL_SIZE' | translate }}</span></a>
                      <button type="button"
                        class="btn-close-lightbox flex h-7 w-7 items-center justify-center rounded-lg bg-slate-800 text-slate-400 transition-colors hover:bg-slate-700 hover:text-white"
                        (click)="closeLightbox()" [title]="'GATE_EVENTS.CLOSE_ESC' | translate">✕</button>
                    </div>
                  </div>
                  <div class="lightbox-body relative flex min-h-[300px] items-center justify-center overflow-auto bg-slate-950 p-3">
                    <img [src]="lb.url" [alt]="lb.title" decoding="async" class="lightbox-img max-h-[75vh] w-auto max-w-full rounded-xl object-contain shadow-2xl" />
                    @if (lb.total > 1) {
                      <button type="button" class="lightbox-prev absolute left-3 top-1/2 flex h-11 w-11 -translate-y-1/2 items-center justify-center rounded-full border border-slate-700 bg-slate-900/80 text-2xl leading-none text-white shadow-lg backdrop-blur-sm transition-colors hover:bg-slate-700"
                        (click)="stepLightbox(-1)" [title]="'INVENTORY.PREV_PHOTO' | translate" [attr.aria-label]="'INVENTORY.PREV_PHOTO_LABEL' | translate">‹</button>
                      <button type="button" class="lightbox-next absolute right-3 top-1/2 flex h-11 w-11 -translate-y-1/2 items-center justify-center rounded-full border border-slate-700 bg-slate-900/80 text-2xl leading-none text-white shadow-lg backdrop-blur-sm transition-colors hover:bg-slate-700"
                        (click)="stepLightbox(1)" [title]="'INVENTORY.NEXT_PHOTO' | translate" [attr.aria-label]="'INVENTORY.NEXT_PHOTO_LABEL' | translate">›</button>
                    }
                  </div>
                </div>
              </div>
            }
          }

          @case ('Alerts') {
            <section class="rp-card">
              <h3 class="rp-card-title mb-2">{{ 'NAV.ALERTS' | translate }} @if (!liveAlerts()) {<span class="rp-demo">{{ 'INVENTORY.DEMO' | translate }}</span>}</h3>
              <div class="rp-table-wrap"><table class="rp-table"><thead><tr><th>{{ 'INVENTORY.WHEN' | translate }}</th><th>{{ 'INVENTORY.LEVEL' | translate }}</th><th>{{ 'INVENTORY.ALERT' | translate }}</th></tr></thead><tbody>
                @for (a of alerts(); track $index) {<tr><td>{{ a.when }}</td><td><span [class]="'rp-pill ' + (a.level === 'High' ? 'red' : 'amber')">{{ a.level }}</span></td><td>{{ a.text }}</td></tr>}
              </tbody></table></div>
            </section>
          }
        }
      </rp-page>
    } @else if (quickLoading()) {
      <rp-page [title]="no()" [heading]="true" backLink="/inventory" [backLabel]="'INVENTORY.BACK_TO_INVENTORY' | translate">
        <div class="rp-card">{{ 'INVENTORY.LOADING_CONTAINER' | translate:{ container: no() } }}</div>
      </rp-page>
    } @else {
      <rp-page [title]="'INVENTORY.CONTAINER_NOT_FOUND' | translate" [heading]="true" backLink="/inventory" [backLabel]="'INVENTORY.BACK_TO_INVENTORY' | translate">
        <div class="rp-card">{{ 'INVENTORY.CONTAINER_NOT_FOUND_BODY' | translate:{ container: no() } }}</div>
      </rp-page>
    }

    <app-move-container-modal [container]="inventory.selectedContainer()" [isOpen]="inventory.isMoveModalOpen()" (close)="inventory.closeMoveModal()" (move)="inventory.moveContainer($event.id, $event.location)" />
    <app-inventory-dialogs />

    <!-- Edit Container: container no., ISO code, size/type and basic data (shared form with Add Container) -->
    @if (editOpen()) {
      <div class="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/65 p-4 backdrop-blur-sm" (click)="closeEdit()">
        <div class="flex max-h-[92vh] w-full max-w-2xl flex-col rounded-2xl border border-slate-200 bg-white shadow-2xl dark:border-slate-800 dark:bg-[#111a2e]" role="dialog" aria-labelledby="edit-title" (click)="$event.stopPropagation()">
          <div class="flex items-center justify-between border-b border-slate-100 px-6 py-4 dark:border-slate-800">
            <div class="flex items-center gap-3">
              <span class="material-icons-outlined rounded-xl bg-blue-50 p-2 text-xl text-blue-600 dark:bg-blue-950/50 dark:text-blue-400">edit</span>
              <div>
                <h2 id="edit-title" class="text-lg font-bold text-[#0f2851] dark:text-white">{{ 'INVENTORY.EDIT_CONTAINER' | translate }}</h2>
                <p class="text-xs text-slate-500 dark:text-slate-400">{{ 'INVENTORY.EDIT_CONTAINER_DESC' | translate }}</p>
              </div>
            </div>
            <button type="button" (click)="closeEdit()" [attr.aria-label]="'COMMON.CLOSE' | translate" class="flex h-8 w-8 cursor-pointer items-center justify-center rounded-xl text-slate-500 hover:bg-slate-100 dark:hover:bg-slate-800"><span class="material-icons-outlined text-lg">close</span></button>
          </div>
          <div class="flex-1 overflow-y-auto px-6 py-5">
            <app-container-form mode="edit" [initial]="editInitial()" [error]="editError()" (submitted)="saveEdit($event)" (invalid)="editError.set($event)" />
          </div>
          <div class="flex items-center justify-end gap-2.5 border-t border-slate-100 px-6 py-4 dark:border-slate-800">
            <button type="button" class="rp-btn" (click)="closeEdit()" [disabled]="editSaving()">{{ 'COMMON.CANCEL' | translate }}</button>
            <button type="button" class="rp-btn accent" (click)="editForm()?.submit()" [disabled]="editSaving()" data-edit-save>{{ (editSaving() ? 'INVENTORY.SAVING' : 'COMMON.SAVE_CHANGES') | translate }}</button>
          </div>
        </div>
      </div>
    }
    <!-- High Risk modal for this container -->
    @if (c(); as c) {
      <app-high-risk-modal
        [open]="highRiskOpen()"
        [initialContainerNo]="c.containerNo"
        [lockContainer]="true"
        (closed)="highRiskOpen.set(false)"
        (saved)="inventory.showToast($event.containerNo + ' saved to High Risk Containers.')" />
    }
  `,
})
export class ContainerDetailComponent {
  public readonly store = inject(InventoryStoreService);
  public readonly highRisk = inject(HighRiskContainersService);
  public readonly highRiskOpen = signal(false);
  public readonly inventory = inject(InventoryService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly i18n = inject(LocalizationService);
  private readonly inventoryApi = inject(InventoryApiService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly taskApi = inject(TaskApi);

  public readonly tabs = TABS;
  public tabKey(t: Tab): string {
    return (
      {
        Overview: 'INVENTORY.TAB_OVERVIEW',
        'Gate Pass': 'SHELL.TAB_GATE_PASS',
        'Movement History': 'INVENTORY.TAB_MOVEMENT_HISTORY',
        Documents: 'INVENTORY.TAB_DOCUMENTS',
        'Customs / CHA': 'INVENTORY.TAB_CUSTOMS_CHA',
        Holds: 'INVENTORY.TAB_HOLDS',
        Photos: 'INVENTORY.TAB_PHOTOS',
        Alerts: 'INVENTORY.TAB_ALERTS',
      } satisfies Record<Tab, string>
    )[t];
  }
  public readonly tone = TONE;
  public readonly docTypes = DOC_TYPES;

  /** Create Task form with this container number filled in. */
  public createTask(no: string): void {
    void this.router.navigate(['/tasks/create'], { queryParams: { container: no } });
  }

  public readonly tab = signal<Tab>('Overview');
  /** Print Gate Pass: the pop-up is open. */
  public readonly printPass = signal(false);
  public readonly menu = signal(false);
  public readonly moveView = signal<'timeline' | 'grid' | 'summary'>('timeline');
  public readonly uploadType = signal<string>(DOC_TYPES[0]);

  public readonly no = signal<string>(this.route.snapshot.paramMap.get('no') ?? '');
  /** Re-reads the inventory signal so holds/moves made elsewhere show up here. */
  public readonly c = computed(() => {
    this.inventory.containers();
    // The GET /inventory/containers record first (its yardStatus, e.g. Overstay, is what the page shows); the list
    // built from the gate visits only while that has not come back.
    const base = this.quick() ?? this.store.find(this.no());
    const edited = this.edited();
    return base && edited ? { ...base, ...edited } : base;
  });

  // ---- Edit Container (PUT /inventory/containers/{no}; the backend API is pending) ----
  public readonly editOpen = signal(false);
  public readonly editSaving = signal(false);
  public readonly editError = signal('');
  /** Shown under the header after an edit: saved, or shown on this page only while the API is missing. */
  public readonly editNotice = signal('');
  /** Values edited on this page (applied over the loaded record). */
  private readonly edited = signal<Partial<ContainerInventoryItem> | null>(null);
  public readonly editForm = viewChild(ContainerFormComponent);
  /** The form's starting values, taken when Edit opens (a background reload must not reset what is being typed). */
  public readonly editInitial = signal<Partial<AddInventoryFormData> | null>(null);
  private currentValues(): Partial<AddInventoryFormData> | null {
    const c = this.c();
    if (!c) return null;
    return {
      containerNo: c.containerNo.replace(/\s+/g, '').toUpperCase(),
      isoCode: c.isoCode ?? '',
      sizeType: c.sizeType,
      line: c.line,
      fullEmpty: c.fullEmpty,
      customerName: c.customerName ?? '',
      bookingNo: c.bookingNo ?? '',
      sealNo: c.sealNo ?? '',
      grossWeightKg: c.grossWeightKg,
      isHazardous: !!(c as { isHazardous?: boolean }).isHazardous,
    };
  }

  public openEdit(): void {
    this.menu.set(false);
    this.editError.set('');
    this.editInitial.set(this.currentValues());
    this.editOpen.set(true);
  }

  public closeEdit(): void {
    if (!this.editSaving()) this.editOpen.set(false);
  }

  public saveEdit({ data, reason }: ContainerFormValue): void {
    const c = this.c();
    if (!c || this.editSaving()) return;
    const was = c.containerNo.replace(/\s+/g, '').toUpperCase();
    const changes: Partial<ContainerInventoryItem> = {
      containerNo: data.containerNo,
      isoCode: data.isoCode || undefined,
      sizeType: data.sizeType,
      line: data.line,
      fullEmpty: data.fullEmpty,
      customerName: data.customerName,
      bookingNo: data.bookingNo,
      sealNo: data.sealNo,
      grossWeightKg: data.grossWeightKg,
      ...({ isHazardous: !!data.isHazardous } as object),
    };
    const renamed = data.containerNo !== was;
    this.editError.set('');
    this.editSaving.set(true);
    this.inventory.updateContainer(was, data, reason).subscribe({
      next: () => {
        this.editSaving.set(false);
        this.editOpen.set(false);
        this.edited.update((e) => ({ ...e, ...changes }));
        this.editNotice.set(renamed ? this.i18n.translate('INVENTORY.SAVED_RENAMED', { was, container: data.containerNo }) : this.i18n.translate('INVENTORY.CONTAINER_SAVED'));
        if (renamed) {
          this.no.set(data.containerNo);
          void this.router.navigate(['/inventory/container', data.containerNo], { replaceUrl: true });
        }
      },
      error: (err) => {
        this.editSaving.set(false);
        // The edit route is not on this server (the gateway's own 404 "Resource not found", or 405 / 501): show the
        // change on this page only and say so. A 404 from the API itself ("GESU1234567 not found") is a real error.
        if (editRouteMissing(err)) {
          this.editOpen.set(false);
          this.edited.update((e) => ({ ...e, ...changes }));
          this.editNotice.set(this.i18n.translate('INVENTORY.EDIT_LOCAL_ONLY'));
          return;
        }
        this.editError.set(saveError(err, 'edit'));
      },
    });
  }
  /** This one container, asked for straight away (GET /inventory/containers?search=no), so the page does not wait for
   *  the whole inventory list to load. The full list replaces it once it is in. */
  private readonly quick = signal<ContainerInventoryItem | undefined>(undefined);
  public readonly quickLoading = signal(true);

  public readonly status = computed(() => statusOf(this.c()!));
  /** The details the Gate Pass can show until the pass itself has them. */
  public readonly passKnown = computed(() => knownOfInventory(this.c()!));
  public readonly gateOut = computed(() => isGateOut(this.c()!));
  /** True when the container has both Gate In and Gate Out recorded (in movement history or arrival/gate-out dates). */
  public readonly hasBothGateMoves = computed(() => {
    const list = this.steps();
    const hasIn = list.some((s) => s.kind === 'in');
    const hasOut = list.some((s) => s.kind === 'out');
    if (hasIn && hasOut) return true;
    const item = this.c();
    return !!item?.arrivalDate && (!!item?.gateOutDate || isGateOut(item));
  });
  /** Yard status pill: Gate Out, Overstay (yardStatus from the inventory API) or In Yard. */
  public readonly yardPill = computed(() => {
    const l = lifecycleOf(this.c()!);
    return l === 'Gate Out'
      ? { text: this.i18n.translate('INVENTORY.GATE_OUT'), tone: 'gray' }
      : l === 'Overstay'
        ? { text: this.i18n.translate('STATUS.OVERSTAY'), tone: 'red' }
        : { text: this.i18n.translate('STATUS.IN_YARD'), tone: 'green' };
  });
  public readonly condition = computed(() => conditionOf(this.c()!));
  public readonly slot = computed(() => locationCode(this.c()!));
  /** The API's yardSlot parts, e.g. B / 2 / B / 3 ('—' for a part it does not send). */
  public readonly slotParts = computed(() => {
    const c = this.c()!;
    return [c.block, c.row, c.bay, c.tier].map((v) => (v && v !== '-' ? v : '—')).join(' / ');
  });
  public readonly profile = computed(() => profileOf(this.c()!));
  public readonly holds = computed<Hold[]>(() => this.store.holdsFor(this.c()!));
  public readonly activeHolds = computed(() => this.holds().filter((h) => h.status === 'Active'));
  /** "CUSTOMS HOLD" when a customs hold is active, else the hold type (or "ON HOLD" for several kinds). */
  public readonly holdLabel = computed(() => {
    const types = [...new Set(this.activeHolds().map((h) => h.type || this.i18n.translate('INVENTORY.HOLD')))];
    if (types.some((t) => /custom/i.test(t))) return this.i18n.translate('CUSTOMS.TYPE_CUSTOMS');
    return types.length === 1 ? types[0] : this.i18n.translate('STATUS.ON_HOLD');
  });
  public readonly docs = computed(() => this.store.docsFor(this.c()!));
  public readonly dwell = inject(InventoryDwellService);
  // ---- Movement History: gate events (audit trail) and yard drops, read each time the tab is opened ----
  private readonly moveData = signal<{ audit: any[] | null; drops: any[] | null } | null>(null);
  public readonly movesLoading = signal(false);
  public readonly steps = computed(() => {
    const data = this.moveData();
    if (!data) return [];
    const visits = this.dwell.gateRows(this.no());
    const audited = gateRowsOfAudit(data.audit ?? []);
    // The gate visits stand in when the audit trail has no gate event (or could not be read).
    return movementSteps(audited.length ? withVisitDetails(audited, visits) : visits, data.drops ?? [], this.moveTasks(), (k) => this.i18n.translate(k));
  });
  /** Top of the Summary view: the latest stay at a glance. */
  public readonly moveSummary = computed(() => {
    const steps = this.steps();
    const tr = (k: string) => this.i18n.translate(k);
    const stay = steps.slice(0, steps.findIndex((s) => s.kind === 'in') + 1 || undefined); // newest first, down to the last Gate In
    const gateIn = stay.find((s) => s.kind === 'in');
    const gateOut = stay.find((s) => s.kind === 'out');
    return [
      ...(gateIn ? [{ icon: 'login', label: tr('INVENTORY.GATE_IN'), value: gateIn.at }] : []),
      ...(gateOut ? [{ icon: 'logout', label: tr('INVENTORY.GATE_OUT'), value: gateOut.at }] : [{ icon: 'place', label: tr('INVENTORY.CURRENT_LOCATION'), value: stay[0]?.place ?? '—' }]),
      { icon: 'swap_vert', label: tr('INVENTORY.YARD_DROPS'), value: String(stay.filter((s) => s.kind === 'drop').length) },
    ];
  });
  /** A part that could not be read, so a short list is not taken for the whole history. */
  public readonly movesError = computed(() => {
    const d = this.moveData();
    return d && !d.drops ? 'INVENTORY.DROPS_LOAD_FAILED' : d && !d.audit ? 'INVENTORY.GATE_EVENTS_LOAD_FAILED' : '';
  });
  /** This container's tasks: they name the operator of a drop. Without them the drops still show. */
  private readonly moveTasks = signal<Task[]>([]);
  private movesSub?: Subscription;
  private tasksSub?: Subscription;
  private loadMoves(no: string): void {
    this.movesSub?.unsubscribe();
    this.movesLoading.set(true);
    const rows = (call: Observable<any>) => call.pipe(map((r) => rowsOf(r) as any[] | null), catchError(() => of(null)));
    this.movesSub = forkJoin({ audit: rows(this.inventoryApi.audit(no)), drops: rows(this.inventoryApi.containerDrops(no)) })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((r) => (this.moveData.set(r), this.movesLoading.set(false)));
    this.tasksSub?.unsubscribe();
    this.tasksSub = this.taskApi
      .containerTasks(no)
      .pipe(
        catchError(() => this.taskApi.listPage({ containerNo: no }).pipe(map((r) => r.items))),
        catchError(() => of([] as Task[])),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe((l) => this.moveTasks.set(l));
  }
  public readonly liveCustoms = computed(() => !!this.store.customsFor(this.c()!));
  public readonly liveAlerts = computed(() => !!this.store.alertsFor(this.c()!));
  public readonly customs = computed<[string, string][]>(() => this.store.customsFor(this.c()!) ?? [CUSTOMS_ROWS[0], ['CHA', this.c()!.customerName ?? '—'], ...CUSTOMS_ROWS.slice(2)]);
  public readonly alerts = computed(() => this.store.alertsFor(this.c()!) ?? ALERT_ROWS);
  public readonly gateInTime = computed(() => fmtDateTime(this.c()!.arrivalDate));

  // ---- Photos: the gate's own images for this container's visits, loaded when the tab is opened ----
  private readonly gateApi = inject(GateEventService);
  public readonly photos = signal<ContainerPhoto[]>([]);
  public readonly photosState = signal<'idle' | 'loading' | 'done'>('idle');
  public readonly photoGroup = signal('All');
  public readonly photoIdx = signal(0);
  /** Photo open in the full-size preview (same viewer as Gate events). */
  private readonly lightboxIdx = signal<number | null>(null);
  public readonly lightbox = computed(() => {
    const i = this.lightboxIdx();
    const list = this.shownPhotos();
    const p = i === null ? undefined : list[i];
    return p ? { title: [p.at, p.label].filter(Boolean).join(' · '), url: p.url, index: i!, total: list.length } : null;
  });
  public openLightbox(p: ContainerPhoto): void {
    const i = this.shownPhotos().indexOf(p);
    if (p.url && i >= 0) this.lightboxIdx.set(i);
  }
  public closeLightbox(): void {
    this.lightboxIdx.set(null);
  }
  /** Previous (-1) or next (+1) photo in the preview, wrapping round; the large photo on the tab follows. */
  public stepLightbox(by: number): void {
    const i = this.lightboxIdx();
    const n = this.shownPhotos().length;
    if (i === null || n < 2) return;
    const next = (i + by + n) % n;
    this.lightboxIdx.set(next);
    this.photoIdx.set(next);
  }
  public readonly photoGroups = computed(() => {
    const all = this.photos();
    return ['All', ...new Set(all.map((p) => p.group))].map((name) => ({ name, count: name === 'All' ? all.length : all.filter((p) => p.group === name).length }));
  });
  public readonly shownPhotos = computed(() => (this.photoGroup() === 'All' ? this.photos() : this.photos().filter((p) => p.group === this.photoGroup())));
  public readonly photo = computed(() => this.shownPhotos()[this.photoIdx()] ?? this.shownPhotos()[0]);

  constructor() {
    this.dwell.connect();
    const loadContainerData = (quiet = false) => {
      const no = this.no().replace(/\s+/g, '').toUpperCase();
      if (!no) return;
      this.inventoryApi.containers({ search: no, page: 1, pageSize: 10 }).subscribe({
        next: (r) => {
          // Newest stay of this container.
          const rows = rowsOf(r).map(toInventoryItem).filter((x) => x.containerNo.replace(/\s+/g, '').toUpperCase() === no);
          this.quick.set(rows.sort((a, b) => String(b.arrivalDate ?? '').localeCompare(String(a.arrivalDate ?? '')))[0]);
          this.quickLoading.set(false);
        },
        error: () => { if (!quiet) this.quickLoading.set(false); },
      });
      // Only this container: no every-page load of the inventory (pageSize 200) or of the gate visits.
      this.visits$ = this.dwell.loadContainer(no);
      this.visits$.subscribe();
    };
    loadContainerData(false);
    const liveEvents = inject(TaskRealtimeEvents);
    merge(liveEvents.gateEvents$, liveEvents.invalidations$)
      .pipe(
        auditTime(250),
        filter((e) => liveEvents.isCurrent(e)),
        takeUntilDestroyed(),
      )
      .subscribe(() => {
        if (!this.editOpen()) {
          loadContainerData(true);
          const c = this.c();
          if (c) this.store.loadDetail(c);
        }
      });
    effect(() => {
      const c = this.c();
      if (c) this.store.loadDetail(c);
    });
    effect(() => {
      const container = norm(this.no());
      if (this.tab() === 'Movement History') untracked(() => this.loadMoves(container));
    });
    effect(() => {
      if (this.tab() === 'Photos' && this.photosState() === 'idle' && this.c()) this.loadPhotos(this.c()!.containerNo);
    });
  }

  /** This container's gate visits (GET /gate/visits?containerNumber=&page=1&pageSize=10), loaded once. */
  private visits$: Observable<any[]> = of([]);
  /**
   * Photos: for each visit of this container, GET /gate/visits/{visitId} and its camera images (events[].images,
   * containers[].images). The visit list row's own images are used when that call fails; inventory API photos only
   * when the gate has none.
   */
  private loadPhotos(containerNo: string): void {
    this.photosState.set('loading');
    const idOf = (v: any) => String(v?.visitId ?? v?.VisitId ?? '');
    this.visits$
      .pipe(
        switchMap((listed) => {
          // One call per visit and event (EventType Gate_In / Gate_Out): the backend sends each event's own images.
          const calls = [...new Set(listed.map(idOf).filter(Boolean))].flatMap((id) => {
            const rows = listed.filter((l) => idOf(l) === id);
            const types = [...new Set(rows.flatMap((l) => eventTypesOf(l)))];
            return (types.length ? types : ['GATE_IN', 'GATE_OUT']).map((t) => this.gateApi.getVisitById(id, undefined, t).pipe(map((v) => [v, rows[0]])));
          });
          return calls.length ? forkJoin(calls) : of([]);
        }),
      )
      .subscribe({
        next: (pairs) => {
          const seen = new Set<string>();
          const gate = pairs.flatMap(([v, l]) => [...(v ? photosOfVisit(v, containerNo) : []), ...(l ? photosOfVisit(l, containerNo) : [])]).filter((p) => !seen.has(p.url) && !!seen.add(p.url));
          this.photos.set(gate.length ? gate : (untracked(() => this.store.photosFor(this.c()!)) ?? []));
          this.photosState.set('done');
        },
        error: () => this.photosState.set('done'),
      });
  }

  /** Fields the gate data does not carry: shown from sample values and tagged Demo. */
  public readonly demoLabels = new Set(['Max Gross', 'Payload', 'Manufacture Date']);

  public readonly summary = computed<[string, string][]>(() => {
    const c = this.c()!;
    return [
      [this.i18n.translate('FILTER.LINE'), c.line || '—'],
      [this.i18n.translate('INVENTORY.BY_CARGO'), c.cargoType || '—'],
      [this.i18n.translate('FILTER.TYPE'), c.sizeType || c.isoCode || '—'],
      [this.i18n.translate('COMMON.STATUS'), this.yardPill().text],
      [this.i18n.translate('TABLE.GATE_IN'), this.gateInTime()],
      [this.i18n.translate('INVENTORY.DWELL_DAYS'), `${c.daysInYard}`],
    ];
  });
  public readonly info = computed<[string, string, boolean?][]>(() => {
    const c = this.c()!;
    const p = this.profile();
    return [
      [this.i18n.translate('TABLE.CONTAINER_NO'), c.containerNo],
      [this.i18n.translate('GATE_EVENTS.COL_SIZE_TYPE'), c.sizeType],
      [this.i18n.translate('GATE_EVENTS.ISO_CODE'), c.isoCode ?? '—'],
      [this.i18n.translate('INVENTORY.SEAL_NO'), c.sealNo ?? '—'],
      [this.i18n.translate('GATE_EVENTS.TARE_WEIGHT'), c.tareWeight ? (/^[\d.]+$/.test(c.tareWeight) ? `${Number(c.tareWeight).toLocaleString('en-US')} kg` : c.tareWeight) : '—'],
      [this.i18n.translate('INVENTORY.GATE_LOCATION'), c.gateLocation ?? '—'],
      [this.i18n.translate('INVENTORY.MAX_GROSS'), `${p.maxGross.toLocaleString('en-US')} kg`, true],
      [this.i18n.translate('INVENTORY.PAYLOAD'), `${p.payload.toLocaleString('en-US')} kg`, true],
      [this.i18n.translate('INVENTORY.MANUFACTURE_DATE'), p.manufactured, true],
      // Container Details (same as the Inventory list): — when the API has none
      ...(['Container Type', 'Movement', 'Special Handling'].map((l) => [l === 'Movement' ? this.i18n.translate('INVENTORY.MOVEMENT_CATEGORY') : l === 'Container Type' ? this.i18n.translate('INVENTORY.CONTAINER_TYPE') : this.i18n.translate('INVENTORY.SPECIAL_HANDLING'), c.details?.find((d) => d.label === l)?.value || '—']) as [string, string][]),
    ];
  });

  public move(c: NonNullable<ReturnType<typeof this.c>>): void {
    if (this.store.canMove(c)) this.inventory.openMoveModal(c);
  }

  public upload(e: Event): void {
    const input = e.target as HTMLInputElement;
    const file = input.files?.[0];
    if (file) this.store.addDoc(this.c()!, this.uploadType(), file);
    input.value = '';
  }

  public preview(d: DocItem): void {
    if (d.remote) return this.store.openRemoteDoc(d, false);
    if (d.url) window.open(d.url, '_blank', 'noopener');
    else this.store.say(this.i18n.translate('INVENTORY.PREVIEW_SAMPLE_UNAVAILABLE', { file: d.file }));
  }

  public download(d: DocItem): void {
    if (d.remote) return this.store.openRemoteDoc(d, true);
    if (!d.url) return this.store.say(this.i18n.translate('INVENTORY.DOWNLOAD_SAMPLE_UNAVAILABLE', { file: d.file }));
    const a = document.createElement('a');
    a.href = d.url;
    a.download = d.file;
    a.click();
  }
}
