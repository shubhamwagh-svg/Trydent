import { SheetSpec, writeXlsx } from 'shared/utility/xlsx';
import { TPriority, TType } from '../../task-models';

/** Bulk task upload: the Excel template and how its rows are read. No API calls here. */

/** Task types a bulk task can have, with the words accepted in the file (Import = Drop, Export = Pickup, as on screen). */
export const BULK_TYPES: { value: TType; label: string; words: string[] }[] = [
  { value: 'Drop', label: 'Import', words: ['import', 'drop'] },
  { value: 'Pickup', label: 'Export', words: ['export', 'pickup'] },
  { value: 'Rehandle', label: 'Rehandle', words: ['rehandle'] },
  { value: 'Empty', label: 'Empty', words: ['empty'] },
];
export const BULK_SIZES = ['20FT', '40FT', '45FT'];
const PRIORITY_WORDS: TPriority[] = ['High', 'Medium', 'Low'];
/** Container types: `value` is what the API takes; `read` recognises the file's text (the ISO code's letter included, e.g. 45R1). */
export const CONTAINER_TYPES: { value: string; label: string; read: RegExp }[] = [
  { value: 'DRY', label: 'Dry', read: /^(dry|gp|dc|dv|hc|hq|general|standard|high ?cube)\b|^\w{2}[GV]\w$/i },
  { value: 'REEFER', label: 'Reefer', read: /^(reefer|rf|refrigerated)\b|^\w{2}[RH]\w$/i },
  { value: 'OPEN_TOP', label: 'Open Top', read: /^(open[ _]?top|ot)\b|^\w{2}U\w$/i },
  { value: 'FLAT_RACK', label: 'Flat Rack', read: /^(flat|fr\b)|^\w{2}P\w$/i },
  { value: 'TANK', label: 'Tank', read: /^(tank|tk)\b|^\w{2}T\w$/i },
];

export type Key = 'container' | 'size' | 'kind' | 'type' | 'source' | 'dest' | 'start' | 'priority' | 'remarks';
/** A row as typed in the file; `line` is its row number in the sheet (header = 1). */
export type RawRow = Record<Key, string> & { line: number };

const COLUMNS: { key: Key; header: string; width: number; example: string; help: string; aliases: string[] }[] = [
  { key: 'container', header: 'Container Number *', width: 20, example: 'MSCU1234567', help: 'Required. 4 letters + 7 digits', aliases: ['container', 'container no'] },
  { key: 'size', header: 'Size *', width: 9, example: '40FT', help: 'Required. 20FT, 40FT or 45FT', aliases: ['container size'] },
  { key: 'kind', header: 'Container Type *', width: 18, example: 'Dry', help: 'Required. Dry, Reefer, Open Top, Flat Rack or Tank', aliases: ['type', 'type of container'] },
  // Optional: an empty cell takes the value chosen on the screen.
  { key: 'type', header: 'Task Type', width: 13, example: 'Import', help: 'Optional. Import, Export, Rehandle or Empty', aliases: [] },
  { key: 'source', header: 'Source Location', width: 18, example: 'A-1-A-G', help: 'Optional. The current yard location is used when empty', aliases: ['source'] },
  { key: 'dest', header: 'Destination Location', width: 22, example: 'C-23-G', help: 'Optional. A block (C), a slot (C-23-G or C-23-G-1), GATE IN or GATE OUT', aliases: ['destination', 'block', 'zone', 'destination block/zone'] },
  { key: 'start', header: 'Planned Date/Time', width: 21, example: '31/12/2026 14:30', help: 'Optional. DD/MM/YYYY HH:MM (24 hour)', aliases: ['planned date', 'planned time', 'planned start time'] },
  { key: 'priority', header: 'Priority', width: 11, example: 'Medium', help: 'Optional. High, Medium or Low', aliases: [] },
  { key: 'remarks', header: 'Remarks', width: 30, example: 'Priority customer', help: 'Optional', aliases: ['remark', 'notes'] },
];

/** The Excel template: an empty Tasks sheet and an Instructions sheet. */
export function buildTaskTemplate(): Uint8Array {
  const at = (k: Key) => COLUMNS.findIndex((c) => c.key === k);
  const tasks: SheetSpec = {
    name: 'Tasks',
    header: true,
    rows: [COLUMNS.map((c) => c.header)],
    widths: COLUMNS.map((c) => c.width),
    lists: { [at('size')]: BULK_SIZES, [at('kind')]: CONTAINER_TYPES.map((t) => t.label), [at('type')]: BULK_TYPES.map((t) => t.label), [at('priority')]: PRIORITY_WORDS },
  };
  const instructions: SheetSpec = {
    name: 'Instructions',
    header: true,
    widths: [26, 90, 20],
    rows: [
      ['Column', 'What to enter', 'Example'],
      ...COLUMNS.map((c) => [c.header, c.help, c.example]),
      [],
      ['How to use', 'One container per row in the Tasks sheet, from row 2. Columns with * are required.', ''],
      ['', 'The other columns are optional: an empty cell takes the value chosen on the screen.', ''],
      ['', 'Save the file, then Tasks > Create Task > Bulk upload > Upload Excel.', ''],
    ],
  };
  return writeXlsx([tasks, instructions]);
}

const norm = (v: string) => v.toLowerCase().replace(/[^a-z0-9]/g, '');
export const tidyNo = (v: string) => v.replace(/[\s-]+/g, '').toUpperCase();

/** The sheet's rows (header first) by column; empty rows are skipped. */
export function parseTaskRows(rows: string[][]): RawRow[] {
  const headerAt = rows.findIndex((r) => r.some((c) => c?.trim()));
  if (headerAt < 0) return [];
  const header = rows[headerAt].map((h) => norm(h ?? ''));
  const index = COLUMNS.map((c) => [c.key, header.findIndex((h) => [c.header, ...c.aliases].map(norm).includes(h))] as const);
  if (index.find(([k]) => k === 'container')![1] < 0) throw new Error('The file has no "Container Number" column. Please use the downloaded template.');
  return rows
    .map((r, i) => ({ r, line: i + 1 }))
    .slice(headerAt + 1)
    .filter(({ r }) => r.some((c) => c?.trim()))
    .map(({ r, line }) => {
      const row = { line } as RawRow;
      for (const [k, at] of index) row[k] = (at < 0 ? '' : (r[at] ?? '')).trim();
      row.container = tidyNo(row.container);
      return row;
    });
}

export const typeOf = (v: string): TType | undefined => BULK_TYPES.find((t) => t.words.includes(norm(v)))?.value;
export const priorityOf = (v: string): TPriority | undefined => PRIORITY_WORDS.find((p) => norm(p) === norm(v));
/** "Block C" / "zone c" -> C; anything else upper case. */
export const placeOf = (v: string): string => v.trim().toUpperCase().replace(/\s+/g, ' ').replace(/^(BLOCK|ZONE) /, '');

/**
 * A date cell as epoch ms (local time), NaN when it is not a date: an Excel date (days since 1899-12-30), DD/MM/YYYY HH:MM
 * or YYYY-MM-DD HH:MM (also the screen's datetime-local value).
 */
export function startOf(v: string): number {
  const s = v.trim();
  if (/^\d{5}(\.\d+)?$/.test(s)) {
    const d = new Date(Math.round((Number(s) - 25569) * 1440) * 60_000); // to the minute
    return new Date(d.getUTCFullYear(), d.getUTCMonth(), d.getUTCDate(), d.getUTCHours(), d.getUTCMinutes()).getTime();
  }
  const dmy = /^(\d{1,2})[/.-](\d{1,2})[/.-](\d{4})(?:[ T]+(\d{1,2}):(\d{2})(?::\d{2})?)?$/.exec(s);
  const ymd = /^(\d{4})-(\d{1,2})-(\d{1,2})(?:[ T]+(\d{1,2}):(\d{2})(?::\d{2})?)?$/.exec(s);
  const p = dmy ? [dmy[3], dmy[2], dmy[1], dmy[4], dmy[5]] : ymd ? ymd.slice(1) : null;
  if (!p) return NaN;
  const [y, mo, d, h, mi] = p.map((x) => Number(x ?? 0));
  const out = new Date(y, mo - 1, d, h, mi);
  return out.getMonth() === mo - 1 && out.getDate() === d && h < 24 && mi < 60 ? out.getTime() : NaN; // 31/02 is refused
}

export const kindOf = (v: string) => CONTAINER_TYPES.find((t) => t.read.test(v.trim()));
/** "20", "40' HC", "45ft" -> 20FT / 40FT / 45FT. */
export const sizeOf = (v: string): string | undefined => {
  const ft = /^\s*(20|40|45)(?!\d)/.exec(v)?.[1];
  return ft && `${ft}FT`;
};
