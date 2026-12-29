import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { typeName } from 'app/features/tasks/task-models';
import { OperatorMoveDto, TaskApi, todayIstDate } from 'app/features/tasks/task-api';
import { apiError } from 'app/features/tasks/task-store';
import { TranslatePipe } from 'shared/pipes';
import { OperatorStore, hhmm } from '../operator.store';

interface HistoryRow {
  time: string;
  container: string;
  type: string;
  action: string;
  from: string;
  to: string;
  ok: boolean;
}

/** Screen 10: shift activity ledger backed by GET /api/operators/me/moves?date=YYYY-MM-DD (merged with local scans). */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'op-history',
  imports: [FormsModule, TranslatePipe],
  template: `
    <div class="op-head">
      <h1 class="op-title">{{ 'OPERATOR.SHIFT_ACTIVITY' | translate }}</h1>
      <div class="tools">
        <input type="date" class="dinput" [ngModel]="date()" (ngModelChange)="load($event)" aria-label="Move history date" />
        <button type="button" class="op-icon" (click)="load(date())" [disabled]="loading()" [title]="'COMMON.REFRESH' | translate" [attr.aria-label]="'COMMON.REFRESH' | translate">
          <span class="material-icons" [class.spin]="loading()">refresh</span>
        </button>
      </div>
    </div>

    <div class="op-row tabs" role="tablist">
      @for (t of tabs; track t) {
        <button class="op-btn ghost" role="tab" [attr.aria-selected]="tab() === t" [class.sel]="tab() === t" (click)="tab.set(t)">
          {{ (t === 'Recent Scans' ? 'OPERATOR.RECENT_SCANS' : 'OPERATOR.TASK_HISTORY') | translate }}
        </button>
      }
    </div>

    @if (error()) {
      <p class="op-card err" role="alert"><span class="material-icons">error_outline</span>{{ error() }}</p>
    }

    <div class="op-card" style="overflow-x: auto">
      <table class="op-table">
        <thead>
          <tr>
            <th>{{ 'ALERTS.COL_TIME' | translate }}</th>
            <th>{{ 'COMMON.CONTAINER' | translate }}</th>
            <th>{{ 'COMMON.TYPE' | translate }}</th>
            <th>{{ 'COMMON.FROM' | translate }} → {{ 'COMMON.TO' | translate }}</th>
            <th>{{ 'COMMON.ACTION' | translate }}</th>
            <th>{{ 'COMMON.STATUS' | translate }}</th>
          </tr>
        </thead>
        <tbody>
          @for (r of rows(); track $index) {
            <tr>
              <td>{{ r.time }}</td>
              <td class="op-mono">{{ r.container }}</td>
              <td>{{ typeName(r.type) }}</td>
              <td class="nowrap">{{ r.from || '—' }} → {{ r.to || '—' }}</td>
              <td><span class="op-chip" [class]="'op-chip ' + (r.action === 'Pick Up' ? 'blue' : r.action === 'Drop' ? 'green' : 'orange')">{{ r.action }}</span></td>
              <td>{{ (r.ok ? 'COMMON.VERIFIED' : 'TASKS.STATUS_FAILED') | translate }}</td>
            </tr>
          } @empty {
            <tr><td colspan="6" class="op-muted">{{ (loading() ? 'COMMON.LOADING' : 'OPERATOR.NO_SCANS_YET') | translate }}</td></tr>
          }
        </tbody>
      </table>
    </div>
  `,
  styles: `
    .tools { margin-left: auto; display: flex; align-items: center; gap: 8px; }
    .dinput { height: 40px; border: 1px solid var(--line); border-radius: 10px; padding: 0 10px; background: var(--card); color: var(--text); font: 600 13px Inter, sans-serif; }
    .spin { animation: sp 1s linear infinite; } @keyframes sp { to { transform: rotate(360deg); } }
    .err { display: flex; align-items: center; gap: 8px; margin-bottom: 12px; color: var(--red); border-color: var(--red); font-weight: 600; }
    .tabs { margin-bottom: 12px; } .tabs .op-btn { min-height: 44px; } .sel { background: var(--blue) !important; border-color: var(--blue) !important; color: #fff !important; }
    .nowrap { white-space: nowrap; }
  `,
})
export class HistoryComponent {
  readonly typeName = typeName;
  private readonly s = inject(OperatorStore);
  private readonly api = inject(TaskApi, { optional: true });

  readonly today = todayIstDate();
  readonly date = signal(this.today);
  readonly loading = signal(false);
  readonly error = signal('');
  readonly serverMoves = signal<OperatorMoveDto[]>([]);

  readonly tabs = ['Recent Scans', 'Task History'] as const;
  readonly tab = signal<(typeof this.tabs)[number]>('Recent Scans');

  private readonly allRows = computed<HistoryRow[]>(() => {
    const remote = this.serverMoves().map((m): HistoryRow => ({
      time: m.at ? hhmm(m.at) : '--',
      container: m.containerNo,
      type: m.type,
      action: m.action,
      from: m.from,
      to: m.to,
      ok: m.ok,
    }));
    const local = this.date() === this.today
      ? this.s.scans().map((r): HistoryRow => ({ time: r.time, container: r.container, type: r.type, action: r.action, from: '', to: '', ok: r.ok }))
      : [];
    const seen = new Set(remote.map((r) => `${r.time}|${r.container}|${r.action}`));
    return [...remote, ...local.filter((r) => !seen.has(`${r.time}|${r.container}|${r.action}`))];
  });

  readonly rows = computed(() => (this.tab() === 'Recent Scans' ? this.allRows() : this.allRows().filter((r) => r.action !== 'Pick Up')));

  constructor() {
    this.load(this.date());
  }

  load(date: string): void {
    this.date.set(date || this.today);
    if (typeof this.api?.operatorMoves !== 'function') return;
    this.loading.set(true);
    this.error.set('');
    this.api.operatorMoves(this.date()).subscribe({
      next: (items) => {
        this.serverMoves.set(items);
        this.loading.set(false);
      },
      error: (err) => {
        this.error.set(apiError(err, 'Unable to load move history.'));
        this.loading.set(false);
      },
    });
  }
}
