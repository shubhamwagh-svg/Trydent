import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { AuthService } from 'core/services/auth/auth.service';
import { GateEventService } from 'shared/services/gate-event.service';
import { GateEventsLayoutComponent } from './gate-events-layout.component';

@Component({ standalone: true, template: '' })
class BlankComponent {}

describe('GateEventsLayoutComponent', () => {
  it('picks the main title and sub-option from the URL', async () => {
    TestBed.configureTestingModule({
      imports: [GateEventsLayoutComponent],
      providers: [
        provideRouter([{ path: '**', component: BlankComponent }]),
        { provide: GateEventService, useValue: { getGateCounts: () => of({ totalCount: 5, totalGateIn: 3, totalGateOut: 2 }) } },
        { provide: AuthService, useValue: { selectedSiteId: signal(''), selectedClientId: signal('') } },
      ],
    });
    const router = TestBed.inject(Router);
    const fixture = TestBed.createComponent(GateEventsLayoutComponent);
    const c = fixture.componentInstance;
    const at = async (url: string) => {
      await router.navigateByUrl(url);
      return { section: c.section(), sub: c.sub(), tabs: c.subTabs().length };
    };
    const buttons = async (url: string) => {
      await router.navigateByUrl(url);
      fixture.detectChanges();
      return ['/gate-events/manual', '/gate-events/settings'].map((h) => !!fixture.nativeElement.querySelector(`a[href="${h}"]`));
    };

    expect(await at('/gate-events')).toEqual({ section: 'all', sub: '', tabs: 0 });
    expect(await at('/gate-events/in')).toEqual({ section: 'in', sub: '', tabs: 2 });
    expect(await at('/gate-events/in/details/V-1')).toEqual({ section: 'in', sub: '', tabs: 2 }); // no Arrival Details tab: Truck Queue stays selected
    expect(await at('/gate-events/out/exceptions?x=1')).toEqual({ section: 'out', sub: 'exceptions', tabs: 2 });
    // No Review & Correction sub-option under Inbound / Outbound: it is in the Review tab
    expect(c.subTabs().some((t) => t.path === 'review')).toBe(false);
    expect(c.link({ label: 'Truck Queue', path: '' })).toBe('/gate-events/out');
    fixture.detectChanges(); // runs the effect behind toObservable, which loads the counts
    expect(c.counts()).toEqual({ all: 5, in: 3, out: 2 });
    // Manual Entry and Settings: All, Inbound, Outbound only
    for (const u of ['/gate-events', '/gate-events/in', '/gate-events/out']) expect(await buttons(u)).toEqual([true, true]);
    for (const u of ['/gate-events/passes', '/gate-events/review', '/gate-events/review/in/V-1']) expect(await buttons(u)).toEqual([false, false]);
    // Title per tab
    const titles: string[] = [];
    for (const u of ['/gate-events', '/gate-events/in/details', '/gate-events/out', '/gate-events/passes', '/gate-events/review/out/V-2']) {
      await router.navigateByUrl(u);
      titles.push(c.title());
    }
    expect(titles).toEqual(['GATE_EVENTS.TITLE', 'GATE_EVENTS.TITLE_INBOUND', 'GATE_EVENTS.TITLE_OUTBOUND', 'GATE_EVENTS.TITLE_PASSES', 'GATE_EVENTS.TITLE_REVIEW']);
  });
});
