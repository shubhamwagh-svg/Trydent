import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { IconComponent } from '../../../../shared/components/icon/icon.component';
import { OperationalModuleData } from '../../models/dashboard.model';
import { ModuleVisualComponent } from '../module-visual/module-visual.component';

@Component({
  selector: 'app-module-card',
  standalone: true,
  imports: [RouterLink, IconComponent, ModuleVisualComponent],
  templateUrl: './module-card.component.html',
  styleUrl: './module-card.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ModuleCardComponent {
  readonly module = input.required<OperationalModuleData>();
}
