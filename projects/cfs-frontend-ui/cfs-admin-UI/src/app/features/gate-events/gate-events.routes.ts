import { Routes } from '@angular/router';

const loadGateEvents = () => import('./gate-events.component').then((m) => m.GateEventsComponent);

/**
 * Gate Events (PN120 board M09). GateEventsLayoutComponent shows the main titles (All | Inbound | Outbound)
 * and each section's sub-options. Placeholder routes are replaced by real pages later (route data `when`).
 */
export const GATE_EVENTS_ROUTES: Routes = [
  // Manual Entry: add a gate-in / gate-out the gate missed (full page, no section tabs).
  { path: 'manual', loadComponent: () => import('./manual-entry/manual-entry.component').then((m) => m.ManualEntryComponent) },
  // Settings (gear): Auto Task on / off (full page, no section tabs).
  { path: 'settings', loadComponent: () => import('./gate-settings/gate-settings.component').then((m) => m.GateSettingsComponent) },
  {
    path: '',
    loadComponent: () => import('./gate-events-layout/gate-events-layout.component').then((m) => m.GateEventsLayoutComponent),
    children: [
      // All: every event, with the KPI cards.
      { path: '', loadComponent: loadGateEvents, data: { mode: 'all' } },

      // Inbound: board screens 2, 3, 4, 5, 6 (inbound events only).
      // Truck Queue (board screen 2): GateEventsComponent renders the Inbound Truck Queue in mode 'in'.
      { path: 'in', loadComponent: loadGateEvents, data: { mode: 'in' } },
      // Arrival Details (board screen 3): one inbound event; without a visit id, the latest arrival.
      // No Arrival Details tab: an event opens it from the list; without an event, the Truck Queue.
      { path: 'in/details', redirectTo: 'in' },
      { path: 'in/details/:visitId', loadComponent: loadGateEvents, data: { mode: 'in', detail: true } },
      // Appointments is removed; old links open the Truck Queue.
      { path: 'in/appointments', redirectTo: 'in' },
      // Exception Arrivals (board screen 5) and Review & Manual Correction (screen 6, inbound events).
      { path: 'in/exceptions', loadComponent: loadGateEvents, data: { mode: 'in', view: 'exceptions' } },
      // Review & Manual Correction is under the Review tab now (review/in/:visitId); old links still work.
      { path: 'in/review', redirectTo: 'review' },
      { path: 'in/review/:visitId', redirectTo: 'review/in/:visitId' },

      // Outbound: board screens 8, 9, 10, 6 (outbound events only).
      // Departure Requests (board screen 8): GateEventsComponent renders the Departure Request List in mode 'out'.
      { path: 'out', loadComponent: loadGateEvents, data: { mode: 'out' } },
      // Departure Validation (board screen 9): one outbound event; without a visit id, the latest departure.
      // No Departure Details tab: an event opens it from the list; without an event, the Departure Requests.
      { path: 'out/validation', redirectTo: 'out' },
      { path: 'out/validation/:visitId', loadComponent: loadGateEvents, data: { mode: 'out', detail: true } },
      // Outbound Exceptions (board screen 10) and Review & Manual Correction (screen 6, outbound events).
      { path: 'out/exceptions', loadComponent: loadGateEvents, data: { mode: 'out', view: 'exceptions' } },
      { path: 'out/review', redirectTo: 'review' },
      { path: 'out/review/:visitId', redirectTo: 'review/out/:visitId' },

      // Review: the All list with only the events whose status is Pending (in review).
      { path: 'review', loadComponent: loadGateEvents, data: { mode: 'all', reviewOnly: true } },
      // Review & Manual Correction (board screen 6) of one entry, inside the Review tab: Gate In or Gate Out.
      { path: 'review/in/:visitId', loadComponent: loadGateEvents, data: { mode: 'in', detail: true, view: 'review' } },
      { path: 'review/out/:visitId', loadComponent: loadGateEvents, data: { mode: 'out', detail: true, view: 'review' } },

      // Gate Pass: the gate passes list (GET /gate-passes), 30 per page.
      { path: 'passes', loadComponent: () => import('./gate-passes/gate-passes.component').then((m) => m.GatePassesComponent) },
    ],
  },
];
