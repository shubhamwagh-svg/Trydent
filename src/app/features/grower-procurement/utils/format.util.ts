export function formatInr(amount: number): string {
  return new Intl.NumberFormat('en-IN', {
    style: 'currency',
    currency: 'INR',
    maximumFractionDigits: 0,
  }).format(Number.isFinite(amount) ? amount : 0);
}

export function daysUntil(isoDate: string): number {
  const target = new Date(isoDate + 'T00:00:00');
  const now = new Date();
  now.setHours(0, 0, 0, 0);
  return Math.round((target.getTime() - now.getTime()) / (1000 * 60 * 60 * 24));
}

export function todayIso(): string {
  return new Date().toISOString().slice(0, 10);
}

export function nowTime(): string {
  const d = new Date();
  return `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
}

export function nowTimestamp(): string {
  return `${todayIso()} ${nowTime()}`;
}

export function downloadCsv(
  filename: string,
  headers: readonly string[],
  rows: readonly (readonly (string | number | boolean | undefined)[])[],
): void {
  const escape = (val: string | number | boolean | undefined): string => {
    const s = String(val ?? '');
    return /[",\n]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s;
  };
  const csv = [headers.map(escape).join(','), ...rows.map((r) => r.map(escape).join(','))].join('\n');
  const blob = new Blob([csv], { type: 'text/csv;charset=utf-8;' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  a.click();
  URL.revokeObjectURL(url);
}

export function downloadJson(filename: string, data: unknown): void {
  const blob = new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  a.click();
  URL.revokeObjectURL(url);
}

export function statusBadgeClass(status: string): string {
  const s = status.toLowerCase();
  if (
    s.includes('clear') ||
    s.includes('valid') ||
    s.includes('paid') ||
    s.includes('active') ||
    s.includes('pass') ||
    s.includes('palletized') ||
    s.includes('stored') ||
    s.includes('verified') ||
    s.includes('approved')
  ) {
    return 'b-emerald';
  }
  if (s.includes('hold') || s.includes('reject') || s.includes('fail') || s.includes('exceed') || s.includes('expired') || s.includes('suspend')) {
    return 'b-rose';
  }
  if (s.includes('pending') || s.includes('under qc') || s.includes('sample') || s.includes('packing') || s.includes('ready for approval') || s.includes('expir')) {
    return 'b-amber';
  }
  if (s.includes('planned') || s.includes('confirm') || s.includes('harvest') || s.includes('dispatch') || s.includes('received') || s.includes('graded')) {
    return 'b-sky';
  }
  return 'b-slate';
}
