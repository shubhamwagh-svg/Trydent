import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map } from 'rxjs';
import { environment } from 'environment/environment';
import { ALERT_CATALOG, FUTURE_MODULES, MODULE_LABELS } from './alert-catalog';

/** One alert rule (GET /alerts/rules) as Settings > Alert Triggers shows it. */
export interface AlertRule {
  code: string;
  module: string;
  title: string;
  raiseWhen: string;
  /** What the system does when it is raised. */
  action: string;
  level: string;
  enabled: boolean;
  /** The emails that receive this alert (plus Site Admins, who receive every alert). */
  recipients: string[];
  isFutureModule: boolean;
  /** Role-wise mail: users whose role can open the module also get it. null = the server does not say (not built yet). */
  notifyRoles: boolean | null;
  updatedBy: string | null;
  updatedAt: string | null;
}

export interface AlertModuleGroup {
  module: string;
  label: string;
  rules: AlertRule[];
}

/** One rule change history row from GET /alerts/rules/history. */
export interface AlertRuleHistoryItem {
  code: string;
  module: string;
  title?: string;
  by: string;
  at: string;
  changes: string[];
}

const pick = (o: any, k: string) => o?.[k] ?? o?.[k[0].toUpperCase() + k.slice(1)];

export function mapHistoryItem(raw: any): AlertRuleHistoryItem {
  const ch = pick(raw, 'changes');
  const changes = Array.isArray(ch) ? ch.map((x) => String(x).trim()).filter(Boolean) : ch ? [String(ch).trim()] : [];
  return {
    code: String(pick(raw, 'code') ?? ''),
    module: String(pick(raw, 'module') ?? '*'),
    title: pick(raw, 'title') ? String(pick(raw, 'title')) : undefined,
    by: String(pick(raw, 'by') ?? pick(raw, 'actorName') ?? pick(raw, 'updatedBy') ?? '').trim() || '—',
    at: String(pick(raw, 'at') ?? pick(raw, 'createdAt') ?? pick(raw, 'updatedAt') ?? ''),
    changes,
  };
}

export function mapRule(raw: any): AlertRule {
  const list = pick(raw, 'recipients');
  return {
    code: String(pick(raw, 'code') ?? ''),
    module: String(pick(raw, 'module') ?? 'OTHER'),
    title: String(pick(raw, 'title') ?? pick(raw, 'code') ?? ''),
    raiseWhen: String(pick(raw, 'raiseWhen') ?? ''),
    action: String(pick(raw, 'systemAction') ?? ''),
    level: String(pick(raw, 'level') ?? ''),
    enabled: pick(raw, 'enabled') !== false,
    // Only emails: the backend may also hold role names here.
    recipients: (Array.isArray(list) ? list : []).map((e: unknown) => String(e).trim().toLowerCase()).filter((e: string) => EMAIL.test(e)),
    isFutureModule: !!pick(raw, 'isFutureModule'),
    notifyRoles: typeof pick(raw, 'notifyRoles') === 'boolean' ? pick(raw, 'notifyRoles') : null,
    updatedBy: pick(raw, 'updatedBy') ?? null,
    updatedAt: pick(raw, 'updatedAt') ?? null,
  };
}

export const EMAIL = /^[^\s@,;]+@[^\s@,;]+\.[a-z]{2,}$/i;

/** "A@x.com, bad; b@y.in" -> valid ['a@x.com', 'b@y.in'], invalid ['bad']. Duplicates dropped. */
export function parseEmails(text: string): { valid: string[]; invalid: string[] } {
  const parts = (text || '').split(/[\s,;]+/).map((p) => p.trim().toLowerCase()).filter(Boolean);
  const valid = [...new Set(parts.filter((p) => EMAIL.test(p)))];
  const invalid = parts.filter((p) => !EMAIL.test(p));
  return { valid, invalid };
}

/** Modules in the alerts doc's order; anything else after them, A–Z. */
export const MODULE_ORDER = Object.keys(MODULE_LABELS);

/** GATE_IN -> Gate In (the menu's name when known). */
export const moduleLabel = (m: string) => MODULE_LABELS[m] ?? m.toLowerCase().replace(/_/g, ' ').replace(/\b\w/g, (c) => c.toUpperCase());

/** Saved settings of one alert: from the server, or kept on this device until the alerts service is live. */
export type RuleSettings = Pick<AlertRule, 'enabled' | 'recipients' | 'updatedBy' | 'updatedAt'>;

/**
 * Every alert of the alerts doc, with its saved settings on top; alerts the server has that the doc doesn't are added.
 * Titles, levels and wording come from the doc (short); emails and on/off from the server.
 */
export function mergeWithCatalog(server: AlertRule[], local: Record<string, RuleSettings> = {}): AlertRule[] {
  const byCode = new Map(server.map((r) => [r.code, r]));
  const fromDoc: AlertRule[] = ALERT_CATALOG.map((c) => {
    const s = byCode.get(c.code);
    byCode.delete(c.code);
    // Kept on this device (not yet on the server) wins over the server's copy.
    const saved: RuleSettings = { enabled: s?.enabled ?? true, recipients: s?.recipients ?? [], updatedBy: s?.updatedBy ?? null, updatedAt: s?.updatedAt ?? null };
    return { ...c, isFutureModule: FUTURE_MODULES.includes(c.module), notifyRoles: s?.notifyRoles ?? null, ...saved, ...local[c.code] };
  });
  // Modules not built yet (Seal & Examination, EIR, LCL, Export, Port to CFS) are left out.
  return [...fromDoc, ...[...byCode.values()].map((r) => ({ ...r, ...local[r.code] }))].filter((r) => !FUTURE_MODULES.includes(r.module) && !r.isFutureModule);
}

export function groupByModule(rules: AlertRule[]): AlertModuleGroup[] {
  const by = new Map<string, AlertRule[]>();
  for (const r of rules) by.set(r.module, [...(by.get(r.module) ?? []), r]);
  const rank = (m: string) => (MODULE_ORDER.includes(m) ? MODULE_ORDER.indexOf(m) : MODULE_ORDER.length);
  return [...by.keys()]
    .sort((a, b) => rank(a) - rank(b) || a.localeCompare(b))
    .map((module) => ({ module, label: moduleLabel(module), rules: by.get(module)! }));
}

/** Alert rules of the selected site: GET/PUT /alerts/rules, PUT /alerts/rules/{code}, GET /alerts/rules/history. */
@Injectable({ providedIn: 'root' })
export class AlertTriggersApi {
  private readonly http = inject(HttpClient);
  private readonly base = (environment as { alertsApiBaseUrl?: string }).alertsApiBaseUrl ?? 'https://api.smartyard.prosperinfotech.com/alerts/api';

  public list(): Observable<AlertRule[]> {
    // The gateway forwards GET /alerts/rules only with includeFutureModules set (404 without it); the screen hides those modules.
    return this.http.get<any>(`${this.base}/alerts/rules`, { params: { includeFutureModules: false } }).pipe(
      map((r) => (Array.isArray(r) ? r : (r?.items ?? r?.Items ?? [])).map(mapRule)),
    );
  }

  /** Saves on/off, the full email list and Role-wise mail (when set) of one alert. */
  public save(rule: AlertRule): Observable<AlertRule> {
    const body = { Code: rule.code, Enabled: rule.enabled, Recipients: rule.recipients, ...(rule.notifyRoles === null ? {} : { NotifyRoles: rule.notifyRoles }) };
    return this.http.put<any>(`${this.base}/alerts/rules/${encodeURIComponent(rule.code)}`, body).pipe(map((r) => (r ? mapRule(r) : rule)));
  }

  /** Saves multiple rules in a single bulk request (`PUT /alerts/rules`). */
  public saveBulk(rules: AlertRule[]): Observable<AlertRule[]> {
    const body = rules.map((rule) => ({
      Code: rule.code,
      Enabled: rule.enabled,
      Recipients: rule.recipients,
      ...(rule.notifyRoles === null ? {} : { NotifyRoles: rule.notifyRoles }),
    }));
    return this.http.put<any>(`${this.base}/alerts/rules`, body).pipe(
      map((r) => {
        const list = Array.isArray(r) ? r : (r?.items ?? r?.Items ?? null);
        return Array.isArray(list) ? list.map(mapRule) : rules;
      }),
    );
  }

  /** Change history rows from the backend (`GET /alerts/rules/history?module=&page=&pageSize=`), newest first. */
  public history(module?: string, page = 1, pageSize = 50): Observable<AlertRuleHistoryItem[]> {
    const params: Record<string, string | number> = { page, pageSize };
    if (module) params['module'] = module;
    return this.http.get<any>(`${this.base}/alerts/rules/history`, { params }).pipe(
      map((r) => {
        const list = Array.isArray(r) ? r : (r?.items ?? r?.Items ?? r?.data ?? r?.results ?? []);
        return list.map(mapHistoryItem);
      }),
    );
  }
}
