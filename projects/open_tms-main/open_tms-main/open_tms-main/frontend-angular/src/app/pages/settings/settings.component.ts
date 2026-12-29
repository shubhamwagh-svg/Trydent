import { Component } from '@angular/core';

@Component({
  selector: 'app-settings',
  template: `
    <div class="page-header">
      <div>
        <h1>System Settings & Master Preferences</h1>
        <p class="page-subtitle">Configure geofencing radius, weight units, GST compliance & RF scanner modes</p>
      </div>
      <button class="btn">Save All Settings</button>
    </div>

    <div class="card-grid">
      <div class="card">
        <h3>General Preferences</h3>
        <p style="color: var(--text-muted); margin-top: 8px; font-size: 13px;">Organization Name: <strong>OpenTMS India Logistics</strong></p>
        <p style="color: var(--text-muted); font-size: 13px;">Default Weight Unit: <strong>Kilograms (Kg)</strong></p>
        <p style="color: var(--text-muted); font-size: 13px;">Geofence Radius: <strong>200 Meters</strong></p>
      </div>
      <div class="card">
        <h3>WMS RF Scanner Settings</h3>
        <p style="color: var(--text-muted); margin-top: 8px; font-size: 13px;">Scanner Mode: <strong>Built-in Scanner (HID)</strong></p>
        <p style="color: var(--text-muted); font-size: 13px;">Magic Link QR Login: <strong>Enabled</strong></p>
      </div>
      <div class="card">
        <h3>GST & Statutory Compliance</h3>
        <p style="color: var(--text-muted); margin-top: 8px; font-size: 13px;">Default Tax Regime: <strong>GST Rule 138 (5% RCM & 18% IGST)</strong></p>
        <p style="color: var(--text-muted); font-size: 13px;">Auto E-Way Bill Part-B: <strong>Enabled</strong></p>
      </div>
    </div>
  `
})
export class SettingsComponent {}
