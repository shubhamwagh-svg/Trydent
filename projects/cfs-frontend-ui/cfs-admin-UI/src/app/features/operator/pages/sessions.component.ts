import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { LocalizationService } from 'app/core/services/localization.service';
import { OperatorSessionDto, TaskApi } from 'app/features/tasks/task-api';
import { apiError } from 'app/features/tasks/task-store';
import { TranslatePipe } from 'app/shared/pipes';

/** Screen 16: supervisor view of live active operator sessions (GET /api/operators/sessions). */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'op-sessions',
  imports: [TranslatePipe],
  template: `
    <div class="op-head">
      <h1 class="op-title">{{ 'OPERATOR.SESSIONS_TITLE' | translate }}</h1>
      <button type="button" class="op-icon ml" (click)="load()" [disabled]="loading()" [title]="'COMMON.REFRESH' | translate" [attr.aria-label]="'COMMON.REFRESH' | translate">
        <span class="material-icons" [class.spin]="loading()">refresh</span>
      </button>
    </div>
    <p class="op-sub">{{ 'OPERATOR.SESSIONS_SUMMARY' | translate:{ total: sessions().length, online: online(), offline: offline(), low: low() } }}</p>

    @if (error()) {
      <p class="op-card err" role="alert"><span class="material-icons">error_outline</span>{{ error() }}</p>
    }

    <div class="op-card" style="overflow-x: auto">
      <table class="op-table">
        <thead>
          <tr>
            <th>{{ 'TASKS.OPERATOR' | translate }}</th>
            <th>{{ 'TASKS.EQUIPMENT' | translate }}</th>
            <th>{{ 'TASKS.STATUS' | translate }}</th>
            <th>{{ 'COMMON.LOCATION' | translate }}</th>
            <th>{{ 'NAV.TASKS' | translate }}</th>
            <th>{{ 'OPERATOR.BATTERY' | translate }}</th>
          </tr>
        </thead>
        <tbody>
          @for (r of sessions(); track r.id || r.badge || r.name) {
            <tr>
              <td><b>{{ r.name }}</b>@if (r.badge) {<br /><small class="op-muted">{{ r.badge }}</small>}</td>
              <td>{{ r.equipment }}</td>
              <td><span class="op-chip" [class]="'op-chip ' + (r.status === 'Online' ? 'green' : r.status === 'On Break' ? 'orange' : 'red')">{{ statusLabel(r.status) }}</span></td>
              <td>{{ r.location }}</td>
              <td>{{ r.tasks }}</td>
              <td>
                @if (r.battery !== null) {
                  <span class="op-chip" [class]="'op-chip ' + (r.status === 'Offline' ? 'gray' : r.battery < 20 ? 'red' : 'green')">
                    {{ r.status === 'Offline' ? '0%' : r.battery + '%' }}{{ r.status !== 'Offline' && r.battery < 20 ? ' ' + i18n.translate('OPERATOR.LOW') : '' }}
                  </span>
                } @else {
                  <span class="op-muted">—</span>
                }
              </td>
            </tr>
          } @empty {
            <tr><td colspan="6" class="op-muted">{{ loading() ? ('COMMON.LOADING' | translate) : 'No active operator sessions.' }}</td></tr>
          }
        </tbody>
      </table>
    </div>
  `,
  styles: `
    .ml { margin-left: auto; }
    .spin { animation: sp 1s linear infinite; } @keyframes sp { to { transform: rotate(360deg); } }
    .err { display: flex; align-items: center; gap: 8px; margin-bottom: 12px; color: var(--red); border-color: var(--red); font-weight: 600; }
  `,
})
export class SessionsComponent {
  readonly i18n = inject(LocalizationService);
  private readonly api = inject(TaskApi, { optional: true });

  readonly sessions = signal<OperatorSessionDto[]>([]);
  readonly loading = signal(false);
  readonly error = signal('');

  readonly online = computed(() => this.sessions().filter((r) => r.status === 'Online' || r.status === 'On Break').length);
  readonly offline = computed(() => this.sessions().filter((r) => r.status === 'Offline').length);
  readonly low = computed(() => this.sessions().filter((r) => r.status !== 'Offline' && r.battery !== null && r.battery < 20).length);

  constructor() {
    this.load();
  }

  load(): void {
    if (typeof this.api?.operatorSessions !== 'function') return;
    this.loading.set(true);
    this.error.set('');
    this.api.operatorSessions().subscribe({
      next: (items) => {
        this.sessions.set(items);
        this.loading.set(false);
      },
      error: (err) => {
        this.error.set(apiError(err, 'Unable to load operator sessions.'));
        this.loading.set(false);
      },
    });
  }

  statusLabel(st: string): string {
    if (st === 'Online') return this.i18n.translate('COMMON.ONLINE');
    if (st === 'On Break') return this.i18n.translate('OPERATOR.ON_BREAK');
    return this.i18n.translate('COMMON.OFFLINE');
  }
}
