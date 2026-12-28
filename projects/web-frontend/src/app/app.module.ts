import { NgModule } from '@angular/core';
import { BrowserModule } from '@angular/platform-browser';
import { HttpClientModule, HTTP_INTERCEPTORS } from '@angular/common/http';
import { FormsModule } from '@angular/forms';

import { AppRoutingModule } from './app-routing.module';
import { AppComponent } from './app.component';
import { AuthInterceptor } from './auth.interceptor';

import { DashboardComponent } from './components/dashboard/dashboard.component';
import { ProcessingComponent } from './components/processing/processing.component';
import { QualityComponent } from './components/quality/quality.component';
import { ColdChainComponent } from './components/cold-chain/cold-chain.component';
import { VisionAiComponent } from './components/vision-ai/vision-ai.component';
import { WmsAsnComponent } from './components/wms-asn/wms-asn.component';
import { WmsDnComponent } from './components/wms-dn/wms-dn.component';
import { WmsStockComponent } from './components/wms-stock/wms-stock.component';
import { WmsBinsComponent } from './components/wms-bins/wms-bins.component';
import { WmsOpsComponent } from './components/wms-ops/wms-ops.component';
import { WmsMastersComponent } from './components/wms-masters/wms-masters.component';
import { WmsInvoicesComponent } from './components/wms-invoices/wms-invoices.component';
import { ReportsComponent } from './components/reports/reports.component';

@NgModule({
  declarations: [
    AppComponent,
    DashboardComponent,
    ProcessingComponent,
    QualityComponent,
    ColdChainComponent,
    VisionAiComponent,
    WmsAsnComponent,
    WmsDnComponent,
    WmsStockComponent,
    WmsBinsComponent,
    WmsOpsComponent,
    WmsMastersComponent,
    WmsInvoicesComponent,
    ReportsComponent
  ],
  imports: [
    BrowserModule,
    AppRoutingModule,
    HttpClientModule,
    FormsModule
  ],
  providers: [
    { provide: HTTP_INTERCEPTORS, useClass: AuthInterceptor, multi: true }
  ],
  bootstrap: [AppComponent]
})
export class AppModule { }
