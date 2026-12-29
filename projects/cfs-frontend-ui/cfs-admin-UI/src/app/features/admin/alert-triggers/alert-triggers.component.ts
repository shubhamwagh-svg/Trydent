import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { EMPTY, Observable, catchError, concat, defer, finalize, of, tap } from 'rxjs';
import { AuthService } from 'core/services/auth/auth.service';
import { LocalizationService } from 'core/services/localization.service';
import { PageHeaderComponent } from 'shared/components/organisms/page-header/page-header.component';
import { TranslatePipe } from 'shared/pipes';
import { AlertModuleGroup, AlertRule, AlertTriggersApi, RuleSettings, groupByModule, mergeWithCatalog, moduleLabel, parseEmails } from './alert-triggers.api';

interface Draft {
  enabled: boolean;
  recipients: string[];
}
/** One change to an alert's settings, for the module's Logs. */
export interface AlertLog {
  code: string;
  title: string;
  module: string;
  by: string;
  at: string;
  changes: string[];
}

interface RowMsg {
  kind: 'ok' | 'error';
  text: string;
}

export const LEVELS = ['CRITICAL', 'HIGH', 'MEDIUM', 'LOW'] as const;
export type Level = (typeof LEVELS)[number];

/** Priority colours: pill, the row's left strip, and the module's mix bar. */
const LEVEL_PILL: Record<string, string> = {
  CRITICAL: 'bg-rose-600 text-white',
  HIGH: 'bg-orange-500 text-white',
  MEDIUM: 'bg-amber-400 text-amber-950',
  LOW: 'bg-sky-500 text-white',
};
const LEVEL_BG: Record<string, string> = { CRITICAL: 'bg-rose-600', HIGH: 'bg-orange-500', MEDIUM: 'bg-amber-400', LOW: 'bg-sky-500' };
const MODULE_ICON: Record<string, string> = {
  GATE_IN: 'login',
  GATE_OUT: 'logout',
  TASKS: 'task_alt',
  YARD: 'grid_view',
  OPERATOR: 'precision_manufacturing',
  HOLDS: 'gavel',
  INVENTORY: 'inventory_2',
  DEVICES: 'sensors',
  SECURITY: 'admin_panel_settings',
};
/** Email chips get a stable colour per address. */
const AVATAR = ['bg-indigo-500', 'bg-teal-500', 'bg-fuchsia-500', 'bg-emerald-600', 'bg-cyan-600', 'bg-violet-500', 'bg-pink-500', 'bg-lime-600'];

/**
 * Settings > Alert Triggers: every alert by module, and the emails that receive it.
 * Only those emails (and Site Admins, who see every module) receive an alert.
 */
@Component({
  selector: 'app-alert-triggers',
  standalone: true,
  imports: [PageHeaderComponent, TranslatePipe],
  templateUrl: './alert-triggers.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AlertTriggersComponent {
  private readonly api = inject(AlertTriggersApi);
  private readonly auth = inject(AuthService);
  private readonly i18n = inject(LocalizationService);
  /** Changes made from this screen (kept per site on this device as fallback when server history is unavailable). */
  public readonly logs = signal<AlertLog[]>([]);
  /** Server-side rule change history per module from GET /alerts/rules/history. */
  public readonly serverLogsByModule = signal<Record<string, AlertLog[]>>({});
  public readonly historyLoading = signal(false);
  public readonly showAllLogs = signal(false);

  /** Admins (System / Client / Site) edit; everyone else reads. */
  public readonly canEdit = computed(() => this.auth.hasAdminAccess());

  public readonly rules = signal<AlertRule[]>([]);
  public readonly loading = signal(true);
  /** False while the alerts service does not answer: the doc's alerts show, saves stay on this device. */
  public readonly connected = signal(true);
  public readonly selectedModule = signal<string>('');
  public readonly search = signal('');
  /** Priority chip filter of the selected module. */
  public readonly levelFilter = signal<Level | 'ALL'>('ALL');
  /** The alert whose "+ Add email" box is open. */
  public readonly addOpen = signal<string | null>(null);
  public readonly bulkOpen = signal(false);
  public readonly levels = LEVELS;

  /** Unsaved changes per alert code. */
  public readonly drafts = signal<Record<string, Draft>>({});
  /** What is typed in each alert's email box. */
  public readonly inputs = signal<Record<string, string | undefined>>({});
  public readonly messages = signal<Record<string, RowMsg>>({});
  public readonly saving = signal<Set<string>>(new Set());

  /** "Add to every alert in this module". */
  public readonly bulkText = signal('');
  public readonly bulkMsg = signal<RowMsg | null>(null);
  public readonly bulkProgress = signal<{ done: number; total: number } | null>(null);
  /** Role-wise mail, kept on this device while the server does not send notifyRoles. */
  private readonly roleMailLocal = signal(false);
  /** Role-wise mail is being saved: done / total alerts. */
  public readonly roleMailProgress = signal<{ done: number; total: number } | null>(null);
  public readonly roleMailMsg = signal<RowMsg | null>(null);

  /**
   * Role-wise mail, one switch for every module (top right): on = for each alert, the users whose role can open its module
   * also get it at their login email, besides the emails added on the alert; off = only those emails. From the server when
   * it sends notifyRoles, else as set on this device; off by default.
   */
  public readonly roleMail = computed(() => {
    const known = this.rules().filter((r) => r.notifyRoles !== null);
    return known.length ? known.every((r) => r.notifyRoles) : this.roleMailLocal();
  });

  /** Turns Role-wise mail on / off for every alert of every module: 1 bulk PUT /alerts/rules (falls back to per-alert PUT on 404/405). */
  public toggleRoleMail(): void {
    if (!this.canEdit() || this.roleMailProgress() || !this.rules().length) return;
    const on = !this.roleMail();
    const prev = this.rules();
    this.writeRoleMail(on);
    const todo = prev.map((r) => ({ ...r, notifyRoles: on }));
    this.rules.set(todo);
    this.addRoleMailLog(this.i18n.translate(on ? 'ADMIN.AT_LOG_ROLE_ON' : 'ADMIN.AT_LOG_ROLE_OFF'));
    this.roleMailMsg.set(null);
    if (!this.connected()) return;
    this.roleMailProgress.set({ done: 0, total: todo.length });
    this.api.saveBulk(todo).pipe(
      catchError((err: HttpErrorResponse) => {
        if (err?.status === 404 || err?.status === 405) return this.saveRoleMailIndividually(todo);
        this.rules.set(prev);
        this.writeRoleMail(!on);
        this.roleMailProgress.set(null);
        this.roleMailMsg.set({
          kind: 'error',
          text: this.i18n.translate(err?.status === 403 ? 'ADMIN.AT_NO_PERMISSION' : 'ADMIN.AT_SAVE_FAILED'),
        });
        return EMPTY;
      }),
    ).subscribe({
      next: (saved) => {
        if (saved?.length) {
          const byCode = new Map(saved.map((x) => [x.code, x]));
          this.rules.set(
            todo.map((r) => {
              const s = byCode.get(r.code);
              return s ? { ...r, ...s, recipients: s.recipients ?? r.recipients, notifyRoles: s.notifyRoles ?? on, title: r.title, module: r.module } : r;
            }),
          );
        }
        this.roleMailProgress.set(null);
        this.roleMailMsg.set({ kind: 'ok', text: this.i18n.translate('ADMIN.AT_SAVED') });
        this.invalidateAndReloadHistory();
      },
    });
  }

  /** Fallback when the gateway does not expose bulk PUT /alerts/rules. */
  private saveRoleMailIndividually(todo: AlertRule[]) {
    let failed = 0;
    return new Observable<AlertRule[]>((sub) => {
      concat(
        ...todo.map((r) =>
          defer(() => this.api.save(r)).pipe(
            catchError(() => {
              failed++;
              return EMPTY;
            }),
            finalize(() => this.roleMailProgress.update((p) => (p ? { ...p, done: p.done + 1 } : p))),
          ),
        ),
      ).subscribe({
        complete: () => {
          this.roleMailProgress.set(null);
          if (failed) this.roleMailMsg.set({ kind: 'error', text: this.i18n.translate('ADMIN.AT_BULK_PARTIAL', { saved: todo.length - failed, total: todo.length }) });
          else {
            this.roleMailMsg.set({ kind: 'ok', text: this.i18n.translate('ADMIN.AT_SAVED') });
            this.invalidateAndReloadHistory();
          }
          sub.complete();
        },
      });
    });
  }

  private get roleMailKey(): string {
    return this.localKey.replace('cfs_alert_triggers:', 'cfs_alert_role_mail:');
  }
  private writeRoleMail(on: boolean): void {
    this.roleMailLocal.set(on);
    try {
      localStorage.setItem(this.roleMailKey, JSON.stringify(on));
    } catch {
      /* storage full or blocked */
    }
  }
  /** One line for every module's Logs (module "*"). */
  private addRoleMailLog(change: string): void {
    const entry: AlertLog = { code: 'role-mail', title: this.i18n.translate('ADMIN.AT_ROLE_MAIL'), module: '*', by: this.userName(), at: new Date().toISOString(), changes: [change] };
    const next = [entry, ...this.logs()].slice(0, 500);
    this.logs.set(next);
    try {
      localStorage.setItem(this.logKey, JSON.stringify(next));
    } catch {
      /* storage full or blocked */
    }
  }

  public readonly groups = computed(() => groupByModule(this.rules()));
  public readonly currentGroup = computed<AlertModuleGroup | undefined>(() => this.groups().find((g) => g.module === this.selectedModule()) ?? this.groups()[0]);

  /** The alerts shown: the selected module, or every module when searching. */
  public readonly visible = computed(() => {
    const q = this.search().trim().toLowerCase();
    if (!q) {
      const lv = this.levelFilter();
      return (this.currentGroup()?.rules ?? []).filter((r) => lv === 'ALL' || r.level.toUpperCase() === lv);
    }
    return this.rules().filter((r) =>
      [r.title, r.code, r.raiseWhen, r.action, r.module, ...this.view(r).recipients].some((v) => v.toLowerCase().includes(q)),
    );
  });

  /** Alerts per priority, for the chips and the mix bar. */
  public levelCount(rules: AlertRule[], level: string): number {
    return rules.filter((r) => r.level.toUpperCase() === level).length;
  }

  /** The module's icon on its card. */
  public moduleIcon(module: string): string {
    return MODULE_ICON[module] ?? 'notifications';
  }

  public levelBg(level: string): string {
    return LEVEL_BG[level.toUpperCase()] ?? LEVEL_BG['LOW'];
  }

  public initial(text: string): string {
    return (text.trim()[0] || '?').toUpperCase();
  }

  public avatar(text: string): string {
    let h = 0;
    for (const ch of text) h = (h * 31 + ch.charCodeAt(0)) >>> 0;
    return AVATAR[h % AVATAR.length];
  }

  public openAdd(code: string): void {
    this.addOpen.set(code);
    setTimeout(() => (document.getElementById('at-add-' + code) as HTMLInputElement | null)?.focus());
  }

  /** How many alerts of a module have at least one email. */
  public configured(rules: AlertRule[]): number {
    return rules.filter((r) => this.view(r).recipients.length > 0).length;
  }

  constructor() {
    this.load();
    this.logs.set(this.readLogs());
    try {
      this.roleMailLocal.set(JSON.parse(localStorage.getItem(this.roleMailKey) || 'false') === true);
    } catch {
      /* nothing kept */
    }
  }

  /** The selected module's Logs: server history when available, else local changes + each alert's last update. */
  public readonly moduleLogs = computed<AlertLog[]>(() => {
    const g = this.currentGroup();
    if (!g) return [];
    const srv = this.serverLogsByModule()[g.module];
    if (srv) return srv;
    const mine = this.logs().filter((l) => l.module === g.module || l.module === '*');
    const fromServer = g.rules
      .filter((r) => r.updatedAt && !mine.some((l) => l.code === r.code && l.at === r.updatedAt))
      .map((r) => ({ code: r.code, title: r.title, module: r.module, by: r.updatedBy || '—', at: r.updatedAt!, changes: [] }));
    return [...mine, ...fromServer].sort((x, y) => Date.parse(y.at) - Date.parse(x.at));
  });

  /** Fetches GET /alerts/rules/history?module={m}&page=1&pageSize=50 for the active module. */
  public loadHistory(module: string, force = false): void {
    if (!module || !this.connected()) return;
    if (!force && this.serverLogsByModule()[module]) return;
    this.historyLoading.set(true);
    this.api.history(module, 1, 50).pipe(
      catchError(() => EMPTY),
      finalize(() => this.historyLoading.set(false)),
    ).subscribe((items) => {
      const titles = new Map(this.rules().map((r) => [r.code, r.title]));
      const mapped: AlertLog[] = items.map((h) => ({
        code: h.code,
        module: h.module,
        title: h.title || titles.get(h.code) || (h.code === 'role-mail' ? this.i18n.translate('ADMIN.AT_ROLE_MAIL') : h.code),
        by: h.by,
        at: h.at,
        changes: h.changes,
      }));
      mapped.sort((x, y) => Date.parse(y.at) - Date.parse(x.at));
      this.serverLogsByModule.update((cur) => ({ ...cur, [module]: mapped }));
    });
  }

  private invalidateAndReloadHistory(module?: string): void {
    if (module) {
      this.serverLogsByModule.update((cur) => {
        const { [module]: _, ...rest } = cur;
        return rest;
      });
      this.loadHistory(module, true);
      return;
    }
    this.serverLogsByModule.set({});
    const cur = this.currentGroup()?.module;
    if (cur) this.loadHistory(cur, true);
  }

  private get logKey(): string {
    return this.localKey.replace('cfs_alert_triggers:', 'cfs_alert_trigger_logs:');
  }

  private readLogs(): AlertLog[] {
    try {
      const v = JSON.parse(localStorage.getItem(this.logKey) || '[]');
      return Array.isArray(v) ? v : [];
    } catch {
      return [];
    }
  }

  /** What changed between the saved alert and the new one, in words. */
  private describe(before: AlertRule | undefined, after: AlertRule): string[] {
    const was = before?.recipients ?? [];
    const out: string[] = [];
    for (const e of after.recipients.filter((x) => !was.includes(x))) out.push(this.i18n.translate('ADMIN.AT_LOG_ADDED', { email: e }));
    for (const e of was.filter((x) => !after.recipients.includes(x))) out.push(this.i18n.translate('ADMIN.AT_LOG_REMOVED', { email: e }));
    if (before && before.enabled !== after.enabled) out.push(this.i18n.translate(after.enabled ? 'ADMIN.AT_LOG_ON' : 'ADMIN.AT_LOG_OFF'));
    return out;
  }

  private addLog(before: AlertRule | undefined, after: AlertRule): void {
    const changes = this.describe(before, after);
    if (!changes.length) return;
    const entry: AlertLog = { code: after.code, title: after.title, module: after.module, by: after.updatedBy || this.userName(), at: after.updatedAt || new Date().toISOString(), changes };
    const next = [entry, ...this.logs()].slice(0, 500);
    this.logs.set(next);
    try {
      localStorage.setItem(this.logKey, JSON.stringify(next));
    } catch {
      /* storage full or blocked */
    }
  }

  public load(): void {
    this.loading.set(true);
    this.api.list().subscribe({
      next: (server) => {
        this.connected.set(true);
        this.show(mergeWithCatalog(server, this.readLocal()));
        this.syncLocal();
      },
      error: () => {
        this.connected.set(false);
        this.show(mergeWithCatalog([], this.readLocal()));
      },
    });
  }

  private show(rules: AlertRule[]): void {
    this.rules.set(rules);
    this.loading.set(false);
    if (!this.selectedModule() && rules.length) this.selectedModule.set(groupByModule(rules)[0].module);
    const mod = this.selectedModule();
    if (mod && this.connected()) this.loadHistory(mod);
  }

  /** Settings saved while the alerts service was not live, per site (localStorage). */
  private get localKey(): string {
    const site = (this.auth as { selectedSiteId?: () => string }).selectedSiteId?.() ?? '';
    return `cfs_alert_triggers:${site}`;
  }

  private readLocal(): Record<string, RuleSettings> {
    try {
      return JSON.parse(localStorage.getItem(this.localKey) || '{}') ?? {};
    } catch {
      return {};
    }
  }

  private writeLocal(map: Record<string, RuleSettings>): void {
    try {
      if (Object.keys(map).length) localStorage.setItem(this.localKey, JSON.stringify(map));
      else localStorage.removeItem(this.localKey);
    } catch {
      /* storage full or blocked: nothing kept */
    }
  }

  /** Once the alerts service answers, settings kept on this device are sent to it, one alert at a time. */
  private syncLocal(): void {
    const local = this.readLocal();
    const todo = this.rules().filter((r) => local[r.code]);
    if (!todo.length) return;
    concat(
      ...todo.map((r) =>
        defer(() => this.api.save(r)).pipe(
          tap(() => {
            const rest = this.readLocal();
            delete rest[r.code];
            this.writeLocal(rest);
          }),
          catchError(() => EMPTY),
        ),
      ),
    ).subscribe();
  }

  public selectModule(module: string): void {
    this.selectedModule.set(module);
    this.showAllLogs.set(false);
    this.levelFilter.set('ALL');
    this.bulkOpen.set(false);
    this.addOpen.set(null);
    this.search.set('');
    this.bulkMsg.set(null);
    this.loadHistory(module);
  }

  /** The alert as edited (its draft), else as saved. */
  public view(r: AlertRule): Draft {
    return this.drafts()[r.code] ?? { enabled: r.enabled, recipients: r.recipients };
  }

  public dirty(r: AlertRule): boolean {
    const d = this.drafts()[r.code];
    return !!d && (d.enabled !== r.enabled || d.recipients.join() !== r.recipients.join());
  }

  public levelPill(level: string): string {
    return LEVEL_PILL[level.toUpperCase()] ?? LEVEL_PILL['LOW'];
  }

  public moduleName(module: string): string {
    return moduleLabel(module);
  }

  public setInput(code: string, value: string): void {
    this.inputs.update((m) => ({ ...m, [code]: value }));
  }

  /** Enter / comma / Add: the typed emails go on the alert; wrong ones stay in the box with a message. */
  public addEmails(r: AlertRule): void {
    const { valid, invalid } = parseEmails(this.inputs()[r.code] ?? '');
    if (valid.length) {
      const cur = this.view(r);
      this.setDraft(r, { ...cur, recipients: [...new Set([...cur.recipients, ...valid])] });
    }
    this.setInput(r.code, invalid.join(', '));
    this.setMsg(r.code, invalid.length ? { kind: 'error', text: this.i18n.translate('ADMIN.AT_INVALID_EMAIL', { value: invalid.join(', ') }) } : null);
  }

  public onKey(r: AlertRule, e: KeyboardEvent): void {
    if (e.key === 'Enter' || e.key === ',' || e.key === ';') {
      e.preventDefault();
      this.addEmails(r);
    }
  }

  public removeEmail(r: AlertRule, email: string): void {
    const cur = this.view(r);
    this.setDraft(r, { ...cur, recipients: cur.recipients.filter((e) => e !== email) });
  }

  public toggle(r: AlertRule): void {
    const cur = this.view(r);
    this.setDraft(r, { ...cur, enabled: !cur.enabled });
  }

  public undo(r: AlertRule): void {
    this.drafts.update((m) => {
      const { [r.code]: _, ...rest } = m;
      return rest;
    });
    this.setMsg(r.code, null);
  }

  public save(r: AlertRule): void {
    if (this.inputs()[r.code]?.trim()) this.addEmails(r);
    if (this.messages()[r.code]?.kind === 'error') return;
    const next = { ...r, ...this.view(r) };
    this.saveRule(next).subscribe({ error: () => undefined });
  }

  /** Adds the typed emails to every alert of the module that doesn't have them yet, one alert at a time. */
  public applyToModule(): void {
    const group = this.currentGroup();
    if (!group) return;
    const { valid, invalid } = parseEmails(this.bulkText());
    if (invalid.length || !valid.length) {
      this.bulkMsg.set({ kind: 'error', text: this.i18n.translate('ADMIN.AT_INVALID_EMAIL', { value: invalid.join(', ') || this.bulkText() }) });
      return;
    }
    const todo = group.rules
      .map((r) => ({ ...r, ...this.view(r) }))
      .filter((r) => valid.some((e) => !r.recipients.includes(e)))
      .map((r) => ({ ...r, recipients: [...new Set([...r.recipients, ...valid])] }));
    if (!todo.length) {
      this.bulkMsg.set({ kind: 'ok', text: this.i18n.translate('ADMIN.AT_ALREADY_ALL') });
      return;
    }
    let failed = 0;
    this.bulkProgress.set({ done: 0, total: todo.length });
    this.bulkMsg.set(null);
    concat(
      ...todo.map((r) =>
        defer(() => this.saveRule(r)).pipe(
          catchError(() => {
            failed++;
            return EMPTY;
          }),
          finalize(() => this.bulkProgress.update((p) => (p ? { ...p, done: p.done + 1 } : p))),
        ),
      ),
    ).subscribe({ complete: () => this.finishBulk(todo.length, failed) });
  }

  private finishBulk(total: number, failed: number): void {
    this.bulkProgress.set(null);
    if (!failed) this.bulkText.set('');
    this.bulkMsg.set(
      failed
        ? { kind: 'error', text: this.i18n.translate('ADMIN.AT_BULK_PARTIAL', { saved: total - failed, total }) }
        : { kind: 'ok', text: this.i18n.translate('ADMIN.AT_BULK_DONE', { count: total }) },
    );
  }

  private saveRule(next: AlertRule) {
    this.saving.update((s) => new Set(s).add(next.code));
    const request = this.connected()
      ? this.api.save(next)
      : defer(() => {
          const kept: AlertRule = { ...next, updatedBy: this.userName(), updatedAt: new Date().toISOString() };
          this.writeLocal({ ...this.readLocal(), [next.code]: { enabled: kept.enabled, recipients: kept.recipients, updatedBy: kept.updatedBy, updatedAt: kept.updatedAt } });
          return of(kept);
        });
    return request.pipe(
      tap({
        next: (saved) => {
          const before = this.rules().find((x) => x.code === next.code);
          const merged = { ...next, ...saved, recipients: saved.recipients ?? next.recipients, title: next.title, module: next.module };
          if (!merged.updatedBy) merged.updatedBy = this.userName();
          if (!merged.updatedAt) merged.updatedAt = new Date().toISOString();
          this.addLog(before, merged);
          this.rules.update((list) => list.map((x) => (x.code === next.code ? merged : x)));
          this.undo(next);
          this.setMsg(next.code, { kind: 'ok', text: this.i18n.translate('ADMIN.AT_SAVED') });
          if (this.connected()) this.invalidateAndReloadHistory(next.module);
        },
        error: (err: HttpErrorResponse) =>
          this.setMsg(next.code, {
            kind: 'error',
            text: this.i18n.translate(err?.status === 403 ? 'ADMIN.AT_NO_PERMISSION' : 'ADMIN.AT_SAVE_FAILED'),
          }),
      }),
      finalize(() =>
        this.saving.update((s) => {
          const n = new Set(s);
          n.delete(next.code);
          return n;
        }),
      ),
    );
  }

  private userName(): string {
    const c = (this.auth as { userClaims?: () => any }).userClaims?.() ?? {};
    return String(c.name ?? c.unique_name ?? c.preferred_username ?? c.email ?? '').trim() || 'admin';
  }

  /** Hover text of an alert's ⓘ: when it is raised, what the system does, who changed it last. */
  public details(r: AlertRule): string {
    const lines = [r.raiseWhen];
    if (r.action) lines.push(this.i18n.translate('ADMIN.AT_ACTION', { action: r.action }));
    if (r.updatedBy || r.updatedAt) lines.push(this.i18n.translate('ADMIN.AT_UPDATED', { by: r.updatedBy || '—', at: this.when(r.updatedAt) }));
    return lines.filter(Boolean).join('\n');
  }

  private setDraft(r: AlertRule, d: Draft): void {
    this.drafts.update((m) => ({ ...m, [r.code]: d }));
    if (this.messages()[r.code]?.kind === 'ok') this.setMsg(r.code, null);
  }

  private setMsg(code: string, msg: RowMsg | null): void {
    this.messages.update((m) => {
      const { [code]: _, ...rest } = m;
      return msg ? { ...rest, [code]: msg } : rest;
    });
  }

  public when(iso: string | null): string {
    if (!iso) return '';
    const d = new Date(iso);
    return isNaN(d.getTime()) ? '' : d.toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', hour12: false }).replace(',', '');
  }
}
