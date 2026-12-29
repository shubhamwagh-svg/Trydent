import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive } from '@angular/router';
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
  private readonly router = inject(Router);

  readonly expandedGroups = signal<Record<string, boolean>>({ transportation: true });

  onToggleCollapse(): void {
    this.layout.toggleSidebar();
  }

  onNavItemClick(itemId?: string, hasChildren?: boolean, route?: string): void {
    if (hasChildren && itemId) {
      const isOpen = !!this.expandedGroups()[itemId];
      const onRoute = route ? this.router.url.startsWith(route) : false;
      this.expandedGroups.update((curr) => ({
        ...curr,
        [itemId]: onRoute ? !isOpen : true,
      }));
    }
    this.layout.closeMobileMenu();
  }

  onToggleGroup(itemId: string, event: Event): void {
    event.preventDefault();
    event.stopPropagation();
    this.expandedGroups.update((curr) => ({
      ...curr,
      [itemId]: !curr[itemId],
    }));
  }

  isGroupExpanded(itemId: string): boolean {
    return !!this.expandedGroups()[itemId];
  }
}
