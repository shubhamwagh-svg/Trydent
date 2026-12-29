import { ChangeDetectionStrategy, Component, DestroyRef, NgZone, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { LocalizationService } from 'app/core/services/localization.service';
import { OperatorShiftDto, TaskApi, todayIstDate } from 'app/features/tasks/task-api';
import { apiError } from 'app/features/tasks/task-store';
import { AuthService } from 'core/services/auth/auth.service';
import { TranslatePipe } from 'shared/pipes';
import { activeTask } from '../active-task';
import { OperatorStore } from '../operator.store';

/** Shift length used for "Remaining" and the progress ring (8 h). */
const SHIFT_MS = 8 * 3_600_000;

interface ShiftView {
  date: string;
  status: 'NOT_STARTED' | 'ON_DUTY' | 'ON_BREAK' | 'ENDED';
  start: number | null;
  end: number | null;
  breakMs: number;
  breakAt: number | null;
  ended: boolean;
}

const dur = (ms: number) => {
  const m = Math.max(0, Math.floor(ms / 60_000));
  return m >= 60 ? `${Math.floor(m / 60)}h ${String(m % 60).padStart(2, '0')}m` : `${m}m`;
};
const clock = (t: number | null) => (t ? new Date(t).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }) : '--');

const toShiftView = (dto: OperatorShiftDto): ShiftView => ({
  date: dto.date,
  status: dto.status === 'ON_BREAK' ? 'ON_BREAK' : dto.status === 'ENDED' ? 'ENDED' : dto.status === 'ON_DUTY' ? 'ON_DUTY' : 'NOT_STARTED',
  start: dto.startedAt,
  end: dto.endedAt,
  breakMs: dto.breakTotalMs,
  breakAt: dto.breakStartedAt,
  ended: dto.status === 'ENDED',
});

/**
 * Screen 11: Break / Status. Bound to:
 * - GET /api/operators/me (profile header)
 * - GET /api/operators/me/shift?date=YYYY-MM-DD
 * - POST /api/operators/me/shift/start
 * - POST /api/operators/me/break/start
 * - POST /api/operators/me/break/end
 * - POST /api/operators/me/shift/end
 */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  selector: 'op-profile',
  imports: [FormsModule, RouterLink, TranslatePipe],
  template: `
    <div class="op-head">
      <a class="op-back" routerLink="/stacker-operator" [attr.aria-label]="'COMMON.BACK' | translate" [title]="'COMMON.BACK' | translate"><span class="material-icons">arrow_back</span></a>
      <h1 class="op-title">{{ 'OPERATOR.NAV_BREAK_STATUS' | translate }}</h1>
      <div class="date-tools">
        <input type="date" class="dinput" [ngModel]="shiftDate()" (ngModelChange)="loadShift($event)" aria-label="Shift date" />
        <button type="button" class="op-icon" (click)="refresh()" [disabled]="loading()" [title]="'COMMON.REFRESH' | translate" [attr.aria-label]="'COMMON.REFRESH' | translate">
          <span class="material-icons" [class.spin]="loading()">refresh</span>
        </button>
      </div>
    </div>

    @if (error()) {
      <p class="op-card err" role="alert"><span class="material-icons">error_outline</span>{{ error() }}</p>
    }

    <section class="hero op-card" [class.brk]="status().tone === 'orange'" [class.end]="status().tone === 'red'" [class.idle]="status().tone === 'gray'">
      <span class="avatar material-icons">{{ status().icon }}</span>
      <div class="who">
        <span class="op-label">{{ 'OPERATOR.CURRENT_STATUS' | translate }}</span>
        <h2>{{ status().text }}</h2>
        <span class="op-muted">{{ identityLine() }}</span>
        @if (onBreak()) {<p class="brk-timer"><span class="material-icons">timer</span>{{ 'OPERATOR.ON_BREAK_FOR' | translate }} <b>{{ breakNow() }}</b></p>}
      </div>
      <div class="ring" [style.--p]="pct() + '%'" [attr.aria-label]="pct() + '% ' + ('OPERATOR.OF_SHIFT' | translate)"><b>{{ pct() }}%</b><span>{{ 'OPERATOR.OF_SHIFT' | translate }}</span></div>
    </section>

    <div class="stats">
      @for (k of times(); track k.label) {
        <div class="op-card stat"><span class="material-icons" [style.color]="k.color">{{ k.icon }}</span><div><span class="op-label">{{ k.label }}</span><b>{{ k.value }}</b></div></div>
      }
    </div>

    @if (notStarted() && isToday()) {
      <div class="main-acts one">
        <button class="big start" [disabled]="busy()" (click)="startShift()">
          <span class="material-icons">play_circle</span>
          <span><b>Start Shift</b><span class="sub">Clock in and begin shift tracking</span></span>
        </button>
      </div>
    } @else if (!shift().ended && isToday()) {
      <div class="main-acts">
        <button class="big" [class.resume]="onBreak()" [disabled]="busy()" (click)="toggle()">
          <span class="material-icons">{{ onBreak() ? 'play_arrow' : 'free_breakfast' }}</span>
          <span><b>{{ (onBreak() ? 'OPERATOR.END_BREAK' : 'OPERATOR.START_BREAK') | translate }}</b><span class="sub">{{ (onBreak() ? 'OPERATOR.END_BREAK_SUB' : 'OPERATOR.START_BREAK_SUB') | translate }}</span></span>
        </button>
        <button class="big warn" [disabled]="busy()" (click)="endShift()"><span class="material-icons">logout</span><span><b>{{ 'OPERATOR.END_SHIFT' | translate }}</b><span class="sub">{{ 'OPERATOR.END_SHIFT_SUB' | translate }}</span></span></button>
      </div>
    }

    <div class="acts">
      <a class="act" routerLink="/stacker-operator/tasks"><span class="material-icons">assignment</span><b>{{ 'OPERATOR.MY_TASKS' | translate }}</b><small>{{ s.pending().length }} {{ 'OPERATOR.PENDING_LOWER' | translate }}</small></a>
      <a class="act" routerLink="/stacker-operator/sync"><span class="material-icons">sync</span><b>{{ 'OPERATOR.OFFLINE_UPDATES' | translate }}</b><small>{{ (s.online() ? 'ALERTS.STATUS_ONLINE' : 'ALERTS.STATUS_OFFLINE') | translate }}</small></a>
      <a class="act" routerLink="/stacker-operator/history"><span class="material-icons">history</span><b>{{ 'OPERATOR.HISTORY_TITLE' | translate }}</b><small>{{ 'OPERATOR.MOVES_AND_SCANS' | translate }}</small></a>
      <a class="act" routerLink="/stacker-operator/settings"><span class="material-icons">settings</span><b>{{ 'SHELL.SETTINGS' | translate }}</b><small>{{ 'OPERATOR.SCREEN_OPTIONS' | translate }}</small></a>
      <button class="act bad" (click)="logout()"><span class="material-icons">power_settings_new</span><b>{{ 'OPERATOR.LOGOUT' | translate }}</b><small>{{ 'OPERATOR.PAUSE_SHIFT_EXIT' | translate }}</small></button>
    </div>
  `,
  styles: `
    .date-tools { margin-left: auto; display: flex; align-items: center; gap: 8px; }
    .dinput { height: 40px; border: 1px solid var(--line); border-radius: 10px; padding: 0 10px; background: var(--card); color: var(--text); font: 600 13px Inter, sans-serif; }
    .spin { animation: sp 1s linear infinite; } @keyframes sp { to { transform: rotate(360deg); } }
    .err { display: flex; align-items: center; gap: 8px; margin-bottom: 12px; color: var(--red); border-color: var(--red); font-weight: 600; }
    .hero { display: flex; align-items: center; gap: 16px; flex-wrap: wrap; margin-bottom: 12px; border-left: 6px solid var(--green); }
    .hero.brk { border-left-color: var(--orange); } .hero.end { border-left-color: var(--red); } .hero.idle { border-left-color: #64748b; }
    .avatar { width: 64px; height: 64px; border-radius: 50%; display: grid; place-items: center; font-size: 32px; color: #fff; background: var(--green); }
    .brk .avatar { background: var(--orange); } .end .avatar { background: var(--red); } .idle .avatar { background: #64748b; }
    .who { flex: 1; min-width: 180px; } .who h2 { font-size: 26px; font-weight: 900; margin: 2px 0; color: var(--head); }
    .brk-timer { display: inline-flex; align-items: center; gap: 6px; margin-top: 6px !important; padding: 4px 12px; border-radius: 999px; background: rgba(217, 119, 6, .12); color: var(--orange); font-size: 14px; font-weight: 600; }
    .brk-timer .material-icons { font-size: 18px; } .brk-timer b { font-variant-numeric: tabular-nums; }
    .ring { --p: 0%; width: 88px; height: 88px; border-radius: 50%; display: grid; place-content: center; text-align: center; background: radial-gradient(closest-side, var(--card) 76%, transparent 78%), conic-gradient(var(--blue) var(--p), var(--inset) 0); transition: --p .4s; }
    .ring b { font-size: 19px; color: var(--head); } .ring span { font-size: 10px; color: var(--muted); }
    .stats { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; margin-bottom: 12px; }
    @media (min-width: 900px) { .stats { grid-template-columns: repeat(4, 1fr); } }
    .stat { display: flex; align-items: center; gap: 12px; } .stat .material-icons { font-size: 28px; }
    .stat b { display: block; font-size: 19px; color: var(--head); margin-top: 2px; font-variant-numeric: tabular-nums; }
    .main-acts { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; margin-bottom: 12px; }
    .main-acts.one { grid-template-columns: 1fr; }
    .big { display: flex; align-items: center; justify-content: center; gap: 14px; min-height: 76px; padding: 12px 18px; border-radius: 14px; border: 0; cursor: pointer; text-align: left; color: #fff; background: var(--orange); font: inherit; box-shadow: 0 4px 14px -4px rgba(0, 0, 0, .3); transition: transform .1s, filter .15s; }
    .big:hover:not(:disabled) { filter: brightness(1.05); } .big:active:not(:disabled) { transform: scale(.98); } .big:disabled { opacity: .6; cursor: not-allowed; }
    .big.resume, .big.start { background: var(--green); } .big.warn { background: #0f2851; }
    .big .material-icons { font-size: 34px; } .big b { display: block; font-size: 18px; }
    .big .sub { display: block; margin-top: 2px; font-size: 14px; font-weight: 500; color: rgba(255, 255, 255, .92); }
    .acts { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
    @media (min-width: 900px) { .acts { grid-template-columns: repeat(5, 1fr); } }
    .act { display: flex; flex-direction: column; align-items: center; gap: 4px; padding: 16px 10px; border-radius: 14px; border: 1px solid var(--line); background: var(--card); color: var(--text); cursor: pointer; text-decoration: none; font: inherit; transition: border-color .15s; }
    .act .material-icons { font-size: 28px; color: var(--blue); } .act b { color: var(--head); font-size: 15px; } .act small { color: var(--muted); font-size: 12px; }
    .act.bad .material-icons { color: var(--red); } .act:hover { border-color: var(--blue); }
  `,
})
export class ProfileComponent {
  readonly s = inject(OperatorStore);
  private readonly api = inject(TaskApi, { optional: true });
  private readonly auth = inject(AuthService);
  private readonly i18n = inject(LocalizationService);

  readonly today = todayIstDate();
  readonly shiftDate = signal(this.today);
  readonly loading = signal(false);
  readonly busy = signal(false);
  readonly error = signal('');
  readonly shift = signal<ShiftView>({ date: this.today, status: 'NOT_STARTED', start: null, end: null, breakMs: 0, breakAt: null, ended: false });
  readonly now = signal(Date.now());

  constructor() {
    this.refresh();
    const ngZone = inject(NgZone);
    const id = ngZone.runOutsideAngular(() =>
      setInterval(() => {
        if (typeof document !== 'undefined' && document.hidden) return;
        ngZone.run(() => this.now.set(Date.now()));
      }, 1000),
    );
    inject(DestroyRef).onDestroy(() => clearInterval(id));
  }

  readonly isToday = computed(() => this.shiftDate() === this.today);
  readonly notStarted = computed(() => this.shift().status === 'NOT_STARTED' && !this.shift().start && !this.shift().ended);
  readonly onBreak = computed(() => this.shift().status === 'ON_BREAK' || !!this.shift().breakAt);
  readonly identityLine = computed(() => {
    const p = this.s.profile?.();
    const parts = [p?.name || this.s.name(), p?.badge, p?.equipment].filter(Boolean);
    return parts.join(' · ');
  });

  private readonly breakTotal = computed(() => this.shift().breakMs + (this.shift().breakAt ? this.now() - this.shift().breakAt! : 0));
  readonly breakNow = computed(() => {
    const ms = this.shift().breakAt ? Math.max(0, this.now() - this.shift().breakAt!) : 0;
    const sec = Math.floor(ms / 1000);
    return `${Math.floor(sec / 60)}:${String(sec % 60).padStart(2, '0')}`;
  });
  private readonly elapsed = computed(() => {
    const sh = this.shift();
    if (!sh.start) return 0;
    return Math.max(0, (sh.end ?? this.now()) - sh.start);
  });
  readonly pct = computed(() => Math.min(100, Math.round((this.elapsed() / SHIFT_MS) * 100)));
  readonly times = computed(() => [
    { label: this.i18n.translate('OPERATOR.SHIFT_START'), value: clock(this.shift().start), icon: 'schedule', color: 'var(--blue)' },
    { label: this.i18n.translate('OPERATOR.ELAPSED'), value: dur(this.elapsed()), icon: 'timer', color: 'var(--green)' },
    { label: this.i18n.translate('OPERATOR.BREAK_TIME'), value: dur(this.breakTotal()), icon: 'free_breakfast', color: 'var(--orange)' },
    { label: this.i18n.translate('OPERATOR.REMAINING'), value: this.shift().start ? dur(SHIFT_MS - this.elapsed()) : '--', icon: 'hourglass_bottom', color: '#7c3aed' },
  ]);
  readonly status = computed(() =>
    this.shift().ended
      ? { text: this.i18n.translate('OPERATOR.SHIFT_ENDED'), icon: 'nights_stay', tone: 'red' }
      : this.notStarted()
        ? { text: 'Not Started', icon: 'schedule', tone: 'gray' }
        : this.onBreak()
          ? { text: this.i18n.translate('OPERATOR.ON_BREAK'), icon: 'free_breakfast', tone: 'orange' }
          : { text: this.i18n.translate('OPERATOR.ON_DUTY'), icon: 'engineering', tone: 'green' },
  );

  refresh(): void {
    this.s.loadProfile?.();
    this.loadShift(this.shiftDate());
  }

  loadShift(date: string): void {
    this.shiftDate.set(date || this.today);
    if (typeof this.api?.operatorShift !== 'function') return;
    this.loading.set(true);
    this.error.set('');
    this.api.operatorShift(this.shiftDate()).subscribe({
      next: (dto) => {
        this.applyShift(dto);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.error.set(apiError(err, 'Unable to load shift status.'));
      },
    });
  }

  startShift(): void {
    if (this.busy() || typeof this.api?.startOperatorShift !== 'function') return;
    this.busy.set(true);
    this.error.set('');
    this.api.startOperatorShift().subscribe({
      next: (dto) => {
        this.applyShift(dto, 'ON_DUTY');
        this.busy.set(false);
        this.s.say('Shift started.');
      },
      error: (err) => {
        this.busy.set(false);
        this.error.set(apiError(err, 'Unable to start shift.'));
      },
    });
  }

  toggle(): void {
    if (this.busy()) return;
    const endingBreak = this.onBreak();
    const call$ = endingBreak ? this.api?.endOperatorBreak?.() : this.api?.startOperatorBreak?.();
    if (!call$) return;
    this.busy.set(true);
    this.error.set('');
    call$.subscribe({
      next: (dto) => {
        this.applyShift(dto, endingBreak ? 'ON_DUTY' : 'ON_BREAK');
        this.busy.set(false);
        this.s.say(this.i18n.translate(this.onBreak() ? 'OPERATOR.ON_BREAK_TOAST' : 'OPERATOR.BACK_ON_DUTY_TOAST'), 'info');
      },
      error: (err) => {
        this.busy.set(false);
        this.error.set(apiError(err, 'Unable to update break status.'));
      },
    });
  }

  endShift(): void {
    this.s.confirm({
      icon: 'logout',
      tone: 'warn',
      title: this.i18n.translate('OPERATOR.END_SHIFT_CONFIRM_TITLE'),
      body: this.i18n.translate('OPERATOR.END_SHIFT_CONFIRM_BODY'),
      actions: [
        {
          label: this.i18n.translate('OPERATOR.END_SHIFT'),
          tone: 'danger',
          run: () => {
            if (typeof this.api?.endOperatorShift !== 'function') return;
            this.busy.set(true);
            this.error.set('');
            this.api.endOperatorShift().subscribe({
              next: (dto) => {
                this.applyShift(dto, 'ENDED');
                this.busy.set(false);
                this.s.say(this.i18n.translate('OPERATOR.SHIFT_ENDED_TOAST'), 'info');
              },
              error: (err) => {
                this.busy.set(false);
                this.error.set(apiError(err, 'Unable to end shift.'));
              },
            });
          },
        },
        { label: this.i18n.translate('COMMON.CANCEL'), tone: 'ghost' },
      ],
    });
  }

  /** Signs out; warns first when a started task is not finished (it reopens at the same step on the next login). */
  logout(): void {
    const open = activeTask(this.s.key());
    this.s.confirm({
      icon: open ? 'warning' : 'logout',
      tone: 'warn',
      title: this.i18n.translate('OPERATOR.LOGOUT_CONFIRM_TITLE'),
      body: open ? `${this.i18n.translate('OPERATOR.LOGOUT_OPEN_TASK_WARNING')} (${open})` : this.i18n.translate('OPERATOR.SIGN_OUT_MSG'),
      actions: [{ label: this.i18n.translate('COMMON.OK'), tone: 'danger', run: () => this.auth.logout() }, { label: this.i18n.translate('COMMON.CANCEL'), tone: 'ghost' }],
    });
  }

  private applyShift(dto: OperatorShiftDto, fallbackStatus?: ShiftView['status']): void {
    const view = toShiftView(dto);
    if (fallbackStatus && view.status === 'NOT_STARTED' && !view.start && !view.ended) {
      view.status = fallbackStatus;
      view.ended = fallbackStatus === 'ENDED';
      if (fallbackStatus === 'ON_DUTY' && !view.start) view.start = Date.now();
      if (fallbackStatus === 'ON_BREAK' && !view.breakAt) view.breakAt = Date.now();
      if (fallbackStatus === 'ENDED' && !view.end) view.end = Date.now();
    }
    this.shift.set(view);
    if (this.isToday()) {
      this.s.duty.set(view.status === 'ON_BREAK' ? 'On Break' : 'On Duty');
      this.s.shiftEnded.set(view.ended);
    }
  }
}
