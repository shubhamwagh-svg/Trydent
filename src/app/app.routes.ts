import { Routes } from '@angular/router';
import { tmsAutoAuthGuard } from './features/transportation/tms/core/guards/guards';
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
          import('./features/grower-procurement/components/gp-shell/gp-shell.component').then(
            (m) => m.GpShellComponent,
          ),
        children: [
          { path: '', pathMatch: 'full', redirectTo: 'overview' },
          {
            path: 'overview',
            data: { title: 'Grower & Procurement', section: 'Overview' },
            loadComponent: () =>
              import('./features/grower-procurement/pages/overview/overview.component').then(
                (m) => m.GpOverviewComponent,
              ),
          },
          {
            path: 'growers',
            data: { title: 'Grower & Farm Master', section: 'Grower & Procurement' },
            loadComponent: () =>
              import('./features/grower-procurement/pages/growers/growers.component').then(
                (m) => m.GpGrowersComponent,
              ),
          },
          {
            path: 'harvest',
            data: { title: 'Harvest Planning', section: 'Grower & Procurement' },
            loadComponent: () =>
              import('./features/grower-procurement/pages/harvest/harvest.component').then(
                (m) => m.GpHarvestComponent,
              ),
          },
          {
            path: 'grn',
            data: { title: 'Inbound Receipt (GRN)', section: 'Grower & Procurement' },
            loadComponent: () =>
              import('./features/grower-procurement/pages/grn/grn.component').then(
                (m) => m.GpGrnComponent,
              ),
          },
          {
            path: 'qc-hold',
            data: { title: 'Quality & Hold Management', section: 'Grower & Procurement' },
            loadComponent: () =>
              import('./features/grower-procurement/pages/qc-hold/qc-hold.component').then(
                (m) => m.GpQcHoldComponent,
              ),
          },
          {
            path: 'settlement',
            data: { title: 'Grading & Settlement', section: 'Grower & Procurement' },
            loadComponent: () =>
              import('./features/grower-procurement/pages/settlement/settlement.component').then(
                (m) => m.GpSettlementComponent,
              ),
          },
          {
            path: 'packing',
            data: { title: 'Packing & Palletization', section: 'Grower & Procurement' },
            loadComponent: () =>
              import('./features/grower-procurement/pages/packing/packing.component').then(
                (m) => m.GpPackingComponent,
              ),
          },
          {
            path: 'reports',
            data: { title: 'Reports & Registers', section: 'Grower & Procurement' },
            loadComponent: () =>
              import('./features/grower-procurement/pages/reports/reports.component').then(
                (m) => m.GpReportsComponent,
              ),
          },
        ],
      },
      {
        path: 'gate-appointments',
        title: 'Smart Gate & Weighbridge — Trident One',
        data: { title: 'Smart Gate & Weighbridge', section: 'Operations' },
        loadComponent: () =>
          import('./features/gate-appointments/components/gate-shell/gate-shell.component').then(
            (m) => m.GateShellComponent,
          ),
        children: [
          { path: '', pathMatch: 'full', redirectTo: 'overview' },
          {
            path: 'overview',
            data: { title: 'Smart Gate & Weighbridge', section: 'Overview' },
            loadComponent: () =>
              import('./features/gate-appointments/pages/overview/gate-overview.component').then(
                (m) => m.GateOverviewComponent,
              ),
          },
          {
            path: 'gate',
            data: { title: 'Gate Entries & Passes', section: 'Smart Gate & Weighbridge' },
            loadComponent: () =>
              import('./features/gate-appointments/pages/gate-entries/gate-entries.component').then(
                (m) => m.GateEntriesComponent,
              ),
          },
          {
            path: 'weighbridge',
            data: { title: 'Weighbridge', section: 'Smart Gate & Weighbridge' },
            loadComponent: () =>
              import('./features/gate-appointments/pages/weighbridge/weighbridge.component').then(
                (m) => m.GateWeighbridgeComponent,
              ),
          },
          {
            path: 'reports',
            data: { title: 'Gate & Weighbridge Reports', section: 'Smart Gate & Weighbridge' },
            loadComponent: () =>
              import('./features/gate-appointments/pages/reports/gate-reports.component').then(
                (m) => m.GateReportsComponent,
              ),
          },
        ],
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
        canActivate: [tmsAutoAuthGuard],
        loadComponent: () =>
          import('./features/transportation/transportation.component').then(
            (m) => m.TransportationComponent,
          ),
        children: [
          { path: '', redirectTo: 'dashboard', pathMatch: 'full' },
          {
            path: 'dashboard',
            data: { title: 'Transportation Dashboard', section: 'Transportation / Prosper TMS' },
            loadComponent: () =>
              import('./features/transportation/tms/features/dashboard/dashboard.component').then(
                (m) => m.DashboardComponent,
              ),
          },
          {
            path: 'live-tracking',
            data: { title: 'Live GPS Tracking', section: 'Transportation / Prosper TMS' },
            loadComponent: () =>
              import('./features/transportation/tms/features/operations/extra-features.component').then(
                (m) => m.LiveTrackingComponent,
              ),
          },
          {
            path: 'trips',
            data: { title: 'Trips', section: 'Transportation / Prosper TMS' },
            loadComponent: () =>
              import('./features/transportation/tms/features/operations/extra-features.component').then(
                (m) => m.TripsComponent,
              ),
          },
          {
            path: 'transport-requests',
            data: { title: 'Transport Requests', section: 'Transportation / Prosper TMS' },
            loadComponent: () =>
              import('./features/transportation/tms/features/tms/tms-screens.component').then(
                (m) => m.TmsTransportRequestsComponent,
              ),
          },
          {
            path: 'load-planning',
            data: { title: 'Load Planning', section: 'Transportation / Prosper TMS' },
            loadComponent: () =>
              import('./features/transportation/tms/features/tms/tms-screens.component').then(
                (m) => m.TmsLoadPlanningComponent,
              ),
          },
          {
            path: 'vehicles',
            data: { title: 'Vehicles', section: 'Transportation / Prosper TMS' },
            loadComponent: () =>
              import('./features/transportation/tms/features/vehicles/vehicles.component').then(
                (m) => m.VehiclesComponent,
              ),
          },
          {
            path: 'drivers',
            data: { title: 'Drivers', section: 'Transportation / Prosper TMS' },
            loadComponent: () =>
              import('./features/transportation/tms/features/drivers/drivers.component').then(
                (m) => m.DriversComponent,
              ),
          },
          {
            path: 'trailers',
            data: { title: 'Trailers', section: 'Transportation / Prosper TMS' },
            loadComponent: () =>
              import('./features/transportation/tms/features/tms/tms-screens.component').then(
                (m) => m.TmsTrailersComponent,
              ),
          },
          {
            path: 'billing',
            data: { title: 'Freight Billing', section: 'Transportation / Prosper TMS' },
            loadComponent: () =>
              import('./features/transportation/tms/features/billing/billing.component').then(
                (m) => m.BillingComponent,
              ),
          },
          {
            path: 'reports',
            data: { title: 'TMS Reports', section: 'Transportation / Prosper TMS' },
            loadComponent: () =>
              import('./features/transportation/tms/features/reports/reports.component').then(
                (m) => m.ReportsComponent,
              ),
          },
          {
            path: 'proof-of-delivery',
            data: { title: 'Proof of Delivery (ePOD)', section: 'Transportation / Prosper TMS' },
            loadComponent: () =>
              import('./features/transportation/tms/features/operations/extra-features.component').then(
                (m) => m.DocumentsEpodComponent,
              ),
          },
          {
            path: 'alerts',
            data: { title: 'Transport Alerts', section: 'Transportation / Prosper TMS' },
            loadComponent: () =>
              import('./features/transportation/tms/features/operations/extra-features.component').then(
                (m) => m.NotificationsComponent,
              ),
          },
          {
            path: 'audit',
            data: { title: 'Audit Logs', section: 'Transportation / Prosper TMS' },
            loadComponent: () =>
              import('./features/transportation/tms/features/audit/audit.component').then(
                (m) => m.AuditComponent,
              ),
          },
        ],
      },
      {
        path: 'commercial',
        title: 'Customer, Commercial & Partner Portal — Trident One',
        data: { title: 'Customer, Commercial & Partner Portal', section: 'Business' },
        loadComponent: () =>
          import('./features/commercial/commercial.component').then((m) => m.CommercialComponent),
      },
      {
        path: 'smart-facility',
        title: 'Smart Facility & Workforce — Trident One',
        data: { title: 'Smart Facility & Workforce', section: 'Operations' },
        loadComponent: () =>
          import('./features/smart-facility/smart-facility.component').then(
            (m) => m.SmartFacilityComponent,
          ),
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
