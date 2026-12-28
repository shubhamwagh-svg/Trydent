import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { debounceTime, distinctUntilChanged, map, switchMap } from 'rxjs';
import { Task } from 'app/features/tasks/task-store';
import { TaskApi, YardOccupancyItem } from 'app/features/tasks/task-api';
import { LocalizationService } from 'app/core/services/localization.service';
import { slotLabel } from 'app/features/yard-map/yard-map.service';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { OperatorStore, stamp } from '../operator.store';
import { YardMapComponent } from 'app/features/yard-map/yard-map.component';
import { MapFullscreenComponent } from 'app/shared/components/atoms/map-fullscreen/map-fullscreen.component';
import { TranslatePipe } from 'app/shared/pipes';

interface Found { id: string; size: string; status: string; loc: string; lastMove: string; by: string; next: string }

/** Screen 09: container search and locate: search + quick select + details on the left, the yard map (pinned) on the right. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'op-search',
  imports: [FormsModule, RouterLink, YardMapComponent, MapFullscreenComponent, TranslatePipe],
  template: `
    <div class="wrap">
      <!-- Big search box across the full width, above the list and the map -->
      <section class="op-card find">
        <h2 class="h big"><span class="material-icons">search</span>{{ 'OPERATOR.SEARCH_CONTAINER' | translate }}</h2>
        <!-- Back to the Stacker Operator home, in one row with the search bar -->
        <div class="findrow">
          <a class="op-back" routerLink="/stacker-operator" [attr.aria-label]="'COMMON.BACK' | translate" [title]="'COMMON.BACK' | translate"><span class="material-icons">arrow_back</span></a>
          <label class="sbox big"><span class="material-icons">search</span>
            <input type="search" [ngModel]="q()" (ngModelChange)="q.set($event); sel.set('')" [placeholder]="'OPERATOR.SEARCH_CONTAINER_PH' | translate" autocomplete="off" [attr.aria-label]="'TASKS.CONTAINER_NUMBER' | translate" />
          </label>
        </div>
      </section>
      <div class="side">

        <section class="op-card">
          <div class="sec-head">
            <h2 class="h"><span class="material-icons">{{ mode() === 'occupancy' ? 'grid_view' : 'history' }}</span>{{ mode() === 'occupancy' ? ('In Yard Now (' + occupancyTotal() + ')') : ((q().trim() ? 'OPERATOR.MATCHES' : 'OPERATOR.RECENT_QUICK_SELECT') | translate) }}</h2>
            <div class="mode-btns">
              <button type="button" class="mbtn" [class.on]="mode() === 'tasks'" (click)="mode.set('tasks')">Recent</button>
              <button type="button" class="mbtn" [class.on]="mode() === 'occupancy'" (click)="openOccupancy()">In Yard</button>
            </div>
          </div>
          @if (mode() === 'occupancy') {
            <div class="occ-bar">
              <input type="text" class="blk-input" [ngModel]="block()" (ngModelChange)="loadOccupancy($event)" placeholder="Block (e.g. B)" maxlength="6" aria-label="Filter occupancy by block" />
              <button type="button" class="mbtn" (click)="loadOccupancy(block())" [disabled]="occupancyLoading()">Refresh</button>
            </div>
            @if (occupancyError()) {
              <p class="op-muted occ-err">{{ occupancyError() }}</p>
            }
          }
          <div class="chips">
            @for (c of results(); track c.id) {
              <button type="button" class="chip" [class.on]="c.id === pick().id" (click)="sel.set(c.id)">{{ c.id }}</button>
            } @empty { <p class="op-muted">{{ (mode() === 'occupancy' && occupancyLoading() ? 'COMMON.LOADING' : 'OPERATOR.NO_CONTAINER_FOUND') | translate }}</p> }
          </div>
        </section>

        @if (pick(); as c) {
          <section class="op-card det">
            <div class="top"><b>{{ c.id }}</b>
              <span class="op-chip" [class.green]="c.status === 'In Yard'" [class.red]="c.status === 'On Hold'">
                @if (c.status === 'In Yard') {<span class="material-icons" style="font-size:16px">check</span>}{{ statusLabel(c.status) }}</span>
            </div>
            <div class="grid">
              <div><span class="material-icons">location_on</span><p><span class="op-label">{{ 'OPERATOR.CURRENT_LOCATION' | translate }}</span><b>{{ c.loc }}</b></p></div>
              <div><span class="material-icons">view_week</span><p><span class="op-label">{{ 'OPERATOR.CONTAINER_SIZE' | translate }}</span><b>{{ c.size }}</b></p></div>
              <div><span class="material-icons">event</span><p><span class="op-label">{{ 'OPERATOR.LAST_MOVE' | translate }}</span><b>{{ c.lastMove }}</b><small>{{ 'OPERATOR.BY_AUTHOR' | translate:{ author: c.by || '--' } }}</small></p></div>
              <div><span class="material-icons">assignment</span><p><span class="op-label">{{ 'OPERATOR.NEXT_TASK' | translate }}</span><b>{{ c.next }}</b></p></div>
            </div>
            @if (located() === false) { <p class="op-muted miss">{{ 'OPERATOR.NOT_ON_YARD_MAP' | translate }}</p> }
          </section>
        }
      </div>

      <div class="mapbox" #box><app-yard-map [defaultBaseLayer]="'google-satellite'" /><app-map-fullscreen [target]="box" /></div>
    </div>
  `,
  styles: `
    /* Two columns down to the bottom bar (64px top bar, bottom-bar room, shell zoom 0.88; no header row here); one column on phones. */
    .wrap { display: grid; gap: 14px; grid-template-columns: 1fr; }
    @media (min-width: 900px) { .wrap { grid-template-columns: minmax(320px, 38%) 1fr; grid-template-rows: auto minmax(0, 1fr); height: calc(100dvh / 0.88 - 190px); min-height: 560px; } }
    .find { grid-column: 1 / -1; }
    .findrow { display: flex; align-items: center; gap: 10px; }
    .findrow .op-back { flex: none; } .findrow .sbox { flex: 1; min-width: 0; }
    .h.big { font-size: 26px; gap: 12px; } .h.big .material-icons { font-size: 32px; }
    .sbox.big { padding: 0 18px; border-width: 2px; border-radius: 14px; }
    .sbox.big .material-icons { font-size: 30px; }
    .sbox.big input { min-height: 68px; font-size: 22px; font-weight: 600; letter-spacing: 0.5px; }
    .side { display: flex; flex-direction: column; gap: 12px; min-height: 0; overflow-y: auto; }
    .h { display: flex; align-items: center; gap: 8px; font-size: 17px; font-weight: 800; color: var(--head); margin-bottom: 10px; }
    .h .material-icons { color: var(--muted); }
    .sec-head { display: flex; align-items: center; justify-content: space-between; gap: 8px; margin-bottom: 10px; }
    .sec-head .h { margin-bottom: 0; }
    .mode-btns { display: inline-flex; gap: 4px; }
    .mbtn { height: 32px; padding: 0 10px; border-radius: 8px; border: 1px solid var(--line); background: var(--inset); color: var(--text); font: 700 12px Inter, sans-serif; cursor: pointer; }
    .mbtn.on { background: var(--blue); border-color: var(--blue); color: #fff; }
    .occ-bar { display: flex; gap: 6px; margin-bottom: 8px; }
    .blk-input { flex: 1; min-width: 0; height: 32px; border: 1px solid var(--line); border-radius: 8px; padding: 0 10px; background: var(--card); color: var(--text); font: 600 12px Inter, sans-serif; text-transform: uppercase; }
    .occ-err { color: var(--red); margin-bottom: 6px; }
    .sbox { display: flex; align-items: center; gap: 8px; border: 1px solid var(--line); border-radius: 12px; padding: 0 12px; background: var(--card); }
    .sbox .material-icons { color: var(--muted); }
    .sbox input { flex: 1; min-height: 48px; border: 0; outline: 0; background: transparent; color: var(--text); font-size: 15px; text-transform: uppercase; }
    .sbox input::placeholder { text-transform: none; }
    .chips { display: grid; grid-template-columns: repeat(auto-fill, minmax(140px, 1fr)); gap: 8px; }
    .chip { min-height: 44px; border-radius: 10px; border: 1px solid var(--line); background: var(--card); color: var(--text); font: 600 14px ui-monospace, Consolas, monospace; cursor: pointer; }
    .chip.on { background: var(--blue); border-color: var(--blue); color: #fff; }
    .det .top { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding-bottom: 10px; border-bottom: 1px solid var(--line); }
    .det .top b { font: 900 22px ui-monospace, Consolas, monospace; color: var(--head); }
    .det .grid { display: grid; grid-template-columns: 1fr 1fr; }
    .det .grid > div { display: flex; gap: 10px; padding: 12px 8px; border-bottom: 1px solid var(--line); }
    .det .grid > div:nth-child(odd) { border-right: 1px solid var(--line); }
    .det .grid > div:nth-last-child(-n+2) { border-bottom: 0; }
    .det .grid .material-icons { color: var(--blue); }
    .det .grid p { display: grid; gap: 2px; min-width: 0; } .det .grid b { color: var(--head); word-break: break-word; } .det small { color: var(--muted); }
    .miss { margin-top: 8px; }
    .mapbox { position: relative; height: 100%; min-height: 420px; border-radius: 14px; overflow: hidden; }
  `,
})
export class SearchComponent {
  readonly q = signal(inject(ActivatedRoute).snapshot.queryParamMap.get('q') ?? '');
  readonly sel = signal('');
  private readonly s = inject(OperatorStore);
  private readonly api = inject(TaskApi, { optional: true });
  private readonly i18n = inject(LocalizationService);
  private readonly map = viewChild(YardMapComponent);
  readonly mode = signal<'tasks' | 'occupancy'>('tasks');
  readonly block = signal('');
  readonly occupancy = signal<YardOccupancyItem[]>([]);
  readonly occupancyTotal = signal(0);
  readonly occupancyLoading = signal(false);
  readonly occupancyError = signal('');
  /** Tasks of the matching containers (the last moved ones while nothing is typed), asked 300 ms after typing stops. */
  private readonly found = toSignal(
    toObservable(this.q).pipe(map((q) => q.replace(/\s+/g, '').toUpperCase()), debounceTime(300), distinctUntilChanged(), switchMap((q) => this.s.list.findContainers(q, 8))),
    { initialValue: [] as Task[] },
  );
  /** One entry per container, from its latest task in the main Tasks module (newest first = the recent ones). */
  private readonly containers = computed<Found[]>(() =>
    this.found().filter((t) => !!t.container).map((t) => {
      const moved = t.status === 'Completed';
      return {
        id: t.container, size: t.containerSize ? `${t.containerSize}'` : '--', status: t.status === 'On Hold' ? 'On Hold' : moved ? 'In Yard' : t.status,
        loc: slotLabel(moved ? t.dest : t.source, t.containerSize), lastMove: stamp(t.updated ?? t.created), by: t.operator,
        next: moved ? this.i18n.translate('OPERATOR.NO_PENDING_TASK') : `${t.type} ${slotLabel(t.source, t.containerSize)} -> ${slotLabel(t.dest, t.containerSize)} (${t.id})`,
      };
    }),
  );
  private readonly occupiedContainers = computed<Found[]>(() =>
    this.occupancy().filter((o) => !!o.containerNo).map((o) => ({
      id: o.containerNo,
      size: o.containerSize ? `${o.containerSize}` : '--',
      status: o.status || 'In Yard',
      loc: slotLabel(o.slot, o.containerSize) || o.slot || '--',
      lastMove: '--',
      by: '',
      next: o.block ? `Block ${o.block}` : '--',
    })),
  );

  openOccupancy(): void {
    this.mode.set('occupancy');
    if (!this.occupancy().length && !this.occupancyLoading()) this.loadOccupancy(this.block());
  }

  loadOccupancy(blk: string): void {
    const clean = (blk ?? '').trim().toUpperCase();
    this.block.set(clean);
    if (typeof this.api?.yardOccupancy !== 'function') return;
    this.occupancyLoading.set(true);
    this.occupancyError.set('');
    this.api.yardOccupancy(clean || undefined).subscribe({
      next: (res) => {
        this.occupancy.set(res.items);
        this.occupancyTotal.set(res.total);
        this.occupancyLoading.set(false);
      },
      error: () => {
        this.occupancyError.set('Unable to load yard occupancy.');
        this.occupancyLoading.set(false);
      },
    });
  }

  statusLabel(status: string): string {
    if (status === 'In Yard') return this.i18n.translate('OPERATOR.IN_YARD');
    if (status === 'On Hold') return this.i18n.translate('TASKS.STATUS_ON_HOLD');
    return status;
  }
  readonly results = computed(() => {
    const source = this.mode() === 'occupancy' ? this.occupiedContainers() : this.containers();
    const filter = this.q().replace(/\s+/g, '').toUpperCase();
    return filter ? source.filter((c) => c.id.includes(filter)) : source;
  });
  readonly pick = computed(() => this.results().find((c) => c.id === this.sel()) ?? this.results()[0]);
  /** Whether the picked container was found on the map (null until the map has slots). */
  readonly located = signal<boolean | null>(null);

  /** Pin the picked container on the map; again once the map's slots arrive. */
  private readonly pin = effect(() => {
    const m = this.map(), c = this.pick();
    if (!m || !c || !m.allSlots().length) return;
    this.located.set(untracked(() => m.locateContainer(c.id, false)));
  });
}
