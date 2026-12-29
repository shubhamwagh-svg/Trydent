import { Routes } from '@angular/router';

/** Equipment module: Equipment Master, Sensor Master and Gate Master. */
export const EQUIPMENT_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'master' },
  { path: 'master', loadComponent: () => import('./equipment-pages.component').then((m) => m.EquipmentMasterPageComponent) },
  // Sensor Master: Gate Cameras and Reach Stacker Sensor Health, one address each
  { path: 'sensors', data: { view: 'gate' }, loadComponent: () => import('./sensor-master/sensor-master.component').then((m) => m.SensorMasterComponent) },
  { path: 'sensors/stackers', data: { view: 'stacker' }, loadComponent: () => import('./sensor-master/sensor-master.component').then((m) => m.SensorMasterComponent) },
  { path: 'gates', loadComponent: () => import('./equipment-pages.component').then((m) => m.GateMasterPageComponent) },
];
