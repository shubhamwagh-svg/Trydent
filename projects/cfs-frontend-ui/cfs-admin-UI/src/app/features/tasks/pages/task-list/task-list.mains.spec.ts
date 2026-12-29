import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { TaskListComponent } from './task-list.component';

describe('Task List: a cascading task shows as its Main task', () => {
  async function open(items: object[]) {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(TaskListComponent);
    const settle = async () => { f.detectChanges(); TestBed.tick(); await f.whenStable(); f.detectChanges(); };
    await settle();
    http.match((r) => /\/tasks$/.test(r.url)).forEach((r) => r.flush({ items, total: items.length }));
    await settle();
    return { http, f, settle, ids: () => f.componentInstance.lines().map((l) => l.t.id) };
  }
  const main = { id: 'TSK-3', status: 'WAITING', groupId: 'G', dependsOn: ['TSK-2'], subTasks: [{ id: 'TSK-1', status: 'COMPLETED', groupId: 'G' }, { id: 'TSK-2', status: 'UNASSIGNED', groupId: 'G', dependsOn: ['TSK-1'] }] };

  it('leaves its Sub tasks out and says how many there are; Cancel takes the open ones too', async () => {
    const { http, f, ids } = await open([main, { id: 'TSK-2', status: 'UNASSIGNED', groupId: 'G' }, { id: 'TSK-9', status: 'UNASSIGNED' }]);
    expect(ids()).toEqual(['TSK-3', 'TSK-9']);
    expect(f.nativeElement.textContent).toContain('+2 sub');
    expect(f.componentInstance.openIds(f.componentInstance.lines()[0].t)).toEqual(['TSK-3', 'TSK-2']);
    expect(http.match((r) => r.url.includes('/groups/')).length).toBe(0);
  });

  it('shows the Main task for a Sub task whose Main is on another page', async () => {
    const { http, settle, ids } = await open([{ id: 'TSK-2', status: 'UNASSIGNED', groupId: 'G' }, { id: 'TSK-1', status: 'COMPLETED', groupId: 'G' }]);
    http.expectOne((r) => r.url.endsWith('/tasks/groups/G')).flush({ tasks: [{ id: 'TSK-1' }, { id: 'TSK-2', dependsOn: ['TSK-1'] }, { id: 'TSK-3', dependsOn: ['TSK-2'] }] });
    http.expectOne((r) => r.url.endsWith('/tasks/TSK-3')).flush(main);
    await settle();
    expect(ids()).toEqual(['TSK-3']);
  });
});
