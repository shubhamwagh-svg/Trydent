import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { IconComponent } from '../../shared/components/icon/icon.component';
import { AlertDetailDrawerComponent } from './components/alert-detail-drawer/alert-detail-drawer.component';
import { ALERT_MODULES, INITIAL_ALERTS } from './data/alerts.data';
import { AlertRecord, AlertSeverity, AlertStatus, SlaStatus, computeSlaStatus } from './models/alerts.model';

@Component({
  selector: 'app-alerts-actions',
  standalone: true,
  imports: [FormsModule, RouterLink, IconComponent, AlertDetailDrawerComponent],
  templateUrl: './alerts-actions.component.html',
  styleUrl: './alerts-actions.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AlertsActionsComponent {
  readonly modules = ALERT_MODULES;
  readonly severityOptions: readonly ('all' | AlertSeverity)[] = [
    'all',
    'critical',
    'high',
    'medium',
    'low',
  ];

  readonly alerts = signal<AlertRecord[]>(
    INITIAL_ALERTS.map((a) => ({
      ...a,
      actionSteps: a.actionSteps.map((s) => ({ ...s })),
    })),
  );

  readonly searchQuery = signal('');
  readonly selectedSeverity = signal<'all' | AlertSeverity>('all');
  readonly selectedStatus = signal<'all' | AlertStatus>('all');
  readonly selectedModule = signal('All Modules');
  readonly selectedAlertId = signal<string | null>(null);
  readonly nowMs = signal(Date.now());

  constructor() {
    const timer = setInterval(() => this.nowMs.set(Date.now()), 1000);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  slaInfo(alert: AlertRecord): SlaStatus {
    return computeSlaStatus(alert, this.nowMs());
  }

  readonly selectedAlert = computed(() => {
    const id = this.selectedAlertId();
    return id ? (this.alerts().find((a) => a.id === id) ?? null) : null;
  });

  readonly summary = computed(() => {
    const list = this.alerts();
    return {
      critical: list.filter((a) => a.severity === 'critical' && a.status !== 'resolved').length,
      open: list.filter((a) => a.status === 'open').length,
      inProgress: list.filter((a) => a.status === 'in-progress').length,
      resolved: list.filter((a) => a.status === 'resolved').length,
    };
  });

  readonly filteredAlerts = computed(() => {
    const q = this.searchQuery().trim().toLowerCase();
    const sev = this.selectedSeverity();
    const status = this.selectedStatus();
    const mod = this.selectedModule();

    return this.alerts().filter((item) => {
      if (sev !== 'all' && item.severity !== sev) return false;
      if (status !== 'all' && item.status !== status) return false;
      if (mod !== 'All Modules' && item.module !== mod) return false;
      if (q) {
        const hay = `${item.id} ${item.title} ${item.summary} ${item.module} ${item.owner} ${item.location}`.toLowerCase();
        return hay.includes(q);
      }
      return true;
    });
  });

  setSeverity(severity: 'all' | AlertSeverity): void {
    this.selectedSeverity.set(severity);
  }

  clearFilters(): void {
    this.searchQuery.set('');
    this.selectedSeverity.set('all');
    this.selectedStatus.set('all');
    this.selectedModule.set('All Modules');
  }

  openDetail(id: string): void {
    this.selectedAlertId.set(id);
  }

  closeDetail(): void {
    this.selectedAlertId.set(null);
  }

  updateStatus(id: string, status: AlertStatus): void {
    this.alerts.update((list) =>
      list.map((item) => (item.id === id ? { ...item, status } : item)),
    );
  }

  toggleStep(alertId: string, stepId: string): void {
    this.alerts.update((list) =>
      list.map((item) => {
        if (item.id !== alertId) return item;
        return {
          ...item,
          actionSteps: item.actionSteps.map((s) =>
            s.id === stepId ? { ...s, completed: !s.completed } : s,
          ),
        };
      }),
    );
  }

  updateResolutionNote(alertId: string, note: string): void {
    this.alerts.update((list) =>
      list.map((item) => (item.id === alertId ? { ...item, resolutionNote: note } : item)),
    );
  }

  severityIcon(severity: AlertSeverity): 'alert-triangle' | 'shield-alert' | 'clock' | 'check-circle' {
    switch (severity) {
      case 'critical':
        return 'alert-triangle';
      case 'high':
        return 'shield-alert';
      case 'medium':
        return 'clock';
      case 'low':
        return 'check-circle';
    }
  }

  statusLabel(status: AlertStatus): string {
    if (status === 'in-progress') return 'In Progress';
    return status === 'open' ? 'Open' : 'Resolved';
  }
}
