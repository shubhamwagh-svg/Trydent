import { Component, OnInit } from '@angular/core';
import { TmsService, MiningDriver } from '../../services/tms.service';

@Component({
  selector: 'app-driver-management',
  template: `
    <div class="page-header">
      <div>
        <div style="display: flex; align-items: center; gap: 10px;">
          <span class="badge" style="background: #EEF2FF; color: var(--primary); font-size: 11px;">FLEET WORKFORCE & SAFETY</span>
          <span class="badge" style="background: #DCFCE7; color: #15803D; font-size: 11px;">KYC & DL VERIFIED</span>
        </div>
        <h1 style="margin-top: 6px;">Commercial Driver Management & Safety Console</h1>
        <p class="page-subtitle">Commercial DL Verification, FASTag Driver Linkage, Medical Fitness, Shift Rostering & Safety Ratings</p>
      </div>
    </div>

    <!-- Drivers Table -->
    <div class="card" style="padding: 0; overflow: hidden;">
      <div style="padding: 16px 24px; border-bottom: 1px solid var(--border-light); background: #FAF5FF;">
        <h3 style="font-size: 16px; font-weight: 800; margin: 0;">Verified Commercial Driver Roster & Safety Scores</h3>
      </div>
      <table class="data-table" style="margin-top: 0;">
        <thead>
          <tr>
            <th>Driver Code & Name</th>
            <th>Contact Phone</th>
            <th>Driving License (DL)</th>
            <th>Driver Safety Pass</th>
            <th>Medical Fitness</th>
            <th>Assigned Vehicle</th>
            <th>Duty Status</th>
            <th>Safety Score</th>
            <th>Completed Trips</th>
          </tr>
        </thead>
        <tbody>
          <tr *ngFor="let d of drivers">
            <td>
              <strong style="color: var(--primary);">{{ d.driverCode }}</strong>
              <div style="font-size: 13px; font-weight: 700; color: var(--text-primary); margin-top: 2px;">{{ d.fullName }}</div>
              <div style="font-size: 10px; color: var(--text-muted);">Aadhaar: {{ d.aadhaarMasked }}</div>
            </td>
            <td><strong>{{ d.phoneNumber }}</strong></td>
            <td>
              <strong>{{ d.licenseNumber }}</strong>
              <div style="font-size: 10px; color: #059669;">Valid to: {{ d.licenseValidUntil }}</div>
            </td>
            <td>
              <span class="badge" style="background: #FEF3C7; color: #92400E; font-size: 10px;">{{ d.miningSafetyPassNo }}</span>
            </td>
            <td>
              <div style="font-size: 12px; font-weight: 600;">{{ d.medicalFitnessExpiry }}</div>
              <span class="badge" style="background: #DCFCE7; color: #15803D; font-size: 9px;">FIT TO OPERATE</span>
            </td>
            <td><strong style="color: #0891B2;">{{ d.assignedVehicleNo }}</strong></td>
            <td>
              <span class="badge" style="background: #DCFCE7; color: #15803D;">{{ d.dutyStatus }}</span>
            </td>
            <td>
              <div style="display: flex; align-items: center; gap: 4px;">
                <span class="material-icons" style="color: #F59E0B; font-size: 16px;">star</span>
                <strong style="font-size: 14px; color: #D97706;">{{ d.safetyScoreRating }}</strong>
                <span style="font-size: 11px; color: var(--text-muted);">/ 5.0</span>
              </div>
              <div style="font-size: 10px; color: var(--text-muted); margin-top: 2px;">Violations: {{ d.speedViolationsCount }}</div>
            </td>
            <td><strong style="font-size: 14px;">{{ d.totalTripsCompleted }}</strong></td>
          </tr>
        </tbody>
      </table>
    </div>
  `
})
export class DriverManagementComponent implements OnInit {
  drivers: MiningDriver[] = [];

  constructor(private tmsService: TmsService) {}

  ngOnInit(): void {
    this.tmsService.getDrivers().subscribe(data => {
      this.drivers = data;
    });
  }
}
