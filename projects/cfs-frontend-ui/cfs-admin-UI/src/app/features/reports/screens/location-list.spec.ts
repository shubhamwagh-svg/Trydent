import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from 'core/services/auth/auth.service';
import { vi } from 'vitest';
import { LocationListComponent } from './location-list.component';

const spot = (name: string, id: string) => ({ id, name, bay: name.split('-')[0], stackNumber: Number(name.split('-')[1]), row: name.split('-')[2] });
const drop = { id: 'e1', eventType: 'DROP', containerNumber: 'MSCU1234567', containerSize: '20', location: 'A-3-A', parkingSpotName: 'A-3-A', tier: 'G', eventTime: '2026-12-16T08:00:00Z', eventAt: '2026-12-16T08:00:00Z' };

describe('Reports > Location List', () => {
  const setup = () => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const f = TestBed.createComponent(LocationListComponent);
    const http = TestBed.inject(HttpTestingController);
    f.detectChanges();
    const el: HTMLElement = f.nativeElement;
    const spots = () => http.expectOne((r) => r.url.endsWith('/parking-spots')); // asked once only
    const events = () => http.expectOne((r) => r.url.endsWith('/yard-events/recent'));
    const rows = () => (f.detectChanges(), [...el.querySelectorAll('[data-loc-row]')].map((r) => [...r.querySelectorAll('td')].map((d) => d.textContent!.trim())));
    return { f, c: f.componentInstance, el, spots, events, rows };
  };

  it('shows the Location Master rows in order, filters them and exports the page or every match', async () => {
    const { c, el, spots, events, rows } = setup();
    spots().flush(['A-10-A', 'A-3-A', 'A-1-A', 'B-1-B'].map((n, i) => spot(n, String(i))));
    rows();
    expect(c.ready()).toBe(false); // containers not known yet: nothing to export
    expect(el.textContent).not.toContain('Export');
    events().flush([drop]);
    expect(rows().map((r) => r[0])).toEqual(['A-1-A', 'A-3-A', 'A-10-A', 'B-1-B']);
    expect(c.ready()).toBe(true);
    expect(rows()[1]).toEqual(['A-3-A', 'A-2-A', expect.any(String), 'A', '3', 'A', 'G', '1 × 20', 'Partially Occupied', 'MSCU1234567']);

    // Title, search, Filters, Refresh and Export share the title row; the dropdowns open under it.
    const head = el.querySelector('.rp-head')!;
    expect(head.querySelector('.rp-title')?.textContent).toBe('Location List');
    expect(['[data-loc-search]', '[data-loc-filters]', '[data-rp-export-menu]'].every((s) => head.querySelector(s))).toBe(true);
    expect(el.querySelector('[data-loc-filter]')).toBeNull();
    head.querySelector<HTMLButtonElement>('[data-loc-filters]')!.click();
    rows();
    expect([...el.querySelectorAll('[data-loc-filter]')].map((s) => s.getAttribute('data-loc-filter'))).toEqual(['block', 'bay', 'row', 'tier', 'status']);
    const tier = el.querySelector<HTMLSelectElement>('[data-loc-filter=tier]')!;
    tier.value = 'G';
    tier.dispatchEvent(new Event('change'));
    expect(rows()).toHaveLength(1);
    expect(head.querySelector('[data-loc-filters]')?.textContent).toContain('1');
    c.clear();
    c.setQuery('mscu123');
    expect(rows().map((r) => r[0])).toEqual(['A-3-A']);
    c.clear();

    let blob: Blob | undefined;
    URL.createObjectURL = (b: Blob | MediaSource) => ((blob = b as Blob), 'blob:x');
    URL.revokeObjectURL = () => undefined;
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => undefined);
    c.pageSize.set(2);
    c.export({ scope: 'current', format: 'csv' });
    let text = await blob!.text();
    expect(text).toContain('"Location List (2)"');
    expect(text).not.toContain('"B-1-B"');
    c.setFilter('status', 'Available');
    c.export({ scope: 'all', format: 'csv' });
    text = await blob!.text();
    expect(text).toContain('"Location List (3)"');
    expect(text).toContain('Status: Available');
    expect(text).not.toContain('MSCU1234567');
    vi.restoreAllMocks();
  });

  it('another site: both lists are asked again and nothing is exported meanwhile', () => {
    const { c, spots, events, rows } = setup();
    spots().flush([spot('A-1-A', '1')]);
    events().flush([]);
    expect(c.ready()).toBe(true);
    TestBed.inject(AuthService).selectedSiteId.set('other-site');
    rows();
    expect(c.ready()).toBe(false);
    spots().flush([spot('C-1-A', '9')]);
    events().flush([]);
    expect(rows().map((r) => r[0])).toEqual(['C-1-A']);
    expect(c.ready()).toBe(true);
  });

  it('containers that could not be loaded: says so and gives no export', () => {
    const { c, el, spots, events, rows } = setup();
    vi.spyOn(console, 'error').mockImplementation(() => undefined);
    spots().flush([spot('A-1-A', '1')]);
    events().flush('', { status: 500, statusText: 'x' });
    rows();
    expect(c.ready()).toBe(false);
    expect(el.querySelector('[role=alert]')?.textContent).toContain('could not be loaded');
    vi.restoreAllMocks();
  });
});
