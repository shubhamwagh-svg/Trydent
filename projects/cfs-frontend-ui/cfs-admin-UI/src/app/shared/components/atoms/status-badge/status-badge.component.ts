import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

export type StatusCategory = 'success' | 'pending' | 'error' | 'processing' | 'manual' | 'inactive';

@Component({
  selector: 'app-status-badge',
  standalone: true,
  templateUrl: './status-badge.component.html',
  styleUrls: ['./status-badge.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StatusBadgeComponent {
  public readonly status = input<string | boolean>('Active');
  /** Optional display label (e.g. translated text) while `status` drives the color category. */
  public readonly label = input<string | undefined>(undefined);

  public readonly isActive = computed(() => {
    const val = this.status();
    return String(val).toLowerCase() === 'active' || val === true || String(val) === 'true';
  });

  public readonly statusCategory = computed<StatusCategory>(() => {
    const s = String(this.status()).toLowerCase().trim();
    if (s === 'active' || s === 'completed' || s === 'success' || s === 'done' || s === 'true') {
      return 'success';
    }
    if (s === 'pending' || s === 'waiting' || s === 'queued' || s === 'review' || s === 'in review' || s === 'on hold' || s === 'draft') {
      return 'pending';
    }
    if (s === 'error' || s === 'cancelled' || s === 'canceled' || s === 'failed' || s === 'rejected') {
      return 'error';
    }
    if (
      s === 'processing' ||
      s === 'in progress' ||
      s === 'in_progress' ||
      s === 'assigned' ||
      s === 'arrived at pickup' ||
      s === 'pickup done' ||
      s === 'running' ||
      s === 'moving' ||
      s === 'reviewed'
    ) {
      return 'processing';
    }
    if (s === 'manual') {
      return 'manual';
    }
    return 'inactive';
  });

  public readonly statusText = computed(() => {
    const custom = this.label();
    if (custom !== undefined && custom !== '') return custom;
    const val = this.status();
    if (typeof val === 'boolean') {
      return val ? 'Active' : 'Inactive';
    }
    return String(val);
  });
}
