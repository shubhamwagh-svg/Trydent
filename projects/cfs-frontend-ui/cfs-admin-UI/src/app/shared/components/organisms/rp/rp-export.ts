import { RpKpiData, RpSeries, RpSlice } from './rp-widgets';

export interface RpSection {
  title: string;
  head: string[];
  rows: (string | number)[][];
  /**
   * Columns merged down a group of rows: the rows in a run with the same value in the first listed column form a group.
   * Excel gets one tall cell per group; the CSV keeps the value on the group's first row only.
   */
  merge?: number[];
}

/** For each row, how many rows its group spans (on its first row) or 0 (a later row of the group); all 1 without merge. */
export function mergeSpans(s: RpSection): number[] {
  const key = s.merge?.[0];
  if (key === undefined) return s.rows.map(() => 1);
  const spans = s.rows.map(() => 0);
  for (let i = 0; i < s.rows.length; ) {
    let j = i + 1;
    while (j < s.rows.length && s.rows[j][key] === s.rows[i][key]) j++;
    spans[i] = j - i;
    i = j;
  }
  return spans;
}

export const kpiSection = (kpis: RpKpiData[]): RpSection => ({
  title: 'KPIs',
  head: ['Metric', 'Value', 'Change', 'Data Source'],
  rows: kpis.map((k) => [k.label, k.unit ? `${k.value} ${k.unit}` : k.value, k.delta ?? '', k.demo ? 'Demo' : 'Live']),
});

export const seriesSection = (title: string, labels: string[], series: RpSeries[]): RpSection => ({
  title,
  head: ['Label', ...series.map((s) => s.name)],
  rows: labels.map((l, i) => [l, ...series.map((s) => s.data[i] ?? 0)]),
});

export const sliceSection = (title: string, slices: RpSlice[]): RpSection => {
  const total = slices.reduce((a, s) => a + s.value, 0) || 1;
  return { title, head: ['Category', 'Count', 'Share %'], rows: slices.map((s) => [s.label, s.value, Math.round((s.value / total) * 100)]) };
};

const esc = (v: string | number): string => `"${String(v).replace(/"/g, '""')}"`;

const escHtml = (v: string | number): string =>
  String(v)
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;')
    // A line break in a value stays inside its Excel cell.
    .replace(/\n/g, '<br style="mso-data-placement: same-cell;" />');

/** Downloads the sections as one CSV: a title block, then each section under its own heading, separated by a blank line. */
export function downloadCsv(file: string, reportName: string, range: string, sections: RpSection[]): void {
  const lines: string[] = [[esc('Report'), esc(reportName)].join(','), [esc('Date Range'), esc(range)].join(','), [esc('Generated'), esc(new Date().toLocaleString())].join(',')];
  for (const s of sections) {
    const spans = mergeSpans(s);
    const cols = new Set(s.merge ?? []);
    lines.push('', esc(s.title), s.head.map(esc).join(','), ...s.rows.map((r, i) => r.map((c, k) => esc(spans[i] === 0 && cols.has(k) ? '' : c)).join(',')));
  }
  // BOM so Excel reads UTF-8 (arrows, dashes) correctly.
  const a = document.createElement('a');
  a.href = URL.createObjectURL(new Blob(['\uFEFF' + lines.join('\r\n')], { type: 'text/csv;charset=utf-8' }));
  a.download = `${file}-${new Date().toISOString().slice(0, 10)}.csv`;
  a.click();
  URL.revokeObjectURL(a.href);
}

/** Downloads the sections as an Excel (.xls) workbook with formatted section tables. */
export function downloadExcel(file: string, reportName: string, range: string, sections: RpSection[]): void {
  const sectionTables = sections
    .map((s) => ({ s, spans: mergeSpans(s), cols: new Set(s.merge ?? []) }))
    .map(
      ({ s, spans, cols }) => `
        <h3 style="color: #0f172a; margin: 18px 0 6px;">${escHtml(s.title)}</h3>
        <table>
          <thead>
            <tr style="background-color: #1e3a8a; color: #ffffff; font-weight: bold;">
              ${s.head.map((h) => `<th>${escHtml(h)}</th>`).join('')}
            </tr>
          </thead>
          <tbody>
            ${s.rows
              .map(
                (r, idx) => `
                  <tr style="background-color: ${idx % 2 === 0 ? '#ffffff' : '#f8fafc'};">
                    ${r
                      .map((cell, k) =>
                        !cols.has(k) ? `<td>${escHtml(cell)}</td>` : spans[idx] === 0 ? '' : `<td rowspan="${spans[idx]}" style="vertical-align: top; font-weight: bold; background-color: #ffffff;">${escHtml(cell)}</td>`,
                      )
                      .join('')}
                  </tr>`,
              )
              .join('')}
          </tbody>
        </table>`,
    )
    .join('');

  const html = `
    <html xmlns:o="urn:schemas-microsoft-com:office:office" xmlns:x="urn:schemas-microsoft-com:office:excel" xmlns="http://www.w3.org/TR/REC-html40">
      <head>
        <meta http-equiv="Content-Type" content="text/html; charset=UTF-8" />
        <style>
          table { border-collapse: collapse; width: 100%; font-family: 'Segoe UI', Arial, sans-serif; font-size: 11pt; }
          th, td { border: 1px solid #cbd5e1; padding: 8px 12px; text-align: left; }
        </style>
      </head>
      <body>
        <h2 style="color: #0f172a; margin-bottom: 4px;">${escHtml(reportName)}</h2>
        <p style="color: #64748b; font-size: 10pt; margin-top: 0;">Date Range: <b>${escHtml(range)}</b> | Generated: <b>${escHtml(new Date().toLocaleString())}</b></p>
        ${sectionTables}
      </body>
    </html>`;

  const a = document.createElement('a');
  a.href = URL.createObjectURL(new Blob(['\uFEFF' + html], { type: 'application/vnd.ms-excel;charset=utf-8;' }));
  a.download = `${file}-${new Date().toISOString().slice(0, 10)}.xls`;
  a.click();
  URL.revokeObjectURL(a.href);
}
