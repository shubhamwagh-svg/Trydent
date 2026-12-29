import type { GateEventItem } from './gate-events.component';
import { checkDeparture } from './components/departure-validation/departure-check';
import { containerUnread } from './gate-events.util';

/**
 * Exception rows for Exception Arrivals (PN120 board M09 screen 5) and Outbound Exceptions (screen 10).
 * One row per issue found on an event, from real data only. Tabs with no data source yet are marked demo.
 */
export type ExceptionTab = 'all' | 'nogatepass' | 'unmatched' | 'lowconf' | 'damaged' | 'wrong' | 'unauthorized' | 'hold' | 'docs';

export interface GateIssue {
  /** Tab the issue belongs to. */
  tab: ExceptionTab;
  type: string;
  detail: string;
  status: 'Exception' | 'Review' | 'Stop';
}

export const EXCEPTION_TABS: Record<'in' | 'out', { id: ExceptionTab; label: string; demo: boolean }[]> = {
  in: [
    { id: 'all', label: 'COMMON.ALL', demo: false },
    { id: 'nogatepass', label: 'GATE_EVENTS.EXC_NO_GATE_PASS', demo: true },
    { id: 'unmatched', label: 'GATE_EVENTS.EXC_UNMATCHED_OCR', demo: false },
    { id: 'lowconf', label: 'GATE_EVENTS.EXC_LOW_CONFIDENCE', demo: false },
    { id: 'damaged', label: 'GATE_EVENTS.EXC_DAMAGED_CONTAINER', demo: false },
  ],
  // Outbound: Wrong Container, Unauthorized Move and Hold Violation tabs are removed; a wrong container / truck still shows under All.
  out: [
    { id: 'all', label: 'COMMON.ALL', demo: false },
    { id: 'lowconf', label: 'GATE_EVENTS.EXC_LOW_CONFIDENCE', demo: false },
    { id: 'docs', label: 'GATE_EVENTS.EXC_DOC_MISMATCH', demo: true },
  ],
};

const norm = (v: unknown) => String(v ?? '').replace(/[\s-]/g, '').toUpperCase();

/** exceptionType of GET /gate/visits (and the keys of /gate/visits/counts' exceptions) for each tab. */
export const SERVER_EXCEPTION_TYPE: Record<ExceptionTab, string> = {
  all: 'any', nogatepass: 'noGatePass', unmatched: 'unmatchedOcr', lowconf: 'lowConfidence', damaged: 'damaged', wrong: 'wrongContainer', docs: 'documentMismatch', unauthorized: 'unauthorized', hold: 'holdViolation',
};
const TAB_OF_TYPE: Record<string, ExceptionTab> = Object.fromEntries(Object.entries(SERVER_EXCEPTION_TYPE).map(([tab, type]) => [type.toLowerCase(), tab as ExceptionTab]));
const TYPE_LABEL: Record<string, string> = {
  unmatchedocr: 'Unmatched OCR', lowconfidence: 'Low Confidence', damaged: 'Damaged Container', nogatepass: 'No Gate Pass', wrongcontainer: 'Wrong Container', documentmismatch: 'Document Mismatch',
};

/**
 * The visit's exceptions as the server works them out (GET /gate/visits `exceptions`: type, detail, severity Review / Stop).
 * Undefined when the visit has no such list (an older answer), so the screen's own checks are used.
 */
export function serverIssues(raw: any): GateIssue[] | undefined {
  const list = raw?.exceptions ?? raw?.Exceptions;
  if (!Array.isArray(list)) return undefined;
  return list.map((x: any) => {
    const type = String(x?.type ?? x?.Type ?? '');
    const severity = String(x?.severity ?? x?.Severity ?? 'Review');
    return {
      tab: TAB_OF_TYPE[type.toLowerCase()] ?? 'all',
      type: TYPE_LABEL[type.toLowerCase()] ?? type,
      detail: String(x?.detail ?? x?.Detail ?? ''),
      status: /^stop$/i.test(severity) ? 'Stop' : 'Review',
    } satisfies GateIssue;
  });
}

/** Gate-in issues: container / truck not read or read differently from the visit record, low OCR confidence, damage. */
export function inboundIssues(e: GateEventItem): GateIssue[] {
  const fromServer = serverIssues(e.rawVisit);
  if (fromServer) return fromServer;
  const issues: GateIssue[] = [];
  const events: any[] = e.rawVisit?.events ?? [];
  const inEv = events.find((x) => /IN|ENTER/i.test(String(x.eventType ?? x.EventType ?? '')));

  if (containerUnread(e.containerNo)) {
    issues.push({ tab: 'unmatched', type: 'Unmatched OCR', detail: 'Container number not read', status: 'Exception' });
  } else {
    const read = inEv?.detectedContainerNumber;
    const recorded = e.rawVisit?.containerNumber;
    if (read && recorded && norm(read) !== norm(recorded)) {
      issues.push({ tab: 'unmatched', type: 'Unmatched OCR', detail: `Container read ${read}, recorded ${recorded}`, status: 'Review' });
    }
  }
  const truckRead = inEv?.detectedTruckNumber;
  const truckRecorded = e.rawVisit?.truckNumber;
  if (truckRead && truckRecorded && norm(truckRead) !== norm(truckRecorded)) {
    issues.push({ tab: 'unmatched', type: 'Unmatched OCR', detail: `Truck read ${truckRead}, recorded ${truckRecorded}`, status: 'Review' });
  }
  if (e.confidence < 90) {
    issues.push({ tab: 'lowconf', type: 'Low Confidence', detail: `OCR ${e.confidence}% confidence`, status: 'Review' });
  }
  if (e.damageFlag) {
    issues.push({ tab: 'damaged', type: 'Damaged Container', detail: 'Damage flagged at gate-in', status: 'Exception' });
  }
  return issues;
}

/** Gate-out issues from the independent gate-out check (step 6): mismatches and missing scan evidence are Stop; low OCR confidence is a Review. */
export function outboundIssues(e: GateEventItem): GateIssue[] {
  const fromServer = serverIssues(e.rawVisit);
  if (fromServer) return fromServer;
  const c = checkDeparture(e.rawVisit);
  const issues: GateIssue[] = [];
  if (c.containerOk === false) {
    issues.push({ tab: 'wrong', type: 'Wrong Container', detail: `Expected ${c.expected.container}`, status: 'Stop' });
  }
  if (c.truckOk === false) {
    issues.push({ tab: 'wrong', type: 'Wrong Truck', detail: `Expected ${c.expected.truck}`, status: 'Stop' });
  }
  if (e.confidence < 90) {
    issues.push({ tab: 'lowconf', type: 'Low Confidence', detail: `OCR ${e.confidence}% confidence`, status: 'Review' });
  }
  const missing = c.reasons.filter((r) => !r.includes('mismatch'));
  if (missing.length) {
    issues.push({ tab: 'all', type: 'Incomplete Scan', detail: missing.join('; '), status: 'Stop' });
  }
  return issues;
}
