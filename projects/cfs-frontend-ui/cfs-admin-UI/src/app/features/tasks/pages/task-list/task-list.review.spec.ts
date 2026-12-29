import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { TaskListComponent } from './task-list.component';

describe('Tasks > Review tab', () => {
  it('asks only for tasks in review, offers no Status filter, and completes one with Mark completed', async () => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]), provideHttpClient(), provideHttpClientTesting(),
        { provide: ActivatedRoute, useValue: { snapshot: { data: { status: 'Review' } }, queryParamMap: of(convertToParamMap({ status: 'Completed' })) } },
      ],
    });
    const http = TestBed.inject(HttpTestingController);
    const f = TestBed.createComponent(TaskListComponent);
    const settle = async () => { f.detectChanges(); TestBed.tick(); await f.whenStable(); f.detectChanges(); };
    await settle();
    const list = () => http.match((r) => /\/tasks$/.test(r.url));
    const first = list();
    expect(first.map((r) => r.request.params.get('status'))).toEqual(['IN_REVIEW']);
    first[0].flush({ items: [{ id: 'TSK-1', status: 'IN_REVIEW', containerNo: 'MSCU1234567', subTasks: [{ id: 'TSK-2', status: 'COMPLETED', containerNo: 'TGHU7654321' }] }], total: 1 });
    await settle();

    const c = f.componentInstance;
    expect(c.activeFilterCount()).toBe(0);
    expect(c.selects().some((s) => s.key === 'status')).toBe(false);
    c.reset();
    expect(c.applied().status).toBe('Review');

    const el: HTMLElement = f.nativeElement;
    expect(el.textContent).toContain('MSCU1234567');
    expect(el.textContent).toContain('In Review');
    expect(el.textContent).not.toContain('TGHU7654321'); // a step that is not in review
    [...el.querySelectorAll('button')].find((b) => b.textContent!.includes('Mark completed'))!.click();
    http.expectOne((r) => r.method === 'POST' && r.url.endsWith('/tasks/TSK-1/complete')).flush({});
    await settle();
    expect(list().at(-1)?.request.params.get('status')).toBe('IN_REVIEW'); // the page is read again
  });
});
