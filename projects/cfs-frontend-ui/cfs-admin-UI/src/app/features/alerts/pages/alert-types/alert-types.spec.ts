import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { describe, expect, it } from 'vitest';
import { AlertTypesComponent, countByType } from './alert-types.component';
import { ALERTS_ROUTES } from '../../alerts.routes';

const BASE = 'https://api.smartyard.prosperinfotech.com/alerts/api';
const a = (id: string, code: string, status = 'OPEN') => ({ id, code, module: 'GATE_IN', level: 'HIGH', status, title: code, raisedAt: '2026-12-18T09:00:00Z' });

describe('Alerts > Alert Types', () => {
  it('counts alerts per type; open = not resolved', () => {
    expect(countByType([{ code: 'A', status: 'OPEN' }, { code: 'A', status: 'RESOLVED' }, { code: 'B', status: 'IN_PROGRESS' }] as any)).toEqual({ A: { total: 2, open: 1 }, B: { total: 1, open: 1 } });
  });

  it('with more than 1,000 alerts the server gives every type its exact total', () => {
    TestBed.configureTestingModule({ imports: [AlertTypesComponent], providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(AlertTypesComponent);
    f.detectChanges();
    http.expectOne((r) => r.url === `${BASE}/alerts/rules`).flush([]);
    http.expectOne((r) => r.url === `${BASE}/alerts/counts/by-code`).flush({}, { status: 404, statusText: 'Not Found' });
    http.expectOne((r) => r.params.get('pageSize') === '200').flush({ items: Array.from({ length: 200 }, (_, i) => a('ALT-' + i, 'NEW_SERVER_CODE')), totalCount: 5000 });
    const totals: Record<string, number> = { GATE_IN_CONTAINER_MISMATCH: 3800, NEW_SERVER_CODE: 1200 };
    const running: number[] = [];
    for (let open = http.match((r) => r.params.get('pageSize') === '1'); open.length; open = http.match((r) => r.params.get('pageSize') === '1')) {
      running.push(open.length);
      for (const r of open) r.flush({ items: [], totalCount: r.request.params.get('status') === 'RESOLVED' ? 200 : (totals[r.request.params.get('code')!] ?? 0) });
    }
    const c = f.componentInstance;
    expect(c.counting()).toBe(false);
    expect(c.count('GATE_IN_CONTAINER_MISMATCH')).toEqual({ total: 3800, open: 3600 });
    expect(c.count('NEW_SERVER_CODE')).toEqual({ total: 1200, open: 1000 });
    expect(c.allTotal()).toBe(5000);
    expect(Math.max(...running)).toBeLessThanOrEqual(6);
    http.expectNone((r) => r.params.get('pageSize') === '200'); // no more pages read
  });

  it('replaces the Inbox tab: /alerts/types; old Inbox links open it', () => {
    const at = (p: string) => ALERTS_ROUTES.find((r) => r.path === p)!;
    expect(at('types').loadComponent).toBeDefined();
    expect([at('inbox').redirectTo, at('notification-inbox').redirectTo]).toEqual(['types', 'types']);
  });

  it('lists every type by module with its counts, and a type opens its alerts (code filter on the server)', () => {
    TestBed.configureTestingModule({ imports: [AlertTypesComponent], providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(AlertTypesComponent);
    f.detectChanges();
    http.expectOne((r) => r.url === `${BASE}/alerts/rules`).flush([]);
    // Counts come from one fast aggregated call when the server supports GET /alerts/counts/by-code.
    http.expectOne((r) => r.url === `${BASE}/alerts/counts/by-code`).flush([
      { code: 'GATE_IN_CONTAINER_MISMATCH', total: 2, resolved: 1 },
      { code: 'NEW_SERVER_CODE', total: 1, resolved: 0 },
    ]);
    // The list on the right (all types first).
    http.expectOne((r) => r.url === `${BASE}/alerts` && r.params.get('pageSize') === '25' && !r.params.has('code')).flush({ items: [], totalCount: 0 });
    f.detectChanges();
    const c = f.componentInstance;
    expect(c.count('GATE_IN_CONTAINER_MISMATCH')).toEqual({ total: 2, open: 1 });
    expect(c.allTotal()).toBe(3);
    expect(c.groups()[0].label).toBe('Gate In');
    expect(c.groups().flatMap((g) => g.rules).some((r) => r.code === 'NEW_SERVER_CODE')).toBe(true); // a code no rule names
    expect((f.nativeElement as HTMLElement).querySelector('[data-alert-counts]')).toBeNull(); // no status cards here

    c.onlyRaised.set(true);
    expect(c.groups().flatMap((g) => g.rules).map((r) => r.code).sort()).toEqual(['GATE_IN_CONTAINER_MISMATCH', 'NEW_SERVER_CODE']);

    c.select('GATE_IN_CONTAINER_MISMATCH');
    f.detectChanges();
    const list = http.expectOne((r) => r.url === `${BASE}/alerts` && r.params.get('code') === 'GATE_IN_CONTAINER_MISMATCH');
    expect(list.request.params.get('page')).toBe('1');
    list.flush({ items: [a('ALT-1', 'GATE_IN_CONTAINER_MISMATCH')], totalCount: 1 });
    f.detectChanges();
    expect((f.nativeElement as HTMLElement).querySelector('[data-type-title]')!.textContent).toContain('Container no. mismatch');
    expect((f.nativeElement as HTMLElement).querySelectorAll('[data-alert-row]').length).toBe(1);
  });
});
