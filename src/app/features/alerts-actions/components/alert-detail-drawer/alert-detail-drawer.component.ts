import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { IconComponent } from '../../../../shared/components/icon/icon.component';
import { AlertRecord, AlertSeverity, AlertStatus } from '../../models/alerts.model';

@Component({
  selector: 'app-alert-detail-drawer',
  standalone: true,
  imports: [FormsModule, RouterLink, IconComponent],
  templateUrl: './alert-detail-drawer.component.html',
  styleUrl: './alert-detail-drawer.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AlertDetailDrawerComponent {
  readonly alert = input.required<AlertRecord>();
  readonly slaLabel = input<string>('');
  readonly slaBreached = input<boolean>(false);
  readonly close = output<void>();
  readonly statusChange = output<{ id: string; status: AlertStatus }>();
  readonly stepToggle = output<{ alertId: string; stepId: string }>();
  readonly noteChange = output<{ alertId: string; note: string }>();

  severityIcon(severity: AlertSeverity): 'alert-triangle' | 'shield-alert' | 'clock' | 'check-circle' {
    switch (severity) {
      case 'critical':
        return 'alert-triangle';
      case 'high':
        return 'shield-alert';
      case 'medium':
        return 'clock';
      case 'low':
        return 'check-circle';
    }
  }

  statusLabel(status: AlertStatus): string {
    if (status === 'in-progress') return 'In Progress';
    return status === 'open' ? 'Open' : 'Resolved';
  }
}
