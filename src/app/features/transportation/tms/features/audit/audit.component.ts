import { Component, inject, OnInit, OnDestroy, signal } from '@angular/core';
import { CommonModule } from '@angular/common';
import { Subscription } from 'rxjs';
import { AuthService } from '../../core/services/auth.service';
import { AuditService } from '../../core/services/api.services';
import { AuditLog } from '../../core/models/models';

@Component({
  selector: 'app-audit',
  standalone: true,
  imports: [CommonModule],
  template: `
    <div class="page-container">
      <div class="page-header">
        <div>
          <h2>System Audit & Activity Logs</h2>
          <p>Real-time record of administrative actions, authentication events, and data changes.</p>
        </div>

        <button (click)="loadLogs()" class="btn btn-outline" [disabled]="loading()">
          <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><polyline points="23 4 23 10 17 10"></polyline><polyline points="1 20 1 14 7 14"></polyline><path d="M3.51 9a9 9 0 0 1 14.85-3.36L23 10M1 14l4.64 4.36A9 9 0 0 0 20.49 15"></path></svg>
          <span>{{ loading() ? 'Refreshing...' : 'Refresh Logs' }}</span>
        </button>
      </div>

      <div class="card">
        <div class="card-header">
          <h3>Activity Feed ({{ logs().length }} Recent Events)</h3>
        </div>

        <div class="table-responsive">
          <table class="table">
            <thead>
              <tr>
                <th>Timestamp</th>
                <th>User</th>
                <th>Module</th>
                <th>Action</th>
                <th>Details</th>
              </tr>
            </thead>
            <tbody>
              <tr *ngFor="let l of logs()">
                <td>
                  <span style="font-size:0.75rem; color:#64748b;">
                    {{ l.timestamp | date:'medium' }}
                  </span>
                </td>
                <td>
                  <strong>{{ l.userEmail }}</strong>
                </td>
                <td>
                  <span class="badge badge-neutral">{{ l.module }}</span>
                </td>
                <td>
                  <span class="badge" [ngClass]="getActionBadgeClass(l.action)">
                    {{ l.action }}
                  </span>
                </td>
                <td>{{ l.details }}</td>
              </tr>
              <tr *ngIf="!logs().length && !loading()">
                <td colspan="5" style="text-align: center; color: #94a3b8; padding: 3rem;">
                  No audit logs recorded for this tenant or site context.
                </td>
              </tr>
              <tr *ngIf="loading()">
                <td colspan="5" style="text-align: center; color: #64748b; padding: 2rem;">
                  Loading audit logs...
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .page-container { display: flex; flex-direction: column; gap: 1.5rem; }
    .page-header {
      display: flex; align-items: center; justify-content: space-between;
      h2 { font-size: 1.375rem; font-weight: 700; color: #0f172a; }
      p { font-size: 0.8125rem; color: #64748b; margin-top: 0.125rem; }
    }
  `]
})
export class AuditComponent implements OnInit, OnDestroy {
  private auditService = inject(AuditService);
  private authService = inject(AuthService);

  logs = signal<AuditLog[]>([]);
  loading = signal(false);
  private subs = new Subscription();

  ngOnInit(): void {
    this.loadLogs();

    // Auto-refresh when tenant scope or active site changes
    this.subs.add(
      this.authService.tenantChanged$.subscribe(() => {
        this.loadLogs();
      })
    );
    this.subs.add(
      this.authService.siteChanged$.subscribe(() => {
        this.loadLogs();
      })
    );
  }

  ngOnDestroy(): void {
    this.subs.unsubscribe();
  }

  loadLogs(): void {
    this.loading.set(true);
    this.auditService.getAll().subscribe({
      next: (data) => {
        this.logs.set(data);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  getActionBadgeClass(action: string): string {
    switch (action?.toLowerCase()) {
      case 'login': return 'badge-info';
      case 'switchsite': return 'badge-neutral';
      case 'createvehicle':
      case 'createshipment':
      case 'createdriver':
      case 'createsite':
      case 'createrole':
      case 'createuser':
      case 'createtenant':
        return 'badge-success';
      case 'deletevehicle':
      case 'deleteshipment':
      case 'deletedriver':
      case 'deletesite':
      case 'deleterole':
      case 'deleteuser':
      case 'deletetenant':
        return 'badge-danger';
      default:
        return 'badge-warning';
    }
  }
}
