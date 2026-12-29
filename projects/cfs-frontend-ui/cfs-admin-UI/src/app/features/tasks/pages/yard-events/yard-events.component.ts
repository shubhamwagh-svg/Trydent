import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal, untracked } from '@angular/core';
import { LiveRefreshService } from 'core/services/live-refresh.service';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { Subscription } from 'rxjs';
import { YardMapFocus } from 'app/features/yard-map/yard-map-focus';
import { ServerStateClient } from 'shared/server-state';
import { TaskApi } from '../../task-api';
import { TaskNotifier } from '../../task-notifier';
import { apiError } from '../../task-store';
import { PaginationComponent } from 'shared/components/molecules/pagination/pagination.component';
import { ImageViewerComponent } from 'shared/components/molecules/image-viewer/image-viewer.component';
import { GateCameraPhoto } from 'shared/components/molecules/gate-photo-strip/gate-photo-strip.component';
import { TranslatePipe } from 'shared/pipes';
import { LocalizationService } from 'app/core/services/localization.service';

/** One row of GET /yard-events, as the table shows it. */
export interface YardEvent {
  id: string;
  at: string; // eventTimestamp (else capturedAt)
  type: string; // STACKER_PICK / STACKER_DROP
  status: string; // PICK / DROP
  container: string;
  size: string;
  /** OCR confidence of the container no. in whole percent (containerConfidence 0.9395 -> 94), null when not sent. */
  confidence: number | null;
  spot: string;
  device: string;
  sensor: string;
  distanceMm: number | null;
  pickup: boolean;
  drop: boolean;
  lat: number | null;
  lng: number | null;
  /** Tier exactly as the API sends it (`tier`); empty when null. */
  tier: string;
  image: string;
  /** Every camera image of the event (the first is the thumbnail). */
  images: { url: string; camera: string; at: string }[];
}

const CACHE_KEY = 'yard-events:page:';

const num = (v: unknown): number | null => (v == null || v === '' || isNaN(Number(v)) ? null : Number(v));
/** 0.9395 or 93.95 -> 94 (whole percent). */
export const pct = (v: unknown): number | null => {
  const n = num(v);
  return n === null ? null : Math.round(n <= 1 ? n * 100 : n);
};

export function mapYardEvent(e: any): YardEvent {
  const gps = e?.gps ?? {};
  return {
    id: String(e?.id ?? ''),
    at: String(e?.eventTimestamp ?? e?.capturedAt ?? e?.createdAt ?? ''),
    type: String(e?.eventType ?? ''),
    status: String(e?.eventStatus ?? ''),
    container: String(e?.containerNumber ?? e?.containerNo ?? ''),
    size: String(e?.containerSize ?? ''),
    confidence: pct(e?.containerConfidence ?? e?.ContainerConfidence),
    spot: String(e?.parkingSpotName ?? ''),
    device: String(e?.deviceId ?? ''),
    sensor: [e?.sensorType, e?.sensorId].filter(Boolean).join(' · '),
    distanceMm: num(e?.distanceMm ?? e?.sensors?.[0]?.distanceMm),
    pickup: e?.pickupDetected === true,
    drop: e?.dropDetected === true,
    lat: num(e?.latitude ?? gps.latitude),
    lng: num(e?.longitude ?? gps.longitude),
    tier: e?.tier == null ? '' : typeof e.tier === 'object' ? JSON.stringify(e.tier) : String(e.tier),
    image: String(e?.images?.[0]?.url ?? e?.images?.[0]?.imageUrl ?? ''),
    images: (Array.isArray(e?.images) ? e.images : [])
      .map((i: any) => ({ url: String(i?.url ?? i?.imageUrl ?? ''), camera: String(i?.cameraId ?? i?.imageType ?? 'Camera'), at: String(i?.capturedAt ?? '') }))
      .filter((i: { url: string }) => i.url),
  };
}

const fmt = (iso: string) => {
  const d = new Date(iso);
  return isNaN(d.getTime()) ? '—' : d.toLocaleString('en-GB', { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit', second: '2-digit', hour12: false }).replace(',', '');
};

/** Tasks > Yard Events: the stacker's pick / drop events from GET /yard-events, one page at a time. */
@Component({
  selector: 'app-yard-events',
  standalone: true,
  imports: [PaginationComponent, ImageViewerComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    `
      :host { display: block; }
      th, td { border: 1px solid #e2e8f0; }
      :host-context(.dark) th, :host-context(.dark) td { border-color: #334155; }
      .btn { height: 32px; border: 1px solid #cbd5e1; border-radius: 8px; background: #fff; padding: 0 10px; font-size: 13px; font-weight: 600; color: #0f172a; cursor: pointer; }
      .btn:disabled { opacity: 0.4; cursor: not-allowed; }
      :host-context(.dark) .btn { background: #111a2e; border-color: #334155; color: #e2e8f0; }
    `,
  ],
  template: `
    <div class="task-page flex flex-col gap-3">
      <section class="t-card overflow-hidden rounded-xl border border-slate-200 bg-white dark:border-slate-800 dark:bg-[#111a2e]">
        <div class="flex flex-wrap items-center justify-between gap-3 border-b border-slate-100 px-4 py-3 dark:border-slate-800">
          <!-- Search: any text in the list (container, spot, event, time) -->
          <div class="relative flex min-w-[240px] max-w-md flex-1 items-center">
            <span class="material-icons-outlined pointer-events-none absolute left-3 text-base text-slate-400">search</span>
            <input type="text" [value]="q()" (input)="setQuery($any($event.target).value)" [placeholder]="'TASKS.SEARCH_YARD_EVENTS' | translate" [attr.aria-label]="'TASKS.SEARCH_YARD_EVENTS_ARIA' | translate"
              class="h-9 w-full rounded-xl border border-slate-200 bg-slate-50/70 pl-9 pr-8 text-xs font-medium text-slate-800 outline-none focus:border-brand focus:bg-white focus:ring-2 focus:ring-brand/20 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200" />
            @if (q()) {<button type="button" class="absolute right-2.5 cursor-pointer text-xs text-slate-400 hover:text-slate-600" (click)="setQuery('')" [attr.aria-label]="'TASKS.CLEAR_SEARCH' | translate">✕</button>}
          </div>
          <div class="flex flex-wrap items-center gap-2">
            <!-- Gate Events style Filters button with count badge -->
            <button type="button" data-ye-filters-toggle (click)="toggleFilters()" [attr.aria-expanded]="filtersOpen()"
              class="flex h-9 cursor-pointer items-center gap-1.5 rounded-xl border px-3 text-xs font-bold transition-all"
              [class]="filtersOpen() || activeFilterCount() > 0 ? 'border-brand bg-brand/10 text-brand' : 'border-slate-200 bg-white text-slate-700 hover:bg-slate-50 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200'">
              <span class="material-icons-outlined text-base">tune</span>
              <span>{{ 'COMMON.FILTERS' | translate }}</span>
              @if (activeFilterCount() > 0) {
                <span class="rounded-full bg-brand px-1.5 text-[10px] font-bold text-white">{{ activeFilterCount() }}</span>
              }
            </button>
            @if (q() || activeFilterCount() > 0) {
              <button type="button" (click)="resetFilters()" class="flex h-9 cursor-pointer items-center gap-1 rounded-xl border border-rose-200 bg-rose-50 px-3 text-xs font-semibold text-rose-700 hover:bg-rose-100">✕ {{ 'COMMON.CLEAR' | translate }}</button>
            }
            <button type="button" class="btn flex items-center gap-1" (click)="reload()" [title]="'COMMON.REFRESH' | translate"><span class="material-icons text-base" [class.animate-spin]="loading()">refresh</span>{{ 'COMMON.REFRESH' | translate }}</button>
          </div>
        </div>

        @if (filtersOpen()) {
          <div data-ye-filters-panel class="border-b border-slate-100 bg-slate-50/70 px-4 py-4 dark:border-slate-800 dark:bg-[#0f172a]">
            <div class="grid grid-cols-1 gap-3.5 sm:grid-cols-2 lg:grid-cols-4">
              <label class="text-[11px] font-bold text-slate-600 dark:text-slate-300">{{ 'TASKS.EVENT' | translate }} / {{ 'TASKS.DETECTED' | translate }}
                <select [value]="draftDetected()" (change)="draftDetected.set($any($event.target).value)"
                  class="mt-1 h-9 w-full cursor-pointer rounded-xl border border-slate-200 bg-white px-3 text-xs font-medium text-slate-700 outline-none focus:border-brand dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200">
                  <option value="">{{ 'COMMON.ALL' | translate }}</option>
                  <option value="PICK">PICK</option>
                  <option value="DROP">DROP</option>
                </select>
              </label>

              <label class="text-[11px] font-bold text-slate-600 dark:text-slate-300">{{ 'TABLE.CONTAINER_NO' | translate }}
                <input type="text" [value]="draftContainer()" (input)="draftContainer.set($any($event.target).value)" (keydown.enter)="applyFilters()"
                  placeholder="e.g. MSCU1234567"
                  class="mt-1 h-9 w-full rounded-xl border border-slate-200 bg-white px-3 font-mono text-xs uppercase text-slate-700 outline-none focus:border-brand dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200" />
              </label>

              <label class="text-[11px] font-bold text-slate-600 dark:text-slate-300">{{ 'TASKS.SIZE' | translate }}
                <select [value]="draftSize()" (change)="draftSize.set($any($event.target).value)"
                  class="mt-1 h-9 w-full cursor-pointer rounded-xl border border-slate-200 bg-white px-3 text-xs font-medium text-slate-700 outline-none focus:border-brand dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200">
                  <option value="">{{ 'COMMON.ALL' | translate }}</option>
                  @for (s of sizeOptions(); track s) {
                    <option [value]="s">{{ s }}</option>
                  }
                </select>
              </label>

              <label class="text-[11px] font-bold text-slate-600 dark:text-slate-300">{{ 'TASKS.PARKING_SPOT' | translate }}
                <input type="text" [value]="draftSpot()" (input)="draftSpot.set($any($event.target).value)" (keydown.enter)="applyFilters()"
                  placeholder="e.g. A-02"
                  class="mt-1 h-9 w-full rounded-xl border border-slate-200 bg-white px-3 font-mono text-xs uppercase text-slate-700 outline-none focus:border-brand dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200" />
              </label>

              <label class="text-[11px] font-bold text-slate-600 dark:text-slate-300">{{ 'TABLE.CONFIDENCE' | translate }}
                <select [value]="draftConfidence()" (change)="draftConfidence.set($any($event.target).value)"
                  class="mt-1 h-9 w-full cursor-pointer rounded-xl border border-slate-200 bg-white px-3 text-xs font-medium text-slate-700 outline-none focus:border-brand dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200">
                  <option value="">{{ 'COMMON.ALL' | translate }}</option>
                  <option value="high">High (≥ 95%)</option>
                  <option value="medium">Medium (90–94%)</option>
                  <option value="low">Low (&lt; 90%)</option>
                  <option value="unknown">Unknown</option>
                </select>
              </label>

              <label class="text-[11px] font-bold text-slate-600 dark:text-slate-300">{{ 'YARD.TIER' | translate }}
                <select [value]="draftTier()" (change)="draftTier.set($any($event.target).value)"
                  class="mt-1 h-9 w-full cursor-pointer rounded-xl border border-slate-200 bg-white px-3 text-xs font-medium text-slate-700 outline-none focus:border-brand dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200">
                  <option value="">{{ 'COMMON.ALL' | translate }}</option>
                  @for (t of tierOptions(); track t) {
                    <option [value]="t">{{ t }}</option>
                  }
                </select>
              </label>

              <label class="text-[11px] font-bold text-slate-600 dark:text-slate-300">Date From
                <input type="date" [value]="draftFrom()" (change)="draftFrom.set($any($event.target).value)"
                  class="mt-1 h-9 w-full rounded-xl border border-slate-200 bg-white px-3 text-xs font-medium text-slate-700 outline-none focus:border-brand dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200" />
              </label>

              <label class="text-[11px] font-bold text-slate-600 dark:text-slate-300">Date To
                <input type="date" [value]="draftTo()" (change)="draftTo.set($any($event.target).value)"
                  class="mt-1 h-9 w-full rounded-xl border border-slate-200 bg-white px-3 text-xs font-medium text-slate-700 outline-none focus:border-brand dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200" />
              </label>
            </div>

            <div class="mt-3.5 flex items-center justify-end gap-2">
              <button type="button" (click)="resetFilters()" class="h-9 cursor-pointer rounded-xl border border-slate-200 bg-white px-4 text-xs font-bold text-slate-600 hover:bg-slate-50 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-300">
                {{ 'COMMON.CLEAR' | translate }}
              </button>
              <button type="button" data-ye-apply (click)="applyFilters()" class="h-9 cursor-pointer rounded-xl bg-brand px-5 text-xs font-bold text-white hover:bg-brand-dark">
                Apply Filters
              </button>
            </div>
          </div>
        }

        @if (activeFilterCount() > 0) {
          <div class="flex flex-wrap items-center gap-1.5 border-b border-slate-100 bg-slate-50/40 px-4 py-2 text-[11px] dark:border-slate-800 dark:bg-slate-900/40">
            @if (detected()) {
              <button type="button" (click)="clearFilter('detected')" class="cursor-pointer rounded-full border border-brand/30 bg-brand/10 px-2.5 py-0.5 font-bold text-brand hover:bg-brand/20">Event: {{ detected() }} ✕</button>
            }
            @if (containerFilter()) {
              <button type="button" (click)="clearFilter('container')" class="cursor-pointer rounded-full border border-brand/30 bg-brand/10 px-2.5 py-0.5 font-bold text-brand hover:bg-brand/20">Container: {{ containerFilter() }} ✕</button>
            }
            @if (sizeFilter()) {
              <button type="button" (click)="clearFilter('size')" class="cursor-pointer rounded-full border border-brand/30 bg-brand/10 px-2.5 py-0.5 font-bold text-brand hover:bg-brand/20">Size: {{ sizeFilter() }} ✕</button>
            }
            @if (spotFilter()) {
              <button type="button" (click)="clearFilter('spot')" class="cursor-pointer rounded-full border border-brand/30 bg-brand/10 px-2.5 py-0.5 font-bold text-brand hover:bg-brand/20">Spot: {{ spotFilter() }} ✕</button>
            }
            @if (confidenceFilter()) {
              <button type="button" (click)="clearFilter('confidence')" class="cursor-pointer rounded-full border border-brand/30 bg-brand/10 px-2.5 py-0.5 font-bold text-brand hover:bg-brand/20">Confidence: {{ confidenceFilter() }} ✕</button>
            }
            @if (tierFilter()) {
              <button type="button" (click)="clearFilter('tier')" class="cursor-pointer rounded-full border border-brand/30 bg-brand/10 px-2.5 py-0.5 font-bold text-brand hover:bg-brand/20">Tier: {{ tierFilter() }} ✕</button>
            }
            @if (dateFrom() || dateTo()) {
              <button type="button" (click)="clearFilter('date')" class="cursor-pointer rounded-full border border-brand/30 bg-brand/10 px-2.5 py-0.5 font-bold text-brand hover:bg-brand/20">Date: {{ dateFrom() || '…' }} – {{ dateTo() || '…' }} ✕</button>
            }
          </div>
        }

        @if (error()) {<p class="px-4 py-3 text-sm font-semibold text-red-600">{{ error() }}</p>}

        <div class="overflow-x-auto">
          <table class="w-full text-left text-[13px] text-slate-800 dark:text-slate-200">
            <thead class="bg-slate-100 text-[13px] font-bold text-[#0f2851] dark:bg-slate-800/60 dark:text-slate-100">
              <tr>
                <th class="whitespace-nowrap px-3 py-3">{{ 'TASKS.YARD_MAP' | translate }}</th><th class="whitespace-nowrap px-3 py-3">{{ 'TABLE.TIME' | translate }}</th><th class="whitespace-nowrap px-3 py-3">{{ 'TASKS.EVENT' | translate }}</th><th class="whitespace-nowrap px-3 py-3">{{ 'TABLE.CONTAINER_NO' | translate }}</th>
                <th class="whitespace-nowrap px-3 py-3">{{ 'TABLE.CONFIDENCE' | translate }}</th>
                <th class="whitespace-nowrap px-3 py-3">{{ 'TASKS.SIZE' | translate }}</th><th class="whitespace-nowrap px-3 py-3">{{ 'TASKS.PARKING_SPOT' | translate }}</th><th class="whitespace-nowrap px-3 py-3">{{ 'TASKS.DETECTED' | translate }}</th>
                <th class="whitespace-nowrap px-3 py-3">{{ 'YARD.GPS' | translate }}</th><th class="whitespace-nowrap px-3 py-3">{{ 'YARD.TIER' | translate }}</th><th class="whitespace-nowrap px-3 py-3">{{ 'TASKS.IMAGE' | translate }}</th>
              </tr>
            </thead>
            <tbody>
              @for (e of rows(); track e.id; let i = $index) {
                <tr [class]="i % 2 ? 'bg-slate-50 dark:bg-slate-800/30' : ''">
                  <td class="whitespace-nowrap px-3 py-2.5">
                    <!-- The event's GPS point on our Yard Map -->
                    @if (e.lat && e.lng) {
                      <button type="button" data-view-on-map (click)="viewOnMap(e)" class="inline-flex cursor-pointer items-center gap-1 font-semibold text-brand hover:underline" [title]="('YARD.VIEW_ON_YARD_MAP' | translate) + ' (' + e.lat + ', ' + e.lng + ')'">
                        <span class="material-icons-outlined text-base">location_on</span>{{ 'TASKS.VIEW_ON_MAP' | translate }}
                      </button>
                    } @else {<span class="text-slate-400">—</span>}
                  </td>
                  <td class="whitespace-nowrap px-3 py-2.5">{{ fmt(e.at) }}</td>
                  <td class="whitespace-nowrap px-3 py-2.5 font-semibold" [class]="e.status === 'DROP' ? 'text-amber-600' : 'text-sky-600'">{{ e.status || e.type }}</td>
                  <td class="whitespace-nowrap px-3 py-2.5 font-mono font-bold">{{ e.container && e.container !== 'UNKNOWN' ? e.container : ('COMMON.UNKNOWN' | translate) }}</td>
                  <td class="whitespace-nowrap px-3 py-2.5 font-semibold" [class]="e.confidence === null ? 'text-slate-400' : e.confidence >= 95 ? 'text-emerald-600' : e.confidence >= 90 ? 'text-amber-600' : 'text-rose-600'">{{ e.confidence === null ? '—' : e.confidence + '%' }}</td>
                  <td class="whitespace-nowrap px-3 py-2.5">{{ e.size || '—' }}</td>
                  <td class="whitespace-nowrap px-3 py-2.5 font-mono">{{ e.spot || '—' }}</td>
                  <td class="whitespace-nowrap px-3 py-2.5">{{ (e.pickup ? 'TASKS.TYPE_PICKUP' : e.drop ? 'TASKS.TYPE_DROP' : '') ? ((e.pickup ? 'TASKS.TYPE_PICKUP' : 'TASKS.TYPE_DROP') | translate) : '—' }}</td>
                  <td class="whitespace-nowrap px-3 py-2.5 font-mono text-xs">{{ e.lat != null && e.lng != null ? e.lat.toFixed(6) + ', ' + e.lng.toFixed(6) : '—' }}</td>
                  <td class="whitespace-nowrap px-3 py-2.5">{{ e.tier || '—' }}</td>
                  <td class="px-3 py-2">
                    <!-- Icon only, as on Gate Events: the images load in the viewer on click -->
                    <button type="button" data-photos
                      class="inline-flex h-8 w-8 cursor-pointer items-center justify-center rounded-md border border-slate-200 bg-slate-50 text-brand transition-all hover:border-brand hover:bg-brand/10 disabled:cursor-wait disabled:opacity-60 dark:border-slate-700 dark:bg-slate-800 dark:text-blue-300"
                      [title]="'TASKS.VIEW_PHOTOS' | translate" [attr.aria-label]="'TASKS.VIEW_PHOTOS' | translate"
                      [attr.aria-busy]="photosLoading() === e.id" [disabled]="photosLoading() === e.id" (click)="openImages(e)">
                      @if (photosLoading() === e.id) {
                        <svg class="h-4 w-4 animate-spin" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.5" aria-hidden="true"><circle cx="12" cy="12" r="9" opacity="0.25" /><path d="M21 12a9 9 0 0 0-9-9" stroke-linecap="round" /></svg>
                      } @else {
                        <svg class="h-4 w-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><rect x="3" y="3" width="18" height="18" rx="2" ry="2" /><circle cx="8.5" cy="8.5" r="1.5" /><polyline points="21 15 16 10 5 21" /></svg>
                      }
                    </button>
                  </td>
                </tr>
              } @empty {
                <tr><td colspan="11" class="py-12 text-center text-slate-500">{{ (loading() ? 'TASKS.LOADING_YARD_EVENTS' : q() || detected() ? 'TASKS.NO_YARD_EVENTS_MATCH' : 'TASKS.NO_YARD_EVENTS') | translate }}</td></tr>
              }
            </tbody>
          </table>
        </div>

        @if (viewer(); as v) {
          <app-image-viewer [photos]="v.photos" [startIndex]="0" [title]="v.title" (closed)="viewer.set(null)" />
        }

        <!-- Same pager as the other lists: "Showing 1 to 30 of 5402 events", page numbers, Rows per page -->
        <app-pagination [totalItems]="totalItems()" [currentPage]="page()" [pageSize]="pageSize()" [pageSizeOptions]="[10, 30, 50, 100]"
          [itemLabel]="'TASKS.EVENTS_LOWER' | translate" (pageChange)="page.set($event)" (pageSizeChange)="setPageSize($event)" />
      </section>
    </div>
  `,
})
export class YardEventsComponent {
  private readonly api = inject(TaskApi);
  private readonly i18n = inject(LocalizationService);
  readonly fmt = fmt;
  private readonly router = inject(Router);
  private readonly mapFocus = inject(YardMapFocus);
  /** Opens the Yard Map with a pin on the event's GPS point (and its slot outlined, when it has one). */
  viewOnMap(e: YardEvent): void {
    this.mapFocus.set({ kind: 'event', event: e });
    void this.router.navigate(['/yard-map']);
  }
  /** Rows per page (30 by default): page 1 = events 1-30, page 2 = 31-60, ... */
  readonly pageSize = signal(30);
  readonly page = signal(1);
  /** The page the API sent (when it pages on the server). */
  private readonly pageRows = signal<YardEvent[]>([]);
  /**
   * Every event, when the API ignores Page / PageSize and sends them all at once: the screen then pages them itself,
   * so the table still shows one page (30) at a time and page 2 the next 30.
   */
  private readonly all = signal<YardEvent[] | null>(null);
  /** The rows on screen: exactly one page. */
  /** Search text and the Detected filter ('' = all, PICK, DROP). */
  readonly q = signal('');
  private readonly serverQ = signal('');
  readonly detected = signal<'' | 'PICK' | 'DROP'>('');
  readonly filtersOpen = signal(false);
  readonly containerFilter = signal('');
  readonly sizeFilter = signal('');
  readonly spotFilter = signal('');
  readonly confidenceFilter = signal<'' | 'high' | 'medium' | 'low' | 'unknown'>('');
  readonly tierFilter = signal('');
  readonly dateFrom = signal('');
  readonly dateTo = signal('');

  // Draft values (applied only when clicking Apply Filters or pressing Enter)
  readonly draftDetected = signal('');
  readonly draftContainer = signal('');
  readonly draftSize = signal('');
  readonly draftSpot = signal('');
  readonly draftConfidence = signal('');
  readonly draftTier = signal('');
  readonly draftFrom = signal('');
  readonly draftTo = signal('');

  readonly activeFilterCount = computed(() =>
    [
      this.detected(),
      this.containerFilter().trim(),
      this.sizeFilter(),
      this.spotFilter().trim(),
      this.confidenceFilter(),
      this.tierFilter(),
      this.dateFrom() || this.dateTo(),
    ].filter(Boolean).length,
  );

  readonly sizeOptions = computed(() => {
    const set = new Set<string>(['20', '40', '45']);
    for (const e of this.all() ?? this.pageRows()) {
      const s = e.size?.trim();
      if (s) set.add(s);
    }
    return Array.from(set).sort((a, b) => a.localeCompare(b, undefined, { numeric: true }));
  });

  readonly tierOptions = computed(() => {
    const set = new Set<string>();
    for (const e of this.all() ?? this.pageRows()) {
      const t = e.tier?.trim();
      if (t) set.add(t);
    }
    return Array.from(set).sort((a, b) => a.localeCompare(b, undefined, { numeric: true }));
  });

  private searchTimer?: ReturnType<typeof setTimeout>;
  private allLoadedOnPage1 = false;
  setQuery(v: string): void {
    this.q.set(v);
    this.page.set(1);
    if (this.searchTimer) clearTimeout(this.searchTimer);
    if (this.all() || this.allLoadedOnPage1) {
      this.serverQ.set(v);
      return;
    }
    this.searchTimer = setTimeout(() => this.serverQ.set(v), 250);
  }
  setDetected(v: string): void {
    this.detected.set(v === 'PICK' || v === 'DROP' ? v : '');
    this.draftDetected.set(this.detected());
    this.page.set(1);
  }
  toggleFilters(): void {
    const next = !this.filtersOpen();
    if (next) {
      this.draftDetected.set(this.detected());
      this.draftContainer.set(this.containerFilter());
      this.draftSize.set(this.sizeFilter());
      this.draftSpot.set(this.spotFilter());
      this.draftConfidence.set(this.confidenceFilter());
      this.draftTier.set(this.tierFilter());
      this.draftFrom.set(this.dateFrom());
      this.draftTo.set(this.dateTo());
    }
    this.filtersOpen.set(next);
  }
  applyFilters(): void {
    this.setDetected(this.draftDetected());
    this.containerFilter.set(this.draftContainer().trim());
    this.sizeFilter.set(this.draftSize());
    this.spotFilter.set(this.draftSpot().trim());
    const c = this.draftConfidence();
    this.confidenceFilter.set(c === 'high' || c === 'medium' || c === 'low' || c === 'unknown' ? c : '');
    this.tierFilter.set(this.draftTier());
    this.dateFrom.set(this.draftFrom());
    this.dateTo.set(this.draftTo());
    this.page.set(1);
    this.filtersOpen.set(false);
  }
  clearFilter(kind: 'detected' | 'container' | 'size' | 'spot' | 'confidence' | 'tier' | 'date'): void {
    if (kind === 'detected') { this.detected.set(''); this.draftDetected.set(''); }
    if (kind === 'container') { this.containerFilter.set(''); this.draftContainer.set(''); }
    if (kind === 'size') { this.sizeFilter.set(''); this.draftSize.set(''); }
    if (kind === 'spot') { this.spotFilter.set(''); this.draftSpot.set(''); }
    if (kind === 'confidence') { this.confidenceFilter.set(''); this.draftConfidence.set(''); }
    if (kind === 'tier') { this.tierFilter.set(''); this.draftTier.set(''); }
    if (kind === 'date') { this.dateFrom.set(''); this.dateTo.set(''); this.draftFrom.set(''); this.draftTo.set(''); }
    this.page.set(1);
  }
  resetFilters(): void {
    this.setQuery('');
    this.detected.set(''); this.draftDetected.set('');
    this.containerFilter.set(''); this.draftContainer.set('');
    this.sizeFilter.set(''); this.draftSize.set('');
    this.spotFilter.set(''); this.draftSpot.set('');
    this.confidenceFilter.set(''); this.draftConfidence.set('');
    this.tierFilter.set(''); this.draftTier.set('');
    this.dateFrom.set(''); this.dateTo.set(''); this.draftFrom.set(''); this.draftTo.set('');
    this.filtersOpen.set(false);
    this.page.set(1);
  }
  /** Events matching search + all column filters (whole list when loaded, else current page). */
  private readonly matching = computed(() => {
    const q = this.q().trim().toLowerCase();
    const d = this.detected();
    const cn = this.containerFilter().trim().toUpperCase().replace(/\s+/g, '');
    const sz = this.sizeFilter().trim().toLowerCase();
    const sp = this.spotFilter().trim().toLowerCase();
    const cf = this.confidenceFilter();
    const tr = this.tierFilter();
    const fromMs = this.dateFrom() ? new Date(`${this.dateFrom()}T00:00:00`).getTime() : null;
    const toMs = this.dateTo() ? new Date(`${this.dateTo()}T23:59:59.999`).getTime() : null;
    return (this.all() ?? this.pageRows()).filter((e) => {
      if (d && !(d === 'PICK' ? e.pickup || e.status === 'PICK' : e.drop || e.status === 'DROP')) return false;
      if (cn && !e.container.toUpperCase().replace(/\s+/g, '').includes(cn)) return false;
      if (sz && e.size.trim().toLowerCase() !== sz) return false;
      if (sp && !e.spot.toLowerCase().includes(sp)) return false;
      if (cf === 'high' && (e.confidence === null || e.confidence < 95)) return false;
      if (cf === 'medium' && (e.confidence === null || e.confidence < 90 || e.confidence >= 95)) return false;
      if (cf === 'low' && (e.confidence === null || e.confidence >= 90)) return false;
      if (cf === 'unknown' && e.confidence !== null) return false;
      if (tr && e.tier.trim() !== tr) return false;
      if (fromMs !== null || toMs !== null) {
        const ms = Date.parse(e.at);
        if (Number.isNaN(ms)) return false;
        if (fromMs !== null && ms < fromMs) return false;
        if (toMs !== null && ms > toMs) return false;
      }
      if (q && ![e.container, e.spot, e.status, e.type, e.size, fmt(e.at)].some((v) => v.toLowerCase().includes(q))) return false;
      return true;
    });
  });
  /** The rows on screen: exactly one page of the matching events. */
  readonly rows = computed(() => (this.all() ? this.matching().slice((this.page() - 1) * this.pageSize(), this.page() * this.pageSize()) : this.matching()));
  /** Total from the API (or the full list's length), or null when it sends no count. */
  private readonly apiTotal = signal<number | null>(null);
  readonly total = computed(() =>
    this.all() || (this.allLoadedOnPage1 && (this.q() || this.activeFilterCount() > 0))
      ? this.matching().length
      : this.apiTotal() ?? (this.q() || this.activeFilterCount() > 0 ? this.matching().length : null),
  );
  readonly loading = signal(false);
  readonly error = signal('');
  /**
   * Total for the pager: the API's count; without one, the events seen so far plus one more page while the current
   * page is full (so Next stays available).
   * ponytail: without a count from the API the "of N" grows page by page; ask the backend for totalCount.
   */
  readonly totalItems = computed(() => this.total() ?? (this.page() - 1) * this.pageSize() + this.rows().length + (this.rows().length === this.pageSize() ? this.pageSize() : 0));
  setPageSize(n: number): void {
    this.allLoadedOnPage1 = false;
    this.pageSize.set(n);
    this.page.set(1);
  }
  private readonly serverState = inject(ServerStateClient);
  private sub?: Subscription;
  /** The next page, loaded ahead so Next shows it at once. */
  private ahead?: Subscription;
  /** Data changed while a load was running (its answer may be older than the change): load once more after it. */
  private again = false;

  constructor() {
    // One page of GET /yard-events (Page / PageSize / Q / Detected) on every page / filter change.
    effect(() => {
      this.page();
      this.pageSize();
      this.serverQ();
      this.detected();
      untracked(() => {
        if (!this.all() && !this.allLoadedOnPage1) this.load(); // full in-memory list filters & pages without HTTP calls
      });
    });
    inject(DestroyRef).onDestroy(() => {
      if (this.searchTimer) clearTimeout(this.searchTimer);
      this.stop();
    });
    // Live data: a new PICK / DROP shows the moment the server stores it (hub `YardEventCreated`), else within 30 s.
    inject(LiveRefreshService)
      .watch()
      .subscribe((tick) => {
        // A running load is never cancelled for a live refresh: frequent events would keep it from ever finishing.
        if (this.sub && !this.sub.closed) this.again ||= !tick.timer;
        else this.load({ quiet: true, fresh: true });
      });
  }

  private stop(): void {
    this.sub?.unsubscribe();
    this.ahead?.unsubscribe();
  }

  /** One page, cached briefly per client / site, so a page seen a moment ago (or loaded ahead) shows at once. */
  private fetch(page: number, size: number) {
    const q = this.serverQ().trim();
    const detected = this.detected();
    return this.serverState.query(`${CACHE_KEY}${page}:${size}:${q}:${detected}`, () =>
      this.api.yardEvents(page, size, { q: q || undefined, detected: detected || undefined }),
    );
  }

  /**
   * Loads the current page. `quiet` (live reload): the rows stay on screen, no spinner and no error flash.
   * `fresh` (live reload, Refresh): asks the server, never the cache.
   */
  private load({ quiet = false, fresh = false } = {}): void {
    const page = this.page();
    const size = this.pageSize();
    const q = this.serverQ().trim();
    const detected = this.detected();
    const old = [this.sub, this.ahead];
    this.ahead = undefined;
    if (fresh || this.again) {
      this.stop(); // first, so an older answer cannot go back into the cache
      this.serverState.invalidate(CACHE_KEY);
    }
    this.again = false;
    if (!quiet) {
      this.loading.set(true);
      this.error.set('');
    }
    this.sub = this.fetch(page, size).subscribe({
      next: (r) => {
        const list = r.items.map(mapYardEvent);
        // More than one page came back: the API sent everything, so keep it and page it here.
        const everything = list.length > size && !q && !detected;
        this.all.set(everything ? list : null);
        if (!everything) {
          this.pageRows.set(list);
          this.apiTotal.set(r.total);
          if (page === 1 && !q && !detected && r.total !== null && list.length >= r.total) {
            this.allLoadedOnPage1 = true;
          }
        }
        this.error.set('');
        this.loading.set(false);
        if (this.again) this.load({ quiet: true });
        else if (!quiet && !everything && list.length === size && (r.total == null || page * size < r.total)) {
          this.ahead = this.fetch(page + 1, size).subscribe({ error: () => undefined });
        }
      },
      error: (e) => {
        this.loading.set(false);
        if (!quiet) {
          this.all.set(null);
          this.pageRows.set([]);
          this.error.set(apiError(e, this.i18n.translate('TASKS.YARD_EVENTS_LOAD_FAILED')));
        } // else: a failed live reload keeps what is shown
        if (this.again) this.load({ quiet: true });
      },
    });
    // Dropped only now: the page asked for may be the one already loading ahead, and that request is reused.
    for (const s of old) s?.unsubscribe();
  }

  /** The event whose images are open in the viewer. */
  readonly viewer = signal<{ photos: GateCameraPhoto[]; title: string } | null>(null);
  /** Id of the event whose images are being fetched ('' = none). */
  readonly photosLoading = signal('');
  private readonly notifier = inject(TaskNotifier);
  private readonly destroyRef = inject(DestroyRef);
  /** Photo icon: GET /yard-events/{id}, then its images in the viewer. */
  openImages(e: YardEvent): void {
    if (this.photosLoading()) return;
    this.photosLoading.set(e.id);
    this.api
      .yardEvent(e.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (r) => {
          this.photosLoading.set('');
          const images = r ? mapYardEvent(r).images : [];
          if (!images.length) return this.notifier.show(this.i18n.translate('GATE_EVENTS.TOAST_NO_PHOTOS'), 'info');
          this.viewer.set({
            title: `${e.status || e.type}${e.spot ? ' · ' + e.spot : ''}${e.container && e.container !== 'UNKNOWN' ? ' · ' + e.container : ''}`,
            photos: images.map((i) => ({ label: i.camera, color: '#0ea5e9', tag: e.status || 'STACKER', url: i.url, createdAt: i.at, formattedCreatedAt: i.at ? fmt(i.at) : undefined })),
          });
        },
        error: (err) => {
          this.photosLoading.set('');
          this.notifier.show(apiError(err, this.i18n.translate('TASKS.PHOTOS_LOAD_FAILED')), 'error');
        },
      });
  }

  reload(): void {
    this.allLoadedOnPage1 = false;
    this.load({ fresh: true });
  }
}
