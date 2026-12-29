import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';

interface TmsTab {
  readonly label: string;
  readonly route: string;
}

@Component({
  selector: 'app-transportation',
  standalone: true,
  imports: [RouterLink, RouterLinkActive, RouterOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    .tms-wrap {
      display: flex;
      flex-direction: column;
      gap: 14px;
    }

    .tms-subnav {
      display: flex;
      align-items: center;
      padding: 8px 12px;
      background: #ffffff;
      border: 1px solid var(--to-border);
      border-radius: 12px;
      box-shadow: 0 1px 2px rgba(15, 23, 42, 0.04);
      overflow-x: auto;
    }

    .tms-tabs {
      display: flex;
      align-items: center;
      flex-wrap: nowrap;
      gap: 4px;
    }

    .tms-tab {
      display: inline-flex;
      align-items: center;
      padding: 6px 11px;
      border-radius: 8px;
      font-size: 12px;
      font-weight: 600;
      color: #475569;
      text-decoration: none;
      white-space: nowrap;
      transition: background-color 140ms ease, color 140ms ease;

      &:hover {
        background: #f1f5f9;
        color: #0b1f3a;
      }

      &.is-active {
        background: #eff6ff;
        color: #1d63dc;
      }
    }
  `,
  template: `
    <div class="tms-wrap">
      <nav class="tms-subnav no-print" aria-label="Transportation / Prosper TMS navigation">
        <div class="tms-tabs">
          @for (tab of tabs; track tab.route) {
            <a [routerLink]="tab.route" routerLinkActive="is-active" class="tms-tab">
              {{ tab.label }}
            </a>
          }
        </div>
      </nav>

      <router-outlet />
    </div>
  `,
})
export class TransportationComponent {
  readonly tabs: readonly TmsTab[] = [
    { label: 'Dashboard', route: 'dashboard' },
    { label: 'Live Tracking', route: 'live-tracking' },
    { label: 'Trips', route: 'trips' },
    { label: 'Requests', route: 'transport-requests' },
    { label: 'Load Planning', route: 'load-planning' },
    { label: 'Vehicles', route: 'vehicles' },
    { label: 'Drivers', route: 'drivers' },
    { label: 'Trailers', route: 'trailers' },
    { label: 'Billing', route: 'billing' },
    { label: 'Reports', route: 'reports' },
    { label: 'ePOD', route: 'proof-of-delivery' },
    { label: 'Alerts', route: 'alerts' },
    { label: 'Audit', route: 'audit' },
  ];
}
