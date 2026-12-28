import { Injectable, signal } from '@angular/core';

const SIDEBAR_STORAGE_KEY = 'trident-one.sidebar.collapsed';

@Injectable({
  providedIn: 'root',
})
export class LayoutService {
  readonly isSidebarCollapsed = signal<boolean>(this.readInitialCollapsedState());
  readonly isMobileMenuOpen = signal<boolean>(false);

  toggleSidebar(): void {
    const next = !this.isSidebarCollapsed();
    this.isSidebarCollapsed.set(next);
    this.persistCollapsedState(next);
  }

  setSidebarCollapsed(collapsed: boolean): void {
    this.isSidebarCollapsed.set(collapsed);
    this.persistCollapsedState(collapsed);
  }

  toggleMobileMenu(): void {
    this.isMobileMenuOpen.update((open) => !open);
  }

  closeMobileMenu(): void {
    this.isMobileMenuOpen.set(false);
  }

  private readInitialCollapsedState(): boolean {
    try {
      return localStorage.getItem(SIDEBAR_STORAGE_KEY) === 'true';
    } catch {
      return false;
    }
  }

  private persistCollapsedState(collapsed: boolean): void {
    try {
      localStorage.setItem(SIDEBAR_STORAGE_KEY, String(collapsed));
    } catch {
      // Ignore storage access errors in restricted environments
    }
  }
}
