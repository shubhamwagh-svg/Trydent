import { Routes } from '@angular/router';
import { MainLayoutComponent } from './layout/main-layout/main-layout.component';

export const routes: Routes = [
  {
    path: '',
    component: MainLayoutComponent,
    children: [
      {
        path: '',
        pathMatch: 'full',
        redirectTo: 'dashboard',
      },
      {
        path: 'dashboard',
        title: 'Dashboard — Trident One',
        data: { title: 'Dashboard', section: 'Operations' },
        loadComponent: () =>
          import('./features/dashboard/dashboard.component').then((m) => m.DashboardComponent),
      },
      {
        path: 'grower-procurement',
        title: 'Grower & Procurement — Trident One',
        data: { title: 'Grower & Procurement', section: 'Operations' },
        loadComponent: () =>
          import('./features/grower-procurement/grower-procurement.component').then(
            (m) => m.GrowerProcurementComponent,
          ),
      },
      {
        path: 'gate-appointments',
        title: 'Smart Gate & Weighbridge — Trident One',
        data: { title: 'Smart Gate & Weighbridge', section: 'Operations' },
        loadComponent: () =>
          import('./features/gate-appointments/gate-appointments.component').then(
            (m) => m.GateAppointmentsComponent,
          ),
      },
      {
        path: 'processing-packhouse',
        title: 'Processing & Packhouse — Trident One',
        data: { title: 'Processing & Packhouse', section: 'Operations' },
        loadComponent: () =>
          import('./features/processing-packhouse/processing-packhouse.component').then(
            (m) => m.ProcessingPackhouseComponent,
          ),
      },
      {
        path: 'quality-lab',
        title: 'Quality & Laboratory — Trident One',
        data: { title: 'Quality & Laboratory', section: 'Operations' },
        loadComponent: () =>
          import('./features/quality-lab/quality-lab.component').then(
            (m) => m.QualityLabComponent,
          ),
      },
      {
        path: 'warehouse-cold-chain',
        title: 'Cold Chain WMS — Trident One',
        data: { title: 'Cold Chain WMS', section: 'Operations' },
        loadComponent: () =>
          import('./features/warehouse-cold-chain/warehouse-cold-chain.component').then(
            (m) => m.WarehouseColdChainComponent,
          ),
      },
      {
        path: 'cfs-yard',
        title: 'YMS / CFS / Yard — Trident One',
        data: { title: 'YMS / CFS / Yard', section: 'Operations' },
        loadComponent: () =>
          import('./features/cfs-yard/cfs-yard.component').then((m) => m.CfsYardComponent),
      },
      {
        path: 'transportation',
        title: 'Transportation / Prosper TMS — Trident One',
        data: { title: 'Transportation / Prosper TMS', section: 'Operations' },
        loadComponent: () =>
          import('./features/transportation/transportation.component').then(
            (m) => m.TransportationComponent,
          ),
      },
      {
        path: 'commercial',
        title: 'Customer, Commercial & Partner Portal — Trident One',
        data: { title: 'Customer, Commercial & Partner Portal', section: 'Business' },
        loadComponent: () =>
          import('./features/commercial/commercial.component').then((m) => m.CommercialComponent),
      },
      {
        path: 'alerts-actions',
        title: 'Alerts & Actions — Trident One',
        data: { title: 'Alerts & Actions', section: 'Control' },
        loadComponent: () =>
          import('./features/alerts-actions/alerts-actions.component').then(
            (m) => m.AlertsActionsComponent,
          ),
      },
      {
        path: '**',
        title: 'Page Not Found — Trident One',
        data: { title: 'Not Found', section: 'System' },
        loadComponent: () =>
          import('./shared/components/not-found/not-found.component').then(
            (m) => m.NotFoundComponent,
          ),
      },
    ],
  },
];
