import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { HighRiskContainersService } from '../high-risk-containers.service';
import { HighRiskContainersComponent } from './high-risk-containers.component';

const BASE = 'https://api.smartyard.prosperinfotech.com/gate/api/v1/inventory/high-risk';

const makeDto = (over: Record<string, unknown> = {}) => ({
  id: 'hr-1',
  containerNo: 'MSCU1234567',
  category: 'Expensive Material',
  subject: 'Medical Equipment',
  emails: ['security@cfs.com', 'ops@cfs.com'],
  notes: 'Escort required',
  isActive: true,
  createdBy: 'Anushri',
  createdAt: '2026-12-23T10:00:00Z',
  updatedAt: '2026-12-23T10:00:00Z',
  logs: [
    {
      id: 'hrl-1',
      at: '2026-12-23T10:00:00Z',
      action: 'Added to High Risk',
      by: 'Anushri',
      eventType: null,
      details: 'Expensive Material (Medical Equipment)',
      mailSent: null,
    },
  ],
  ...over,
});

describe('High Risk Containers (API binding)', () => {
  beforeEach(() => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      imports: [HighRiskContainersComponent],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])],
    });
  });

  it('calls POST, PUT, DELETE, lookup, and logs endpoints cleanly', () => {
    const svc = TestBed.inject(HighRiskContainersService);
    const http = TestBed.inject(HttpTestingController);

    // 1. Create (POST)
    let created: any;
    svc
      .save({
        containerNo: 'mscu 1234567',
        category: 'Expensive Material',
        subject: 'Medical Equipment',
        emails: ['security@cfs.com', 'ops@cfs.com'],
        notes: 'Escort required',
      })
      .subscribe((r) => (created = r));
    const post = http.expectOne(BASE);
    expect(post.request.method).toBe('POST');
    expect(post.request.body.containerNo).toBe('MSCU1234567');
    post.flush(makeDto());

    expect(created.containerNo).toBe('MSCU1234567');
    expect(svc.isHighRisk('MSCU1234567')).toBe(true);
    expect(svc.counts()).toEqual({ total: 1, expensive: 1, customer: 0, recipients: 2 });

    // 2. Update (PUT)
    let updated: any;
    svc
      .save({
        containerNo: 'MSCU1234567',
        category: 'Specific Customer',
        subject: 'Acme Pharma',
        emails: ['vip@cfs.com'],
        notes: 'Notify manager',
      })
      .subscribe((r) => (updated = r));
    const put = http.expectOne(`${BASE}/MSCU1234567`);
    expect(put.request.method).toBe('PUT');
    put.flush(
      makeDto({
        category: 'Specific Customer',
        subject: 'Acme Pharma',
        emails: ['vip@cfs.com'],
        logs: [
          {
            id: 'hrl-2',
            at: '2026-12-23T11:00:00Z',
            action: 'Updated',
            by: 'Anushri',
            details: 'Expensive Material → Specific Customer',
          },
          ...makeDto().logs,
        ],
      }),
    );

    expect(updated.category).toBe('Specific Customer');
    expect(svc.counts()).toEqual({ total: 1, expensive: 0, customer: 1, recipients: 1 });

    // 3. Lookup (GET /lookup)
    svc.lookup().subscribe();
    const lk = http.expectOne(`${BASE}/lookup`);
    expect(lk.request.method).toBe('GET');
    lk.flush({ items: [{ containerNo: 'CMAU9876543', category: 'Specific Customer' }] });
    expect(svc.isHighRisk('CMAU9876543')).toBe(true);

    // 4. Container logs (GET /{containerNo}/logs)
    let logCount = 0;
    svc.getLogs('MSCU1234567').subscribe((r) => (logCount = r.totalCount));
    const lg = http.expectOne((r) => r.url === `${BASE}/MSCU1234567/logs`);
    expect(lg.request.method).toBe('GET');
    lg.flush({ items: makeDto().logs, page: 1, pageSize: 25, totalCount: 1 });
    expect(logCount).toBe(1);

    // 5. Delivery logs (GET /alerts/logs)
    let deliveryStatus = '';
    svc.getAlertDeliveryLogs({ containerNo: 'MSCU1234567' }).subscribe((r) => (deliveryStatus = r.items[0].status));
    const dl = http.expectOne((r) => r.url === `${BASE}/alerts/logs`);
    expect(dl.request.params.get('containerNo')).toBe('MSCU1234567');
    dl.flush({
      items: [{ logId: 'd-1', containerNo: 'MSCU1234567', eventType: 'GATE_OUT', eventAt: '2026-12-23T12:00:00Z', status: 'SENT', mailSent: true, recipients: [] }],
      page: 1,
      pageSize: 25,
      totalCount: 1,
    });
    expect(deliveryStatus).toBe('SENT');

    // 6. Delete (DELETE)
    svc.remove('MSCU1234567').subscribe();
    const del = http.expectOne(`${BASE}/MSCU1234567`);
    expect(del.request.method).toBe('DELETE');
    del.flush(null, { status: 204, statusText: 'No Content' });
    expect(svc.isHighRisk('MSCU1234567')).toBe(false);
    http.verify();
  });

  it('loads list from API, renders rows, and fetches both High Risk logs and movement audit logs in drawer', () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(HighRiskContainersComponent);
    f.detectChanges();

    const listReq = http.expectOne((r) => r.url === BASE);
    expect(listReq.request.method).toBe('GET');
    expect(listReq.request.params.get('page')).toBe('1');
    expect(listReq.request.params.get('pageSize')).toBe('10');
    listReq.flush({
      items: [makeDto({ containerNo: 'TGHU9999999', subject: 'Electronics', emails: ['alert@cfs.com'] })],
      page: 1,
      pageSize: 10,
      totalCount: 1,
      counts: { total: 1, expensive: 1, customer: 0, recipients: 1 },
    });
    f.detectChanges();

    const el = f.nativeElement as HTMLElement;
    expect(el.querySelectorAll('[data-hr-row]').length).toBe(1);
    expect(el.textContent).toContain('TGHU9999999');
    expect(el.textContent).toContain('alert@cfs.com');

    (el.querySelector('[data-hr-row]') as HTMLTableRowElement).click();
    f.detectChanges();

    const oneReq = http.expectOne(`${BASE}/TGHU9999999`);
    oneReq.flush(makeDto({ containerNo: 'TGHU9999999', subject: 'Electronics', emails: ['alert@cfs.com'] }));

    const auditReq = http.expectOne((q) => q.url.endsWith('/inventory/containers/TGHU9999999/audit'));
    auditReq.flush([{ at: '2026-12-23T06:00:00Z', action: 'YARD_DROP', text: 'Dropped at B-02-A-1', actor: 'RS-01' }]);
    f.detectChanges();

    const drawerText = el.querySelector('[data-hr-drawer]')?.textContent ?? '';
    expect(drawerText).toContain('Added to High Risk');
    expect(drawerText).toContain('Dropped at B-02-A-1');
    expect(drawerText).toContain('RS-01');
    expect(el.querySelector('[data-hr-inventory-link]')?.getAttribute('href')).toBe('/inventory/container/TGHU9999999');
    http.verify();
  });
});
