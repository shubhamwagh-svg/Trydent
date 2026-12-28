import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { describe, expect, it, beforeEach } from 'vitest';
import { AuthService } from 'core/services/auth/auth.service';
import { AlertTriggersComponent } from './alert-triggers.component';
import { groupByModule, mapRule, parseEmails } from './alert-triggers.api';

const raw = (code: string, module: string, recipients: string[] = []) => ({ code, module, title: code, level: 'HIGH', enabled: true, recipients });

describe('Alert Triggers helpers', () => {
  it('parseEmails trims, lower-cases, splits and drops duplicates; wrong ones come back as invalid', () => {
    expect(parseEmails(' A@x.com, bad; b@y.in a@x.com  a@b')).toEqual({ valid: ['a@x.com', 'b@y.in'], invalid: ['bad', 'a@b'] });
  });

  it('groupByModule follows the alerts doc order', () => {
    const g = groupByModule(['EIR', 'YARD', 'GATE_OUT', 'DEVICES', 'GATE_IN', 'EXPORT'].map((m) => mapRule(raw(m + '_1', m))));
    expect(g.map((x) => x.module)).toEqual(['GATE_IN', 'GATE_OUT', 'YARD', 'DEVICES', 'EIR', 'EXPORT']);
    expect(g[0].label).toBe('Gate In');
  });

  it('mapRule keeps only emails (role names are dropped) and reads PascalCase', () => {
    const r = mapRule({ Code: 'X', Module: 'YARD', Recipients: ['Site Admin', 'Ops@X.com'] });
    expect(r.recipients).toEqual(['ops@x.com']);
    expect(r.code).toBe('X');
  });
});

describe('AlertTriggersComponent', () => {
  let http: HttpTestingController;
  const GATE_A = 'GATE_IN_CONTAINER_MISMATCH';
  const GATE_B = 'GATE_IN_TRUCK_MISMATCH';
  const make = (admin = true, server: any[] | 'down' = [raw(GATE_A, 'GATE_IN', ['a@x.com'])], history: any[] | 'down' = 'down') => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({
      imports: [AlertTriggersComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        provideRouter([]),
        { provide: AuthService, useValue: { hasAdminAccess: () => admin, selectedSiteId: () => 'S1', userClaims: () => ({ name: 'Site Admin' }) } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(AlertTriggersComponent);
    const req = http.expectOne((r) => r.url.endsWith('/alerts/rules'));
    // Without includeFutureModules the gateway answers 404.
    expect(req.request.params.get('includeFutureModules')).toBe('false');
    if (server === 'down') {
      req.flush('no', { status: 404, statusText: 'Not Found' });
    } else {
      req.flush(server);
      const hReq = http.expectOne((r) => r.url.endsWith('/alerts/rules/history') && r.params.get('module') === 'GATE_IN');
      if (history === 'down') hReq.flush('no', { status: 404, statusText: 'Not Found' });
      else hReq.flush(history);
    }
    f.detectChanges();
    return f;
  };
  const rule = (c: AlertTriggersComponent, code: string) => c.rules().find((x) => x.code === code)!;
  beforeEach(() => {
    TestBed.resetTestingModule();
    localStorage.clear();
  });

  it('shows every alert of the alerts doc, by module, with the saved emails from the server', () => {
    const f = make();
    const c = f.componentInstance;
    expect(c.groups().map((g) => g.label).slice(0, 3)).toEqual(['Gate In', 'Gate Out', 'Tasks']);
    expect(c.rules().length).toBe(68);
    expect(c.groups().map((g) => g.label)).not.toContain('EIR');
    expect(c.rules().some((r) => ['SEAL_EXAM', 'EIR', 'LCL_WAREHOUSE', 'EXPORT', 'PORT_TRANSIT'].includes(r.module))).toBe(false);
    expect(f.nativeElement.textContent).not.toContain('Sent to roles');
    expect(rule(c, GATE_A).recipients).toEqual(['a@x.com']);
    expect((f.nativeElement.textContent as string)).toContain('1/7');
  });

  it('rows stay minimal: the "raised when" text and last update are in the ⓘ hover, not on the row', () => {
    const f = make();
    const el = f.nativeElement as HTMLElement;
    const r = rule(f.componentInstance, GATE_A);
    expect(el.textContent).not.toContain(r.raiseWhen);
    expect([...el.querySelectorAll('[title]')].some((n) => n.getAttribute('title') === f.componentInstance.details(r))).toBe(true);
  });

  it('adding an email and Save sends PUT with Code, Enabled and the full email list', () => {
    const c = make().componentInstance;
    const r = rule(c, GATE_B);
    c.setInput(r.code, 'Ops@X.com');
    c.addEmails(r);
    expect(c.dirty(r)).toBe(true);
    c.save(r);
    const req = http.expectOne((q) => q.method === 'PUT' && q.url.endsWith('/alerts/rules/' + GATE_B));
    expect(req.request.body).toEqual({ Code: GATE_B, Enabled: true, Recipients: ['ops@x.com'] });
    req.flush({ ...raw(GATE_B, 'GATE_IN', ['ops@x.com']), updatedBy: 'admin' });
    expect(rule(c, GATE_B).recipients).toEqual(['ops@x.com']);
    expect(c.dirty(rule(c, GATE_B))).toBe(false);
  });

  it('a wrong email is not added and shows a message; nothing is sent', () => {
    const c = make().componentInstance;
    const r = rule(c, GATE_B);
    c.setInput(r.code, 'abc');
    c.save(r);
    http.expectNone((q) => q.method === 'PUT');
    expect(c.messages()[r.code]?.kind).toBe('error');
  });

  it('a refused save keeps the change and says so', () => {
    const c = make().componentInstance;
    const r = rule(c, GATE_B);
    c.setInput(r.code, 'b@y.in');
    c.save(r);
    http.expectOne((q) => q.method === 'PUT').flush('no', { status: 403, statusText: 'Forbidden' });
    expect(c.dirty(r)).toBe(true);
    expect(c.messages()[r.code]?.text).toContain('permission');
  });

  it('Add to all saves only the module alerts that miss the email', () => {
    const c = make().componentInstance;
    c.bulkText.set('a@x.com');
    c.applyToModule();
    for (let i = 0; i < 6; i++) {
      const req = http.expectOne((q) => q.method === 'PUT');
      expect(req.request.url).not.toContain(GATE_A);
      req.flush(req.request.body);
    }
    http.expectNone((q) => q.method === 'PUT');
    expect(c.bulkMsg()?.kind).toBe('ok');
  });

  it('alerts service down: the doc alerts still show, a save is kept on this device and sent once it is live', () => {
    const f = make(true, 'down');
    const c = f.componentInstance;
    expect(c.connected()).toBe(false);
    expect(c.rules().length).toBe(68);
    const r = rule(c, GATE_B);
    c.setInput(r.code, 'gate@x.com');
    c.save(r);
    http.expectNone((q) => q.method === 'PUT');
    expect(rule(c, GATE_B).recipients).toEqual(['gate@x.com']);
    expect(rule(c, GATE_B).updatedBy).toBe('Site Admin');
    expect(JSON.parse(localStorage.getItem('cfs_alert_triggers:S1')!)[GATE_B].recipients).toEqual(['gate@x.com']);

    // Next visit, the service answers: the kept setting is shown and sent.
    const c2 = make(true, []).componentInstance;
    expect(rule(c2, GATE_B).recipients).toEqual(['gate@x.com']);
    const put = http.expectOne((q) => q.method === 'PUT');
    expect(put.request.body.Recipients).toEqual(['gate@x.com']);
    put.flush(put.request.body);
    expect(localStorage.getItem('cfs_alert_triggers:S1')).toBeNull();
  });

  it('without admin rights the page is read-only', () => {
    const el = make(false).nativeElement as HTMLElement;
    expect(el.querySelectorAll('li input').length).toBe(0);
    expect((el.querySelector('button[role=switch]') as HTMLButtonElement).disabled).toBe(true);
  });

  it('a save is written to the module Logs: who, what changed, when', () => {
    const f = make();
    const c = f.componentInstance;
    const r = rule(c, GATE_B);
    c.setInput(r.code, 'ops@x.com');
    c.save(r);
    http.expectOne((q) => q.method === 'PUT').flush({ ...raw(GATE_B, 'GATE_IN', ['ops@x.com']), updatedBy: 'Site Admin', updatedAt: '2026-12-18T09:00:00Z' });
    c.toggle(rule(c, GATE_B));
    c.save(rule(c, GATE_B));
    http.expectOne((q) => q.method === 'PUT').flush({ ...raw(GATE_B, 'GATE_IN', ['ops@x.com']), enabled: false, updatedBy: 'Site Admin', updatedAt: '2026-12-18T09:05:00Z' });
    f.detectChanges();
    const logs = c.moduleLogs().filter((l) => l.code === GATE_B);
    expect(logs.map((l) => l.changes)).toEqual([['turned off'], ['added ops@x.com']]);
    expect(logs[0].by).toBe('Site Admin');
    expect(f.nativeElement.textContent).toContain('added ops@x.com');
    expect(JSON.parse(localStorage.getItem('cfs_alert_trigger_logs:S1')!).length).toBe(2);
    c.selectModule('YARD');
    expect(c.moduleLogs()).toEqual([]);
  });

  it('Role-wise mail uses single bulk PUT /alerts/rules with NotifyRoles: true and refreshes history', () => {
    const f = make(true, [raw(GATE_A, 'GATE_IN', ['a@x.com'])], []);
    const c = f.componentInstance;
    const el = f.nativeElement as HTMLElement;
    expect(c.roleMail()).toBe(false);
    expect(el.textContent).toContain('All modules');
    (el.querySelector('[data-role-mail]') as HTMLButtonElement).click();

    const bulk = http.expectOne((q) => q.method === 'PUT' && q.url.endsWith('/alerts/rules'));
    expect(Array.isArray(bulk.request.body)).toBe(true);
    expect(bulk.request.body.length).toBe(c.rules().length);
    expect(bulk.request.body.every((x: any) => x.NotifyRoles === true)).toBe(true);
    expect(new Set(bulk.request.body.map((x: any) => c.rules().find((r) => r.code === x.Code)!.module)).size).toBe(c.groups().length);
    bulk.flush(bulk.request.body.map((x: any) => ({ code: x.Code, enabled: x.Enabled, recipients: x.Recipients, notifyRoles: true })));

    const hReq = http.expectOne((q) => q.method === 'GET' && q.url.endsWith('/alerts/rules/history') && q.params.get('module') === 'GATE_IN');
    hReq.flush([{ code: 'role-mail', module: '*', by: 'Site Admin', at: '2026-12-22T10:39:00+05:30', changes: ['Role-wise mail turned on'] }]);

    f.detectChanges();
    expect(c.roleMail()).toBe(true);
    expect(c.roleMailMsg()?.kind).toBe('ok');
    expect(c.moduleLogs()[0].changes).toEqual(['Role-wise mail turned on']);

    // Changing module fetches that module's server history while keeping the switch On.
    c.selectModule('YARD');
    http.expectOne((q) => q.method === 'GET' && q.url.endsWith('/alerts/rules/history') && q.params.get('module') === 'YARD').flush([
      { code: 'role-mail', module: '*', by: 'Site Admin', at: '2026-12-22T10:39:00+05:30', changes: ['Role-wise mail turned on'] },
    ]);
    f.detectChanges();
    expect(c.roleMail()).toBe(true);
    expect(el.textContent).toContain('All modules');
    expect(c.moduleLogs()[0].changes).toEqual(['Role-wise mail turned on']);
  });

  it('Role-wise mail falls back to per-alert PUT when bulk PUT /alerts/rules returns 404', () => {
    const f = make();
    const c = f.componentInstance;
    (f.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('[data-role-mail]')!.click();
    http.expectOne((q) => q.method === 'PUT' && q.url.endsWith('/alerts/rules')).flush('no', { status: 404, statusText: 'Not Found' });
    const total = c.rules().length;
    for (let i = 0; i < total; i++) {
      const req = http.expectOne((q) => q.method === 'PUT' && q.url.includes('/alerts/rules/'));
      expect(req.request.body.NotifyRoles).toBe(true);
      req.flush(null);
    }
    http.expectOne((q) => q.method === 'GET' && q.url.endsWith('/alerts/rules/history')).flush([]);
    expect(c.roleMail()).toBe(true);
  });

  it('loads server change history from GET /alerts/rules/history and refreshes after saving one rule', () => {
    const f = make(true, [{ ...raw(GATE_A, 'GATE_IN', ['ops@x.com']), notifyRoles: true }], [
      { code: GATE_A, module: 'GATE_IN', by: 'Admin User', at: '2026-12-22T10:39:00+05:30', changes: ['added ops@x.com', 'Role-wise mail turned on'] },
    ]);
    const c = f.componentInstance;
    expect(c.moduleLogs().length).toBe(1);
    expect(c.moduleLogs()[0]).toMatchObject({ code: GATE_A, by: 'Admin User', changes: ['added ops@x.com', 'Role-wise mail turned on'] });
    expect((f.nativeElement as HTMLElement).textContent).toContain('Admin User');

    const r = rule(c, GATE_A);
    c.toggle(r);
    c.save(r);
    const put = http.expectOne((q) => q.method === 'PUT' && q.url.endsWith('/alerts/rules/' + GATE_A));
    expect(put.request.body).toEqual({ Code: GATE_A, Enabled: false, Recipients: ['ops@x.com'], NotifyRoles: true });
    put.flush({ ...raw(GATE_A, 'GATE_IN', ['ops@x.com']), enabled: false, notifyRoles: true });

    const refresh = http.expectOne((q) => q.method === 'GET' && q.url.endsWith('/alerts/rules/history') && q.params.get('module') === 'GATE_IN');
    refresh.flush([
      { code: GATE_A, module: 'GATE_IN', by: 'Admin User', at: '2026-12-22T10:42:00+05:30', changes: ['turned off'] },
    ]);
    expect(c.moduleLogs()[0].changes).toEqual(['turned off']);
  });

  it('Role-wise mail from the server (notifyRoles) wins over this device (both true and false)', () => {
    localStorage.setItem('cfs_alert_role_mail:S1', 'false');
    const c = make(true, [{ ...raw(GATE_A, 'GATE_IN'), notifyRoles: true }]).componentInstance;
    expect(c.roleMail()).toBe(true);
    // A single alert save keeps sending its NotifyRoles.
    const r = rule(c, GATE_A);
    c.toggle(r);
    c.save(rule(c, GATE_A));
    expect(http.expectOne((q) => q.method === 'PUT').request.body.NotifyRoles).toBe(true);

    localStorage.setItem('cfs_alert_role_mail:S1', 'true');
    const c2 = make(true, [{ ...raw(GATE_A, 'GATE_IN'), notifyRoles: false }]).componentInstance;
    expect(c2.roleMail()).toBe(false);
  });

  it('priority shows in colour: Critical red, High orange, Medium amber', () => {
    const c = make().componentInstance;
    expect(c.levelPill('CRITICAL')).toContain('bg-rose-600');
    expect(c.levelPill('High')).toContain('bg-orange-500');
    expect(c.levelPill('MEDIUM')).toContain('bg-amber-400');
  });
});
