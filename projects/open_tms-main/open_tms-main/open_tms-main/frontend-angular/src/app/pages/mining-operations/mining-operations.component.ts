import { Component, OnInit } from '@angular/core';
import { TmsService, MiningStockpile } from '../../services/tms.service';

@Component({
  selector: 'app-mining-operations',
  template: `
    <div class="page-header">
      <div>
        <div style="display: flex; align-items: center; gap: 10px;">
          <span class="badge" style="background: #FEF3C7; color: #92400E; font-size: 11px;">MINING ERP CORE</span>
          <span class="badge" style="background: #DCFCE7; color: #15803D; font-size: 11px;">DGMS & IBM COMPLIANT</span>
        </div>
        <h1 style="margin-top: 6px;">Mining Operations, Pit Extractions & Mineral Stockpile Control</h1>
        <p class="page-subtitle">Real-time Quarry Hauling, Primary Crusher Feed, Mineral Grade Analysis (Fe% / GCV) & e-Ravanna Reconciliation</p>
      </div>
      <div style="display: flex; gap: 12px;">
        <button class="btn" style="background: var(--primary);" (click)="showExtractionModal = true">
          <span class="material-icons">add_circle</span> Record Pit Extraction
        </button>
      </div>
    </div>

    <!-- Production KPI Metric Cards -->
    <div class="card-grid" style="grid-template-columns: repeat(4, 1fr); margin-bottom: 24px;">
      <div class="card" style="border-top: 4px solid #4F46E5; padding: 20px;">
        <div style="display: flex; justify-content: space-between; align-items: center;">
          <span style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Total Stockpile Reserve</span>
          <span class="material-icons" style="color: #4F46E5;">layers</span>
        </div>
        <div style="font-size: 26px; font-weight: 900; color: var(--text-primary); margin-top: 6px;">
          {{ getTotalStockpileTonnage() | number:'1.0-0' }} MT
        </div>
        <span style="font-size: 11px; color: #059669; font-weight: 700;">↑ 4 Active Mineral Yards</span>
      </div>

      <div class="card" style="border-top: 4px solid #059669; padding: 20px;">
        <div style="display: flex; justify-content: space-between; align-items: center;">
          <span style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Daily Mine Extraction</span>
          <span class="material-icons" style="color: #059669;">terrain</span>
        </div>
        <div style="font-size: 26px; font-weight: 900; color: #059669; margin-top: 6px;">
          {{ getTotalDailyExtraction() | number:'1.0-0' }} MT/day
        </div>
        <span style="font-size: 11px; color: var(--text-muted);">From Pit Alpha & Quarry 2</span>
      </div>

      <div class="card" style="border-top: 4px solid #0891B2; padding: 20px;">
        <div style="display: flex; justify-content: space-between; align-items: center;">
          <span style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Daily TMS Dispatch</span>
          <span class="material-icons" style="color: #0891B2;">local_shipping</span>
        </div>
        <div style="font-size: 26px; font-weight: 900; color: #0891B2; margin-top: 6px;">
          {{ getTotalDailyDispatch() | number:'1.0-0' }} MT/day
        </div>
        <span style="font-size: 11px; color: #0891B2; font-weight: 700;">Weighbridge & Rail Siding</span>
      </div>

      <div class="card" style="border-top: 4px solid #D97706; padding: 20px;">
        <div style="display: flex; justify-content: space-between; align-items: center;">
          <span style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Active e-Ravanna Permits</span>
          <span class="material-icons" style="color: #D97706;">assignment</span>
        </div>
        <div style="font-size: 26px; font-weight: 900; color: #D97706; margin-top: 6px;">
          184 Valid Passes
        </div>
        <span style="font-size: 11px; color: #059669; font-weight: 700;">100% Royalty Paid</span>
      </div>
    </div>

    <!-- Mineral Stockpile Yards Live Grid -->
    <div style="margin-bottom: 28px;">
      <h3 style="font-size: 17px; font-weight: 800; margin-bottom: 16px; display: flex; align-items: center; gap: 8px;">
        <span class="material-icons" style="color: var(--primary);">grid_goldenratio</span>
        Mineral Stockpile Inventories & Quality Grade Assurance
      </h3>

      <div class="card-grid" style="grid-template-columns: repeat(2, 1fr); gap: 20px;">
        <div *ngFor="let s of stockpiles" class="card" style="padding: 22px;">
          <div style="display: flex; justify-content: space-between; align-items: flex-start; margin-bottom: 12px;">
            <div>
              <span class="badge" style="background: #EEF2FF; color: var(--primary); font-size: 10px; margin-bottom: 4px;">{{ s.stockpileCode }}</span>
              <h4 style="font-size: 16px; font-weight: 800; color: var(--text-primary); margin: 0;">{{ s.mineralName }}</h4>
              <div style="font-size: 12px; color: var(--text-secondary); margin-top: 2px;">{{ s.stockpileZone }}</div>
            </div>
            <div style="text-align: right;">
              <span class="badge" style="background: #DCFCE7; color: #15803D; font-size: 11px; font-weight: 800;">{{ s.mineralGrade }}</span>
              <div style="font-size: 10px; color: var(--text-muted); margin-top: 4px;">Moisture: {{ s.moisturePercent }}%</div>
            </div>
          </div>

          <!-- Progress Capacity Bar -->
          <div style="margin: 16px 0;">
            <div style="display: flex; justify-content: space-between; font-size: 12px; font-weight: 700; margin-bottom: 6px;">
              <span>Available Volume: <strong style="color: var(--primary);">{{ s.currentQuantityMt | number:'1.0-0' }} MT</strong></span>
              <span style="color: var(--text-muted);">Max Cap: {{ s.capacityMaxMt | number:'1.0-0' }} MT</span>
            </div>
            <div style="width: 100%; height: 10px; background: #E2E8F0; border-radius: 6px; overflow: hidden;">
              <div [style.width.%]="(s.currentQuantityMt / s.capacityMaxMt) * 100" style="height: 100%; background: linear-gradient(90deg, #4F46E5, #06B6D4); border-radius: 6px;"></div>
            </div>
          </div>

          <div style="display: flex; justify-content: space-between; background: #F8FAFC; padding: 12px 16px; border-radius: 8px; font-size: 12px; border: 1px solid var(--border-light);">
            <div>
              <span style="color: var(--text-muted); display: block;">Daily Pit Feed:</span>
              <strong style="color: #059669;">+ {{ s.dailyExtractionRateMt | number:'1.0-0' }} MT/d</strong>
            </div>
            <div>
              <span style="color: var(--text-muted); display: block;">Daily Truck Dispatch:</span>
              <strong style="color: #0891B2;">- {{ s.dailyDispatchRateMt | number:'1.0-0' }} MT/d</strong>
            </div>
            <div>
              <span style="color: var(--text-muted); display: block;">Last Surveyed:</span>
              <strong style="color: var(--text-secondary);">{{ s.lastSurveyedAt }}</strong>
            </div>
          </div>
        </div>
      </div>
    </div>

    <!-- Extraction Batch Modal -->
    <div *ngIf="showExtractionModal" class="modal-overlay">
      <div class="modal-card" style="max-width: 550px;">
        <div class="modal-header">
          <h3 style="font-size: 16px; font-weight: 800; margin: 0;">Log Daily Pit Extraction & Crusher Feed</h3>
          <button class="close-btn" (click)="showExtractionModal = false"><span class="material-icons">close</span></button>
        </div>
        <div class="modal-body" style="padding: 20px;">
          <div style="margin-bottom: 14px;">
            <label class="form-label">Select Stockpile Yard</label>
            <select [(ngModel)]="newExtraction.stockpileId" class="form-control">
              <option *ngFor="let s of stockpiles" [value]="s.id">{{ s.mineralName }} ({{ s.stockpileCode }})</option>
            </select>
          </div>
          <div style="margin-bottom: 14px;">
            <label class="form-label">Extracted Tonnage (MT)</label>
            <input type="number" [(ngModel)]="newExtraction.quantityMt" class="form-control" />
          </div>
          <div style="margin-bottom: 14px;">
            <label class="form-label">Assigned Excavator & Operator</label>
            <input type="text" [(ngModel)]="newExtraction.excavator" class="form-control" placeholder="Caterpillar 349D - Ranjan Patra" />
          </div>
          <div style="margin-bottom: 14px;">
            <label class="form-label">Pit Bench Location</label>
            <input type="text" [(ngModel)]="newExtraction.benchLocation" class="form-control" placeholder="Pit Alpha - Bench RL 320m" />
          </div>
        </div>
        <div class="modal-footer">
          <button class="btn" style="background: #64748B;" (click)="showExtractionModal = false">Cancel</button>
          <button class="btn" style="background: var(--primary);" (click)="recordExtraction()">Record to Stockpile</button>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .modal-overlay {
      position: fixed;
      top: 0; left: 0; right: 0; bottom: 0;
      background: rgba(15, 23, 42, 0.6);
      backdrop-filter: blur(4px);
      display: flex;
      align-items: center;
      justify-content: center;
      z-index: 1000;
      padding: 20px;
    }
    .modal-card {
      background: white;
      border-radius: 16px;
      width: 100%;
      box-shadow: 0 25px 50px -12px rgba(0, 0, 0, 0.25);
    }
    .modal-header {
      padding: 18px 24px;
      border-bottom: 1px solid var(--border-light);
      display: flex;
      justify-content: space-between;
      align-items: center;
    }
    .modal-footer {
      padding: 14px 24px;
      border-top: 1px solid var(--border-light);
      display: flex;
      justify-content: flex-end;
      gap: 12px;
      background: #F8FAFC;
      border-bottom-left-radius: 16px;
      border-bottom-right-radius: 16px;
    }
    .form-label {
      display: block;
      font-size: 11px;
      font-weight: 700;
      color: var(--text-secondary);
      margin-bottom: 4px;
    }
    .form-control {
      width: 100%;
      padding: 8px 12px;
      border: 1px solid var(--border-light);
      border-radius: 8px;
      font-size: 13px;
      outline: none;
    }
    .close-btn {
      background: transparent;
      border: none;
      cursor: pointer;
      color: var(--text-muted);
    }
  `]
})
export class MiningOperationsComponent implements OnInit {
  stockpiles: MiningStockpile[] = [];
  showExtractionModal = false;
  newExtraction = {
    stockpileId: 'stk-1',
    quantityMt: 450,
    excavator: 'Caterpillar 349D - Ranjan Patra',
    benchLocation: 'Pit Alpha - Bench RL 320m'
  };

  constructor(private tmsService: TmsService) {}

  ngOnInit(): void {
    this.tmsService.getStockpiles().subscribe(data => {
      this.stockpiles = data;
    });
  }

  getTotalStockpileTonnage(): number {
    return this.stockpiles.reduce((acc, curr) => acc + curr.currentQuantityMt, 0);
  }

  getTotalDailyExtraction(): number {
    return this.stockpiles.reduce((acc, curr) => acc + curr.dailyExtractionRateMt, 0);
  }

  getTotalDailyDispatch(): number {
    return this.stockpiles.reduce((acc, curr) => acc + curr.dailyDispatchRateMt, 0);
  }

  recordExtraction(): void {
    this.tmsService.updateStockpileQuantity(this.newExtraction.stockpileId, this.newExtraction.quantityMt);
    this.showExtractionModal = false;
  }
}
