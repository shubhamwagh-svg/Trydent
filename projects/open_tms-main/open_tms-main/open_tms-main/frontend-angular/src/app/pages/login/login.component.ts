import { Component } from '@angular/core';
import { Router } from '@angular/router';

@Component({
  selector: 'app-login',
  template: `
    <div class="login-wrapper">
      <div class="login-card">
        <!-- Brand Logo Header -->
        <div style="text-align: center; margin-bottom: 30px;">
          <div style="display: inline-flex; align-items: center; justify-content: center; width: 56px; height: 56px; background: var(--primary-light); color: var(--primary); border-radius: 16px; margin-bottom: 12px;">
            <span class="material-icons" style="font-size: 32px;">local_shipping</span>
          </div>
          <h1 style="font-family: 'Outfit', sans-serif; font-size: 24px; font-weight: 800; color: var(--text-primary);">
            Indian TMS & WMS Portal
          </h1>
          <p style="font-size: 13px; color: var(--text-secondary); margin-top: 4px;">
            Enterprise Transport & Warehouse Management System
          </p>
        </div>

        <!-- Login Form -->
        <form (submit)="onLogin($event)">
          <div style="margin-bottom: 16px;">
            <label style="display: block; font-size: 12px; font-weight: 700; color: var(--text-secondary); text-transform: uppercase; margin-bottom: 6px;">
              Email or Mobile Number
            </label>
            <input
              type="text"
              [(ngModel)]="email"
              name="email"
              placeholder="admin@opentms.in"
              style="width: 100%; padding: 12px 14px; border: 1px solid var(--border-light); border-radius: 10px; font-size: 14px; color: var(--text-primary); outline: none; transition: border 0.2s;"
              required
            />
          </div>

          <div style="margin-bottom: 20px;">
            <label style="display: block; font-size: 12px; font-weight: 700; color: var(--text-secondary); text-transform: uppercase; margin-bottom: 6px;">
              Password
            </label>
            <input
              type="password"
              [(ngModel)]="password"
              name="password"
              placeholder="••••••••"
              style="width: 100%; padding: 12px 14px; border: 1px solid var(--border-light); border-radius: 10px; font-size: 14px; color: var(--text-primary); outline: none;"
              required
            />
          </div>

          <!-- Quick Demo Role Quick-Select Buttons -->
          <div style="margin-bottom: 24px; background: var(--bg-app); border: 1px solid var(--border-light); padding: 12px; border-radius: 10px;">
            <span style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase; display: block; margin-bottom: 8px;">
              Quick Demo Role Login:
            </span>
            <div style="display: flex; flex-wrap: wrap; gap: 6px;">
              <button
                type="button"
                (click)="selectRole('Warehouse Manager', 'wm@opentms.in')"
                style="background: #FFFFFF; border: 1px solid var(--border-light); font-size: 11px; font-weight: 700; padding: 5px 10px; border-radius: 6px; cursor: pointer; color: var(--primary);"
              >
                Warehouse Manager
              </button>
              <button
                type="button"
                (click)="selectRole('Fleet Logistics', 'fleet@opentms.in')"
                style="background: #FFFFFF; border: 1px solid var(--border-light); font-size: 11px; font-weight: 700; padding: 5px 10px; border-radius: 6px; cursor: pointer; color: var(--accent-cyan);"
              >
                Fleet Logistics
              </button>
              <button
                type="button"
                (click)="selectRole('Finance Admin', 'finance@opentms.in')"
                style="background: #FFFFFF; border: 1px solid var(--border-light); font-size: 11px; font-weight: 700; padding: 5px 10px; border-radius: 6px; cursor: pointer; color: var(--accent-emerald);"
              >
                Finance Admin
              </button>
            </div>
          </div>

          <button type="submit" class="btn" style="width: 100%; justify-content: center; padding: 14px; font-size: 14px;">
            <span class="material-icons">login</span> Sign In to Dashboard
          </button>
        </form>

        <div style="margin-top: 20px; text-align: center; font-size: 12px; color: var(--text-muted);">
          GST Rule 138 & E-Way Bill Compliant Enterprise System
        </div>
      </div>
    </div>
  `
})
export class LoginComponent {
  email = 'admin@opentms.in';
  password = 'password123';

  constructor(private router: Router) {}

  selectRole(roleName: string, roleEmail: string): void {
    this.email = roleEmail;
    localStorage.setItem('auth_user_role', roleName);
    localStorage.setItem('auth_user_email', roleEmail);
    this.router.navigate(['/indian-workflow']);
  }

  onLogin(e: Event): void {
    e.preventDefault();
    localStorage.setItem('auth_user_role', 'Administrator');
    localStorage.setItem('auth_user_email', this.email);
    this.router.navigate(['/indian-workflow']);
  }
}
