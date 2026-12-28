import { ChangeDetectionStrategy, Component } from '@angular/core';
import { ModulePlaceholderComponent } from '../../shared/components/module-placeholder/module-placeholder.component';

@Component({
  selector: 'app-processing-packhouse',
  standalone: true,
  imports: [ModulePlaceholderComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-module-placeholder
      title="Processing & Packhouse"
      description="Grading, sorting, packing lines, and batch throughput operations."
      icon="processing"
      routePath="/processing-packhouse"
    />
  `,
})
export class ProcessingPackhouseComponent {}
