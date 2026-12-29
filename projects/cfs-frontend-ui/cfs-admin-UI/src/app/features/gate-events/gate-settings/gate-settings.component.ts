import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { catchError, of, switchMap } from 'rxjs';
import { AuthService } from 'core/services/auth/auth.service';
import { BackLinkComponent } from 'app/features/tasks/dialogs/task-header';
import { apiError } from 'app/features/tasks/task-store';
import { LocalizationService } from 'core/services/localization.service';
import { TranslatePipe } from 'shared/pipes';
import { AutoTaskState, SiteService } from 'shared/services/site.service';
import { fmtDateTime } from 'shared/types/inventory/inventory-view';

/** Gate Events > Settings: Auto Task on / off for the selected site (GET /sites, PUT /sites/{id}). */
@Component({
  selector: 'app-gate-settings',
  standalone: true,
  imports: [BackLinkComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    `
      :host { display: block; }
      .sw { position: relative; display: inline-block; width: 44px; height: 24px; flex-shrink: 0; border-radius: 999px; background: #cbd5e1; transition: background 0.15s; }
      .sw::after { content: ''; position: absolute; top: 3px; left: 3px; width: 18px; height: 18px; border-radius: 50%; background: #fff; transition: transform 0.15s; }
      .sw.on { background: #16a34a; }
      .sw.on::after { transform: translateX(20px); }
    `,
  ],
  template: `
    <div class="flex flex-col gap-3">
      <div><app-back-link to="/gate-events" /></div>
      <h1 class="text-2xl font-black tracking-tight text-[#0f2851] dark:text-white">{{ 'GATE_EVENTS.SETTINGS_TITLE' | translate }}</h1>

      <section class="max-w-xl rounded-2xl border border-slate-200 bg-white p-4 dark:border-slate-800 dark:bg-[#0b1324]">
        <button type="button" role="switch" [attr.aria-checked]="on()" [attr.aria-busy]="busy()" [disabled]="busy() || !ready()" (click)="toggle()"
          class="flex w-full cursor-pointer items-center justify-between gap-3 rounded-lg px-2 py-2.5 text-left hover:bg-slate-50 disabled:cursor-not-allowed disabled:opacity-60 dark:hover:bg-slate-800/60">
          <span>
            <span class="block text-sm font-bold text-slate-900 dark:text-white">{{ 'GATE_EVENTS.AUTO_TASK' | translate }}</span>
            <span class="block text-xs text-slate-500 dark:text-slate-400">{{ 'GATE_EVENTS.AUTO_TASK_HINT' | translate }}</span>
          </span>
          <span class="flex items-center gap-2 text-xs font-bold text-slate-600 dark:text-slate-300">
            {{ (on() ? 'GATE_EVENTS.AUTO_TASK_ON' : 'GATE_EVENTS.AUTO_TASK_OFF') | translate }}<span class="sw" [class.on]="on()"></span>
          </span>
        </button>
        <!-- Last change, as the server has it -->
        @if (state(); as s) {
          <dl data-audit class="mx-2 mt-2 grid grid-cols-[auto_1fr] gap-x-6 gap-y-2 border-t border-slate-200 pt-3 text-sm dark:border-slate-800">
            <dt class="text-slate-500 dark:text-slate-400">{{ 'GATE_EVENTS.AUTO_TASK_SITE' | translate }}</dt><dd class="font-semibold text-slate-900 dark:text-white">{{ s.site || '—' }}</dd>
            <dt class="text-slate-500 dark:text-slate-400">{{ 'GATE_EVENTS.AUTO_TASK_STATUS' | translate }}</dt><dd class="font-semibold" [class]="s.on ? 'text-emerald-700 dark:text-emerald-400' : 'text-slate-900 dark:text-white'">{{ (s.on ? 'GATE_EVENTS.AUTO_TASK_ON' : 'GATE_EVENTS.AUTO_TASK_OFF') | translate }}</dd>
            @if (s.by || s.at) {
              <dt class="text-slate-500 dark:text-slate-400">{{ 'GATE_EVENTS.AUTO_TASK_BY' | translate }}</dt><dd class="break-words font-semibold text-slate-900 dark:text-white">{{ s.by || '—' }}</dd>
              <dt class="text-slate-500 dark:text-slate-400">{{ 'GATE_EVENTS.AUTO_TASK_AT' | translate }}</dt><dd class="font-semibold text-slate-900 dark:text-white">{{ s.at ? when(s.at) : '—' }}</dd>
            } @else {
              <dt class="text-slate-500 dark:text-slate-400">{{ 'GATE_EVENTS.AUTO_TASK_BY' | translate }}</dt><dd class="text-slate-500 dark:text-slate-400">{{ 'GATE_EVENTS.AUTO_TASK_NO_CHANGE' | translate }}</dd>
            }
          </dl>
        }
        @if (error()) {<p role="alert" class="px-2 pt-1 text-sm font-semibold text-red-700 dark:text-red-400">{{ error() }}</p>}
      </section>
    </div>
  `,
})
export class GateSettingsComponent {
  private readonly auth = inject(AuthService);
  private readonly sites = inject(SiteService);
  private readonly i18n = inject(LocalizationService);
  private readonly destroyRef = inject(DestroyRef);

  /** Auto Task and its last change, as the server has it. */
  readonly state = signal<AutoTaskState | null>(null);
  readonly on = computed(() => !!this.state()?.on);
  readonly when = fmtDateTime; // in the viewer's own time (the API sends UTC)
  /** The site's current value is known; until then nothing can be switched. */
  readonly ready = signal(false);
  readonly busy = signal(false);
  readonly error = signal('');

  constructor() {
    // The selected site's value; read again when another site is selected.
    effect((onCleanup) => {
      this.auth.selectedSiteId();
      const id = this.auth.getActiveSiteId();
      this.state.set(null);
      this.ready.set(false);
      this.error.set('');
      if (!id) return this.error.set(this.i18n.translate('GATE_EVENTS.AUTO_TASK_NO_SITE'));
      this.busy.set(true);
      const sub = this.sites.autoTask(id).subscribe({
        next: (state) => {
          this.busy.set(false);
          if (!state) return this.error.set(this.i18n.translate('GATE_EVENTS.AUTO_TASK_NO_SITE'));
          this.state.set(state);
          this.ready.set(true);
        },
        error: (err) => this.fail(err, 'GATE_EVENTS.AUTO_TASK_LOAD_FAILED'),
      });
      onCleanup(() => sub.unsubscribe());
    });
  }

  toggle(): void {
    const id = this.auth.getActiveSiteId();
    if (!id || this.busy() || !this.ready()) return;
    const next = !this.on();
    this.busy.set(true);
    this.error.set('');
    const by = this.auth.userName();
    const sent = (): AutoTaskState => ({ on: next, site: this.state()?.site ?? '', by, at: new Date().toISOString() });
    this.sites.setAutoTask(id, next, by, this.auth.getActiveClientId()).pipe(
      // Read back: what the server really saved. It is saved even when this read fails: then what was sent is shown.
      switchMap(() => this.sites.autoTask(id).pipe(catchError(() => of(sent())))),
      takeUntilDestroyed(this.destroyRef),
    ).subscribe({
      next: (state) => {
        if (this.auth.getActiveSiteId() !== id) return; // another site is shown now
        this.busy.set(false);
        this.state.set(state);
        if (state?.on !== next) this.error.set(this.i18n.translate('GATE_EVENTS.AUTO_TASK_SAVE_FAILED'));
      },
      error: (err) => this.auth.getActiveSiteId() === id && this.fail(err, 'GATE_EVENTS.AUTO_TASK_SAVE_FAILED'),
    });
  }
  private fail(err: any, key: string): void {
    this.busy.set(false);
    this.error.set(err?.message === 'SITE_NOT_FOUND' ? this.i18n.translate('GATE_EVENTS.AUTO_TASK_NO_SITE') : apiError(err, this.i18n.translate(key)));
  }
}
