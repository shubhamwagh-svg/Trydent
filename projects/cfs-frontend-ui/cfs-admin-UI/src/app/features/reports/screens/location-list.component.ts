import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AuthService } from 'core/services/auth/auth.service';
import { LiveRefreshService } from 'core/services/live-refresh.service';
import { LocalizationService } from 'app/core/services/localization.service';
import { TranslatePipe } from 'shared/pipes';
import { PaginationComponent } from 'shared/components/molecules/pagination/pagination.component';
import { RpExportSelection, RpPageComponent } from 'shared/components/organisms/rp/rp-page.component';
import { downloadCsv, downloadExcel } from 'shared/components/organisms/rp/rp-export';
import { locationRecordsOf } from '../../yard-map/components/location-master/location-master.component';
import { LocationMasterRecord } from '../../yard-map/components/location-master/location-master.models';
import { YardMapService } from '../../yard-map/yard-map.service';

type FilterKey = 'block' | 'bay' | 'row' | 'tier' | 'status';
const NO_FILTERS: Record<FilterKey, string> = { block: '', bay: '', row: '', tier: '', status: '' };
const STATUS_KEY: Record<string, string> = { Occupied: 'YARD.OCCUPIED', 'Partially Occupied': 'YARD.PARTIALLY_OCCUPIED', Available: 'YARD.AVAILABLE' };
const STATUS_CLS: Record<string, string> = { Occupied: 'text-red-600 dark:text-red-400', 'Partially Occupied': 'text-amber-600 dark:text-amber-400', Available: 'text-emerald-600 dark:text-emerald-400' };
const natural = (a: string, b: string) => a.localeCompare(b, undefined, { numeric: true });

/**
 * Yard Map Details > Location List: every yard slot with its status and containers, from the same data as Yard Map >
 * Location Master (GET /parking-spots + the latest drops), with search, filters and CSV / Excel export.
 */
@Component({
  selector: 'app-report-location-list',
  standalone: true,
  imports: [RpPageComponent, PaginationComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    `
      .loc-table th, .loc-table td { border: 1px solid #e2e8f0; }
      :host-context(.dark) .loc-table th, :host-context(.dark) .loc-table td { border-color: #334155; }
    `,
  ],
  template: `
    <!-- No export until slots and containers are both loaded: every slot would be written as Available. -->
    <rp-page class="rp-title-row" [title]="'REPORTS.TAB_LOCATION_LIST' | translate" [heading]="true" [exportable]="ready()" [exportFormats]="true" [exportScopes]="true" (exportedWithScope)="export($event)">
      <ng-container filters>
        <div class="relative flex min-w-[280px] items-center">
          <span class="material-icons-outlined pointer-events-none absolute left-3 text-base text-slate-400">search</span>
          <input type="text" class="rp-input w-full" style="padding-left: 2.1rem" data-loc-search [value]="q()" (input)="setQuery($any($event.target).value)"
            [placeholder]="'REPORTS.SEARCH_LOCATION_PLACEHOLDER' | translate" [attr.aria-label]="'REPORTS.SEARCH_LOCATION_PLACEHOLDER' | translate" />
        </div>
        <button type="button" data-loc-filters (click)="showFilters.set(!showFilters())" [attr.aria-expanded]="showFilters()"
          class="flex h-9 cursor-pointer items-center gap-2 rounded-xl border px-3 text-xs font-semibold transition-all"
          [class]="showFilters() || filterCount() ? 'border-brand bg-brand/10 text-brand' : 'border-slate-200 text-slate-600 dark:border-slate-700 dark:text-slate-300'">
          <svg class="h-4 w-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M22 3H2l8 9.46V19l4 2v-8.54L22 3z" /></svg>
          <span>{{ 'COMMON.FILTERS' | translate }}</span>
          @if (filterCount()) {<span class="rounded-full bg-brand px-1.5 text-[10px] font-bold text-white">{{ filterCount() }}</span>}
          <svg class="h-3 w-3 transition-transform" [class.rotate-180]="showFilters()" viewBox="0 0 20 20" fill="currentColor"><path d="M5 7l5 6 5-6z" /></svg>
        </button>
        @if (filtered()) {<button type="button" class="rp-btn" data-loc-clear (click)="clear()">✕ {{ 'COMMON.CLEAR' | translate }}</button>}
        <button type="button" class="rp-btn" [disabled]="loading()" (click)="reload()"><span class="material-icons text-base" [class.animate-spin]="loading()">refresh</span> {{ 'COMMON.REFRESH' | translate }}</button>
      </ng-container>

      <section class="rp-card" style="padding: 0; overflow: hidden">
        @if (showFilters()) {
          <div class="grid grid-cols-2 gap-3 border-b border-slate-100 bg-slate-50/60 px-4 py-4 sm:grid-cols-3 lg:grid-cols-5 dark:border-slate-800 dark:bg-[#0f172a]">
            @for (f of selects(); track f.key) {
              <label class="text-[11px] font-bold uppercase tracking-wider text-slate-500 dark:text-slate-400">{{ f.label | translate }}
                <select class="rp-select mt-1 w-full normal-case" [attr.data-loc-filter]="f.key" (change)="setFilter(f.key, $any($event.target).value)">
                  <option value="" [selected]="!filters()[f.key]">{{ 'COMMON.ALL' | translate }}</option>
                  @for (o of f.options; track o) {<option [value]="o" [selected]="filters()[f.key] === o">{{ f.key === 'status' ? (statusKey[o] | translate) : o }}</option>}
                </select>
              </label>
            }
          </div>
        }
        @if (failed()) {<p role="alert" class="px-4 py-3 text-sm font-semibold text-red-600">{{ 'REPORTS.LOCATIONS_LOAD_ERROR' | translate }}</p>}
        <div class="overflow-x-auto">
          <table class="loc-table w-full text-left text-[13px] text-slate-800 dark:text-slate-200">
            <thead class="bg-slate-100 font-bold text-[#0f2851] dark:bg-slate-800/60 dark:text-slate-100">
              <tr>@for (h of headerKeys; track h) {<th class="whitespace-nowrap px-3 py-3">{{ h | translate }}</th>}</tr>
            </thead>
            <tbody>
              @for (r of rows(); track r.id; let i = $index) {
                <tr data-loc-row [class]="i % 2 ? 'bg-slate-50 dark:bg-slate-800/30' : ''">
                  @for (v of cells(r); track $index; let c = $index) {
                    <td class="whitespace-nowrap px-3 py-2.5" [class]="c === 0 ? 'font-mono font-bold text-blue-700 dark:text-sky-400' : c === 8 ? 'font-semibold ' + statusCls[r.status] : ''">{{ v }}</td>
                  }
                </tr>
              } @empty {
                <tr><td [attr.colspan]="headerKeys.length" class="py-12 text-center text-slate-500" data-loc-empty>
                  {{ (loading() ? 'REPORTS.LOADING_LOCATIONS' : filtered() ? 'YARD.NO_LOCATIONS_MATCH' : 'REPORTS.NO_LOCATIONS') | translate }}
                </td></tr>
              }
            </tbody>
          </table>
        </div>
        <app-pagination [totalItems]="matching().length" [currentPage]="page()" [pageSize]="pageSize()" [pageSizeOptions]="[10, 30, 50, 100]"
          [itemLabel]="'YARD.LOCATIONS' | translate" (pageChange)="page.set($event)" (pageSizeChange)="pageSize.set($event); page.set(1)" />
      </section>
    </rp-page>
  `,
})
export class LocationListComponent {
  private readonly auth = inject(AuthService);
  private readonly yard = inject(YardMapService);
  private readonly i18n = inject(LocalizationService);
  public readonly statusKey = STATUS_KEY;
  public readonly statusCls = STATUS_CLS;
  public readonly headerKeys = ['YARD.LOCATION', 'YARD.FORTY_FT_SLOT', 'YARD.BLOCK', 'YARD.BAY', 'YARD.STACK', 'YARD.ROW', 'YARD.TIER', 'YARD.CAPACITY', 'COMMON.STATUS', 'REPORTS.COL_CONTAINERS'];

  public readonly q = signal('');
  public readonly filters = signal(NO_FILTERS);
  public readonly showFilters = signal(false);
  public readonly filterCount = computed(() => Object.values(this.filters()).filter(Boolean).length);
  public readonly page = signal(1);
  public readonly pageSize = signal(30);

  public readonly failed = computed(() => this.yard.parkingSpotsFailed() || this.yard.eventDropsState() === 'failed');
  public readonly loading = computed(() => this.yard.parkingSpotsLoading() || this.yard.eventDropsState() === 'loading');
  public readonly ready = computed(() => !this.failed() && !this.loading() && this.all().length > 0);

  public readonly all = computed(() => locationRecordsOf(this.yard.placedSlots()).sort((a, b) => natural(a.location, b.location)));
  public readonly selects = computed(() => {
    const of = (k: 'block' | 'bay' | 'row') => [...new Set(this.all().map((r) => r[k]))].filter((v) => v && v !== '-').sort(natural);
    return [
      { key: 'block', label: 'YARD.BLOCK', options: of('block') },
      { key: 'bay', label: 'YARD.BAY', options: of('bay') },
      { key: 'row', label: 'YARD.ROW', options: of('row') },
      { key: 'tier', label: 'YARD.TIER', options: ['G', '1', '2', '3'] }, // slots with a container on that tier
      { key: 'status', label: 'COMMON.STATUS', options: Object.keys(STATUS_KEY) },
    ] as { key: FilterKey; label: string; options: string[] }[];
  });
  public readonly filtered = computed(() => !!this.q().trim() || this.filterCount() > 0);
  public readonly matching = computed(() => {
    const q = this.q().trim().toLowerCase();
    const f = this.filters();
    return this.all().filter((r) =>
      (!f.block || r.block === f.block) && (!f.bay || r.bay === f.bay) && (!f.row || r.row === f.row) && (!f.status || r.status === f.status) &&
      (!f.tier || r.tierUse?.some((t) => t.name === f.tier && t.no)) && (!q || this.cells(r).some((v) => v.toLowerCase().includes(q))));
  });
  public readonly rows = computed(() => this.matching().slice((this.page() - 1) * this.pageSize(), this.page() * this.pageSize()));

  constructor() {
    // Loaded on opening and again when another site is selected (as the other reports do).
    let opened = false;
    effect(() => {
      this.auth.selectedSiteId();
      untracked(() => {
        // The service starts loading the slots itself the first time it is used: not asked twice.
        this.reload(opened || !this.yard.parkingSpotsLoading());
        opened = true;
      });
    });
    inject(LiveRefreshService)
      .watch(inject(DestroyRef))
      .subscribe((t) => {
        this.reload(!t.yardOnly);
      });
  }

  public reload(slots = true): void {
    this.yard.loadEventDrops(true); // asked again, so containers of a site shown earlier are never exported
    if (slots) this.yard.loadParkingSpots().subscribe();
  }
  public setQuery(v: string): void {
    this.q.set(v);
    this.page.set(1);
  }
  public setFilter(key: FilterKey, v: string): void {
    this.filters.update((f) => ({ ...f, [key]: v }));
    this.page.set(1);
  }
  public clear(): void {
    this.filters.set(NO_FILTERS);
    this.setQuery('');
  }

  /** One row as the table and the export show it. */
  public cells(r: LocationMasterRecord): string[] {
    return [r.location, r.fortySlot || '-', r.block, r.bay, String(r.stack ?? '-'), r.row, r.tier, r.capacity, this.i18n.translate(STATUS_KEY[r.status] ?? r.status), r.assignedContainer || '-'];
  }

  /** Current Data = the page on screen; All Data = every row matching the search / filters. */
  public export({ scope, format }: RpExportSelection): void {
    const t = (k: string) => this.i18n.translate(k);
    const list = scope === 'all' ? this.matching() : this.rows();
    const f = this.filters();
    const q = this.q().trim();
    // The yard as it is now: the export's period line says so, with the search / filters applied.
    const range = [t('REPORTS.CURRENT_YARD'), q && `${t('COMMON.SEARCH_LOWER')} "${q}"`, ...this.selects().filter((s) => f[s.key]).map((s) => `${t(s.label)}: ${s.key === 'status' ? t(STATUS_KEY[f.status]) : f[s.key]}`)].filter(Boolean).join(' · ');
    (format === 'excel' ? downloadExcel : downloadCsv)('location-list', t('REPORTS.TAB_LOCATION_LIST'), range, [
      { title: `${t('REPORTS.TAB_LOCATION_LIST')} (${list.length})`, head: this.headerKeys.map(t), rows: list.map((r) => this.cells(r)) },
    ]);
  }
}
