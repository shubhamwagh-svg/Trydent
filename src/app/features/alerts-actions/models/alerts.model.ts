export type AlertSeverity = 'critical' | 'high' | 'medium' | 'low';
export type AlertStatus = 'open' | 'in-progress' | 'resolved';

export const SLA_MINUTES_BY_SEVERITY: Record<AlertSeverity, number> = {
  critical: 30,
  high: 120,
  medium: 240,
  low: 480,
};

export interface AlertActionStep {
  readonly id: string;
  readonly label: string;
  completed: boolean;
}

export interface AlertRecord {
  readonly id: string;
  readonly title: string;
  readonly summary: string;
  readonly severity: AlertSeverity;
  status: AlertStatus;
  readonly module: string;
  readonly moduleRoute: string;
  readonly location: string;
  readonly owner: string;
  readonly timestamp: string;
  readonly createdAtMs: number;
  readonly slaMinutes: number;
  readonly slaRemaining: string;
  readonly actionSteps: AlertActionStep[];
  resolutionNote: string;
}

export interface SlaStatus {
  readonly label: string;
  readonly breached: boolean;
  readonly done: boolean;
}

export function computeSlaStatus(alert: AlertRecord, nowMs: number): SlaStatus {
  if (alert.status === 'resolved') {
    return { label: 'Completed', breached: false, done: true };
  }
  const deadlineMs = alert.createdAtMs + alert.slaMinutes * 60_000;
  const diffSec = Math.floor((deadlineMs - nowMs) / 1000);
  if (diffSec <= 0) {
    const overMin = Math.floor(Math.abs(diffSec) / 60);
    return {
      label: overMin > 0 ? `Breached (${overMin}m ago)` : 'Breached',
      breached: true,
      done: false,
    };
  }
  const hrs = Math.floor(diffSec / 3600);
  const mins = Math.floor((diffSec % 3600) / 60);
  const secs = diffSec % 60;
  if (hrs > 0) {
    return { label: `${hrs}h ${mins}m left`, breached: false, done: false };
  }
  return {
    label: `${mins}m ${String(secs).padStart(2, '0')}s left`,
    breached: false,
    done: false,
  };
}
