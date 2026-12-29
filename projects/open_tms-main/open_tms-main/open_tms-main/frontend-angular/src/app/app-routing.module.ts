import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';

import { LoginComponent } from './pages/login/login.component';
import { WorkflowComponent } from './pages/workflow/workflow.component';
import { DashboardComponent } from './pages/dashboard/dashboard.component';
import { OrdersComponent } from './pages/orders/orders.component';
import { ShipmentsComponent } from './pages/shipments/shipments.component';
import { ChallansComponent } from './pages/challans/challans.component';
import { CarrierBiddingComponent } from './pages/carrier-bidding/carrier-bidding.component';
import { GateEntryComponent } from './pages/gate-entry/gate-entry.component';
import { ReceivingAppointmentsComponent } from './pages/receiving-appointments/receiving-appointments.component';
import { ReceivingComponent } from './pages/receiving/receiving.component';
import { PutawayComponent } from './pages/putaway/putaway.component';
import { WavesComponent } from './pages/waves/waves.component';
import { PickingComponent } from './pages/picking/picking.component';
import { PackingComponent } from './pages/packing/packing.component';
import { LoadingComponent } from './pages/loading/loading.component';
import { QuotesComponent } from './pages/quotes/quotes.component';
import { InvoicesComponent } from './pages/invoices/invoices.component';
import { CarrierInvoicesComponent } from './pages/carrier-invoices/carrier-invoices.component';
import { PaymentsComponent } from './pages/payments/payments.component';
import { LocationsComponent } from './pages/locations/locations.component';
import { ZonesComponent } from './pages/zones/zones.component';
import { SettingsComponent } from './pages/settings/settings.component';

// Generic Multi-Industry TMS & Fleet Modules
import { BiltyManagementComponent } from './pages/bilty-management/bilty-management.component';
import { MiningLiveTrackingComponent } from './pages/mining-live-tracking/mining-live-tracking.component';
import { FleetAssetsComponent } from './pages/fleet-assets/fleet-assets.component';
import { DriverManagementComponent } from './pages/driver-management/driver-management.component';

const routes: Routes = [
  { path: '', redirectTo: 'login', pathMatch: 'full' },
  { path: 'login', component: LoginComponent },
  { path: 'dashboard', component: DashboardComponent },
  { path: 'indian-workflow', component: WorkflowComponent },

  // Transport Operations (TMS) & Indian Bilty
  { path: 'bilty-management', component: BiltyManagementComponent },
  { path: 'orders', component: OrdersComponent },
  { path: 'shipments', component: ShipmentsComponent },
  { path: 'challans', component: ChallansComponent },
  { path: 'carrier-bidding', component: CarrierBiddingComponent },

  // Telematics, Fleet & Drivers
  { path: 'live-tracking', component: MiningLiveTrackingComponent },
  { path: 'fleet-assets', component: FleetAssetsComponent },
  { path: 'drivers', component: DriverManagementComponent },

  // WMS & Yard Operations
  { path: 'wms/gate-entry', component: GateEntryComponent },
  { path: 'wms/receiving-appointments', component: ReceivingAppointmentsComponent },
  { path: 'wms/receiving', component: ReceivingComponent },
  { path: 'wms/putaway', component: PutawayComponent },
  { path: 'wms/waves', component: WavesComponent },
  { path: 'wms/picking', component: PickingComponent },
  { path: 'wms/packing', component: PackingComponent },
  { path: 'wms/loading', component: LoadingComponent },

  // Finance & GST
  { path: 'finance/quotes', component: QuotesComponent },
  { path: 'finance/invoices', component: InvoicesComponent },
  { path: 'finance/carrier-invoices', component: CarrierInvoicesComponent },
  { path: 'finance/payments', component: PaymentsComponent },

  // Admin
  { path: 'locations', component: LocationsComponent },
  { path: 'wms/zones', component: ZonesComponent },
  { path: 'settings', component: SettingsComponent },
  { path: '**', redirectTo: 'login' }
];

@NgModule({
  imports: [RouterModule.forRoot(routes)],
  exports: [RouterModule]
})
export class AppRoutingModule { }
