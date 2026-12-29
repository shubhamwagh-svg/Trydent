import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, of, map } from 'rxjs';
import {
  DashboardStats, SuperAdminDashboard, Vehicle, Shipment, Driver, Site,
  Tenant, Role, Permission, User, AuditLog,
  Trip, Container, Transporter,
  TripRequest, DocumentEpod, FreightInvoice, GpsDevice,
  TripLiveLocation, PlaceSuggestion, TransporterReportSummary
} from '../models/models';

@Injectable({ providedIn: 'root' })
export class DashboardService {
  private http = inject(HttpClient);
  getStats(): Observable<DashboardStats> {
    return this.http.get<DashboardStats>('/api/dashboard/stats');
  }
  getSuperAdminStats(): Observable<SuperAdminDashboard> {
    return this.http.get<SuperAdminDashboard>('/api/dashboard/super-admin');
  }
}

@Injectable({ providedIn: 'root' })
export class VehicleService {
  private http = inject(HttpClient);

  getAll(siteId?: string): Observable<Vehicle[]> {
    let params = new HttpParams();
    if (siteId) params = params.set('siteId', siteId);
    return this.http.get<Vehicle[]>('/api/vehicles', { params });
  }

  getById(id: string): Observable<Vehicle> {
    return this.http.get<Vehicle>(`/api/vehicles/${id}`);
  }

  create(data: Partial<Vehicle>): Observable<Vehicle> {
    return this.http.post<Vehicle>('/api/vehicles', data);
  }

  update(id: string, data: Partial<Vehicle>): Observable<void> {
    return this.http.put<void>(`/api/vehicles/${id}`, data);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`/api/vehicles/${id}`);
  }

  exportCsv(siteId?: string): Observable<Blob> {
    let params = new HttpParams();
    if (siteId) params = params.set('siteId', siteId);
    return this.http.get('/api/vehicles/export', { params, responseType: 'blob' });
  }
}

@Injectable({ providedIn: 'root' })
export class ShipmentService {
  private http = inject(HttpClient);

  getAll(siteId?: string): Observable<Shipment[]> {
    let params = new HttpParams();
    if (siteId) params = params.set('siteId', siteId);
    return this.http.get<Shipment[]>('/api/shipments', { params });
  }

  getById(id: string): Observable<Shipment> {
    return this.http.get<Shipment>(`/api/shipments/${id}`);
  }

  create(data: Partial<Shipment>): Observable<Shipment> {
    return this.http.post<Shipment>('/api/shipments', data);
  }

  update(id: string, data: Partial<Shipment>): Observable<void> {
    return this.http.put<void>(`/api/shipments/${id}`, data);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`/api/shipments/${id}`);
  }
}

@Injectable({ providedIn: 'root' })
export class DriverService {
  private http = inject(HttpClient);

  getAll(siteId?: string): Observable<Driver[]> {
    let params = new HttpParams();
    if (siteId) params = params.set('siteId', siteId);
    return this.http.get<Driver[]>('/api/drivers', { params });
  }

  getById(id: string): Observable<Driver> {
    return this.http.get<Driver>(`/api/drivers/${id}`);
  }

  create(data: Partial<Driver>): Observable<Driver> {
    return this.http.post<Driver>('/api/drivers', data);
  }

  update(id: string, data: Partial<Driver>): Observable<void> {
    return this.http.put<void>(`/api/drivers/${id}`, data);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`/api/drivers/${id}`);
  }
}

@Injectable({ providedIn: 'root' })
export class SiteService {
  private http = inject(HttpClient);

  getAll(tenantId?: string): Observable<Site[]> {
    let params = new HttpParams();
    if (tenantId) params = params.set('tenantId', tenantId);
    return this.http.get<Site[]>('/api/sites', { params });
  }

  getById(id: string): Observable<Site> {
    return this.http.get<Site>(`/api/sites/${id}`);
  }

  create(data: Partial<Site>): Observable<Site> {
    return this.http.post<Site>('/api/sites', data);
  }

  update(id: string, data: Partial<Site>): Observable<void> {
    return this.http.put<void>(`/api/sites/${id}`, data);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`/api/sites/${id}`);
  }
}

@Injectable({ providedIn: 'root' })
export class TenantService {
  private http = inject(HttpClient);

  getAll(): Observable<Tenant[]> {
    return this.http.get<Tenant[]>('/api/tenants');
  }

  getCurrent(): Observable<Tenant> {
    return this.http.get<Tenant>('/api/tenants/current');
  }

  getById(id: string): Observable<Tenant> {
    return this.http.get<Tenant>(`/api/tenants/${id}`);
  }

  create(data: any): Observable<Tenant> {
    return this.http.post<Tenant>('/api/tenants', data);
  }

  update(id: string, data: Partial<Tenant>): Observable<void> {
    return this.http.put<void>(`/api/tenants/${id}`, data);
  }

  updateCurrent(data: Partial<Tenant>): Observable<void> {
    return this.http.put<void>('/api/tenants/current', data);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`/api/tenants/${id}`);
  }
}

@Injectable({ providedIn: 'root' })
export class RoleService {
  private http = inject(HttpClient);

  getAll(tenantId?: string): Observable<Role[]> {
    let params = new HttpParams();
    if (tenantId) params = params.set('tenantId', tenantId);
    return this.http.get<Role[]>('/api/roles', { params });
  }

  getById(id: string): Observable<Role> {
    return this.http.get<Role>(`/api/roles/${id}`);
  }

  create(data: any): Observable<Role> {
    return this.http.post<Role>('/api/roles', data);
  }

  update(id: string, data: any): Observable<void> {
    return this.http.put<void>(`/api/roles/${id}`, data);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`/api/roles/${id}`);
  }
}

@Injectable({ providedIn: 'root' })
export class UserService {
  private http = inject(HttpClient);

  getAll(tenantId?: string, siteId?: string, allSites?: boolean): Observable<User[]> {
    let params = new HttpParams();
    if (tenantId) params = params.set('tenantId', tenantId);
    if (siteId) params = params.set('siteId', siteId);
    if (allSites !== undefined) params = params.set('allSites', allSites.toString());
    return this.http.get<User[]>('/api/users', { params });
  }

  getById(id: string): Observable<User> {
    return this.http.get<User>(`/api/users/${id}`);
  }

  create(data: any): Observable<User> {
    return this.http.post<User>('/api/users', data);
  }

  update(id: string, data: any): Observable<void> {
    return this.http.put<void>(`/api/users/${id}`, data);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`/api/users/${id}`);
  }
}

@Injectable({ providedIn: 'root' })
export class PermissionService {
  private http = inject(HttpClient);

  getAll(): Observable<Permission[]> {
    return this.http.get<Permission[]>('/api/permissions');
  }
}

@Injectable({ providedIn: 'root' })
export class AuditService {
  private http = inject(HttpClient);

  getAll(): Observable<AuditLog[]> {
    return this.http.get<AuditLog[]>('/api/audit');
  }
}

@Injectable({ providedIn: 'root' })
export class TripService {
  private http = inject(HttpClient);

  getAll(siteId?: string, sortBy?: string, sortOrder?: string, search?: string): Observable<Trip[]> {
    let params = new HttpParams();
    if (siteId) params = params.set('siteId', siteId);
    if (sortBy) params = params.set('sortBy', sortBy);
    if (sortOrder) params = params.set('sortOrder', sortOrder);
    if (search) params = params.set('search', search);
    return this.http.get<Trip[]>('/api/trips', { params });
  }

  getById(id: string): Observable<Trip> {
    return this.http.get<Trip>(`/api/trips/${id}`);
  }

  create(data: any): Observable<Trip> {
    return this.http.post<Trip>('/api/trips', data);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`/api/trips/${id}`);
  }

  getLiveLocation(tripNumber?: string): Observable<TripLiveLocation> {
    let params = new HttpParams();
    if (tripNumber) params = params.set('tripNumber', tripNumber);
    return this.http.get<TripLiveLocation>('/api/trips/live-location', { params });
  }

  getLiveAlerts(): Observable<any[]> {
    return this.http.get<any[]>('/api/trips/alerts');
  }

  searchPlaces(query: string = ''): Observable<PlaceSuggestion[]> {
    const params = new HttpParams().set('q', (query || '').trim());
    return this.http.get<any>('/api/trips/places-autocomplete', { params }).pipe(
      map(res => Array.isArray(res) ? res : (res?.value || []))
    );
  }
}

@Injectable({ providedIn: 'root' })
export class ContainerService {
  private http = inject(HttpClient);

  getAll(siteId?: string, sortBy?: string, sortOrder?: string, search?: string): Observable<Container[]> {
    let params = new HttpParams();
    if (siteId) params = params.set('siteId', siteId);
    if (sortBy) params = params.set('sortBy', sortBy);
    if (sortOrder) params = params.set('sortOrder', sortOrder);
    if (search) params = params.set('search', search);
    return this.http.get<Container[]>('/api/containers', { params });
  }

  getById(id: string): Observable<Container> {
    return this.http.get<Container>(`/api/containers/${id}`);
  }

  create(data: any): Observable<Container> {
    return this.http.post<Container>('/api/containers', data);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`/api/containers/${id}`);
  }
}

@Injectable({ providedIn: 'root' })
export class TransporterService {
  private http = inject(HttpClient);

  getAll(sortBy?: string, sortOrder?: string, search?: string): Observable<Transporter[]> {
    let params = new HttpParams();
    if (sortBy) params = params.set('sortBy', sortBy);
    if (sortOrder) params = params.set('sortOrder', sortOrder);
    if (search) params = params.set('search', search);
    return this.http.get<Transporter[]>('/api/transporters', { params });
  }

  getById(id: string): Observable<Transporter> {
    return this.http.get<Transporter>(`/api/transporters/${id}`);
  }

  create(data: any): Observable<Transporter> {
    return this.http.post<Transporter>('/api/transporters', data);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`/api/transporters/${id}`);
  }
}

@Injectable({ providedIn: 'root' })
export class TripRequestService {
  private http = inject(HttpClient);

  getAll(siteId?: string, status?: string): Observable<TripRequest[]> {
    let params = new HttpParams();
    if (siteId) params = params.set('siteId', siteId);
    if (status) params = params.set('status', status);
    return this.http.get<TripRequest[]>('/api/triprequests', { params });
  }

  getById(id: string): Observable<TripRequest> {
    return this.http.get<TripRequest>(`/api/triprequests/${id}`);
  }

  create(data: any): Observable<TripRequest> {
    return this.http.post<TripRequest>('/api/triprequests', data);
  }

  accept(id: string): Observable<any> {
    return this.http.post(`/api/triprequests/${id}/accept`, {});
  }

  decline(id: string): Observable<any> {
    return this.http.post(`/api/triprequests/${id}/decline`, {});
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`/api/triprequests/${id}`);
  }
}

@Injectable({ providedIn: 'root' })
export class DocumentEpodService {
  private http = inject(HttpClient);

  getAll(siteId?: string, docType?: string): Observable<DocumentEpod[]> {
    let params = new HttpParams();
    if (siteId) params = params.set('siteId', siteId);
    if (docType) params = params.set('docType', docType);
    return this.http.get<DocumentEpod[]>('/api/documents', { params });
  }

  getById(id: string): Observable<DocumentEpod> {
    return this.http.get<DocumentEpod>(`/api/documents/${id}`);
  }

  create(data: any): Observable<DocumentEpod> {
    return this.http.post<DocumentEpod>('/api/documents', data);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`/api/documents/${id}`);
  }
}

@Injectable({ providedIn: 'root' })
export class InvoiceService {
  private http = inject(HttpClient);

  getAll(status?: string): Observable<FreightInvoice[]> {
    let params = new HttpParams();
    if (status) params = params.set('status', status);
    return this.http.get<FreightInvoice[]>('/api/invoices', { params });
  }

  getById(id: string): Observable<FreightInvoice> {
    return this.http.get<FreightInvoice>(`/api/invoices/${id}`);
  }

  create(data: any): Observable<FreightInvoice> {
    return this.http.post<FreightInvoice>('/api/invoices', data);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`/api/invoices/${id}`);
  }
}

@Injectable({ providedIn: 'root' })
export class GpsDeviceService {
  private http = inject(HttpClient);

  getAll(vehicleId?: string, status?: string): Observable<GpsDevice[]> {
    let params = new HttpParams();
    if (vehicleId) params = params.set('vehicleId', vehicleId);
    if (status) params = params.set('status', status);
    return this.http.get<GpsDevice[]>('/api/gpsdevices', { params });
  }

  getById(id: string): Observable<GpsDevice> {
    return this.http.get<GpsDevice>(`/api/gpsdevices/${id}`);
  }

  create(data: any): Observable<GpsDevice> {
    return this.http.post<GpsDevice>('/api/gpsdevices', data);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`/api/gpsdevices/${id}`);
  }
}

@Injectable({ providedIn: 'root' })
export class BillingService {
  private http = inject(HttpClient);

  getMetrics(siteId?: string): Observable<{ configuredRatesCount: number; uninvoicedTripsCount: number; totalUnbilledAmount: number; invoicesGeneratedCount: number; paymentsReceived?: number }> {
    let params = new HttpParams();
    if (siteId) params = params.set('siteId', siteId);
    return this.http.get<any>('/api/billing/metrics', { params });
  }

  getRates(search?: string, siteId?: string): Observable<any[]> {
    let params = new HttpParams();
    if (search) params = params.set('search', search);
    if (siteId) params = params.set('siteId', siteId);
    return this.http.get<any[]>('/api/billing/rates', { params });
  }

  createRate(dto: any): Observable<any> {
    return this.http.post<any>('/api/billing/rates', dto);
  }

  deleteRate(id: string): Observable<void> {
    return this.http.delete<void>(`/api/billing/rates/${id}`);
  }

  getUninvoicedTrips(search?: string, status?: string, siteId?: string): Observable<any[]> {
    let params = new HttpParams();
    if (search) params = params.set('search', search);
    if (status && status !== 'all') params = params.set('status', status);
    if (siteId) params = params.set('siteId', siteId);
    return this.http.get<any[]>('/api/billing/uninvoiced-trips', { params });
  }




  generateInvoice(payload: any): Observable<any> {
    const body = Array.isArray(payload) ? { tripIds: payload } : payload;
    return this.http.post<any>('/api/billing/generate-invoice', body);
  }

  getInvoices(siteId?: string): Observable<any[]> {
    let params = new HttpParams();
    if (siteId) params = params.set('siteId', siteId);
    return this.http.get<any[]>('/api/billing/invoices', { params });
  }

  recordPayment(invoiceId: string, dto: { status?: string; paymentReference?: string; paymentMode?: string; paymentDate?: string; notes?: string }): Observable<any> {
    return this.http.put<any>(`/api/billing/invoices/${invoiceId}/payment`, dto);
  }

  updateInvoiceStatus(invoiceId: string, status: string): Observable<any> {
    return this.http.put<any>(`/api/billing/invoices/${invoiceId}/status`, { status });
  }

  createAdHocTrip(dto: any): Observable<any> {
    return this.http.post<any>('/api/billing/trips/ad-hoc', dto);
  }
}

@Injectable({ providedIn: 'root' })
export class ReportService {
  private http = inject(HttpClient);

  getTransporterSummary(dateRange: string = '30d', search?: string, siteId?: string): Observable<TransporterReportSummary> {
    let params = new HttpParams().set('dateRange', dateRange);
    if (search) params = params.set('search', search);
    if (siteId) params = params.set('siteId', siteId);
    return this.http.get<TransporterReportSummary>('/api/reports/transporter-summary', { params });
  }

  exportRegister(dateRange: string = '30d', siteId?: string): Observable<Blob> {
    let params = new HttpParams().set('dateRange', dateRange);
    if (siteId) params = params.set('siteId', siteId);
    return this.http.get('/api/reports/export-register', { params, responseType: 'blob' });
  }

  exportEpod(siteId?: string): Observable<Blob> {
    let params = new HttpParams();
    if (siteId) params = params.set('siteId', siteId);
    return this.http.get('/api/reports/export-epod', { params, responseType: 'blob' });
  }
}

@Injectable({ providedIn: 'root' })
export class MasterDataService {
  private http = inject(HttpClient);

  downloadTemplate(type: 'vehicles' | 'drivers' | 'gps' | 'profile', siteId?: string): Observable<Blob> {
    let params = new HttpParams().set('type', type);
    if (siteId) params = params.set('siteId', siteId);
    return this.http.get('/api/master-data/template', { params, responseType: 'blob' });
  }

  bulkUpload(type: 'vehicles' | 'drivers' | 'gps' | 'profile', csvContent: string, siteId?: string): Observable<any> {
    return this.http.post<any>('/api/master-data/bulk-upload', {
      type,
      csvContent,
      siteId: siteId || null
    });
  }
}

@Injectable({ providedIn: 'root' })
export class TrailerService {
  private http = inject(HttpClient);

  getAll(siteId?: string): Observable<any[]> {
    let params = new HttpParams();
    if (siteId) params = params.set('siteId', siteId);
    return this.http.get<any[]>('/api/trailers', { params });
  }

  create(payload: any): Observable<any> {
    return this.http.post<any>('/api/trailers', payload);
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`/api/trailers/${id}`);
  }
}
