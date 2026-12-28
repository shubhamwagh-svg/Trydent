import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { LayoutService } from '../../core/services/layout.service';
import { NavigationService } from '../../core/services/navigation.service';
import { IconComponent } from '../components/icon/icon.component';

@Component({
  selector: 'app-sidebar',
  standalone: true,
  imports: [RouterLink, RouterLinkActive, IconComponent],
  templateUrl: './sidebar.component.html',
  styleUrl: './sidebar.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SidebarComponent {
  readonly layout = inject(LayoutService);
  readonly navigation = inject(NavigationService);

  onToggleCollapse(): void {
    this.layout.toggleSidebar();
  }

  onNavItemClick(): void {
    this.layout.closeMobileMenu();
  }
}
