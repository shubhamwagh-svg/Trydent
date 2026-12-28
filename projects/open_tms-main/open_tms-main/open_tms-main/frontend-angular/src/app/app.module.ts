import { NgModule } from '@angular/core';
import { BrowserModule } from '@angular/platform-browser';
import { HttpClientModule } from '@angular/common/http';
import { FormsModule } from '@angular/forms';

import { AppRoutingModule } from './app-routing.module';
import { AppComponent } from './app.component';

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

// Mining ERP & Bilty Hub Components
import { BiltyManagementComponent } from './pages/bilty-management/bilty-management.component';
import { MiningOperationsComponent } from './pages/mining-operations/mining-operations.component';
import { MiningLiveTrackingComponent } from './pages/mining-live-tracking/mining-live-tracking.component';
import { FleetAssetsComponent } from './pages/fleet-assets/fleet-assets.component';
import { DriverManagementComponent } from './pages/driver-management/driver-management.component';

@NgModule({
  declarations: [
    AppComponent,
    LoginComponent,
    WorkflowComponent,
    DashboardComponent,
    OrdersComponent,
    ShipmentsComponent,
    ChallansComponent,
    CarrierBiddingComponent,
    GateEntryComponent,
    ReceivingAppointmentsComponent,
    ReceivingComponent,
    PutawayComponent,
    WavesComponent,
    PickingComponent,
    PackingComponent,
    LoadingComponent,
    QuotesComponent,
    InvoicesComponent,
    CarrierInvoicesComponent,
    PaymentsComponent,
    LocationsComponent,
    ZonesComponent,
    SettingsComponent,
    // Mining ERP & Bilty Declarations
    BiltyManagementComponent,
    MiningOperationsComponent,
    MiningLiveTrackingComponent,
    FleetAssetsComponent,
    DriverManagementComponent
  ],
  imports: [
    BrowserModule,
    AppRoutingModule,
    HttpClientModule,
    FormsModule
  ],
  providers: [],
  bootstrap: [AppComponent]
})
export class AppModule { }
