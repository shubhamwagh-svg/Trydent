import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { TaskDetailComponent } from './task-detail.component';

describe('Task Detail of a linked task', () => {
  it('puts Dependencies first, and a click on a card opens that task', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([{ path: 'tasks/:id', component: TaskDetailComponent }]), provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const sub = { id: 'TSK-1', status: 'UNASSIGNED', containerNo: 'MSCU1000001', groupId: 'G', dependsOn: [] };
    const main = { id: 'TSK-2', status: 'WAITING', containerNo: 'MSCU1000002', groupId: 'G', dependsOn: ['TSK-1'], subTasks: [sub] };
    const h = await RouterTestingHarness.create('/tasks/TSK-2');
    const settle = async () => {
      for (let i = 0; i < 4; i++) {
        http.match(() => true).filter((r) => !r.cancelled).forEach((r) => r.flush(/groups\/G$/.test(r.request.url) ? { tasks: [sub, main] } : /tasks\/TSK-1$/.test(r.request.url) ? sub : /tasks\/TSK-2$/.test(r.request.url) ? main : []));
        h.detectChanges();
        await h.fixture.whenStable();
      }
    };
    await settle();
    const el = h.routeNativeElement!;
    expect(el.querySelector('section.order-first h2')!.textContent).toContain('Dependencies');
    expect(el.querySelector('h1')!.textContent).toContain('TSK-2');
    el.querySelector<HTMLAnchorElement>('section.order-first a')!.click();
    await settle();
    expect(el.querySelector('h1')!.textContent).toContain('TSK-2'); // the Sub task (TSK-1) shows its Main task's number
    expect(el.querySelector('h1')!.parentElement!.textContent).toContain('Sub');
    expect(el.querySelector('section.order-first')!.textContent).toContain('MSCU1000002'); // the Main card is still there to go back
  });
});
