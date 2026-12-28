import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { ALL_EVENTS_FROM, GateEventsComponent } from './gate-events.component';
import { GateEventService } from 'shared/services/gate-event.service';

describe('Gate Events: clicking a KPI card fetches only that card\'s events', () => {
  it('Total Gate In / Out / OCR Verified / In Review (24 Hrs) send eventFrom = 24 h ago (+ direction or gateStatus); Today cards from midnight; chip and DOM buttons work; click again clears', () => {
    TestBed.configureTestingModule({ imports: [GateEventsComponent], providers: [provideHttpClient(), provideHttpClientTesting()] });
    const spy = vi.spyOn(TestBed.inject(GateEventService), 'getVisits').mockReturnValue(of({ items: [], page: 1, pageSize: 25, totalCount: 47, totalPages: 2 } as any));
    const f = TestBed.createComponent(GateEventsComponent);
    const c = f.componentInstance;
    const el = f.nativeElement as HTMLElement;
    f.detectChanges();
    const last = () => spy.mock.calls.at(-1)![0]!;
    const midnight = new Date(new Date().setHours(0, 0, 0, 0)).toISOString();
    const ago24 = (iso?: string) => Math.abs(Date.now() - 24 * 3600_000 - Date.parse(iso ?? '')) < 60_000;

    // Click DOM card: Total Gate Out (24 Hrs)
    el.querySelector<HTMLButtonElement>('[data-kpi-card="gate-out"]')!.click();
    f.detectChanges();
    expect([last().eventType, last().page, ago24(last().eventFrom)]).toEqual(['GATE_OUT', 1, true]);
    expect(c.kpiChip()).toBe('Total Gate Out · 24 Hrs');
    expect(c.activeFilterCount()).toBe(1);
    expect(c.totalItems()).toBe(47);
    expect(el.querySelector('[data-kpi-card="gate-out"]')?.classList.contains('kpi-active')).toBe(true);
    expect(el.querySelector('[data-kpi-chip]')?.textContent).toContain('Total Gate Out · 24 Hrs');

    // Click DOM card: Total Gate In (24 Hrs)
    el.querySelector<HTMLButtonElement>('[data-kpi-card="gate-in"]')!.click();
    f.detectChanges();
    expect([last().eventType, ago24(last().eventFrom)]).toEqual(['GATE_IN', true]);
    expect(c.kpiChip()).toBe('Total Gate In · 24 Hrs');

    // Click DOM card: OCR Verified (24 Hrs)
    el.querySelector<HTMLButtonElement>('[data-kpi-card="ocr-verified"]')!.click();
    f.detectChanges();
    expect([last().gateStatus, last().eventType, ago24(last().eventFrom)]).toEqual(['Active', undefined, true]);
    expect(c.kpiChip()).toBe('OCR Verified · 24 Hrs');

    // Click DOM card: In Review (24 Hrs)
    el.querySelector<HTMLButtonElement>('[data-kpi-card="in-review"]')!.click();
    f.detectChanges();
    expect([last().gateStatus, last().eventType, ago24(last().eventFrom)]).toEqual(['Pending', undefined, true]);
    expect(c.kpiChip()).toBe('In Review · 24 Hrs');

    // Clear chip removes KPI filter
    el.querySelector<HTMLButtonElement>('[data-kpi-chip]')!.click();
    f.detectChanges();
    expect([c.selectedKpiFilter(), last().gateStatus, last().eventFrom]).toEqual(['All', undefined, ALL_EVENTS_FROM]);

    c.selectKpiCard('Today Gate In');
    expect([last().eventType, last().eventFrom]).toEqual(['GATE_IN', midnight]);

    c.selectKpiCard('Today Gate In'); // same card again: back to every event
    expect([last().eventType, last().eventFrom]).toEqual([undefined, ALL_EVENTS_FROM]);

    // resetFilters also clears an active KPI filter
    c.selectKpiCard('In Review');
    c.resetFilters();
    expect(c.selectedKpiFilter()).toBe('All');
  });
});
