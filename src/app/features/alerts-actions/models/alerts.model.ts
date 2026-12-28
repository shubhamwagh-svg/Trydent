export type AlertSeverity = 'critical' | 'high' | 'medium' | 'low';
export type AlertStatus = 'open' | 'in-progress' | 'resolved';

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
  readonly slaRemaining: string;
  readonly actionSteps: AlertActionStep[];
  resolutionNote: string;
}
