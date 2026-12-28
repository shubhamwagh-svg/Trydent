import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TaskActionsComponent } from './task-header';

describe('Create Task menu', () => {
  it('offers one task, bulk upload and the Cascading Planner (no Manual Move)', () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const f = TestBed.createComponent(TaskActionsComponent);
    f.componentInstance.open.set(true);
    f.detectChanges();
    const items = [...(f.nativeElement as HTMLElement).querySelectorAll('[role="menuitem"] .font-bold')].map((a) => a.textContent!.trim());
    expect(items).toEqual(['Create one task', 'Bulk upload (Excel)', 'Cascading Planner']);
  });
});
