import { ChangeDetectionStrategy, Component } from '@angular/core';
import { KpiCardComponent } from './components/kpi-card/kpi-card.component';
import { ModuleCardComponent } from './components/module-card/module-card.component';
import { DASHBOARD_KPIS, OPERATIONAL_MODULES } from './data/dashboard.data';

@Component({
  selector: 'app-dashboard',
  standalone: true,
  imports: [KpiCardComponent, ModuleCardComponent],
  templateUrl: './dashboard.component.html',
  styleUrl: './dashboard.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DashboardComponent {
  readonly kpis = DASHBOARD_KPIS;
  readonly modules = OPERATIONAL_MODULES;
}
