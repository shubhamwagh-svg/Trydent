import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';

@Injectable({
  providedIn: 'root'
})
export class TridentApiService {
  // Configurable base URL pointing to the .NET 8 Web API
  readonly apiBase = 'http://localhost:5000/api/trident';

  constructor(private http: HttpClient) {}

  // Control Tower Dashboard
  getDashboard(): Observable<any> {
    return this.http.get(`${this.apiBase}/dashboard`);
  }

  // Cold Chain & IoT
  getColdRooms(): Observable<any[]> {
    return this.http.get<any[]>(`${this.apiBase}/cold-chain/rooms`);
  }
  getTempReadings(roomCode?: string): Observable<any[]> {
    const q = roomCode ? `?roomCode=${encodeURIComponent(roomCode)}` : '';
    return this.http.get<any[]>(`${this.apiBase}/cold-chain/readings${q}`);
  }
  recordTempReading(payload: any): Observable<any> {
    return this.http.post(`${this.apiBase}/cold-chain/readings`, payload);
  }
  getAlerts(): Observable<any[]> {
    return this.http.get<any[]>(`${this.apiBase}/cold-chain/alerts`);
  }
  resolveAlert(id: number): Observable<any> {
    return this.http.post(`${this.apiBase}/cold-chain/alerts/${id}/resolve`, {});
  }
  getWarehouseFlow(): Observable<any[]> {
    return this.http.get<any[]>(`${this.apiBase}/cold-chain/flow`);
  }

  // Processing & Packhouse
  getProcessingOverview(): Observable<any> {
    return this.http.get(`${this.apiBase}/processing/overview`);
  }
  createIntakeBatch(payload: any): Observable<any> {
    return this.http.post(`${this.apiBase}/processing/intake`, payload);
  }
  advanceIntakeStage(id: number, grade?: string): Observable<any> {
    return this.http.post(`${this.apiBase}/processing/intake/${id}/advance`, grade ? JSON.stringify(grade) : null, {
      headers: { 'Content-Type': 'application/json' }
    });
  }

  // Quality & Laboratory
  getQualityOverview(): Observable<any> {
    return this.http.get(`${this.apiBase}/quality/overview`);
  }
  createInspection(payload: any): Observable<any> {
    return this.http.post(`${this.apiBase}/quality/inspections`, payload);
  }
  updateInspectionDecision(id: number, decision: string): Observable<any> {
    return this.http.post(`${this.apiBase}/quality/inspections/${id}/decision`, JSON.stringify(decision), {
      headers: { 'Content-Type': 'application/json' }
    });
  }
  createLabTest(payload: any): Observable<any> {
    return this.http.post(`${this.apiBase}/quality/lab-tests`, payload);
  }

  // Vision AI & Forklift
  getVisionAiOverview(): Observable<any> {
    return this.http.get(`${this.apiBase}/vision-ai/overview`);
  }
  createForkliftTask(payload: any): Observable<any> {
    return this.http.post(`${this.apiBase}/vision-ai/tasks`, payload);
  }
  advanceForkliftTask(id: number): Observable<any> {
    return this.http.post(`${this.apiBase}/vision-ai/tasks/${id}/advance`, {});
  }

  // Ported GreaterWMS Modules
  getAsns(): Observable<any[]> { return this.http.get<any[]>(`${this.apiBase}/wms/asn`); }
  createAsn(payload: any): Observable<any> { return this.http.post(`${this.apiBase}/wms/asn`, payload); }
  advanceAsn(id: number): Observable<any> { return this.http.post(`${this.apiBase}/wms/asn/${id}/advance`, {}); }

  getDns(): Observable<any[]> { return this.http.get<any[]>(`${this.apiBase}/wms/dn`); }
  createDn(payload: any): Observable<any> { return this.http.post(`${this.apiBase}/wms/dn`, payload); }
  advanceDn(id: number): Observable<any> { return this.http.post(`${this.apiBase}/wms/dn/${id}/advance`, {}); }

  getStock(): Observable<any[]> { return this.http.get<any[]>(`${this.apiBase}/wms/stock`); }
  getGoods(): Observable<any[]> { return this.http.get<any[]>(`${this.apiBase}/wms/goods`); }
  createGoods(payload: any): Observable<any> { return this.http.post(`${this.apiBase}/wms/goods`, payload); }

  getBins(): Observable<any[]> { return this.http.get<any[]>(`${this.apiBase}/wms/bins`); }
  createBin(payload: any): Observable<any> { return this.http.post(`${this.apiBase}/wms/bins`, payload); }

  getCycleCounts(): Observable<any[]> { return this.http.get<any[]>(`${this.apiBase}/wms/cycle-counts`); }
  reconcileCycleCount(id: number): Observable<any> { return this.http.post(`${this.apiBase}/wms/cycle-counts/${id}/reconcile`, {}); }

  getReturns(): Observable<any[]> { return this.http.get<any[]>(`${this.apiBase}/wms/returns`); }
  updateReturnStatus(id: number, status: string): Observable<any> {
    return this.http.post(`${this.apiBase}/wms/returns/${id}/status`, JSON.stringify(status), {
      headers: { 'Content-Type': 'application/json' }
    });
  }

  getMasters(): Observable<any> { return this.http.get(`${this.apiBase}/wms/masters`); }
  addSupplier(payload: any): Observable<any> { return this.http.post(`${this.apiBase}/wms/suppliers`, payload); }
  addCustomer(payload: any): Observable<any> { return this.http.post(`${this.apiBase}/wms/customers`, payload); }
  addDriver(payload: any): Observable<any> { return this.http.post(`${this.apiBase}/wms/drivers`, payload); }

  // Deep ERP Barcode Flow & Invoices
  getGateStickers(): Observable<any[]> { return this.http.get<any[]>(`${this.apiBase}/erp/gate-stickers`); }
  createGateSticker(payload: any): Observable<any> { return this.http.post(`${this.apiBase}/erp/gate-sticker`, payload); }
  mapGateToPallet(payload: any): Observable<any> { return this.http.post(`${this.apiBase}/erp/handheld-map`, payload); }
  forkliftCameraPutaway(payload: any): Observable<any> { return this.http.post(`${this.apiBase}/erp/forklift-putaway`, payload); }
  searchInventoryLocation(query: string): Observable<any[]> {
    return this.http.get<any[]>(`${this.apiBase}/erp/search-inventory?query=${encodeURIComponent(query || '')}`);
  }
  getInvoices(): Observable<any[]> { return this.http.get<any[]>(`${this.apiBase}/erp/invoices`); }
  generateOutboundInvoice(payload: any): Observable<any> { return this.http.post(`${this.apiBase}/erp/invoices/outbound`, payload); }
  getBarcodeTrail(): Observable<any[]> { return this.http.get<any[]>(`${this.apiBase}/erp/barcode-trail`); }

  // Bilty / LR (Lorry Receipt) & Weighbridge ERP
  getBilties(): Observable<any[]> { return this.http.get<any[]>(`${this.apiBase}/erp/bilty`); }
  createBilty(payload: any): Observable<any> { return this.http.post(`${this.apiBase}/erp/bilty`, payload); }
  getWeighbridge(): Observable<any[]> { return this.http.get<any[]>(`${this.apiBase}/erp/bilty/weighbridge`); }
  createWeighbridge(payload: any): Observable<any> { return this.http.post(`${this.apiBase}/erp/bilty/weighbridge`, payload); }

  // Indian GST & Export Tax Invoice Engine
  getGstInvoices(): Observable<any[]> { return this.http.get<any[]>(`${this.apiBase}/erp/gst-invoices`); }
  createGstInvoice(payload: any): Observable<any> { return this.http.post(`${this.apiBase}/erp/gst-invoices`, payload); }
  markGstInvoicePaid(id: number): Observable<any> { return this.http.post(`${this.apiBase}/erp/gst-invoices/${id}/mark-paid`, {}); }
}
