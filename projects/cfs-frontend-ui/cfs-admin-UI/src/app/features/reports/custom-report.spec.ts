import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { ReportSources, Row, SOURCES, applyFilters, groupCounts, sortRows, sourceOf, toCsv } from './custom-report';
import { ReportsApiService } from './reports-api.service';
import { BuilderComponent } from './screens/builder.component';

const NOW = new Date('2026-12-01T15:00:00').getTime();
const DAY = 86_400_000;
const tasks: Row[] = [
  { id: 'T1', type: 'Import', status: 'Completed', operator: 'Ravi', created: NOW - 1 * DAY },
  { id: 'T2', type: 'Export', status: 'Assigned', operator: 'Asha', created: NOW - 2 * DAY },
  { id: 'T3', type: 'Import', status: 'Assigned', operator: '', created: NOW - 40 * DAY },
];

describe('Custom report logic', () => {
  it('exposes every live report source and enriched columns in the builder', () => {
    expect(SOURCES.map((s) => s.id)).toEqual([
      'gate', 'executive-kpis', 'inventory', 'tasks', 'yard',
      'gate-passes', 'alerts', 'gate-exceptions', 'holds',
      'yard-utilization', 'location-list', 'equipment', 'gate-master', 'sensor-master',
      'container-history', 'task-audit', 'alert-settings-changes',
    ]);
    expect(sourceOf('gate').fields.map((f) => f.label)).toEqual([
      'Created Date / Time', 'Cycle', 'Direction', 'Truck Plate', 'Container No', 'Size', 'OCR Result', 'Confidence', 'Status', 'Damage',
    ]);
    expect(sourceOf('executive-kpis').fields.map((f) => f.label)).toEqual(['Metric', 'Count / Value', 'Detail']);
    expect(sourceOf('inventory').fields.map((f) => f.key)).toContain('location');
    expect(sourceOf('tasks').fields.map((f) => f.key)).toContain('completed');
    expect(sourceOf('yard').fields.map((f) => f.key)).toContain('tier');
    expect(sourceOf('alerts').fields.map((f) => f.key)).toEqual(expect.arrayContaining(['module', 'level', 'status', 'containerNo', 'code']));
    expect(sourceOf('holds').fields.map((f) => f.key)).toEqual(expect.arrayContaining(['ref', 'containerNo', 'type', 'reason', 'releasedAt']));
    expect(sourceOf('container-history').fields.map((f) => f.key)).toEqual(expect.arrayContaining(['container', 'seq', 'action', 'path', 'moves']));
  });

  const src = sourceOf('tasks');
  it('filters by period and by every condition', () => {
    expect(applyFilters(tasks, src, [], '30d', NOW).map((r) => r.id)).toEqual(['T1', 'T2']);
    expect(applyFilters(tasks, src, [{ field: 'type', op: 'is', value: 'import' }], 'all', NOW).map((r) => r.id)).toEqual(['T1', 'T3']);
    expect(applyFilters(tasks, src, [{ field: 'operator', op: 'empty', value: '' }], 'all', NOW).map((r) => r.id)).toEqual(['T3']);
    expect(applyFilters(tasks, src, [{ field: 'status', op: 'not', value: 'Completed' }, { field: 'type', op: 'contains', value: 'port' }], '30d', NOW).map((r) => r.id)).toEqual(['T2']);
    expect(applyFilters(tasks, src, [{ field: 'type', op: 'is', value: '' }], 'all', NOW)).toHaveLength(3); // unfinished condition: ignored
    // numeric rule value emitted as raw number by <input type="number"> must not crash with .trim is not a function
    const invRows: Row[] = [{ container: 'MSCU1', days: 3 }, { container: 'MSCU2', days: 10 }];
    expect(applyFilters(invRows, sourceOf('inventory'), [{ field: 'days', op: 'gt', value: 5 as unknown as string }], 'all', NOW).map((r) => r.container)).toEqual(['MSCU2']);
    // date YYYY-MM-DD comparison works at local midnight
    const dRows: Row[] = [{ id: 'A', created: new Date(2026, 11, 1, 12, 0).getTime() }, { id: 'B', created: new Date(2026, 10, 28, 23, 59).getTime() }];
    expect(applyFilters(dRows, src, [{ field: 'created', op: 'after', value: '2026-12-01' }], 'all', NOW).map((r) => r.id)).toEqual(['A']);
    expect(applyFilters(dRows, src, [{ field: 'created', op: 'before', value: '2026-11-30' }], 'all', NOW).map((r) => r.id)).toEqual(['B']);
  });
  it('sorts (blanks last), groups by single or multiple fields, writes CSV with labels', () => {
    expect(sortRows(tasks, 'operator', true).map((r) => r.id)).toEqual(['T2', 'T1', 'T3']);
    expect(groupCounts(tasks, 'type')).toEqual([{ label: 'Import', count: 2 }, { label: 'Export', count: 1 }]);
    expect(groupCounts(tasks, ['type', 'status'])).toEqual([
      { label: 'Import · Completed', count: 1 },
      { label: 'Export · Assigned', count: 1 },
      { label: 'Import · Assigned', count: 1 },
    ]);
    expect(toCsv([tasks[0]], [src.fields[0], src.fields[3]])).toBe('"Task ID","Status"\n"T1","Completed"');
  });
});

describe('Custom Report Builder screen', () => {
  it('pick Tasks -> preview shows real rows; filter; group; save to My Reports and reopen', () => {
    localStorage.clear();
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const api = TestBed.inject(ReportsApiService);
    vi.spyOn(api, 'listCustom').mockReturnValue(of({ items: [], page: 1, pageSize: 100, totalCount: 0 }));
    vi.spyOn(api, 'queryCustom').mockReturnValue(throwError(() => new Error('offline')));
    vi.spyOn(api, 'createCustom').mockReturnValue(throwError(() => new Error('offline')));
    vi.spyOn(api, 'updateCustom').mockReturnValue(throwError(() => new Error('offline')));
    vi.spyOn(api, 'deleteCustom').mockReturnValue(throwError(() => new Error('offline')));
    const load = vi.spyOn(TestBed.inject(ReportSources), 'load').mockReturnValue(of(tasks));
    const f = TestBed.createComponent(BuilderComponent);
    const c = f.componentInstance;
    expect(c.previewRows).toBe(200);
    expect(c.formats.map((x) => x.id)).toEqual(['csv', 'xlsx']);
    f.detectChanges();
    expect((f.nativeElement as HTMLElement).querySelector('.cr-preview')?.textContent ?? '').not.toContain('CSV');
    // Domain -> sub-report picker selects source, all columns, and module filter rule when applicable
    c.pickDomain('exceptions');
    expect(c.selectedDomain()?.title).toBe('Exceptions & Alerts');
    const yardEx = c.selectedDomain()!.reports.find((r) => r.key === 'yard-exceptions')!;
    c.pickSubReport(c.selectedDomain()!, yardEx);
    expect(c.source()).toBe('alerts');
    expect(c.cols()).toEqual(sourceOf('alerts').fields.map((f) => f.key));
    expect(c.rules()).toEqual([{ field: 'module', op: 'is', value: 'Yard' }]);

    c.pick('gate');
    expect(c.cols()).toEqual(sourceOf('gate').fields.map((f) => f.key)); // all 10 exact Gate Operations columns selected immediately
    c.pick('tasks');
    expect(c.cols()).toEqual(sourceOf('tasks').fields.map((f) => f.key));
    expect(load).toHaveBeenCalledWith('tasks');
    c.period.set('all');
    expect(c.result()).toHaveLength(3);
    c.addRule();
    c.setRule(0, { field: 'status', op: 'is', value: 'Assigned' });
    expect(c.result().map((r) => r.id)).toEqual(['T2', 'T3']);
    f.detectChanges();
    expect((f.nativeElement as HTMLElement).querySelector('[data-cr-active-filters]')?.textContent ?? '').toContain('Status is Assigned');
    expect((f.nativeElement as HTMLElement).querySelector('[data-cr-total]')?.textContent ?? '').toContain('2 matching');
    c.step.set(3);
    c.toggleGroup('type');
    expect(c.groups()).toEqual([{ label: 'Export', count: 1 }, { label: 'Import', count: 1 }].sort((a, b) => b.count - a.count || 0));
    c.toggleGroup('status');
    expect(c.groupBys()).toEqual(['type', 'status']);
    expect(c.groupLabel()).toBe('Task Type · Status');
    expect(c.groups()).toEqual([{ label: 'Export · Assigned', count: 1 }, { label: 'Import · Assigned', count: 1 }]);
    f.detectChanges();
    expect((f.nativeElement as HTMLElement).querySelector('[data-cr-group-chips]')?.textContent ?? '').toContain('1. Task Type');
    expect((f.nativeElement as HTMLElement).querySelector('[data-cr-group-chips]')?.textContent ?? '').toContain('2. Status');
    // Uncheck status to keep single-field groupBy assertion below
    c.toggleGroup('status');

    // Step 2 Add condition button and Clear filters work cleanly
    c.step.set(2);
    f.detectChanges();
    expect((f.nativeElement as HTMLElement).querySelectorAll('[data-cr-rule]').length).toBe(1);
    ((f.nativeElement as HTMLElement).querySelector('[data-cr-add-rule]') as HTMLButtonElement).click();
    f.detectChanges();
    expect((f.nativeElement as HTMLElement).querySelectorAll('[data-cr-rule]').length).toBe(2);
    expect(c.activeRules()).toHaveLength(1); // blank second condition does not break or count as active
    c.removeRule(1);
    f.detectChanges();
    expect((f.nativeElement as HTMLElement).querySelectorAll('[data-cr-rule]').length).toBe(1);
    c.step.set(3);

    c.save();
    expect(c.nameError()).toBe('Give the report a name.');
    c.name.set('Open tasks by type');
    c.save();
    expect(c.saved().map((r) => r.name)).toEqual(['Open tasks by type']);
    expect(JSON.parse(localStorage.getItem('custom-reports-v1')!)[0]).toMatchObject({ source: 'tasks', groupBy: 'type', rules: [{ field: 'status', op: 'is', value: 'Assigned' }] });

    c.startNew();
    expect(c.source()).toBeNull();
    c.open(c.saved()[0]);
    expect([c.source(), c.name(), c.result().length]).toEqual(['tasks', 'Open tasks by type', 2]);
    c.remove(c.saved()[0]);
    expect(c.saved()).toEqual([]);
    localStorage.clear();
  });

  it('syncs saved reports, live query, and export with ReportsApiService', () => {
    localStorage.clear();
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const api = TestBed.inject(ReportsApiService);
    const serverReport = {
      id: 'srv-1',
      name: 'Server Gate Report',
      description: 'From backend',
      source: 'tasks' as const,
      cols: ['id', 'status'],
      rules: [],
      period: 'all' as const,
      groupBy: '',
      groupBys: [],
      chart: 'bar' as const,
      sortBy: '',
      asc: true,
      format: 'xlsx' as const,
      schedule: '' as const,
      recipients: [],
      savedAt: Date.now(),
    };
    const listSpy = vi.spyOn(api, 'listCustom').mockReturnValue(of({ items: [serverReport], page: 1, pageSize: 100, totalCount: 1 }));
    const querySpy = vi.spyOn(api, 'queryCustom').mockReturnValue(of({ columns: [], items: tasks, groups: [], page: 1, pageSize: 200, totalCount: 42 }));
    const exportSpy = vi.spyOn(api, 'exportCustom').mockReturnValue(of(new Blob(['xlsx'], { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' })));
    const deleteSpy = vi.spyOn(api, 'deleteCustom').mockReturnValue(of(void 0));
    vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:mock');
    vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => {});
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {});

    const f = TestBed.createComponent(BuilderComponent);
    const c = f.componentInstance;
    expect(listSpy).toHaveBeenCalled();
    expect(c.saved()[0].id).toBe('srv-1');
    expect(c.activeTab()).toBe('build');

    f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    expect(el.querySelector('[data-cr-domains]')).toBeTruthy();
    expect(el.querySelector('[data-cr-saved-panel]')).toBeNull();
    (el.querySelector('[data-cr-tab-saved]') as HTMLButtonElement).click();
    f.detectChanges();
    expect(c.activeTab()).toBe('saved');
    expect(el.querySelector('[data-cr-saved-panel]')?.textContent).toContain('Server Gate Report');
    expect(el.querySelector('[data-cr-domains]')).toBeNull();

    // Clicking Open stays on My Reports tab and displays the report inline
    (el.querySelector('[data-cr-view-btn]') as HTMLButtonElement).click();
    f.detectChanges();
    expect(c.activeTab()).toBe('saved');
    expect(el.querySelector('[data-cr-viewed-panel]')?.textContent).toContain('Server Gate Report');
    expect(el.querySelector('[data-cr-viewed-panel]')?.textContent).toContain('T1');
    expect(querySpy).toHaveBeenCalled();

    // Clicking Edit switches to the Build Report tab and loads the report
    (el.querySelector('[data-cr-viewed-edit]') as HTMLButtonElement).click();
    f.detectChanges();
    expect(c.activeTab()).toBe('build');
    expect(el.querySelector('[data-cr-viewed-panel]')).toBeNull();
    expect(c.totalCount()).toBe(42);

    c.downloadCurrent();
    expect(exportSpy).toHaveBeenCalled();

    c.remove(c.saved()[0]);
    expect(deleteSpy).toHaveBeenCalledWith('srv-1');
    expect(c.saved()).toEqual([]);
    vi.restoreAllMocks();
  });
});
