import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { vi } from 'vitest';
import { LIVE_POLL_MS } from 'core/services/live-refresh.service';
import { TaskListComponent } from './task-list.component';

describe('Task List: live timer and event refreshes', () => {
  it('asks for the tasks when opened, then refreshes quietly on the live timer when signed in', async () => {
    vi.useFakeTimers();
    sessionStorage.setItem('cfs_admin_token', 'test');
    try {
      TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
      const http = TestBed.inject(HttpTestingController);
      const f = TestBed.createComponent(TaskListComponent);
      f.detectChanges();
      await vi.advanceTimersByTimeAsync(0);
      const opened = http.match((q) => /\/tasks$/.test(q.url));
      expect(opened.length).toBeGreaterThan(0); // the list on open
      opened.forEach((r) => r.flush({ items: [], totalCount: 0 }));
      await vi.advanceTimersByTimeAsync(LIVE_POLL_MS + 500);
      const timed = http.match((q) => /\/tasks$/.test(q.url));
      expect(timed.length).toBeGreaterThan(0);
      timed.forEach((r) => r.flush({ items: [], totalCount: 0 }));
    } finally {
      sessionStorage.removeItem('cfs_admin_token');
      vi.useRealTimers();
    }
  });
});
