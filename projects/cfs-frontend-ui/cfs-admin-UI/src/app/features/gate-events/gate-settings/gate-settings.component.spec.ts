import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from 'core/services/auth/auth.service';
import { fmtDateTime } from 'shared/types/inventory/inventory-view';
import { GateSettingsComponent } from './gate-settings.component';

const SITE = {
  id: 'S-1', clientId: 'c-1', clientName: 'Acme', name: 'Mundra', code: 'MUN', address: 'Port Road', latitude: 22.8, longitude: 69.7, status: 'Active',
  timeZone: 'IST', defaultContainerCapacity: 500, gateOperationEnabled: true, notificationsEnabled: false, locationsCount: 3, locations: [], autoTask: false,
};

const audit = (f: { nativeElement: HTMLElement }) => [...f.nativeElement.querySelectorAll('[data-audit] dd')].map((d) => d.textContent!.trim());

describe('Gate Events > Settings: Auto Task', () => {
  function setup() {
    sessionStorage.clear();
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([])] });
    const auth = TestBed.inject(AuthService);
    auth.selectedSiteId.set('s-1');
    auth.selectedClientId.set('c-1');
    auth.profileName.set('Asha');
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(GateSettingsComponent);
    f.detectChanges();
    const sw = (f.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('[role=switch]')!;
    const list = (items: object[]) => { http.expectOne((r) => r.method === 'GET' && r.url.endsWith('/sites')).flush({ items, total: items.length }); f.detectChanges(); };
    const put = () => http.expectOne((r) => r.method === 'PUT' && r.url.endsWith('/sites/s-1'));
    return { f, sw, http, list, put };
  }

  it('sends Auto Task, who and when, and every other site field as the server has it now', () => {
    const { f, sw, list, put } = setup();
    expect(sw.disabled).toBe(true); // value not known yet
    list([SITE]);
    expect([sw.disabled, sw.getAttribute('aria-checked')]).toEqual([false, 'false']);
    sw.click();
    list([{ ...SITE, address: 'New Road' }]); // changed by someone else meanwhile
    const req = put();
    const { AutoTaskUpdatedTime, ...body } = req.request.body;
    expect(body).toEqual({
      ClientId: 'c-1', Name: 'Mundra', Code: 'MUN', Address: 'New Road', Latitude: 22.8, Longitude: 69.7, Status: 'Active', TimeZone: 'IST',
      DefaultContainerCapacity: 500, GateOperationEnabled: true, NotificationsEnabled: false, AutoTask: true, AutoTaskUpdatedBy: 'Asha',
    });
    expect(Math.abs(Date.parse(AutoTaskUpdatedTime) - Date.now())).toBeLessThan(5000);
    expect(sw.getAttribute('aria-checked')).toBe('false');
    req.flush(null);
    f.detectChanges();
    expect(sw.getAttribute('aria-checked')).toBe('false'); // not before the server shows it saved
    list([{ ...SITE, autoTask: 'on', autoTaskUpdatedBy: 'Asha', autoTaskUpdatedTime: AutoTaskUpdatedTime }]);
    expect([sw.disabled, sw.getAttribute('aria-checked')]).toEqual([false, 'true']);
    expect(audit(f)).toEqual(['Mundra', 'On', 'Asha', fmtDateTime(AutoTaskUpdatedTime)]);
  });

  it('shows the last change under the switch, or that there is none', () => {
    const a = setup();
    a.list([{ ...SITE, autoTask: 'off', autoTaskUpdatedBy: 'Abhay Mohite', autoTaskUpdatedTime: '2026-12-16T11:14:22.756+00:00' }]);
    expect(audit(a.f)).toEqual(['Mundra', 'Off', 'Abhay Mohite', fmtDateTime('2026-12-16T11:14:22.756+00:00')]);
    TestBed.resetTestingModule();
    const b = setup();
    b.list([{ ...SITE, autoTask: 'off', autoTaskUpdatedBy: null, autoTaskUpdatedTime: null }]);
    expect(audit(b.f)).toEqual(['Mundra', 'Off', 'No change recorded yet']);
  });

  it('saved, but reading it back fails: shown as saved', () => {
    const { f, sw, http, list, put } = setup();
    list([SITE]);
    sw.click();
    list([SITE]);
    put().flush(null);
    http.expectOne((r) => r.method === 'GET').flush('', { status: 500, statusText: 'x' });
    f.detectChanges();
    expect(audit(f).slice(0, 3)).toEqual(['Mundra', 'On', 'Asha']);
    expect(f.nativeElement.querySelector('[role=alert]')).toBeNull();
  });

  it('a save the server did not keep is not shown as done', () => {
    const { f, sw, list, put } = setup();
    list([SITE]);
    sw.click();
    list([SITE]);
    put().flush(null);
    list([SITE]);
    expect(sw.getAttribute('aria-checked')).toBe('false');
    expect(f.nativeElement.textContent).toContain('could not be saved');
  });

  it('a site that is not in the list cannot be switched, so nothing is overwritten', () => {
    const { f, sw, http, list } = setup();
    list([{ id: 'sample', name: 'Pune' }]);
    expect(sw.disabled).toBe(true);
    expect(f.nativeElement.textContent).toContain('site was not found');
    http.expectNone((r) => r.method === 'PUT');
  });

  it('a failed save keeps the old value and says so', () => {
    const { f, sw, list, put } = setup();
    list([{ ...SITE, autoTask: true }]);
    sw.click();
    list([SITE]);
    put().flush('', { status: 403, statusText: 'Forbidden' });
    f.detectChanges();
    expect(sw.getAttribute('aria-checked')).toBe('true');
    expect(f.nativeElement.textContent).toContain('permission');
  });
});
