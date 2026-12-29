import { TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { OperatorShiftDto, TaskApi, todayIstDate } from 'app/features/tasks/task-api';
import { AuthService } from 'core/services/auth/auth.service';
import { OperatorStore } from '../operator.store';
import { ProfileComponent } from './profile.component';

const shift = (overrides: Partial<OperatorShiftDto> = {}): OperatorShiftDto => ({
  date: todayIstDate(),
  status: 'ON_DUTY',
  startedAt: Date.now() - 3_600_000,
  endedAt: null,
  breakStartedAt: null,
  breakTotalMs: 0,
  breaks: [],
  ...overrides,
});

describe('Break / Status (API-bound)', () => {
  it('loads shift, starts shift when not started, toggles breaks, and ends shift via APIs', () => {
    const start = Date.now() - 3_600_000;
    const breakAt = Date.now() - 5 * 60_000 - 7_000;
    const api = {
      operatorShift: vi.fn(() => of(shift({ status: 'NOT_STARTED', startedAt: null }))),
      startOperatorShift: vi.fn(() => of(shift({ status: 'ON_DUTY', startedAt: start }))),
      startOperatorBreak: vi.fn(() => of(shift({ status: 'ON_BREAK', startedAt: start, breakStartedAt: breakAt }))),
      endOperatorBreak: vi.fn(() => of(shift({ status: 'ON_DUTY', startedAt: start, breakStartedAt: null, breakTotalMs: 5 * 60_000 + 7_000 }))),
      endOperatorShift: vi.fn(() => of(shift({ status: 'ENDED', startedAt: start, endedAt: Date.now() }))),
    };
    const s = {
      key: () => 'ravi',
      name: () => 'Ravi',
      profile: signal({ id: 'op-1', name: 'Ravi', badge: 'OP100', equipment: 'RS-01', equipmentId: 'RS-01', shift: 'Morning', zone: 'B', status: 'On Duty' }),
      loadProfile: vi.fn(),
      duty: signal<'On Duty' | 'On Break'>('On Duty'),
      shiftEnded: signal(false),
      pending: () => [],
      online: () => true,
      say: vi.fn(),
      confirm: vi.fn((m: { actions: { run?: () => void }[] }) => m.actions[0]?.run?.()),
    };
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: TaskApi, useValue: api },
        { provide: OperatorStore, useValue: s },
        { provide: AuthService, useValue: { logout: vi.fn() } },
      ],
    });
    const c = TestBed.createComponent(ProfileComponent).componentInstance;

    expect(api.operatorShift).toHaveBeenCalledWith(todayIstDate());
    expect(s.loadProfile).toHaveBeenCalled();
    expect(c.notStarted()).toBe(true);
    expect(c.identityLine()).toBe('Ravi · OP100 · RS-01');

    c.startShift();
    expect(api.startOperatorShift).toHaveBeenCalledTimes(1);
    expect(c.status().text).toBe('On Duty');

    c.toggle(); // Start Break
    expect(api.startOperatorBreak).toHaveBeenCalledTimes(1);
    expect([c.onBreak(), s.duty(), c.status().text]).toEqual([true, 'On Break', 'On Break']);

    c.now.set(breakAt + 5 * 60_000 + 7_000);
    expect([c.breakNow(), c.times()[2].value]).toEqual(['5:07', '5m']);

    c.toggle(); // End Break
    expect(api.endOperatorBreak).toHaveBeenCalledTimes(1);
    expect([c.onBreak(), s.duty()]).toEqual([false, 'On Duty']);

    c.endShift();
    expect(api.endOperatorShift).toHaveBeenCalledTimes(1);
    expect([c.shift().ended, s.shiftEnded()]).toEqual([true, true]);
  });
});
