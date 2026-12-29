import { HttpClient, HttpParams } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { EMPTY, Observable, catchError, debounceTime, expand, map, of, reduce, switchMap, tap } from 'rxjs';
import { ApiUrlService } from 'core/services/api.url.service';
import { LocalizationService } from 'app/core/services/localization.service';
import { GateRow, HistoryStep, movementSteps } from 'app/features/inventory/movement-history';
import { DateRangePickerComponent } from 'shared/components/molecules/date-picker/date-range-picker.component';
import { PaginationComponent } from 'shared/components/molecules/pagination/pagination.component';
import { downloadCsv, downloadExcel } from 'shared/components/organisms/rp/rp-export';
import { RpExportFormat, RpPageComponent } from 'shared/components/organisms/rp/rp-page.component';
import { InventoryApiService } from 'shared/services/inventory-api.service';
import { TranslatePipe } from 'shared/pipes';
import { isoWindow, lastDaysRange, whenText } from './report-range';

/** One container of the report: its movement steps (newest first) and where it is now. */
export interface ContainerHistory {
  no: string;
  steps: HistoryStep[];
  departed: boolean;
  /** Where the last step left it ('' when it has gone out). */
  location: string;
  lastEvent: string;
  lastT: number;
  moves: number;
}

/** A gate event or a yard drop of one container, as read from the site-wide lists. */
export interface ContainerEvents {
  gate: GateRow[];
  drops: any[];
}

const val = (o: any, ...keys: string[]): any => {
  for (const k of keys) {
    const v = o?.[k] ?? o?.[k.charAt(0).toUpperCase() + k.slice(1)];
    if (v !== undefined && v !== null && v !== '') return v;
  }
  return undefined;
};
const norm = (v: unknown): string => String(v ?? '').toUpperCase().replace(/\s+/g, '');

/** Gate visits (GET /gate/visits by event time) → each container's Gate In / Gate Out. */
export function addGateVisits(into: Map<string, ContainerEvents>, visits: any[]): void {
  for (const v of visits) {
    for (const e of (val(v, 'events') ?? []) as any[]) {
      const no = norm(val(e, 'detectedContainerNumber') ?? val(v, 'containerNumber'));
      const t = Date.parse(String(val(e, 'capturedAt') ?? ''));
      if (!no || Number.isNaN(t)) continue;
      const c = Number(val(e, 'detectedContainerConfidence'));
      const row: GateRow = {
        t,
        out: /OUT/i.test(String(val(e, 'eventType') ?? '')),
        conf: Number.isFinite(c) && c > 0 ? Math.round(c <= 1 ? c * 100 : c) : null,
        actor: val(e, 'createdByUserId') ? 'Manual entry' : undefined,
        device: val(e, 'deviceId'),
        truck: val(e, 'detectedTruckNumber') ?? val(v, 'truckNumber'),
        driver: val(v, 'driverName'),
      };
      const ce = into.get(no) ?? { gate: [], drops: [] };
      ce.gate.push(row);
      into.set(no, ce);
    }
  }
}

/** Stacker yard events (GET {yardops}/yard-events) → each container's drops (a pick does not change where it is). */
export function addYardDrops(into: Map<string, ContainerEvents>, events: any[], start = -Infinity, end = Infinity): void {
  for (const e of events) {
    if (!/DROP/i.test(String(val(e, 'eventType') ?? ''))) continue;
    const no = norm(val(e, 'containerNumber', 'containerNo'));
    const t = Date.parse(String(val(e, 'eventTimestamp', 'capturedAt', 'createdAt') ?? ''));
    if (!no || Number.isNaN(t) || t < start || t > end) continue;
    const ce = into.get(no) ?? { gate: [], drops: [] };
    ce.drops.push(e);
    into.set(no, ce);
  }
}

/** Each container's movement history (the same steps as the container page), newest container first. */
export function containerHistories(all: Map<string, ContainerEvents>, tr: (k: string) => string): ContainerHistory[] {
  return [...all.entries()]
    .map(([no, ce]) => {
      const steps = movementSteps(ce.gate, ce.drops, [], tr);
      const last = steps[0];
      const departed = last?.kind === 'out';
      return { no, steps, departed, location: departed ? '' : (last?.place ?? ''), lastEvent: last?.title ?? '', lastT: last?.t ?? 0, moves: ce.drops.length };
    })
    .filter((h) => h.steps.length)
    .sort((a, b) => b.lastT - a.lastT);
}

/** The export's container cell, as the screen shows it: no., status, last location, yard moves (one per line). */
export function containerCell(h: ContainerHistory, tr: (k: string) => string): string {
  return [
    h.no,
    tr(h.departed ? 'REPORTS.AU_DEPARTED' : 'REPORTS.AU_IN_YARD'),
    h.location ? `${tr('REPORTS.AU_LAST_LOCATION')}: ${h.location}` : '',
    `${tr('REPORTS.AU_MOVES')}: ${h.moves}`,
  ].filter(Boolean).join('\n');
}

/** Maps one grouped container record returned by GET {gate}/inventory/containers/history. */
function mapServerContainerHistory(item: any, tr: (k: string) => string): ContainerHistory {
  const no = norm(val(item, 'containerNo', 'containerNumber')) || '—';
  const statusStr = String(val(item, 'status') ?? '').toUpperCase();
  const departed = statusStr === 'DEPARTED' || statusStr === 'GATE_OUT' || statusStr === 'OUT';
  const rawSteps: any[] = Array.isArray(val(item, 'steps')) ? val(item, 'steps') : [];
  const steps: HistoryStep[] = rawSteps.map((s, idx) => {
    const atIso = String(val(s, 'at', 'timestamp', 'capturedAt', 'eventTimestamp', 'createdAt') ?? '');
    const t = Date.parse(atIso) || 0;
    const rawKind = String(val(s, 'kind', 'eventType', 'type') ?? '').toLowerCase();
    const kind: HistoryStep['kind'] = /out|exit|depart/.test(rawKind) ? 'out' : /drop|move|yard/.test(rawKind) ? 'drop' : 'in';
    const tone: HistoryStep['tone'] = kind === 'out' ? 'blue' : kind === 'drop' ? 'amber' : 'green';
    const fromLoc = String(val(s, 'from', 'fromLocation', 'source') ?? '');
    const toLoc = String(val(s, 'to', 'toLocation', 'place', 'location', 'parkingSpotName') ?? '');
    const path = String(val(s, 'path') ?? '') || (fromLoc && toLoc ? `${fromLoc} → ${toLoc}` : toLoc || fromLoc || '—');
    return {
      seq: Number(val(s, 'seq', 'step')) || rawSteps.length - idx,
      kind,
      tone,
      t,
      at: whenText(atIso),
      title: String(val(s, 'title', 'action') ?? '') || tr(kind === 'out' ? 'INVENTORY.GATE_OUT' : kind === 'drop' ? 'INVENTORY.YARD_DROP' : 'INVENTORY.GATE_IN'),
      badge: val(s, 'badge') ? String(val(s, 'badge')) : undefined,
      place: toLoc,
      path,
      by: String(val(s, 'by', 'actor', 'performedBy', 'operator', 'deviceId') ?? ''),
      facts: Array.isArray(val(s, 'facts')) ? val(s, 'facts') : [],
    };
  });
  const last = steps[0];
  return {
    no,
    steps,
    departed,
    location: departed ? '' : String(val(item, 'lastLocation', 'location', 'currentLocation') ?? last?.place ?? ''),
    lastEvent: last?.title ?? '',
    lastT: last?.t ?? (Date.parse(String(val(item, 'lastAt', 'updatedAt') ?? '')) || 0),
    moves: Number(val(item, 'moves', 'yardMoves')) || steps.filter((s) => s.kind === 'drop').length,
  };
}

/** Other lines of one container's trail (GET /inventory/containers/{no}/audit): holds, edits, documents (not its gate events). */
export interface TrailLine {
  at: string;
  action: string;
  text: string;
  by: string;
  reason: string;
}

/**
 * System & Audit > Container History: backed by the unified Gate endpoint
 * GET /api/v1/inventory/containers/history?from=&to=&q=&status=&page=&pageSize=.
 */
@Component({
  selector: 'app-report-container-history',
  standalone: true,
  imports: [RpPageComponent, DateRangePickerComponent, PaginationComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <rp-page class="rp-head-top" [title]="'REPORTS.TAB_CONTAINER_HISTORY' | translate" [exportable]="true" [exportFormats]="true" (exported)="export('csv')" (exportedFormat)="export($event)">
      <ng-container filters>
        <div class="w-56"><app-date-range-picker [placeholder]="'REPORTS.AU_DATES' | translate" [from]="from()" [to]="to()" (fromChange)="from.set($event); page.set(1)" (toChange)="to.set($event); page.set(1)" /></div>
        <select class="rp-select" data-ch-status [value]="status()" (change)="status.set($any($event.target).value); page.set(1)" aria-label="Container status">
          <option value="">All Statuses</option>
          <option value="IN_YARD">In Yard</option>
          <option value="DEPARTED">Departed</option>
        </select>
        <input class="rp-input" type="search" data-ch-search [value]="q()" (input)="q.set($any($event.target).value); page.set(1)" [placeholder]="'REPORTS.AU_CH_SEARCH' | translate" [attr.aria-label]="'REPORTS.AU_CH_SEARCH' | translate" />
        <button type="button" class="rp-btn" (click)="refresh()"><span class="material-icons text-base" [class.animate-spin]="loading()">refresh</span> {{ 'COMMON.REFRESH' | translate }}</button>
      </ng-container>

      @if (exportError()) {<p role="alert" class="text-sm font-semibold text-red-600">{{ exportError() }}</p>}

      <section class="rp-card" style="padding: 0; overflow: hidden">
        @if (error()) {<p role="alert" class="px-4 py-3 text-sm font-semibold text-red-600" data-au-error>{{ error() }}</p>}
        <div class="rp-table-wrap">
          <table class="rp-table">
            <thead>
              <tr>
                <th>{{ 'COMMON.CONTAINER_NO' | translate }}</th>
                <th class="w-10">#</th>
                <th>{{ 'REPORTS.AU_TIME' | translate }}</th>
                <th>{{ 'REPORTS.AU_ACTION' | translate }}</th>
                <th>{{ 'REPORTS.AU_PATH' | translate }}</th>
                <th>{{ 'REPORTS.AU_BY' | translate }}</th>
              </tr>
            </thead>
            @for (h of shown(); track h.no) {
              <tbody data-ch-group class="border-t-2 border-slate-300 dark:border-slate-600">
                @for (s of h.steps; track s.seq; let first = $first) {
                  <tr data-ch-step>
                    @if (first) {
                      <td [attr.rowspan]="h.steps.length + (trails()[h.no]?.length ? 1 : 0)" class="align-top bg-white dark:bg-slate-900" style="min-width: 200px; border-right: 1px solid var(--rp-line)" data-ch-row>
                        <p class="font-mono text-[13px] font-bold text-slate-800 dark:text-slate-100">{{ h.no }}</p>
                        <span class="mt-1 inline-flex items-center rounded-full px-2 py-0.5 text-xs font-bold"
                          [class]="h.departed ? 'bg-blue-50 text-blue-700 dark:bg-blue-900/30 dark:text-blue-300' : 'bg-emerald-50 text-emerald-700 dark:bg-emerald-900/30 dark:text-emerald-300'">
                          {{ (h.departed ? 'REPORTS.AU_DEPARTED' : 'REPORTS.AU_IN_YARD') | translate }}
                        </span>
                        @if (h.location) {
                          <p class="mt-1 text-xs text-slate-500">{{ 'REPORTS.AU_LAST_LOCATION' | translate }}: <b class="text-slate-700 dark:text-slate-200">{{ h.location }}</b></p>
                        }
                        <p class="text-xs text-slate-500">{{ 'REPORTS.AU_MOVES' | translate }}: {{ h.moves }}</p>
                        @if (!trails()[h.no]) {
                          <button type="button" class="mt-1 text-xs font-semibold text-blue-600 hover:underline dark:text-blue-400" data-ch-more (click)="loadTrail(h.no)">{{ 'REPORTS.AU_SHOW_OTHER' | translate }}</button>
                        } @else if (!trails()[h.no].length) {
                          <p class="mt-1 text-xs text-slate-400">{{ 'REPORTS.AU_NO_OTHER' | translate }}</p>
                        }
                      </td>
                    }
                    <td class="text-xs font-bold text-slate-400">
                      <span class="mr-1 inline-block h-2.5 w-2.5 rounded-full" [class]="s.tone === 'green' ? 'bg-emerald-500' : s.tone === 'blue' ? 'bg-blue-500' : 'bg-amber-500'"></span>{{ s.seq }}
                    </td>
                    <td class="whitespace-nowrap">{{ s.at }}</td>
                    <td class="whitespace-nowrap font-semibold">{{ s.title }}@if (s.badge) { <span class="ml-1 rounded bg-slate-100 px-1.5 text-[11px] font-semibold text-slate-600 dark:bg-slate-700 dark:text-slate-300">{{ s.badge }}</span>}</td>
                    <td class="font-semibold text-slate-800 dark:text-slate-100" data-ch-path>{{ s.path }}</td>
                    <td class="text-slate-500">{{ s.by || '—' }}</td>
                  </tr>
                } @empty {
                  <tr data-ch-step>
                    <td class="align-top bg-white dark:bg-slate-900" style="min-width: 200px; border-right: 1px solid var(--rp-line)" data-ch-row>
                      <p class="font-mono text-[13px] font-bold text-slate-800 dark:text-slate-100">{{ h.no }}</p>
                      <span class="mt-1 inline-flex items-center rounded-full px-2 py-0.5 text-xs font-bold"
                        [class]="h.departed ? 'bg-blue-50 text-blue-700 dark:bg-blue-900/30 dark:text-blue-300' : 'bg-emerald-50 text-emerald-700 dark:bg-emerald-900/30 dark:text-emerald-300'">
                        {{ (h.departed ? 'REPORTS.AU_DEPARTED' : 'REPORTS.AU_IN_YARD') | translate }}
                      </span>
                      @if (h.location) {
                        <p class="mt-1 text-xs text-slate-500">{{ 'REPORTS.AU_LAST_LOCATION' | translate }}: <b class="text-slate-700 dark:text-slate-200">{{ h.location }}</b></p>
                      }
                      <p class="text-xs text-slate-500">{{ 'REPORTS.AU_MOVES' | translate }}: {{ h.moves }}</p>
                    </td>
                    <td colspan="5" class="text-xs text-slate-400">—</td>
                  </tr>
                }
                @if (trails()[h.no]?.length) {
                  <tr data-ch-other-row>
                    <td colspan="5" class="bg-slate-50/70 dark:bg-slate-900/40">
                      <p class="text-xs font-bold text-slate-500">{{ 'REPORTS.AU_OTHER_CHANGES' | translate }}</p>
                      <ul class="mt-1 space-y-0.5 text-sm" data-ch-other>
                        @for (l of trails()[h.no]; track $index) {
                          <li><span class="text-xs text-slate-500">{{ l.at }}</span> · <b>{{ l.action }}</b> · {{ l.text }}@if (l.reason) { ({{ l.reason }})} · <span class="text-slate-500">{{ l.by }}</span></li>
                        }
                      </ul>
                    </td>
                  </tr>
                }
              </tbody>
            } @empty {
              <tbody>
                @if (!error()) {
                  <tr><td colspan="6" class="text-center" style="padding: 40px 12px; color: var(--rp-muted)" data-au-empty>{{ (loading() ? 'REPORTS.AU_LOADING' : 'REPORTS.AU_NONE') | translate }}</td></tr>
                }
              </tbody>
            }
          </table>
        </div>
        <app-pagination [totalItems]="total()" [currentPage]="page()" [pageSize]="pageSize()" [pageSizeOptions]="[25, 50, 100]" [itemLabel]="'REPORTS.AU_CONTAINERS' | translate"
          (pageChange)="page.set($event)" (pageSizeChange)="pageSize.set($event); page.set(1)" />
      </section>
    </rp-page>
  `,
})
export class ContainerHistoryReportComponent {
  private readonly http = inject(HttpClient);
  private readonly gateApiUrl = inject(ApiUrlService).gateApiUrl;
  private readonly i18n = inject(LocalizationService);
  private readonly inventory = inject(InventoryApiService);
  private readonly tr = (k: string) => this.i18n.translate(k);

  public readonly from = signal(lastDaysRange(7).from);
  public readonly to = signal(lastDaysRange(7).to);
  public readonly status = signal('');
  public readonly q = signal('');
  public readonly page = signal(1);
  public readonly pageSize = signal(25);
  public readonly loading = signal(false);
  public readonly error = signal('');
  public readonly exportError = signal('');
  public readonly all = signal<ContainerHistory[]>([]);
  public readonly total = signal(0);
  /** Each container's other changes, loaded when asked for. */
  public readonly trails = signal<Record<string, TrailLine[]>>({});
  private readonly tick = signal(0);

  public readonly shown = computed(() => this.all());

  constructor() {
    toObservable(
      computed(() => ({
        from: this.from(),
        to: this.to(),
        status: this.status(),
        q: this.q().trim(),
        page: this.page(),
        pageSize: this.pageSize(),
        tick: this.tick(),
      })),
    )
      .pipe(
        debounceTime(150),
        tap(() => {
          this.loading.set(true);
          this.error.set('');
        }),
        switchMap((r) =>
          this.fetchPage(r.page, r.pageSize, r.from, r.to, r.q, r.status).pipe(
            catchError(() => {
              this.error.set(this.tr('REPORTS.AU_LOAD_ERROR') + '.');
              return of({ items: [] as ContainerHistory[], total: 0 });
            }),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((res) => {
        this.all.set(res.items);
        this.total.set(res.total);
        this.loading.set(false);
      });
  }

  public refresh(): void {
    this.trails.set({});
    this.tick.update((n) => n + 1);
  }

  public when(t: number): string {
    return t ? whenText(new Date(t).toISOString()) : '—';
  }

  /** The container's holds, edits and documents (its gate events and moves are already in the steps). */
  public loadTrail(no: string): void {
    if (this.trails()[no]) return;
    this.inventory.audit(no).subscribe({
      next: (r: any) => {
        const items: any[] = Array.isArray(r) ? r : (r?.items ?? r?.Items ?? []);
        const lines = items
          .filter((a) => !/^(gate[\s_-]?(in|out)|moved?|drop(ped)?|yard[\s_-]?drop)$/i.test(String(val(a, 'action') ?? '').trim()))
          .map((a) => ({
            at: whenText(String(val(a, 'at', 'timestamp') ?? '')),
            action: String(val(a, 'action') ?? '').replace(/_/g, ' ').replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase().replace(/(^|\s)\S/g, (c) => c.toUpperCase()),
            text: String(val(a, 'text', 'detail') ?? ''),
            by: String(val(a, 'actor') ?? '—'),
            reason: String(val(a, 'reason') ?? ''),
          }));
        this.trails.update((m) => ({ ...m, [no]: lines }));
      },
      error: () => this.trails.update((m) => ({ ...m, [no]: [] })),
    });
  }

  /** Unified backend endpoint: GET /api/v1/inventory/containers/history. */
  private fetchPage(
    page: number,
    pageSize: number,
    from: string,
    to: string,
    q: string,
    status: string,
  ): Observable<{ items: ContainerHistory[]; total: number }> {
    const w = isoWindow(from, to);
    let params = new HttpParams().set('page', page).set('pageSize', pageSize);
    if (w.from) params = params.set('from', w.from);
    if (w.to) params = params.set('to', w.to);
    if (q) params = params.set('q', q);
    if (status) params = params.set('status', status);
    return this.http.get<any>(`${this.gateApiUrl}/inventory/containers/history`, { params }).pipe(
      map((r) => {
        const rawItems: any[] = Array.isArray(r) ? r : (r?.items ?? r?.Items ?? []);
        const items = rawItems.map((x) => mapServerContainerHistory(x, this.tr));
        const total = Number(r?.totalCount ?? r?.TotalCount ?? items.length) || 0;
        return { items, total };
      }),
    );
  }

  /** Exports every matching container from the server (100 per page, up to 5,000). */
  public export(format: RpExportFormat): void {
    this.exportError.set('');
    const size = 100;
    this.fetchPage(1, size, this.from(), this.to(), this.q().trim(), this.status())
      .pipe(
        expand((p, i) => (p.items.length === size && (i + 2) * size <= 5000 ? this.fetchPage(i + 2, size, this.from(), this.to(), this.q().trim(), this.status()) : EMPTY)),
        reduce((acc, p) => acc.concat(p.items), [] as ContainerHistory[]),
      )
      .subscribe({
        next: (list) => {
          if (!list.length) return this.exportError.set(this.tr('REPORTS.AU_EXPORT_ERROR'));
          const title = this.tr('REPORTS.TAB_CONTAINER_HISTORY');
          const period = [this.from() || '…', this.to() || '…'].join(' – ') + (this.q().trim() ? ` · "${this.q().trim()}"` : '');
          const head = ['COMMON.CONTAINER_NO', '#', 'REPORTS.AU_TIME', 'REPORTS.AU_ACTION', 'REPORTS.AU_PATH', 'REPORTS.AU_BY'].map((k) => (k === '#' ? k : this.tr(k)));
          const rows = list.flatMap((h) => {
            const cell = containerCell(h, this.tr);
            return h.steps.map((s) => [cell, String(s.seq), s.at, s.badge ? `${s.title} · ${s.badge}` : s.title, s.path, s.by || '—']);
          });
          (format === 'excel' ? downloadExcel : downloadCsv)('container-history', title, period, [{ title: `${title} (${list.length})`, head, rows, merge: [0] }]);
        },
        error: () => this.exportError.set(this.tr('REPORTS.AU_EXPORT_ERROR')),
      });
  }
}
