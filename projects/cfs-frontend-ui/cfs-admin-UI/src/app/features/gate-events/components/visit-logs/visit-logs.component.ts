import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { TranslatePipe } from 'shared/pipes';

/** One line of the Logs: who did what, when (GET /gate/visits/{id} audits, and the review fields). */
export interface VisitLog {
  at: number;
  who: string;
  action: string;
  /** "Container no.: MSCU1 → MSCU2" */
  changes: string[];
  notes: string;
}

const FIELD_LABELS: Record<string, string> = { containernumber: 'Container no.', size: 'Size', trucknumber: 'Truck no.', sealno: 'Seal no.', status: 'Status' };
const label = (k: string): string => FIELD_LABELS[k.toLowerCase()] ?? k;
const ACTIONS: [RegExp, string][] = [[/^CREATED?$/i, 'Created'], [/CORRECT|EDIT|UPDATE/i, 'Edited'], [/APPROV|ACTIV|VERIF/i, 'Marked as Active'], [/REJECT/i, 'Rejected'], [/FLAG/i, 'Flagged for inspection']];
const msOf = (v: unknown): number => {
  const t = v ? Date.parse(String(v)) : NaN;
  return Number.isNaN(t) ? 0 : t;
};
const actionOf = (code: string): string =>
  ACTIONS.find(([re]) => re.test(code))?.[1] ?? code.replace(/_/g, ' ').toLowerCase().replace(/^\w/, (ch) => ch.toUpperCase());

/** The visit's logs, newest first: its audit records, plus the Mark as Active (approve) the server keeps on the visit only. */
export function visitLogs(raw: any): VisitLog[] {
  const list = raw?.audits ?? raw?.Audits;
  const audits: any[] = Array.isArray(list) ? list : [];
  const logs: VisitLog[] = audits.map((a) => {
    let changes: string[] = [];
    try {
      const c = JSON.parse(String(a.changes ?? a.Changes ?? '') || '{}');
      // { field: { old, new } } today; a list of { Field, OldValue, NewValue } (what the screen sends) also works.
      changes = Array.isArray(c)
        ? c.map((x: any) => `${label(String(x.field ?? x.Field ?? ''))}: ${(x.oldValue ?? x.OldValue) || '—'} → ${(x.newValue ?? x.NewValue) || '—'}`)
        : Object.entries(c ?? {}).map(([k, v]: [string, any]) => `${label(k)}: ${v?.old || '—'} → ${v?.new || '—'}`);
    } catch {
      changes = [];
    }
    // The status before and after (log columns PreviousStatus / NewStatus), unless the change list already says it.
    const prev = String(a.previousStatus ?? a.PreviousStatus ?? '');
    const next = String(a.newStatus ?? a.NewStatus ?? '');
    if (prev && next && prev !== next && !changes.some((x) => x.startsWith('Status:'))) changes.push(`Status: ${prev} → ${next}`);
    return {
      at: msOf(a.updatedAt ?? a.UpdatedAt ?? a.createdAt ?? a.CreatedAt),
      who: String(a.userName ?? a.UserName ?? a.updatedBy ?? a.UpdatedBy ?? '') || 'Unknown user',
      action: actionOf(String(a.action ?? a.Action ?? '')),
      changes,
      notes: String(a.notes ?? a.Notes ?? ''),
    };
  });
  // Approve keeps who / when on the visit itself (no audit record yet): shown unless an audit already says so.
  const reviewedAt = msOf(raw?.reviewedAt ?? raw?.ReviewedAt);
  if (reviewedAt && !logs.some((l) => l.action === 'Marked as Active' && Math.abs(l.at - reviewedAt) < 60_000)) {
    logs.push({
      at: reviewedAt,
      who: String(raw?.reviewedByUserName ?? raw?.ReviewedByUserName ?? '') || 'Unknown user',
      action: actionOf(String(raw?.reviewStatus ?? raw?.ReviewStatus ?? 'Approved')),
      changes: [],
      notes: String(raw?.reviewNotes ?? raw?.ReviewNotes ?? ''),
    });
  }
  // An edit the server recorded only on the visit (no audit record).
  const editedAt = msOf(raw?.lastEditedAt ?? raw?.LastEditedAt);
  if (editedAt && !logs.some((l) => l.action === 'Edited')) {
    logs.push({ at: editedAt, who: String(raw?.lastEditedByUserName ?? raw?.LastEditedByUserName ?? '') || 'Unknown user', action: 'Edited', changes: [], notes: '' });
  }
  return logs.sort((a, b) => b.at - a.at);
}

/** Logs of a gate visit (every Gate Events detail page): who changed what, and when. */
@Component({
  selector: 'app-visit-logs',
  standalone: true,
  imports: [TranslatePipe],
  templateUrl: './visit-logs.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class VisitLogsComponent {
  /** The raw visit from GET /gate/visits/{id} (its audits and review fields). */
  public readonly visit = input<unknown>();
  public readonly logs = computed(() => visitLogs(this.visit()));

  public when(t: number): string {
    return t ? new Date(t).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', hour12: false }) : '—';
  }
}
