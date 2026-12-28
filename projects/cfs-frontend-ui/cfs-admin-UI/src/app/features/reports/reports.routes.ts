import { Route, Routes } from '@angular/router';
import { builtCount, CATALOG_DOMAINS, MOVED_REPORTS } from './reports-demo.data';

/** Report screens by key. A domain's tabs point at these; the screen lives at /reports/<domain>/<key>. */
const SCREENS: Record<string, NonNullable<Route['loadComponent']>> = {
  executive: () => import('./screens/executive.component').then((m) => m.ExecutiveComponent),
  'gate-operations': () => import('./reports.component').then((m) => m.ReportsComponent),
  'yard-utilization': () => import('./screens/yard-utilization.component').then((m) => m.YardUtilizationComponent),
  'location-list': () => import('./screens/location-list.component').then((m) => m.LocationListComponent),
  'movement-trend': () => import('./screens/movement-trend.component').then((m) => m.MovementTrendComponent),
  'task-list': () => import('./screens/task-operations.component').then((m) => m.TaskOperationsComponent),
  'equipment-register': () => import('./screens/equipment-register.component').then((m) => m.EquipmentRegisterComponent),
  'gate-master': () => import('./screens/gate-master-report.component').then((m) => m.GateMasterReportComponent),
  'sensor-master': () => import('./screens/sensor-master-report.component').then((m) => m.SensorMasterReportComponent),
  'gate-pass-list': () => import('./screens/gate-pass-list.component').then((m) => m.GatePassListComponent),
  'gate-passes': () => import('./screens/gate-passes-report.component').then((m) => m.GatePassesReportComponent),
  'dwell-aging': () => import('./screens/dwell-aging.component').then((m) => m.DwellAgingComponent),
  'customs-cha': () => import('./screens/customs-cha.component').then((m) => m.CustomsChaComponent),
  alerts: () => import('./screens/alerts-report.component').then((m) => m.AlertsReportComponent),
  'gate-exceptions': () => import('./screens/gate-exceptions-report.component').then((m) => m.GateExceptionsReportComponent),
  'task-exceptions': () => import('./screens/task-exceptions-report.component').then((m) => m.TaskExceptionsReportComponent),
  'container-history': () => import('./screens/container-history-report.component').then((m) => m.ContainerHistoryReportComponent),
  // System & Audit: one screen, the tab picks the log.
  ...Object.fromEntries(
    ['user-activity', 'user-role-changes', 'gate-edits', 'task-audit', 'alert-actions', 'alert-emails', 'alert-settings-changes', 'device-status'].map((k) => [
      k,
      () => import('./screens/audit-log-report.component').then((m) => m.AuditLogReportComponent),
    ]),
  ),
};

const domainRoutes: Routes = CATALOG_DOMAINS.map((d) => {
  const built = d.reports.filter((r) => r.built);
  const moved = Object.entries(MOVED_REPORTS).filter(([from]) => from.startsWith(`${d.id}/`));
  return {
    path: d.id,
    data: { domain: d.id },
    loadComponent: () => import('./screens/domain-shell.component').then((m) => m.DomainShellComponent),
    children: builtCount(d)
      ? [{ path: '', pathMatch: 'full', redirectTo: built[0].key }, ...built.map((r) => ({ path: r.key, loadComponent: SCREENS[r.module ? 'alerts' : r.key], ...(r.module ? { data: { module: r.module, title: r.key } } : {}) })), ...moved.map(([from, to]) => ({ path: from.split('/')[1], redirectTo: `/reports/${to}` }))]
      : [],
  };
});

/** /reports is the Report Catalog; each domain opens its own tabbed page. Builder and Scheduled are standalone tools. */
export const REPORTS_ROUTES: Routes = [
  { path: '', loadComponent: () => import('./screens/catalog.component').then((m) => m.CatalogComponent) },
  { path: 'builder', loadComponent: () => import('./screens/builder.component').then((m) => m.BuilderComponent) },
  { path: 'scheduled', loadComponent: () => import('./screens/scheduled.component').then((m) => m.ScheduledComponent) },
  ...domainRoutes,
  { path: '**', redirectTo: '' },
];
