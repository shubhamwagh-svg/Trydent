import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { LayoutService } from '../../core/services/layout.service';
import { NavigationService } from '../../core/services/navigation.service';
import { IconComponent } from '../components/icon/icon.component';

@Component({
  selector: 'app-header',
  standalone: true,
  imports: [IconComponent],
  templateUrl: './header.component.html',
  styleUrl: './header.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class HeaderComponent {
  readonly layout = inject(LayoutService);
  readonly navigation = inject(NavigationService);

  onMenuClick(): void {
    this.layout.toggleMobileMenu();
  }
}
