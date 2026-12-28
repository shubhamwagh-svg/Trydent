import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { TranslatePipe } from 'shared/pipes';
import { ALERT_MODULES, AlertSummary, moduleName } from '../../alerts.api';

/** All, then one tab per alert module, each with how many alerts the time range has (GET /alerts/summary byModule). */
@Component({
  selector: 'app-alert-module-tabs',
  standalone: true,
  imports: [TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="flex flex-wrap gap-2" role="tablist" [attr.aria-label]="'ALERTS.COL_MODULE' | translate" data-module-tabs>
      @for (t of tabs(); track t.id) {
        <button type="button" role="tab" [attr.aria-selected]="module() === t.id" [attr.data-module]="t.id || 'ALL'" (click)="picked.emit(t.id)"
          class="flex h-9 cursor-pointer items-center gap-2 rounded-lg border px-3 text-xs font-bold transition-colors"
          [class]="module() === t.id ? 'border-brand bg-brand text-white' : 'border-slate-200 bg-white text-slate-700 hover:border-brand dark:border-slate-700 dark:bg-[#111a2e] dark:text-slate-200'">
          {{ t.id ? t.name : ('COMMON.ALL' | translate) }}
          <span class="rounded-full px-1.5 text-[10.5px]" [class]="module() === t.id ? 'bg-white/20' : 'bg-slate-100 dark:bg-slate-800'">{{ t.count ?? '—' }}</span>
        </button>
      }
    </div>
  `,
})
export class AlertModuleTabsComponent {
  /** The open tab: '' = All. */
  public readonly module = input('');
  /** The time range's summary over all modules; null while unknown. */
  public readonly summary = input<AlertSummary | null>(null);
  public readonly picked = output<string>();

  public readonly tabs = computed(() => {
    const s = this.summary();
    return [
      { id: '', name: '', count: s ? s.open + s.acknowledged + s.inProgress + s.resolved : null },
      ...ALERT_MODULES.map((id) => ({ id, name: moduleName(id), count: s ? (s.byModule[id] ?? 0) : null })),
    ];
  });
}
