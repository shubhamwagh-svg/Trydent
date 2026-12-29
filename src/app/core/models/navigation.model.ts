export interface NavSubItem {
  readonly id: string;
  readonly label: string;
  readonly route: string;
  readonly queryParams?: Readonly<Record<string, string>>;
}

export interface NavItem {
  readonly id: string;
  readonly label: string;
  readonly route: string;
  readonly externalUrl?: string;
  readonly icon: NavIconName;
  readonly description: string;
  readonly children?: readonly NavSubItem[];
}

export type NavIconName =
  | 'dashboard'
  | 'gate'
  | 'processing'
  | 'quality'
  | 'warehouse'
  | 'cfs'
  | 'transportation'
  | 'commercial'
  | 'alerts'
  | 'chevron-left'
  | 'chevron-right'
  | 'menu'
  | 'close'
  | 'bell'
  | 'building'
  | 'user'
  | 'trident'
  | 'arrow-left'
  | 'shield-alert'
  | 'container'
  | 'lightbulb'
  | 'clock'
  | 'globe'
  | 'thermometer'
  | 'trending-up'
  | 'trending-down'
  | 'check-circle'
  | 'alert-circle'
  | 'alert-triangle'
  | 'sprout';

export interface PageMeta {
  readonly title: string;
  readonly section?: string;
}
