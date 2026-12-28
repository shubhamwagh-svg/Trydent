import { describe, expect, it } from 'vitest';
describe('taskNo: one number for a linked task', () => {
  it('a Sub task shows its Main task\'s number; a normal task its own', async () => {
    const { taskNo } = await import('./task-models');
    const sub = { id: 'TSK-000002', groupId: 'GRP-1' } as any;
    const main = { id: 'TSK-000003', groupId: 'GRP-1', subTasks: [sub] } as any;
    expect(taskNo(sub, [main, sub])).toBe('TSK-000003');
    expect(taskNo({ id: 'TSK-000009', groupId: 'GRP-1' } as any, [main])).toBe('TSK-000003'); // same group, not listed under the Main
    expect(taskNo(main, [main])).toBe('TSK-000003');
    expect(taskNo({ id: 'TSK-000010' } as any, [main])).toBe('TSK-000010');
  });
});
