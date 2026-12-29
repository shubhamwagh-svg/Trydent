import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, Router, provideRouter } from '@angular/router';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { TaskApi } from 'app/features/tasks/task-api';
import { TaskRealtimeEvents } from 'app/features/tasks/task-realtime-events';
import { Task, TaskStore } from 'app/features/tasks/task-store';
import { AuthService } from 'core/services/auth/auth.service';
import { OperatorPrefs } from '../operator-prefs';
import { OperatorStore } from '../operator.store';
import { OperatorTaskList } from '../operator-task-list';
import { TaskExecComponent } from './task-exec.component';

const makeTask = (id: string, status: Task['status'], extra: Partial<Task> = {}): Task =>
  ({
    id,
    type: 'Pickup',
    priority: 'Medium',
    status,
    container: 'MSKU1234567',
    source: 'A-1-A',
    dest: 'B-1-B',
    equipment: 'RS-01',
    operator: 'Ravi',
    due: 0,
    sla: 'On Track',
    created: 0,
    site: 'Site 1',
    ...extra,
  }) as Task;

describe('TaskExecComponent: SignalR-driven autoDone completion', () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  function setup(initial: Task[], openId: string, serverStatus: Task['status'] = 'In Progress') {
    localStorage.clear();
    const latest = signal<Task[]>(initial);
    const taskStatus = vi.fn(() => of(serverStatus));
    const storeMock = {
      latest,
      loading: signal(false),
      error: signal(''),
      changed: signal(0),
      watchLive: () => of(undefined),
      refresh: vi.fn(),
      setStatus: vi.fn(() => of({})),
      assign: vi.fn(() => of({})),
      completeThrough: vi.fn(() => of({})),
    };
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        {
          provide: ActivatedRoute,
          useValue: {
            paramMap: of(convertToParamMap({ id: openId })),
            queryParamMap: of(convertToParamMap({})),
            snapshot: { queryParamMap: convertToParamMap({}) },
          },
        },
        { provide: TaskStore, useValue: storeMock }, { provide: OperatorTaskList, useValue: storeMock },
        { provide: TaskApi, useValue: { taskStatus, recentYardEvents: () => of([]) } },
        { provide: AuthService, useValue: { userName: signal('Ravi'), getUserId: () => 'u-1' } },
      ],
    });
    // No Leaflet map in these tests (on the real screen it always shows).
    vi.spyOn(TestBed.inject(OperatorPrefs), 'shows').mockImplementation((_g, k) => k !== 'map');
    const bus = TestBed.inject(TaskRealtimeEvents);
    const opStore = TestBed.inject(OperatorStore);
    const router = TestBed.inject(Router);
    const navigate = vi.spyOn(router, 'navigate').mockResolvedValue(true);
    const completedOnServer = vi.spyOn(opStore, 'completedOnServer');
    const fixture = TestBed.createComponent(TaskExecComponent);
    fixture.detectChanges();
    TestBed.flushEffects();
    return { fixture, setStatus: storeMock.setStatus, component: fixture.componentInstance, latest, bus, opStore, taskStatus, navigate, completedOnServer };
  }

  it('triggers autoDone once on SignalR completion event, shows Task Completed popup, and navigates to next cascading step', async () => {
    const sub1 = makeTask('TSK-SUB1', 'In Progress');
    const main = makeTask('TSK-MAIN', 'Waiting', { dependsOn: ['TSK-SUB1'], subTasks: [sub1] });
    const { bus, latest, taskStatus, opStore, navigate, completedOnServer } = setup([main, sub1], 'TSK-SUB1', 'In Progress');

    // Initial open check returned In Progress -> modal not shown yet
    expect(opStore.modal()).toBeNull();

    // Hardware completes task -> SignalR emits TaskStatusUpdated(COMPLETED)
    taskStatus.mockReturnValue(of('Completed'));
    bus.publish(bus.reset(), { taskId: 'TSK-SUB1', status: 'COMPLETED' });

    expect(taskStatus).toHaveBeenCalledTimes(2);
    expect(completedOnServer).toHaveBeenCalledTimes(1);
    expect(opStore.modal()?.title).toBe('Task Completed');

    // Subsequent store refresh with Completed status must NOT re-trigger autoDone
    latest.set([{ ...main }, { ...sub1, status: 'Completed' }]);
    TestBed.flushEffects();
    expect(completedOnServer).toHaveBeenCalledTimes(1);

    await vi.advanceTimersByTimeAsync(5_000);
    expect(opStore.modal()).toBeNull();
    expect(navigate).toHaveBeenCalledWith(['/stacker-operator/task', 'TSK-MAIN']);
  });

  it('triggers autoDone once when TaskStore refreshes active task to Completed without a task-specific event (e.g. reconnect resync)', async () => {
    const t = makeTask('TSK-1', 'In Progress');
    const { latest, opStore, navigate, completedOnServer } = setup([t], 'TSK-1', 'In Progress');

    latest.set([{ ...t, status: 'Completed' }]);
    TestBed.flushEffects();

    expect(completedOnServer).toHaveBeenCalledTimes(1);
    expect(opStore.modal()?.title).toBe('Task Completed');

    await vi.advanceTimersByTimeAsync(5_000);
    expect(navigate).toHaveBeenCalledWith(['/stacker-operator/tasks']);
  });

  it('does not trigger autoDone when Confirm Drop already completed the task locally', () => {
    const t = makeTask('TSK-1', 'In Progress');
    const { component, latest, taskStatus, opStore, navigate, completedOnServer } = setup([t], 'TSK-1', 'In Progress');

    taskStatus.mockReturnValue(of('Completed'));
    component.checkDrop();
    expect(opStore.modal()).toBeNull(); // a note only
    expect(navigate).toHaveBeenCalledWith(['/stacker-operator/tasks']);
    expect(completedOnServer).toHaveBeenCalledTimes(1);

    latest.set([{ ...t, status: 'Completed' }]);
    TestBed.flushEffects();
    expect(completedOnServer).toHaveBeenCalledTimes(1);
    expect(opStore.modal()).toBeNull();
  });

  it('Complete before the yard reports the drop sends the task to Review, with no popup', () => {
    const { component, opStore, setStatus, navigate, completedOnServer } = setup([makeTask('TSK-1', 'In Progress')], 'TSK-1');
    const say = vi.spyOn(opStore, 'say');
    component.checkDrop();
    expect(setStatus).toHaveBeenCalledWith('TSK-1', 'Review');
    expect(opStore.modal()).toBeNull();
    expect(say).toHaveBeenCalledWith(expect.stringContaining('gone in review'), 'info');
    expect(navigate).toHaveBeenCalledWith(['/stacker-operator/tasks'], { queryParams: { tab: 'review' } });
    expect(completedOnServer).not.toHaveBeenCalled();
  });

  it('a refused Review stays on the task and shows the error; a drop reported in between finishes it', () => {
    const { component, opStore, setStatus, taskStatus, navigate, completedOnServer } = setup([makeTask('TSK-1', 'In Progress')], 'TSK-1');
    setStatus.mockReturnValue(throwError(() => ({ status: 400, error: { message: 'One or more errors occurred!', errors: { generalErrors: ['Invalid status value.'] } } })) as never);
    component.checkDrop();
    expect(opStore.modal()?.tone).toBe('danger');
    expect(opStore.modal()?.body).toContain('could not go in review');
    expect(component.checking()).toBe(false);
    expect(navigate).not.toHaveBeenCalled();

    opStore.closeModal();
    taskStatus.mockReturnValueOnce(of('In Progress')).mockReturnValueOnce(of('Completed'));
    component.checkDrop();
    expect(opStore.modal()).toBeNull();
    expect(completedOnServer).toHaveBeenCalledTimes(1);
  });

  it('does not trigger autoDone when opening an already-Completed task', () => {
    const t = makeTask('TSK-DONE', 'Completed');
    const { opStore, completedOnServer } = setup([t], 'TSK-DONE', 'Completed');
    expect(completedOnServer).not.toHaveBeenCalled();
    expect(opStore.modal()).toBeNull();
  });
});
