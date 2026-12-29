import { Routes } from '@angular/router';

export const ADMIN_ROUTES: Routes = [
  {
    path: '',
    loadComponent: () => import('./admin.component').then((m) => m.AdminComponent),
  },
  {
    // Equipment has its own module now; old links still open it.
    path: 'equipment',
    redirectTo: '/equipment/master',
  },
  {
    // Settings > Alert Triggers: which emails receive which alerts.
    path: 'alert-triggers',
    loadComponent: () => import('./alert-triggers/alert-triggers.component').then((m) => m.AlertTriggersComponent),
  },
  {
    path: 'sites',
    loadChildren: () => import('../sites/sites.routes').then((m) => m.SITES_ROUTES),
  },
  {
    path: 'users',
    loadChildren: () => import('../users/users.routes').then((m) => m.USERS_ROUTES),
  },
  {
    path: 'roles',
    loadChildren: () => import('../roles/roles.routes').then((m) => m.ROLES_ROUTES),
  },
];
