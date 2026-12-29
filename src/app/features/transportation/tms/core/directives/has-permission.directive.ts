import { Directive, Input, TemplateRef, ViewContainerRef, effect, inject } from '@angular/core';
import { AuthService } from '../services/auth.service';

@Directive({
  selector: '[hasPermission]',
  standalone: true
})
export class HasPermissionDirective {
  private authService = inject(AuthService);
  private templateRef = inject(TemplateRef<any>);
  private viewContainer = inject(ViewContainerRef);

  private requiredPermission = '';
  private isVisible = false;

  constructor() {
    // Re-evaluate when permissions signal changes
    effect(() => {
      this.authService.currentUser();
      this.updateView();
    });
  }

  @Input()
  set hasPermission(val: string | [string, string]) {
    if (Array.isArray(val)) {
      this.requiredPermission = `${val[0]}.${val[1]}`;
    } else {
      this.requiredPermission = val;
    }
    this.updateView();
  }

  private updateView(): void {
    if (!this.requiredPermission) {
      if (!this.isVisible) {
        this.viewContainer.createEmbeddedView(this.templateRef);
        this.isVisible = true;
      }
      return;
    }

    const parts = this.requiredPermission.split('.');
    const module = parts[0];
    const action = parts[1] || 'View';

    const hasAccess = this.authService.hasPermission(module, action);

    if (hasAccess && !this.isVisible) {
      this.viewContainer.createEmbeddedView(this.templateRef);
      this.isVisible = true;
    } else if (!hasAccess && this.isVisible) {
      this.viewContainer.clear();
      this.isVisible = false;
    }
  }
}
