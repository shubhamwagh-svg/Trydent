import { NavIconName } from '../../../core/models/navigation.model';

export type AccentTone = 'blue' | 'teal' | 'green' | 'orange' | 'purple' | 'red';

export interface KpiCardData {
  readonly id: string;
  readonly title: string;
  readonly value: string;
  readonly changeText: string;
  readonly trendDirection: 'up' | 'down';
  readonly isPositiveSentiment: boolean;
  readonly icon: NavIconName;
  readonly tone: AccentTone;
  readonly sparkline: readonly number[];
  readonly route: string;
  readonly externalUrl?: string;
}

export interface AlertItem {
  readonly id: string;
  readonly title: string;
  readonly priority: 'critical' | 'high' | 'medium' | 'info';
  readonly icon: NavIconName;
  readonly timestamp: string;
}

export interface ModuleCardMetric {
  readonly label: string;
  readonly value: string;
  readonly badge?: string;
  readonly badgePositive?: boolean;
}

export interface OperationalModuleData {
  readonly id: string;
  readonly title: string;
  readonly description: string;
  readonly route: string;
  readonly externalUrl?: string;
  readonly icon: NavIconName;
  readonly tone: AccentTone;
  readonly imageUrl?: string;
  readonly imageAlt?: string;
  readonly primaryMetric: ModuleCardMetric;
  readonly secondaryMetric?: ModuleCardMetric;
  readonly sparkline?: readonly number[];
  readonly progressPercent?: number;
  readonly isCommercialMap?: boolean;
  readonly shipmentBars?: readonly number[];
  readonly alerts?: readonly AlertItem[];
}
