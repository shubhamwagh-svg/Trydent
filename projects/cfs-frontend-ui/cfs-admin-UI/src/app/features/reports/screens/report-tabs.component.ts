import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

export interface ReportTab {
  id: string;
  /** Text as shown (already translated). */
  label: string;
  icon?: string;
}

/** Tabs inside a report, above its list (the look of Task Operations > Task List). No counts. */
@Component({
  selector: 'app-report-tabs',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: [
    `
      .tabs { display: flex; flex-wrap: wrap; gap: 8px; }
      button { display: inline-flex; align-items: center; gap: 6px; height: 38px; padding: 0 14px; border: 1px solid #cbd5e1; border-radius: 10px; background: #fff; color: #334155; font-size: 13px; font-weight: 700; cursor: pointer; }
      button.on { border-color: #1d4ed8; background: #1d4ed8; color: #fff; }
      .material-icons { font-size: 18px; }
      :host-context(.dark) button:not(.on) { border-color: #334155; background: #111a2e; color: #e2e8f0; }
    `,
  ],
  template: `
    <div class="tabs" role="tablist" [attr.aria-label]="label()">
      @for (t of tabs(); track t.id) {
        <button type="button" role="tab" [class.on]="active() === t.id" [attr.aria-selected]="active() === t.id" [attr.data-tab]="t.id || 'ALL'" (click)="picked.emit(t.id)">
          @if (t.icon) {<span class="material-icons" aria-hidden="true">{{ t.icon }}</span>}{{ t.label }}
        </button>
      }
    </div>
  `,
})
export class ReportTabsComponent {
  readonly tabs = input.required<ReportTab[]>();
  readonly active = input('');
  readonly label = input('');
  readonly picked = output<string>();
}
