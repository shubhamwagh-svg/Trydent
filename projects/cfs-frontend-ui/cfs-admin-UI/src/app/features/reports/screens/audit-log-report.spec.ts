import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, provideRouter } from '@angular/router';
import { beforeEach, describe, expect, it } from 'vitest';
import { CATALOG_DOMAINS } from '../reports-demo.data';
import {
  AuditLogReportComponent,
  actionWords,
  alertActionRow,
  alertEmailRow,
  alertSettingsChangeRow,
  deviceStatusRow,
  gateEditRows,
  loginActivityRow,
  taskAuditRow,
  userRoleChangeRow,
} from './audit-log-report.component';

const make = (kind: string) => {
  TestBed.resetTestingModule();
  TestBed.configureTestingModule({
    imports: [AuditLogReportComponent],
    providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([]), { provide: ActivatedRoute, useValue: { snapshot: { routeConfig: { path: kind } } } }],
  });
  const f = TestBed.createComponent(AuditLogReportComponent);
  f.detectChanges();
  return { f, http: TestBed.inject(HttpTestingController) };
};

const waitDebounce = () => new Promise((r) => setTimeout(r, 180));

describe('System & Audit reports', () => {
  beforeEach(() => TestBed.resetTestingModule());

  it('System & Audit has a tab for every log the system keeps', () => {
    const d = CATALOG_DOMAINS.find((x) => x.id === 'audit')!;
    expect(d.reports.map((r) => r.key)).toEqual([
      'user-activity', 'user-role-changes', 'gate-edits', 'container-history', 'task-audit', 'alert-actions', 'alert-emails', 'alert-settings-changes', 'device-status',
    ]);
    expect(d.reports.every((r) => r.built)).toBe(true);
  });

  it('maps DTO rows accurately for every System & Audit tab', () => {
    expect(actionWords('LoginSucceeded')).toBe('Login Succeeded');
    expect(taskAuditRow({ id: 'a1', taskId: 'T-100', action: 'STATUS_CHANGED', details: 'Assigned → In Progress', performedBy: 'ravi', performedAt: '2026-12-22T05:00:00Z' }).cells.slice(1)).toEqual(['T-100', 'Status Changed', 'ravi', 'Assigned → In Progress']);
    expect(loginActivityRow({ id: 'l1', userName: 'asha', action: 'LOGIN_SUCCEEDED', ipAddress: '10.0.0.5', device: 'Chrome', details: 'OK', createdAt: '2026-12-22T05:00:00Z' }).cells.slice(1)).toEqual(['asha', 'Login Succeeded', 'Chrome', 'OK']);
    expect(userRoleChangeRow({ id: 'u1', performedBy: 'admin', action: 'ROLE_UPDATED', entityType: 'Role', entityName: 'Operator', details: 'Added tasks.view', createdAt: '2026-12-22T05:00:00Z' }).cells.slice(1)).toEqual(['admin', 'Role Updated', 'Role: Operator', 'Added tasks.view']);
    expect(gateEditRows({ id: 'g1', containerNumber: 'MSCU1', gate: 'Gate In', changes: '[{"Field":"ContainerNumber","OldValue":"MSCU0","NewValue":"MSCU1"}]', userName: 'ravi', updatedAt: '2026-12-22T05:00:00Z' })[0].cells.slice(1)).toEqual(['MSCU1', 'Gate In', 'Container Number', 'MSCU0', 'MSCU1', 'ravi']);
    expect(alertActionRow({ id: 'aa1', alertCode: 'ALT-1', action: 'ACKNOWLEDGED', fromStatus: 'OPEN', toStatus: 'ACKNOWLEDGED', performedBy: 'asha', details: 'Checked', performedAt: '2026-12-22T05:00:00Z' }).cells.slice(1)).toEqual(['ALT-1', 'Acknowledged', 'OPEN → ACKNOWLEDGED', 'asha', 'Checked']);
    expect(alertEmailRow({ id: 'ae1', alertCode: 'ALT-1', channel: 'email', recipient: 'ops@x.com', subject: 'Low OCR', status: 'SENT', error: '', sentAt: '2026-12-22T05:00:00Z' }).cells.slice(1)).toEqual(['ALT-1', 'EMAIL', 'ops@x.com', 'Low OCR', 'Sent', '—']);
    expect(alertSettingsChangeRow({ id: 'as1', module: 'GATE_IN', code: 'LOW_OCR', by: 'admin', changes: ['Enabled: false → true'], at: '2026-12-22T05:00:00Z' }).cells.slice(1)).toEqual(['Gate In', 'LOW_OCR', 'admin', 'Enabled: false → true']);
    expect(deviceStatusRow({ id: 'd1', deviceName: 'CAM-01', deviceType: 'CAMERA', status: 'OFFLINE', previousStatus: 'ONLINE', reason: 'Heartbeat lost', changedAt: '2026-12-22T05:00:00Z' }).cells.slice(1)).toEqual(['CAM-01', 'Camera', 'Offline', 'Online', 'Heartbeat lost']);
  });

  it('Task Audit loads GET /audit a page at a time, with the dates and the server total', async () => {
    const { f, http } = make('task-audit');
    await Promise.resolve();
    await new Promise((r) => setTimeout(r));
    const req = http.expectOne((q) => q.url.endsWith('/audit'));
    expect(req.request.params.get('entity')).toBe('task');
    expect(req.request.params.get('Page')).toBe('1');
    expect(req.request.params.get('PageSize')).toBe('25');
    expect(req.request.params.get('from')).toBeTruthy();
    req.flush({ items: [{ id: 'a1', taskId: 'T-100', action: 'TASK_CREATED', details: 'x', performedBy: 'ravi', performedAt: '2026-12-22T05:00:00Z' }], totalCount: 31 });
    f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelectorAll('[data-au-row]').length).toBe(1);
    expect(el.textContent).toContain('Task Created');
    expect(f.componentInstance.total()).toBe(31);
  });

  it('binds Login Activity, User & Role Changes, Gate Edits, Alert Actions, Alert Emails, Alert Settings Changes, and Device Status to their live APIs', async () => {
    const cases: { kind: string; path: string; paramCheck?: Record<string, string>; sample: any }[] = [
      { kind: 'user-activity', path: '/audit-logs', paramCheck: { category: 'login', page: '1', pageSize: '25' }, sample: { id: '1', userName: 'asha', action: 'LOGIN_SUCCEEDED', createdAt: '2026-12-22T05:00:00Z' } },
      { kind: 'user-role-changes', path: '/audit-logs', paramCheck: { category: 'users-roles', page: '1', pageSize: '25' }, sample: { id: '2', performedBy: 'admin', action: 'ROLE_UPDATED', createdAt: '2026-12-22T05:00:00Z' } },
      { kind: 'gate-edits', path: '/gate/visits/audits', paramCheck: { page: '1', pageSize: '25' }, sample: { id: '3', containerNumber: 'MSCU1234567', field: 'ContainerNumber', oldValue: 'A', newValue: 'B', userName: 'ravi', updatedAt: '2026-12-22T05:00:00Z' } },
      { kind: 'alert-actions', path: '/alerts/history', paramCheck: { page: '1', pageSize: '25' }, sample: { id: '4', alertCode: 'ALT-1', action: 'RESOLVED', performedBy: 'asha', performedAt: '2026-12-22T05:00:00Z' } },
      { kind: 'alert-emails', path: '/alerts/notifications/log', paramCheck: { page: '1', pageSize: '25' }, sample: { id: '5', alertCode: 'ALT-1', channel: 'EMAIL', recipient: 'ops@x.com', status: 'SENT', sentAt: '2026-12-22T05:00:00Z' } },
      { kind: 'alert-settings-changes', path: '/alerts/rules/history', paramCheck: { page: '1', pageSize: '50' }, sample: { id: '6', module: 'GATE_IN', code: 'LOW_OCR', by: 'admin', changes: ['Enabled: true'], at: '2026-12-22T05:00:00Z' } },
      { kind: 'device-status', path: '/devices/status-history', paramCheck: { page: '1', pageSize: '25' }, sample: { id: '7', deviceName: 'CAM-01', status: 'OFFLINE', changedAt: '2026-12-22T05:00:00Z' } },
    ];

    for (const tc of cases) {
      const { f, http } = make(tc.kind);
      await waitDebounce();
      const req = http.expectOne((q) => q.url.endsWith(tc.path));
      expect(req.request.params.get('from')).toBeTruthy();
      expect(req.request.params.get('to')).toBeTruthy();
      for (const [k, v] of Object.entries(tc.paramCheck ?? {})) {
        expect(req.request.params.get(k), `${tc.kind} param ${k}`).toBe(v);
      }
      req.flush({ items: [tc.sample], totalCount: 9 });
      f.detectChanges();
      const el = f.nativeElement as HTMLElement;
      expect(el.querySelectorAll('[data-au-row]').length, tc.kind).toBe(1);
      expect(f.componentInstance.total(), tc.kind).toBe(9);
      expect(el.querySelector('[data-au-waiting]'), tc.kind).toBeNull();
    }
  });

  it('Task Audit export reads every page 100 at a time (the most GET /audit gives)', async () => {
    const { f, http } = make('task-audit');
    await new Promise((r) => setTimeout(r, 0));
    http.match(() => true).forEach((q) => q.flush({ items: [], totalCount: 0 }));
    (URL as any).createObjectURL = () => 'blob:x';
    (URL as any).revokeObjectURL = () => undefined;
    f.componentInstance.export('csv');
    const row = (i: number) => ({ id: 'a' + i, taskId: 'T-' + i, action: 'TASK_CREATED', performedBy: 'ravi', performedAt: '2026-12-22T05:00:00Z' });
    const p1 = http.expectOne((q) => q.url.endsWith('/audit') && q.params.get('Page') === '1');
    expect(p1.request.params.get('PageSize')).toBe('100');
    p1.flush({ items: Array.from({ length: 100 }, (_, i) => row(i)), totalCount: 150 });
    const p2 = http.expectOne((q) => q.url.endsWith('/audit') && q.params.get('Page') === '2');
    expect(p2.request.params.get('PageSize')).toBe('100');
    p2.flush({ items: Array.from({ length: 50 }, (_, i) => row(100 + i)), totalCount: 150 });
    http.expectNone((q) => q.url.endsWith('/audit'));
    expect(f.componentInstance.exportError()).toBe('');
  });
});
