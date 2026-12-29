/**
 * Placeholder values for report fields that have no API yet (PN120 Reports, KPIs & Analytics Suite).
 * Every widget that shows one of these carries a "Demo" tag. Replace with real data as the APIs arrive.
 */
import { dayLabel } from './reports-data.service';

const DAY_MS = 86_400_000;

/** Deterministic wave so the demo charts look the same on every load. */
export const wave = (n: number, base: number, amp: number, seed = 1): number[] =>
  Array.from({ length: n }, (_, i) => Math.max(0, Math.round(base + amp * (0.6 * Math.sin(i * 0.9 + seed) + 0.4 * Math.cos(i * 1.7 + seed * 2)))));

/** Labels for the last `n` days ending today. */
export const lastDays = (n: number): string[] => Array.from({ length: n }, (_, i) => dayLabel(Date.now() - (n - 1 - i) * DAY_MS));

export const C = {
  blue: '#29a3e8',
  green: '#16aa69',
  amber: '#f5b324',
  orange: '#f07a2a',
  red: '#e04848',
  violet: '#7c4dd8',
  gray: '#94a3b8',
  navy: '#1d78d8',
};

export const pillFor = (s: string): string =>
  /critical|on hold|customs hold|held|rejected|full/i.test(s) ? 'red' : /delayed|warning|inspection|busy|pending|under/i.test(s) ? 'amber' : /available|on track|active|approved|cleared/i.test(s) ? 'green' : /transit/i.test(s) ? 'blue' : 'gray';

// ---- Report catalog (screen 2) ----
export interface DomainReport {
  /** Route segment under /reports/<domain>/. */
  key: string;
  /** Tab label. */
  tab: string;
  /** Alerts of one module only (the Alerts report's screen). */
  module?: string;
  /** False = planned, shown as a disabled "soon" tab. */
  built: boolean;
}

export interface CatalogDomain {
  id: string;
  title: string;
  blurb: string;
  icon: string;
  tone: string;
  /** Catalog tab (All Reports / Operations / ...) this domain appears under. */
  tab: string;
  reports: DomainReport[];
}

const soon = (tab: string): DomainReport => ({ key: tab.toLowerCase().replace(/[^a-z0-9]+/g, '-'), tab, built: false });

export const CATALOG_DOMAINS: CatalogDomain[] = [
  {
    id: 'yard', title: 'Gate Operations', blurb: 'Gate-In & Gate-Out, operations, movements', icon: 'grid_view', tone: 'blue', tab: 'Operations',
    reports: [
      { key: 'executive', tab: 'Executive KPI Dashboard', built: true },
      { key: 'gate-operations', tab: 'Gate Operations', built: true },
      soon('Yard Slot Allocation Summary'),
    ],
  },
  {
    id: 'yardmap', title: 'Yard Map Details', blurb: 'Block utilization, yard locations, container movement', icon: 'map', tone: 'sky', tab: 'Operations',
    reports: [
      { key: 'yard-utilization', tab: 'Yard Utilization & Block Heatmap', built: true },
      { key: 'location-list', tab: 'Location List', built: true },
      { key: 'movement-trend', tab: 'Container Movement', built: true },
    ],
  },
  {
    id: 'tasks', title: 'Task Operations', blurb: 'All, unassigned, in progress and completed tasks', icon: 'assignment', tone: 'amber', tab: 'Operations',
    reports: [{ key: 'task-list', tab: 'Task List', built: true }],
  },
  {
    id: 'equipment', title: 'Equipment & Assets', blurb: 'Maintenance status, fuel, utilization', icon: 'precision_manufacturing', tone: 'green', tab: 'Equipment',
    reports: [{ key: 'equipment-register', tab: 'Equipment Register', built: true }, { key: 'gate-master', tab: 'Gate Master', built: true }, { key: 'sensor-master', tab: 'Sensor Master', built: true }],
  },
  {
    id: 'gate', title: 'Gate & Appointments', blurb: 'Pre-advise, bookings, gate appointments', icon: 'event_available', tone: 'violet', tab: 'Operations',
    reports: [{ key: 'gate-passes', tab: 'Gate Pass Summary', built: true }, { key: 'gate-pass-list', tab: 'Gate Pass List', built: true }, soon('Appointment Adherence'), soon('Pre-advise vs Arrival')],
  },
  {
    id: 'containers', title: 'Containers & Inventory', blurb: 'Status, aging, location, yard map', icon: 'inventory_2', tone: 'sky', tab: 'Containers',
    reports: [{ key: 'dwell-aging', tab: 'Dwell Time & Aging', built: true }],
  },
  {
    id: 'customs', title: 'Customs & Compliance', blurb: 'Hold, clearance, custom release', icon: 'gavel', tone: 'red', tab: 'Compliance',
    reports: [{ key: 'customs-cha', tab: 'Customs / CHA Status', built: true }, soon('Customs Release Log')],
  },
  {
    id: 'exceptions', title: 'Exceptions & Alerts', blurb: 'Alerts, gate and task exceptions, holds', icon: 'warning_amber', tone: 'orange', tab: 'Containers',
    reports: [
      { key: 'alerts', tab: 'Alerts', built: true }, { key: 'gate-exceptions', tab: 'Gate Exceptions', built: true }, { key: 'task-exceptions', tab: 'Task Exceptions', built: true },
      { key: 'yard-exceptions', tab: 'Yard Exceptions', module: 'YARD', built: true },
      { key: 'operator-exceptions', tab: 'Operator Exceptions', module: 'OPERATOR', built: true },
      { key: 'hold-exceptions', tab: 'Hold Exceptions', module: 'HOLDS', built: true },
      { key: 'inventory-exceptions', tab: 'Inventory Exceptions', module: 'INVENTORY', built: true },
      { key: 'device-exceptions', tab: 'Device Exceptions', module: 'DEVICES', built: true },
      { key: 'security-exceptions', tab: 'Security Exceptions', module: 'SECURITY', built: true },
    ],
  },
  {
    id: 'audit', title: 'System & Audit', blurb: 'User activity logs, security, system configs', icon: 'admin_panel_settings', tone: 'gray', tab: 'Compliance',
    reports: [
      { key: 'user-activity', tab: 'User Activity / Login', built: true },
      { key: 'user-role-changes', tab: 'User & Role Changes', built: true },
      { key: 'gate-edits', tab: 'Gate Edits', built: true },
      { key: 'container-history', tab: 'Container History', built: true },
      { key: 'task-audit', tab: 'Task Audit', built: true },
      { key: 'alert-actions', tab: 'Alert Actions', built: true },
      { key: 'alert-emails', tab: 'Alert Emails / SMS Sent', built: true },
      { key: 'alert-settings-changes', tab: 'Alert Settings Changes', built: true },
      { key: 'device-status', tab: 'Device Status', built: true },
    ],
  },
];

/** Reports that were under Gate Operations before Yard Map Details: old links and saved schedules still find them. */
export const MOVED_REPORTS: Record<string, string> = {
  'yard/yard-utilization': 'yardmap/yard-utilization',
  'yard/location-list': 'yardmap/location-list',
  'yard/movement-trend': 'yardmap/movement-trend',
  'exceptions/holds': 'exceptions/hold-exceptions', // Hold & Clearance Aging (demo data), removed
};

export const builtCount = (d: CatalogDomain): number => d.reports.filter((r) => r.built).length;

// ---- Scheduled reports (screen 7) ----
export interface ScheduledReport {
  id: number;
  /** Backend schedule ID (UUID/string) when synced with the server. */
  serverId?: string;
  /** Latest delivery status from the backend (e.g. SENT, FAILED, PARTIAL). */
  lastRunStatus?: string;
  name: string;
  /** Inbuilt (a catalog report) or Custom (a Report Builder report). */
  kind: 'Inbuilt' | 'Custom';
  /** Catalog report key (Inbuilt) or saved report id (Custom). */
  report: string;
  frequency: 'Hourly' | 'Daily' | 'Weekly' | 'Monthly';
  /** HH:mm; for Hourly only the minutes count. */
  time: string;
  /** Weekly: 0 = Sunday .. 6; Monthly: day of the month 1..28. */
  day: number;
  format: 'Excel' | 'CSV';
  recipients: string;
  lastRun: string;
  nextRun: string;
  active: boolean;
}

// ---- Report builder (screens 3-6) ----
export const BUILDER_COLUMNS: { group: string; items: string[] }[] = [
  { group: 'Container', items: ['Container No.', 'In-Gate Time', 'Out-Gate Time', 'In-Gate Yard Status', 'Move Count', 'Dwell Days', 'Carrier', 'Gross Weight'] },
  { group: 'Equipment', items: ['Equipment ID', 'Type', 'Capacity', 'Speed', 'Fuel Level (L)', 'Engine Hours'] },
  { group: 'Performance', items: ['Efficiency (%)', 'Status', 'Fault Codes'] },
  { group: 'Operator', items: ['Operator Name', 'Shift', 'Logged-in Time'] },
];

const SAMPLE: Record<string, string[]> = {
  'Container No.': ['MSCU1234567', 'TRHU9876543', 'CMAU1122334', 'GESU1234567', 'OOCL1122334'],
  'In-Gate Time': ['24 Apr 06:12', '24 Apr 07:40', '24 Apr 09:05', '25 Apr 10:24', '25 Apr 11:48'],
  'Out-Gate Time': ['26 Apr 14:30', '—', '27 Apr 08:15', '—', '28 Apr 16:02'],
  'In-Gate Yard Status': ['Available', 'In Transit', 'On Hold', 'Available', 'To Inspection'],
  'Move Count': ['3', '2', '5', '1', '4'],
  'Dwell Days': ['2.4', '4.1', '12', '1.2', '7.5'],
  Carrier: ['Maersk', 'Hapag-Lloyd', 'CMA CGM', 'Evergreen', 'OOCL'],
  'Gross Weight': ['24,300 kg', '18,900 kg', '27,450 kg', '12,100 kg', '22,780 kg'],
  'Equipment ID': ['RS-01', 'RS-02', 'RS-03', 'RTG-03', 'ST-01'],
  Type: ['Reach Stacker', 'Reach Stacker', 'Reach Stacker', 'RTG Crane', 'Stacker'],
  Capacity: ['45 t', '45 t', '40 t', '40 t', '35 t'],
  Speed: ['22 km/h', '20 km/h', '24 km/h', '9 km/h', '18 km/h'],
  'Fuel Level (L)': ['182', '96', '140', '210', '64'],
  'Engine Hours': ['4,120', '3,860', '5,210', '6,740', '2,950'],
  'Efficiency (%)': ['92', '78', '88', '95', '71'],
  Status: ['Active', 'Idle', 'Active', 'Active', 'Maintenance'],
  'Fault Codes': ['—', 'P0217', '—', '—', 'E1042'],
  'Operator Name': ['R. Sharma', 'A. Khan', 'M. Singh', 'S. Patel', 'J. Doe'],
  Shift: ['Morning', 'Morning', 'Evening', 'Night', 'Mid-Day'],
  'Logged-in Time': ['06:00', '06:10', '14:00', '22:00', '10:00'],
};

export const sampleRows = (cols: string[]): string[][] => Array.from({ length: 5 }, (_, r) => cols.map((c) => SAMPLE[c]?.[r] ?? '—'));


// ---- Dwell & aging (screen 9) ----
export const TOP_AGING = [
  { id: 'MSCU1234567', age: 42, block: 'A5', status: 'On Hold', customer: 'ABC Logistics' },
  { id: 'TRHU9876543', age: 38, block: 'B12', status: 'In Transit', customer: 'Global Port' },
  { id: 'CMAU1122334', age: 35, block: 'C3', status: 'Customs Hold', customer: 'Oceanic Ltd' },
  { id: 'CMAU1122335', age: 31, block: 'D2', status: 'To Inspection', customer: 'Transworld' },
  { id: 'MSCU1234568', age: 28, block: 'F9', status: 'Available', customer: 'FastLink' },
];

// ---- Customs / CHA (screen 12) ----
export const CLEARANCE_TAT = { labels: ['0-12 Hrs', '12-24 Hrs', '24-48 Hrs', '48+ Hrs'], data: [320, 120, 64, 32], colors: [C.navy, C.green, C.amber, C.red] };
export const DOC_SUBMISSION = [
  { label: 'Approved', value: 46, color: C.blue },
  { label: 'Submitted', value: 28, color: C.green },
  { label: 'Pending', value: 16, color: C.amber },
  { label: 'Rejected', value: 10, color: C.red },
];
export const CHA_ROWS = [
  { name: 'ABC Customs', total: 145, held: 50, cleared: 85, under: 10, alerts: 2 },
  { name: 'Global Clearing', total: 141, held: 42, cleared: 84, under: 15, alerts: 0 },
  { name: 'Swift Logistics', total: 120, held: 35, cleared: 75, under: 10, alerts: 1 },
  { name: 'Transworld CHA', total: 120, held: 28, cleared: 82, under: 10, alerts: 0 },
  { name: 'Fast Forward', total: 100, held: 12, cleared: 78, under: 10, alerts: 1 },
];

// ---- Container movement & inventory (screen 14 / executive) ----
export const INVENTORY_STATUS = [
  { label: 'Import', value: 285, color: C.navy },
  { label: 'Export', value: 214, color: C.green },
  { label: 'Empty', value: 161, color: C.blue },
  { label: 'Transhipment', value: 205, color: C.amber },
  { label: 'On Hold', value: 27, color: C.red },
];
