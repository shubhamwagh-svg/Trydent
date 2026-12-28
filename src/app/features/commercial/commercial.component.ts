import { ChangeDetectionStrategy, Component } from '@angular/core';
import { ModulePlaceholderComponent } from '../../shared/components/module-placeholder/module-placeholder.component';

@Component({
  selector: 'app-commercial',
  standalone: true,
  imports: [ModulePlaceholderComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-module-placeholder
      title="Customer, Commercial & Partner Portal"
      description="Orders, inventory, shipments and customer collaboration."
      icon="commercial"
      routePath="/commercial"
    />
  `,
})
export class CommercialComponent {}
