import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from 'shared/pipes';
import { OperatorStore } from '../operator.store';

/** Home tile "Alerts" — bound to GET /api/alerts?module=operator&operatorId=me&status=open&page=1&pageSize=25. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'op-alerts',
  imports: [RouterLink, TranslatePipe],
  template: `
    <div class="op-head">
      <a class="op-back" routerLink="/stacker-operator" [attr.aria-label]="'COMMON.BACK' | translate" [title]="'COMMON.BACK' | translate"><span class="material-icons">arrow_back</span></a>
      <h1 class="op-title">{{ 'SHELL.ALERTS' | translate }}</h1>
      <button type="button" class="op-icon ml" (click)="s.loadAlerts()" [disabled]="s.alertsLoading()" [title]="'COMMON.REFRESH' | translate" [attr.aria-label]="'COMMON.REFRESH' | translate">
        <span class="material-icons" [class.spin]="s.alertsLoading()">refresh</span>
      </button>
    </div>

    @if (s.alertsError()) {
      <p class="op-card err" role="alert"><span class="material-icons">error_outline</span>{{ s.alertsError() }}</p>
    }

    @if (s.alerts.length) {
      <div class="op-grid m2">
        @for (a of s.alerts; track a.id || a.title) {
          <div class="op-card acard" [style.border-left]="'6px solid ' + (a.tone === 'danger' ? 'var(--red)' : 'var(--orange)')">
            <div class="op-row op-between">
              <b>{{ a.title }}</b>
              <span class="op-chip" [class]="'op-chip ' + (a.tone === 'danger' ? 'red' : 'orange')">{{ a.level || a.status || 'OPEN' }}</span>
            </div>
            @if (a.detail) {<p class="op-muted">{{ a.detail }}</p>}
            <div class="meta">
              @if (a.containerNo) {<span class="op-mono">{{ a.containerNo }}</span>}
              @if (a.location) {<span>{{ a.location }}</span>}
              <span class="op-muted tm">{{ a.time }}</span>
            </div>
          </div>
        }
      </div>
    } @else if (s.alertsLoading()) {
      <p class="op-muted">{{ 'COMMON.LOADING' | translate }}...</p>
    } @else {
      <!-- Nothing to do: a clear symbol in the middle of the screen -->
      <div class="none" role="status">
        <span class="ring"><span class="material-icons">notifications_off</span></span>
        <b>{{ 'OPERATOR.NO_ALERTS_TITLE' | translate }}</b>
        <p class="op-muted">{{ 'OPERATOR.NO_ALERTS_SUB' | translate }}</p>
      </div>
    }
  `,
  styles: `
    .ml { margin-left: auto; }
    .spin { animation: sp 1s linear infinite; } @keyframes sp { to { transform: rotate(360deg); } }
    .err { display: flex; align-items: center; gap: 8px; margin-bottom: 12px; color: var(--red); border-color: var(--red); font-weight: 600; }
    .acard { display: grid; gap: 8px; }
    .meta { display: flex; flex-wrap: wrap; align-items: center; gap: 8px; font-size: 12px; }
    .meta .tm { margin-left: auto; }
    .none { min-height: calc(100dvh / 0.88 - 260px); display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 10px; text-align: center; }
    .ring { display: grid; place-items: center; width: 120px; height: 120px; border-radius: 50%; background: #e8f7ee; color: var(--green); margin-bottom: 6px; }
    .ring .material-icons { font-size: 64px; }
    :host-context(.dark) .ring { background: rgba(18, 161, 80, 0.15); }
    .none b { font-size: 22px; color: var(--head); }
    .none p { font-size: 15px; }
  `,
})
export class AlertsComponent {
  readonly s = inject(OperatorStore);
  constructor() {
    this.s.loadAlerts?.();
  }
}
