import { Injectable, computed, inject, signal } from '@angular/core';
import { Subscription, catchError, of } from 'rxjs';
import { Alert, AlertLevel, AlertsApi, moduleName } from 'app/features/alerts/alerts.api';

export type BellKind = 'alert' | 'activity';
export type BellSeverity = 'critical' | 'high' | 'medium' | 'low' | 'success' | 'info';

export interface BellItem {
  id: string;
  kind: BellKind;
  title: string;
  description: string;
  module: string;
  severity: BellSeverity;
  time: string;
  at: number;
  route: string;
  queryParams?: Record<string, string>;
}

const STORAGE_KEY = 'cfs_bell_notices_v1';
const CACHE_MS = 30_000;
const MAX_ACTIVITY = 15;

const LEVEL_RANK: Record<AlertLevel, number> = { CRITICAL: 0, HIGH: 1, MEDIUM: 2, LOW: 3 };

function relativeTime(isoOrMs: string | number): string {
  const t = typeof isoOrMs === 'number' ? isoOrMs : Date.parse(isoOrMs || '');
  if (!t || Number.isNaN(t)) return '';
  const diffSec = Math.max(0, Math.floor((Date.now() - t) / 1000));
  if (diffSec < 60) return 'Just now';
  const min = Math.floor(diffSec / 60);
  if (min < 60) return `${min}m ago`;
  const hr = Math.floor(min / 60);
  if (hr < 24) return `${hr}h ago`;
  const days = Math.floor(hr / 24);
  return `${days}d ago`;
}

function severityOfLevel(level: AlertLevel): BellSeverity {
  if (level === 'CRITICAL') return 'critical';
  if (level === 'HIGH') return 'high';
  if (level === 'MEDIUM') return 'medium';
  return 'low';
}

function routeForModule(mod: string): { route: string; queryParams?: Record<string, string> } {
  const m = mod.toUpperCase();
  if (m === 'TASKS' || m === 'OPERATOR') return { route: '/tasks' };
  if (m === 'HOLDS') return { route: '/customs' };
  if (m === 'GATE_IN' || m === 'GATE_OUT') return { route: '/alerts', queryParams: { module: m } };
  return { route: '/alerts', ...(m ? { queryParams: { module: m } } : {}) };
}

function loadActivity(): BellItem[] {
  try {
    const raw = typeof sessionStorage !== 'undefined' ? sessionStorage.getItem(STORAGE_KEY) : null;
    const parsed = raw ? JSON.parse(raw) : [];
    return Array.isArray(parsed) ? parsed.slice(0, MAX_ACTIVITY) : [];
  } catch {
    return [];
  }
}

function saveActivity(items: BellItem[]): void {
  try {
    if (typeof sessionStorage !== 'undefined') sessionStorage.setItem(STORAGE_KEY, JSON.stringify(items));
  } catch {
    // storage blocked — keep in memory only
  }
}

/**
 * Unified top-bar Bell feed:
 * 1) Live open alerts from AlertsApi (prioritizing Critical / High, Tasks, Operator IN_REVIEW/overdue, Holds)
 * 2) Session activity confirmations (gate edit/review, hold placed/released, failed report emails once API exists)
 */
@Injectable({ providedIn: 'root' })
export class NotificationsFeedService {
  private readonly alertsApi = inject(AlertsApi, { optional: true });
  private sub?: Subscription;
  private lastLoadedAt = 0;
  private lastSiteKey = '';

  readonly loading = signal(false);
  readonly openAlertsTotal = signal(0);
  readonly liveAlerts = signal<BellItem[]>([]);
  readonly activity = signal<BellItem[]>(loadActivity());

  readonly allItems = computed<BellItem[]>(() => [...this.liveAlerts(), ...this.activity()].sort((a, b) => {
    // Critical / High live alerts stay at the top; then sort newest first
    const aCrit = a.kind === 'alert' && (a.severity === 'critical' || a.severity === 'high') ? 0 : 1;
    const bCrit = b.kind === 'alert' && (b.severity === 'critical' || b.severity === 'high') ? 0 : 1;
    if (aCrit !== bCrit) return aCrit - bCrit;
    return b.at - a.at;
  }));

  readonly totalCount = computed(() => Math.max(this.openAlertsTotal(), this.liveAlerts().length) + this.activity().length);

  refresh(force = false, siteKey = ''): void {
    if (!this.alertsApi) return;
    const siteChanged = !!siteKey && siteKey !== this.lastSiteKey;
    if (!force && !siteChanged && Date.now() - this.lastLoadedAt < CACHE_MS) return;
    if (siteChanged) {
      this.liveAlerts.set([]);
      this.openAlertsTotal.set(0);
    }
    this.lastSiteKey = siteKey || this.lastSiteKey;
    this.loading.set(true);
    this.sub?.unsubscribe();
    this.sub = this.alertsApi
      .list({ status: 'OPEN', page: 1, pageSize: 15 })
      .pipe(catchError(() => of(null)))
      .subscribe((res) => {
        this.loading.set(false);
        this.lastLoadedAt = Date.now();
        if (!res) return;
        this.openAlertsTotal.set(res.total);
        const prioritized = [...res.items].sort((a, b) => {
          const rankDiff = (LEVEL_RANK[a.level] ?? 9) - (LEVEL_RANK[b.level] ?? 9);
          if (rankDiff !== 0) return rankDiff;
          return (Date.parse(b.raisedAt || b.occurredAt || '') || 0) - (Date.parse(a.raisedAt || a.occurredAt || '') || 0);
        });
        this.liveAlerts.set(prioritized.slice(0, 10).map((a) => this.mapAlertItem(a)));
      });
  }

  addActivity(
    title: string,
    description: string,
    opts?: { module?: string; severity?: BellSeverity; route?: string; queryParams?: Record<string, string> },
  ): void {
    const now = Date.now();
    const item: BellItem = {
      id: `act-${now}-${Math.random().toString(36).slice(2, 6)}`,
      kind: 'activity',
      title,
      description,
      module: opts?.module ?? 'Activity',
      severity: opts?.severity ?? 'info',
      time: new Date(now).toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' }),
      at: now,
      route: opts?.route ?? '/alerts',
      queryParams: opts?.queryParams,
    };
    const next = [item, ...this.activity()].slice(0, MAX_ACTIVITY);
    this.activity.set(next);
    saveActivity(next);
  }

  clearActivity(): void {
    this.activity.set([]);
    saveActivity([]);
  }

  private mapAlertItem(a: Alert): BellItem {
    const atIso = a.raisedAt || a.occurredAt || '';
    const at = Date.parse(atIso) || Date.now();
    const refParts = [a.containerNo, a.taskId].filter(Boolean);
    const desc = [a.description || a.title, refParts.length ? `(${refParts.join(' · ')})` : ''].filter(Boolean).join(' ');
    const target = routeForModule(a.module);
    return {
      id: `alt-${a.id || a.internalId}`,
      kind: 'alert',
      title: a.title || moduleName(a.module),
      description: desc,
      module: moduleName(a.module || 'ALERT'),
      severity: severityOfLevel(a.level),
      time: relativeTime(atIso) || 'Open',
      at,
      route: target.route,
      queryParams: target.queryParams,
    };
  }
}
