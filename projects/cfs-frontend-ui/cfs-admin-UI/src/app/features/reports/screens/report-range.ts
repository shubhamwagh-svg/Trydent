import { filterWindow } from 'shared/components/molecules/date-picker/time-range-picker.component';

const iso = (d: Date): string => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;

/** The last `n` days ending today, as the date range picker holds them (yyyy-mm-dd, local days). */
export function lastDaysRange(n: number): { from: string; to: string } {
  const now = new Date();
  return { from: iso(new Date(now.getFullYear(), now.getMonth(), now.getDate() - (n - 1))), to: iso(now) };
}

/** Picked days as UTC ISO times for the API, whole local days; undefined for an open end. */
export function isoWindow(from: string, to: string): { from?: string; to?: string } {
  const { start, end } = filterWindow({ rangeFrom: from, rangeTo: to });
  return { from: start == null ? undefined : new Date(start).toISOString(), to: end == null ? undefined : new Date(end).toISOString() };
}

/** 18 Dec 2026 15:50, or — when there is no valid time. */
export function whenText(v: string | number | null | undefined): string {
  const t = v ? new Date(v).getTime() : NaN;
  return Number.isNaN(t) ? '—' : new Date(t).toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', hour12: false }).replace(',', '');
}
