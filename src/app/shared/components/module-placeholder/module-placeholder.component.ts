import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { NavIconName } from '../../../core/models/navigation.model';
import { IconComponent } from '../icon/icon.component';

@Component({
  selector: 'app-module-placeholder',
  standalone: true,
  imports: [IconComponent],
  templateUrl: './module-placeholder.component.html',
  styleUrl: './module-placeholder.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ModulePlaceholderComponent {
  readonly title = input.required<string>();
  readonly description = input.required<string>();
  readonly icon = input.required<NavIconName>();
  readonly routePath = input.required<string>();
}
