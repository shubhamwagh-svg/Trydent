import { ChangeDetectionStrategy, Component } from '@angular/core';
import { ModulePlaceholderComponent } from '../../shared/components/module-placeholder/module-placeholder.component';

@Component({
  selector: 'app-gate-appointments',
  standalone: true,
  imports: [ModulePlaceholderComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-module-placeholder
      title="Smart Gate & Weighbridge"
      description="Vehicle check-in, weighing, security & automated entry."
      icon="gate"
      routePath="/gate-appointments"
    />
  `,
})
export class GateAppointmentsComponent {}
