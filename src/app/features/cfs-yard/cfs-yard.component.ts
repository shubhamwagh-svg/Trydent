import { ChangeDetectionStrategy, Component } from '@angular/core';
import { ModulePlaceholderComponent } from '../../shared/components/module-placeholder/module-placeholder.component';

@Component({
  selector: 'app-cfs-yard',
  standalone: true,
  imports: [ModulePlaceholderComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-module-placeholder
      title="YMS / CFS / Yard"
      description="Yard visibility, container tracking and intelligent moves."
      icon="cfs"
      routePath="/cfs-yard"
    />
    <div class="cfs-portal-action">
      <a
        class="open-portal-btn"
        href="https://cfs.prosperinfotech.com/dashboard"
        target="_blank"
        rel="noopener noreferrer"
      >
        Open Prosper CFS Dashboard
      </a>
    </div>
  `,
  styles: `
    .cfs-portal-action {
      margin-top: 16px;
      display: flex;
      justify-content: flex-start;
    }

    .open-portal-btn {
      display: inline-flex;
      align-items: center;
      padding: 10px 18px;
      border-radius: 8px;
      background: #071d36;
      color: #ffffff;
      font-size: 13px;
      font-weight: 600;
      text-decoration: none;
      transition: background-color 150ms ease;

      &:hover {
        background: #0f2f54;
      }
    }
  `,
})
export class CfsYardComponent {}
