import { ChangeDetectionStrategy, Component } from '@angular/core';
import { ModulePlaceholderComponent } from '../../shared/components/module-placeholder/module-placeholder.component';

@Component({
  selector: 'app-grower-procurement',
  standalone: true,
  imports: [ModulePlaceholderComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-module-placeholder
      title="Grower & Procurement"
      description="Farmer onboarding, procurement, intake & traceability."
      icon="sprout"
      routePath="/grower-procurement"
    />
  `,
})
export class GrowerProcurementComponent {}
