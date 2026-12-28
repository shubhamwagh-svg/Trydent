import { ChangeDetectionStrategy, Component } from '@angular/core';
import { ModulePlaceholderComponent } from '../../shared/components/module-placeholder/module-placeholder.component';

@Component({
  selector: 'app-quality-lab',
  standalone: true,
  imports: [ModulePlaceholderComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-module-placeholder
      title="Quality & Laboratory"
      description="Quality checks, lab testing and compliance."
      icon="quality"
      routePath="/quality-lab"
    />
  `,
})
export class QualityLabComponent {}
