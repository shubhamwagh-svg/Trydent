import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { EquipmentStore } from 'app/features/yard-map/components/equipment-master/equipment.store';
import { YardMapService } from 'app/features/yard-map/yard-map.service';
import { readXlsx } from 'shared/utility/xlsx';
import { ContainerSearch } from '../../container-search';
import { TaskActionsComponent } from '../../dialogs/task-header';
import { TaskApi } from '../../task-api';
import { TaskRef } from '../../task-store';
import { BulkTaskComponent } from './bulk-task.component';
import { buildTaskTemplate, kindOf, parseTaskRows, startOf } from './bulk-tasks';

const A = 'MSCU1234567,40FT,Dry';
const B = 'MSCU7654321,20,reefer';

async function setup(...lines: string[]) {
  const inYard: Record<string, any> = {
    MSCU1234567: { no: 'MSCU1234567', sizeType: "40' HC", location: 'A-2-A-1', gate: { status: 'In Yard' }, category: { containerType: '', movementCategory: 'Import Loaded', specialHandling: '' } },
    MSCU7654321: { no: 'MSCU7654321', sizeType: "20' GP", location: 'B-1-A-1', gate: { status: 'In Yard' } },
    BUSY1111111: { no: 'BUSY1111111', sizeType: "20' GP", location: 'B-1-A-2', gate: { status: 'In Yard' } },
    GONE1111111: { no: 'GONE1111111', sizeType: "20' GP", location: 'B-1-A-2', gatedOut: true },
  };
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
      { provide: ContainerSearch, useValue: { search: (no: string) => of(inYard[no] ? [inYard[no]] : []) } },
      { provide: YardMapService, useValue: { slots: signal([{ name: 'A-1-A' }, { name: 'C-23-G' }]) } },
      { provide: EquipmentStore, useValue: { registered: signal([{ id: 'RS-01', type: 'Reach Stacker' }]) } },
      { provide: TaskRef, useValue: { operators: signal(['Asha']), operatorId: (n: string) => (n === 'Asha' ? 'op-1' : undefined), equipmentId: () => undefined } },
    ],
  });
  vi.spyOn(TestBed.inject(TaskApi), 'containerTasks').mockImplementation((no) =>
    of(no === 'BUSY1111111' ? [{ id: 'TSK-5', status: 'Assigned' }] : [{ id: 'TSK-1', status: 'Completed' }]) as any);
  const f = TestBed.createComponent(BulkTaskComponent);
  const c = f.componentInstance;
  const csv = 'Container Number *,Size *,Container Type *,Task Type,Source Location,Destination Location,Planned Date/Time,Priority,Remarks\n' + lines.join('\n');
  await c.load({ name: 'tasks.csv', text: async () => csv, arrayBuffer: async () => new TextEncoder().encode('file').buffer } as unknown as File);
  c.type.set('Drop');
  c.dest.set('C');
  c.start.set('2099-12-31T14:30');
  f.detectChanges();
  return { f, c, http: TestBed.inject(HttpTestingController) };
}
const kinds = (c: BulkTaskComponent) => c.rows().map((r) => r.errors.map((e) => e.kind));

describe('Tasks > Bulk upload', () => {
  it('the template requires only Container Number, Size and Container Type; the rest is optional', async () => {
    const rows = await readXlsx(buildTaskTemplate());
    expect(rows[0]).toEqual(['Container Number *', 'Size *', 'Container Type *', 'Task Type', 'Source Location', 'Destination Location', 'Planned Date/Time', 'Priority', 'Remarks']);
    expect(parseTaskRows([...rows, ['mscu 123456-7', '40FT', 'Dry']])).toMatchObject([{ line: 2, container: 'MSCU1234567', size: '40FT', kind: 'Dry', type: '', dest: '' }]);
    const at = new Date(2026, 11, 31, 14, 30).getTime();
    expect([startOf('31/12/2026 14:30'), startOf('2026-12-31T14:30'), startOf('46387.6041666667')]).toEqual([at, at, at]);
    expect(startOf('31/02/2026 10:00')).toBeNaN();
    expect(['Dry', 'GP', '40 HC', '45R1', 'open top', 'OPEN_TOP', 'Flat Rack', 'Tank', 'Box'].map((k) => kindOf(k)?.value)).toEqual(['DRY', 'DRY', undefined, 'REEFER', 'OPEN_TOP', 'OPEN_TOP', 'FLAT_RACK', 'TANK', undefined]);
  });

  it('counts each kind of problem and selects only the valid rows', async () => {
    const { c } = await setup(A, A, 'BUSY1111111,20,Dry', 'GONE1111111,20,Dry', 'MSCU7654321,,', 'BAD,99,Box');
    expect(kinds(c)).toEqual([[], ['duplicate'], ['duplicate'], ['container'], ['missing', 'missing'], ['other', 'other', 'other']]);
    expect(Object.fromEntries(c.filters().map((x) => [x.id, x.count]))).toEqual({ all: 6, valid: 1, invalid: 5, duplicate: 2, container: 1, location: 0, missing: 1 });
    expect(c.selected().map((r) => r.line)).toEqual([2]);
    c.filter.set('missing');
    expect(c.shown().map((r) => r.line)).toEqual([6]);
  });

  it('a row can be corrected in the preview', async () => {
    const { c } = await setup('GONE1111111,,');
    c.edit(2, 'container', 'mscu1234567');
    c.edit(2, 'size', '20FT');
    c.edit(2, 'kind', 'Dry');
    expect(kinds(c)).toEqual([[]]);
    expect(c.rows()[0].warning).toContain("40' HC"); // Inventory says 40 ft: a warning, not a refusal
  });

  it('asks for the common details before Confirm; Export goes to GATE OUT', async () => {
    const { c } = await setup(A);
    c.type.set('');
    expect(c.detailsError()).toBe('TASKS.BULK_ERR_TYPE_MISSING');
    c.confirm();
    expect(c.confirming()).toBe(false);
    c.type.set('Drop');
    c.dest.set('');
    expect(c.detailsError()).toBe('TASKS.BULK_ERR_DEST_MISSING');
    c.type.set('Pickup');
    expect([c.rows()[0].dest, c.detailsError()]).toEqual(['GATE OUT', '']);
    c.start.set('2020-01-01T10:00');
    expect(c.detailsError()).toBe('TASKS.BULK_ERR_START_PAST');
  });

  it("a filled optional cell wins over the screen's value; a wrong one is an error of that row", async () => {
    const { c, http } = await setup(A, B + ',Export,A-1-A-G,c-23-g,30/12/2099 09:00,high,Urgent', 'BUSY1111111,20,Dry,Fly,Q-1,Z-9-Z,01/01/2020 10:00,Soon,');
    expect(kinds(c)).toEqual([[], [], ['duplicate', 'other', 'other', 'location', 'location', 'other']]);
    c.confirm();
    await c.create();
    const tasks = http.expectOne((r) => r.url.endsWith('/tasks/bulk')).request.body.tasks;
    expect(tasks[0]).toMatchObject({ rowNo: 3, sequence: 1, type: 'PICKUP', source: 'A-1-A-G', destination: 'C-23-G', priority: 'HIGH', notes: 'Urgent', plannedStartTime: new Date(2099, 11, 30, 9, 0).toISOString() }); // planned a day earlier
    expect(tasks[1]).toMatchObject({ rowNo: 2, sequence: 2, type: 'DROP', source: 'A-2-A-1', destination: 'C', priority: 'MEDIUM' });
  });

  it('nothing is asked on screen when the file has it all', async () => {
    const { c } = await setup(A + ',Import,,C,31/12/2099 14:30,,');
    c.type.set('');
    c.dest.set('');
    c.start.set('');
    expect(c.detailsError()).toBe('');
  });

  it('creates nothing before Confirm, then sends one array with the common details and the upload', async () => {
    const { f, c, http } = await setup(A, B, 'BAD,20,Dry');
    c.operator.set('Asha');
    c.priority.set('High');
    c.reference.set('JOB-7');
    c.remarks.set('Urgent');
    await c.create();
    http.expectNone((r) => r.method === 'POST');
    c.confirm();
    f.detectChanges();
    expect(f.nativeElement.textContent).toContain('Create 2 tasks?');
    expect(f.nativeElement.textContent).toContain('Import 2. Planned 31 Dec 2099');
    await c.create();
    const body = http.expectOne((r) => r.method === 'POST' && r.url.endsWith('/tasks/bulk')).request.body;
    expect(body).toMatchObject({ fileName: 'tasks.csv', fileContent: btoa('file'), totalRecords: 3, rejected: [{ rowNo: 4, containerNo: 'BAD' }] });
    const common = { type: 'DROP', destination: 'C', priority: 'HIGH', status: 'ASSIGNED', operatorId: 'op-1', customerReference: 'JOB-7', notes: 'Urgent', plannedStartTime: new Date(2099, 11, 31, 14, 30).toISOString() };
    expect(body.tasks).toHaveLength(2);
    expect(body.tasks[0]).toMatchObject({ ...common, rowNo: 2, sequence: 1, containerNo: 'MSCU1234567', containerSize: '40', containerType: 'DRY', movementCategory: 'Import Loaded', source: 'A-2-A-1' });
    expect(body.tasks[1]).toMatchObject({ ...common, rowNo: 3, sequence: 2, containerNo: 'MSCU7654321', containerSize: '20', containerType: 'REEFER', source: 'B-1-A-1' });
  });

  it('shows each result; only a failed row can be tried again', async () => {
    const { f, c, http } = await setup(A, B);
    c.confirm();
    await c.create();
    http.expectOne((r) => r.url.endsWith('/tasks/bulk')).flush({ results: [{ rowNo: 2, success: true, taskId: 'TSK-9' }, { rowNo: 3, success: false, error: 'Slot is full' }] });
    f.detectChanges();
    expect(f.nativeElement.textContent).toContain('Created TSK-9');
    expect(f.nativeElement.textContent).toContain('Slot is full');
    expect(c.selected().map((r) => r.line)).toEqual([3]);
  });

  it('creates the tasks one by one while the backend has no bulk route', async () => {
    const { c, http } = await setup(A, B);
    c.confirm();
    await c.create();
    http.expectOne((r) => r.url.endsWith('/tasks/bulk')).flush('', { status: 404, statusText: 'Not Found' });
    for (const no of ['MSCU1234567', 'MSCU7654321']) {
      const one = http.expectOne((r) => r.method === 'POST' && r.url.endsWith('/tasks'));
      expect(one.request.body.containerNo).toBe(no);
      one.flush({ id: 'TSK-' + no, containerNo: no });
    }
    expect([...c.results().values()].every((r) => r.ok)).toBe(true);
    expect(c.saving()).toBe(false);
  });

  it('a server error on the array is not retried row by row (the tasks may exist)', async () => {
    const { c, http } = await setup(A);
    c.confirm();
    await c.create();
    http.expectOne((r) => r.url.endsWith('/tasks/bulk')).flush('', { status: 500, statusText: 'Error' });
    http.expectNone((r) => r.method === 'POST' && r.url.endsWith('/tasks'));
    expect(c.results().get(2)!.error).toContain('Check the task list');
  });

  it('the Create Task button offers one task or bulk upload', () => {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const f = TestBed.createComponent(TaskActionsComponent);
    f.detectChanges();
    const el = f.nativeElement as HTMLElement;
    el.querySelector<HTMLButtonElement>('[aria-haspopup=menu]')!.click();
    f.detectChanges();
    expect([...el.querySelectorAll('[role=menuitem]')].map((a) => a.getAttribute('href'))).toEqual(['/tasks/create', '/tasks/bulk', '/tasks/cascading']);
  });
});
