import { Component, OnInit } from '@angular/core';
import { TmsService, MiningMachinery } from '../../services/tms.service';

@Component({
  selector: 'app-fleet-assets',
  template: `
    <div class="page-header">
      <div>
        <div style="display: flex; align-items: center; gap: 10px;">
          <span class="badge" style="background: #EEF2FF; color: var(--primary); font-size: 11px;">FLEET & HEAVY ASSETS</span>
          <span class="badge" style="background: #FEF3C7; color: #92400E; font-size: 11px;">FUEL & ENGINE HOURS</span>
        </div>
        <h1 style="margin-top: 6px;">Commercial Fleet & Equipment Asset Management</h1>
        <p class="page-subtitle">Commercial Trucks, Multi-Axle Trailers, Tippers, Preventive Maintenance & Fitness/PUC Compliance</p>
      </div>
    </div>

    <!-- Fleet Asset Cards -->
    <div class="card-grid" style="grid-template-columns: repeat(4, 1fr); margin-bottom: 24px;">
      <div class="card" style="border-left: 4px solid #4F46E5; padding: 18px 20px;">
        <div style="font-size: 12px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Total Fleet Assets</div>
        <div style="font-size: 26px; font-weight: 900; color: var(--text-primary); margin-top: 4px;">{{ machinery.length }} Active Units</div>
        <div style="font-size: 11px; color: #059669; font-weight: 700;">95.8% Operational Availability</div>
      </div>

      <div class="card" style="border-left: 4px solid #059669; padding: 18px 20px;">
        <div style="font-size: 12px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Cumulative Operating Hours</div>
        <div style="font-size: 26px; font-weight: 900; color: #059669; margin-top: 4px;">{{ getTotalEngineHours() | number:'1.0-0' }} Hrs</div>
        <div style="font-size: 11px; color: var(--text-muted); margin-top: 4px;">Verified Telematics Logs</div>
      </div>

      <div class="card" style="border-left: 4px solid #0891B2; padding: 18px 20px;">
        <div style="font-size: 12px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Average Fleet Fuel Economy</div>
        <div style="font-size: 26px; font-weight: 900; color: #0891B2; margin-top: 4px;">3.8 KMPL / 28 L/h</div>
        <div style="font-size: 11px; color: #059669; font-weight: 700;">Optimized Route Efficiency</div>
      </div>

      <div class="card" style="border-left: 4px solid #D97706; padding: 18px 20px;">
        <div style="font-size: 12px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Fitness & PUC Compliance</div>
        <div style="font-size: 26px; font-weight: 900; color: #D97706; margin-top: 4px;">100% Valid</div>
        <div style="font-size: 11px; color: #059669; font-weight: 700;">Zero Impending Expiries</div>
      </div>
    </div>

    <!-- Machinery List Table -->
    <div class="card" style="padding: 0; overflow: hidden;">
      <div style="padding: 16px 24px; border-bottom: 1px solid var(--border-light); background: #FAF5FF;">
        <h3 style="font-size: 16px; font-weight: 800; margin: 0;">Commercial Fleet Register, Maintenance Schedule & Fuel Status</h3>
      </div>
      <table class="data-table" style="margin-top: 0;">
        <thead>
          <tr>
            <th>Asset Tag & Reg No</th>
            <th>Type & Make Model</th>
            <th>Assigned Facility / Hub</th>
            <th>Assigned Driver / Operator</th>
            <th>Operating Hours / KM</th>
            <th>Fuel Level</th>
            <th>Payload Cap (MT)</th>
            <th>Fitness / PUC Valid</th>
            <th>Status</th>
          </tr>
        </thead>
        <tbody>
          <tr *ngFor="let m of machinery">
            <td>
              <strong style="color: var(--primary);">{{ m.assetTag }}</strong>
              <div style="font-size: 12px; color: var(--text-secondary); margin-top: 2px;">{{ m.registrationNo }}</div>
            </td>
            <td>
              <span class="badge" style="background: #EEF2FF; color: var(--primary);">{{ m.assetType }}</span>
              <div style="font-size: 12px; color: var(--text-primary); font-weight: 600; margin-top: 4px;">{{ m.makeModel }}</div>
            </td>
            <td><strong>{{ m.assignedSite }}</strong></td>
            <td>{{ m.operatorDriverName }}</td>
            <td>
              <strong>{{ m.engineHoursTotal | number:'1.1-1' }} Hrs</strong>
              <div style="font-size: 10px; color: var(--text-muted);">Next Svc: {{ m.nextServiceDueHours }}h</div>
            </td>
            <td>
              <div style="display: flex; align-items: center; gap: 8px;">
                <div style="width: 50px; height: 8px; background: #E2E8F0; border-radius: 4px; overflow: hidden;">
                  <div [style.width.%]="m.fuelLevelPercent" [style.background]="m.fuelLevelPercent < 30 ? '#EF4444' : '#10B981'" style="height: 100%;"></div>
                </div>
                <span style="font-size: 12px; font-weight: 700;">{{ m.fuelLevelPercent }}%</span>
              </div>
              <div style="font-size: 10px; color: var(--text-muted); margin-top: 2px;">{{ m.fuelConsumptionRate }} L/hr</div>
            </td>
            <td><strong style="color: #059669;">{{ m.payloadCapacityMt }} MT</strong></td>
            <td>
              <div style="font-size: 12px; font-weight: 600;">Fitness: {{ m.fitnessValidUntil }}</div>
              <div style="font-size: 10px; color: var(--text-muted);">PUC: {{ m.pucValidUntil }}</div>
            </td>
            <td>
              <span class="badge" [style.background]="m.operationalStatus === 'ACTIVE_HAULING' ? '#DCFCE7' : '#FEF3C7'" [style.color]="m.operationalStatus === 'ACTIVE_HAULING' ? '#15803D' : '#92400E'">
                {{ m.operationalStatus }}
              </span>
            </td>
          </tr>
        </tbody>
      </table>
    </div>
  `
})
export class FleetAssetsComponent implements OnInit {
  machinery: MiningMachinery[] = [];

  constructor(private tmsService: TmsService) {}

  ngOnInit(): void {
    this.tmsService.getMachinery().subscribe(data => {
      this.machinery = data;
    });
  }

  getTotalEngineHours(): number {
    return this.machinery.reduce((acc, curr) => acc + curr.engineHoursTotal, 0);
  }
}
