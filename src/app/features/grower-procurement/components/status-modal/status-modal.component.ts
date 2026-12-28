import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { BATCH_STATUSES, OPERATORS, STATUS_REASONS } from '../../data/master-options';
import { BatchStatus } from '../../models/gp.models';
import { GpStoreService } from '../../services/gp-store.service';
import { statusBadgeClass } from '../../utils/format.util';

@Component({
  selector: 'app-gp-status-modal',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (batch(); as b) {
      <div class="gp-modal-bg" (click)="close()">
        <div class="gp-modal narrow" (click)="$event.stopPropagation()" role="dialog" aria-modal="true">
          <div class="gp-modal-hd">
            <h3>Change Batch Status</h3>
            <button type="button" class="gp-btn ghost sm" (click)="close()">Close</button>
          </div>

          <div class="gp-modal-bd">
            <div class="gp-calc-box">
              {{ b.id }} &middot; Current:
              <span class="gp-badge" [class]="badgeClass(b.status)">{{ b.status }}</span>
            </div>

            @if (errorMsg()) {
              <div class="gp-warn-box">{{ errorMsg() }}</div>
            }

            <div class="gp-field">
              <label>New Status *</label>
              <select class="gp-select" [ngModel]="newStatus()" (ngModelChange)="newStatus.set($event)">
                @for (st of statuses; track st) {
                  <option [value]="st">{{ st }}</option>
                }
              </select>
            </div>

            <div class="gp-field">
              <label>Reason {{ requiresReason() ? '*' : '(Optional)' }}</label>
              <select class="gp-select" [ngModel]="reason()" (ngModelChange)="reason.set($event)">
                <option value="">-- Select Reason --</option>
                @for (r of reasons; track r) {
                  <option [value]="r">{{ r }}</option>
                }
              </select>
            </div>

            <div class="gp-field">
              <label>Remarks / Notes {{ requiresReason() ? '*' : '' }}</label>
              <textarea
                rows="3"
                class="gp-textarea"
                placeholder="Enter detailed reason, lab ref, or release justification..."
                [ngModel]="remarks()"
                (ngModelChange)="remarks.set($event)"
              ></textarea>
            </div>

            <div class="gp-field">
              <label>Changed By *</label>
              <select class="gp-select" [ngModel]="changedBy()" (ngModelChange)="changedBy.set($event)">
                @for (op of operators; track op) {
                  <option [value]="op">{{ op }}</option>
                }
              </select>
            </div>
          </div>

          <div class="gp-modal-ft">
            <button type="button" class="gp-btn outline" (click)="close()">Cancel</button>
            <button type="button" class="gp-btn primary" (click)="confirm()">Confirm Status Change</button>
          </div>
        </div>
      </div>
    }
  `,
})
export class GpStatusModalComponent {
  private readonly store = inject(GpStoreService);

  readonly statuses = BATCH_STATUSES;
  readonly reasons = STATUS_REASONS;
  readonly operators = OPERATORS;

  readonly newStatus = signal<BatchStatus>('Cleared');
  readonly reason = signal<string>('');
  readonly remarks = signal<string>('');
  readonly changedBy = signal<string>('Anushka Kulkarni');
  readonly errorMsg = signal<string>('');

  readonly batch = computed(() => {
    const id = this.store.statusModalBatchId();
    return id ? this.store.getBatch(id) ?? null : null;
  });

  readonly requiresReason = computed(() => {
    const b = this.batch();
    const target = this.newStatus();
    if (!b) return false;
    return (
      target === 'On Hold' ||
      target === 'Rejected' ||
      b.status === 'On Hold' ||
      b.status === 'Rejected'
    );
  });

  constructor() {
    effect(() => {
      const b = this.batch();
      if (b) {
        this.newStatus.set(b.status);
        this.reason.set(b.currentHoldReason ?? '');
        this.remarks.set('');
        this.changedBy.set(this.store.activeOperator());
        this.errorMsg.set('');
      }
    });
  }

  badgeClass(status: string): string {
    return statusBadgeClass(status);
  }

  close(): void {
    this.store.statusModalBatchId.set(null);
  }

  confirm(): void {
    const b = this.batch();
    if (!b) return;
    if (this.requiresReason() && (!this.reason().trim() || !this.remarks().trim())) {
      this.errorMsg.set(
        'Reason and Remarks are mandatory when placing, rejecting, or releasing a batch from Hold.',
      );
      return;
    }
    this.store.changeBatchStatus({
      batchId: b.id,
      newStatus: this.newStatus(),
      reason: this.reason() || undefined,
      remarks: this.remarks() || `Status manually updated to ${this.newStatus()}.`,
      changedBy: this.changedBy(),
      sourceModule: 'Status Modal',
    });
    this.close();
  }
}
