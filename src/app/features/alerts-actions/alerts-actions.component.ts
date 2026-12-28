import { ChangeDetectionStrategy, Component } from '@angular/core';
import { ModulePlaceholderComponent } from '../../shared/components/module-placeholder/module-placeholder.component';

@Component({
  selector: 'app-alerts-actions',
  standalone: true,
  imports: [ModulePlaceholderComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-module-placeholder
      title="Alerts & Actions"
      description="Operational exceptions, SLA escalations, and action tracking."
      icon="alerts"
      routePath="/alerts-actions"
    />
  `,
})
export class AlertsActionsComponent {}
