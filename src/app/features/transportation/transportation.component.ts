import { ChangeDetectionStrategy, Component } from '@angular/core';
import { ModulePlaceholderComponent } from '../../shared/components/module-placeholder/module-placeholder.component';

@Component({
  selector: 'app-transportation',
  standalone: true,
  imports: [ModulePlaceholderComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-module-placeholder
      title="Transportation / Prosper TMS"
      description="Fleet, trailer & container tracking with real-time visibility."
      icon="transportation"
      routePath="/transportation"
    />
  `,
})
export class TransportationComponent {}
