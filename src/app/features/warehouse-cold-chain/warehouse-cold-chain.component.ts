import { ChangeDetectionStrategy, Component } from '@angular/core';
import { ModulePlaceholderComponent } from '../../shared/components/module-placeholder/module-placeholder.component';

@Component({
  selector: 'app-warehouse-cold-chain',
  standalone: true,
  imports: [ModulePlaceholderComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-module-placeholder
      title="Cold Chain WMS"
      description="Cold storage, inventory, temperature monitoring."
      icon="warehouse"
      routePath="/warehouse-cold-chain"
    />
  `,
})
export class WarehouseColdChainComponent {}
