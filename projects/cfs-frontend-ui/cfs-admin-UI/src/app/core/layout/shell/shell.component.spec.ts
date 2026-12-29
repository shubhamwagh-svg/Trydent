import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { describe, expect, it, beforeEach } from 'vitest';
import { MODULE_REPORTS, ShellComponent } from './shell.component';
import { CATALOG_DOMAINS } from 'app/features/reports/reports-demo.data';
import { AuthService } from 'core/services/auth/auth.service';
import { AdminRepository } from 'core/services/admin.repository';
import { ThemeService } from 'core/services/theme.service';
import { DashboardService } from 'app/features/dashboard/services/dashboard.service';
import { MockAdminRepository, MockAuthService, MockDashboardService } from 'shared/utility/test-mocks';

describe('ShellComponent', () => {
  let component: ShellComponent;
  let fixture: ComponentFixture<ShellComponent>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [ShellComponent],
      providers: [
        provideRouter([]),
        ThemeService,
        { provide: AuthService, useClass: MockAuthService },
        { provide: AdminRepository, useClass: MockAdminRepository },
        { provide: DashboardService, useClass: MockDashboardService },
      ],
    }).compileComponents();

    fixture = TestBed.createComponent(ShellComponent);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should create', () => {
    expect(component).toBeTruthy();
  });

  it('every module report exists in the Report Catalog', () => {
    for (const m of MODULE_REPORTS) {
      expect(CATALOG_DOMAINS.find((d) => d.id === m.domain)?.reports.find((r) => r.key === m.report)?.built, m.report).toBe(true);
    }
  });

  it("the report icon opens the open module's report; none on Reports itself or without access to it", () => {
    const link = () => (fixture.detectChanges(), (fixture.nativeElement as HTMLElement).querySelector('[data-module-report]')?.getAttribute('href') ?? null);
    const access = vi.spyOn(component.auth, 'hasModuleAccess').mockReturnValue(true);
    const at = (url: string) => (component.currentUrl.set(url), link());
    expect(at('/gate-events/in?x=1')).toBe('/reports/yard/gate-operations');
    expect(at('/gate-events/passes')).toBe('/reports/gate/gate-pass-list');
    expect(at('/dashboard')).toBe('/reports/yard/executive');
    expect(at('/yard-map?tab=heatmap')).toBe('/reports/yardmap/yard-utilization');
    expect(at('/tasks/list')).toBe('/reports/tasks/task-list');
    expect(at('/inventory')).toBe('/reports/containers/dwell-aging');
    expect(at('/yard-map')).toBe('/reports/yardmap/yard-utilization');
    expect(at('/yard-map?tab=locations')).toBe('/reports/yardmap/location-list');
    expect(at('/reports/yard/executive')).toBeNull();
    expect(at('/admin')).toBeNull();
    access.mockReturnValue(false);
    component.currentUrl.set('/dashboard');
    expect(component.moduleReport()).toBeNull();
  });

  it('should toggle location menu and minimize when clicking header or outside anywhere in project', () => {
    // 1. Initial state: closed
    expect(component.locationMenuOpen()).toBe(false);

    // 2. Click header: opens popup
    component.toggleLocationMenu();
    expect(component.locationMenuOpen()).toBe(true);

    // 3. Click header again: minimizes popup
    component.toggleLocationMenu();
    expect(component.locationMenuOpen()).toBe(false);

    // 4. Open popup again
    component.toggleLocationMenu();
    expect(component.locationMenuOpen()).toBe(true);

    // 5. Click outside anywhere in document: closes/minimizes popup
    const outsideElement = document.createElement('div');
    document.body.appendChild(outsideElement);
    const outsideClickEvent = new MouseEvent('click', { bubbles: true });
    Object.defineProperty(outsideClickEvent, 'target', { value: outsideElement });
    component.onDocumentClick(outsideClickEvent);
    expect(component.locationMenuOpen()).toBe(false);

    // Clean up
    document.body.removeChild(outsideElement);
  });

  it('shows live open alerts (Critical/High first) and activity confirmations in Bell, with real empty state and tabs', () => {
    const feed = component.notificationsFeed;
    feed.clearActivity();
    feed.liveAlerts.set([]);
    feed.openAlertsTotal.set(0);
    component.toggleNotificationsMenu();
    fixture.detectChanges();

    // No hardcoded fake sample alerts when empty
    const listText = (fixture.nativeElement as HTMLElement).querySelector('[data-bell-list]')?.textContent ?? '';
    expect(listText).toContain('No active alerts right now.');
    expect(component.notificationCount()).toBe(0);

    // Live Critical alert + Hold/Activity confirmations update count, tabs, and list
    feed.liveAlerts.set([
      { id: 'alt-1', kind: 'alert', title: 'Task overdue SLA', description: 'T-42 overdue', module: 'Tasks', severity: 'critical', time: '2m ago', at: Date.now() - 120_000, route: '/tasks' },
    ]);
    feed.openAlertsTotal.set(12);
    feed.addActivity('Hold placed', 'Customs hold placed on MSCU1234567', { module: 'Holds', severity: 'high', route: '/customs' });
    feed.addActivity('Gate event reviewed', 'Marked MSCU7654321 as Reviewed', { module: 'Gate Review', severity: 'success', route: '/gate-events' });
    fixture.detectChanges();

    expect(component.notificationCount()).toBe(14);
    expect(component.visibleBellItems()[0].title).toBe('Task overdue SLA');

    component.bellTab.set('activity');
    fixture.detectChanges();
    expect(component.visibleBellItems().map((x) => x.title)).toEqual(['Gate event reviewed', 'Hold placed']);

    component.bellTab.set('alerts');
    fixture.detectChanges();
    expect(component.visibleBellItems().map((x) => x.title)).toEqual(['Task overdue SLA']);

    feed.clearActivity();
    expect(feed.activity()).toEqual([]);
  });
});