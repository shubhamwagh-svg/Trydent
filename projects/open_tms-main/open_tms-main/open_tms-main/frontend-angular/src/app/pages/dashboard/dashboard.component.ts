import { Component, OnInit } from '@angular/core';
import { TmsService, IndianBilty, MiningStockpile } from '../../services/tms.service';

@Component({
  selector: 'app-dashboard',
  template: `
    <div class="page-header">
      <div>
        <div style="display: flex; align-items: center; gap: 8px;">
          <span class="badge" style="background: #EEF2FF; color: var(--primary); font-size: 11px;">ENTERPRISE COMMAND CENTER</span>
          <span class="badge" style="background: #DCFCE7; color: #15803D; font-size: 11px;">MULTI-INDUSTRY TMS & ERP</span>
        </div>
        <h1 style="margin-top: 6px;">Enterprise Logistics Growth & TMS Command Dashboard</h1>
        <p class="page-subtitle">Real-Time Executive Intelligence: Active Freight Transits, Indian Bilties (LR), Fleet Telematics, & Warehouse Operations</p>
      </div>
      <div style="display: flex; gap: 10px;">
        <button class="btn" style="background: #059669;">
          <span class="material-icons">download</span> Download Monthly Audit Report
        </button>
      </div>
    </div>

    <!-- Top KPI Analytics Grid -->
    <div class="card-grid" style="grid-template-columns: repeat(4, 1fr); margin-bottom: 24px;">
      <div class="card" style="border-top: 4px solid var(--primary); padding: 20px;">
        <div style="display: flex; justify-content: space-between; align-items: center; margin-bottom: 8px;">
          <span style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Active Fleet Transponders</span>
          <span class="material-icons" style="color: var(--primary);">local_shipping</span>
        </div>
        <h2 style="font-size: 26px; font-weight: 900; color: var(--primary); margin: 0;">142 Vehicles</h2>
        <p style="color: #059669; font-size: 11px; margin-top: 6px; font-weight: 700;">↑ 94.2% Fleet Utilization</p>
      </div>

      <div class="card" style="border-top: 4px solid #059669; padding: 20px;">
        <div style="display: flex; justify-content: space-between; align-items: center; margin-bottom: 8px;">
          <span style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Daily Freight Dispatched</span>
          <span class="material-icons" style="color: #059669;">share_location</span>
        </div>
        <h2 style="font-size: 26px; font-weight: 900; color: #059669; margin: 0;">11,840 MT</h2>
        <p style="color: #059669; font-size: 11px; margin-top: 6px; font-weight: 700;">100% E-Way Bill & Bilty Verified</p>
      </div>

      <div class="card" style="border-top: 4px solid #0891B2; padding: 20px;">
        <div style="display: flex; justify-content: space-between; align-items: center; margin-bottom: 8px;">
          <span style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">FASTag On-Time SLA</span>
          <span class="material-icons" style="color: #0891B2;">speed</span>
        </div>
        <h2 style="font-size: 26px; font-weight: 900; color: #0891B2; margin: 0;">98.4% On-Time</h2>
        <p style="color: #0891B2; font-size: 11px; margin-top: 6px; font-weight: 700;">NHAI Toll Plaza Verified</p>
      </div>

      <div class="card" style="border-top: 4px solid #D97706; padding: 20px;">
        <div style="display: flex; justify-content: space-between; align-items: center; margin-bottom: 8px;">
          <span style="font-size: 11px; font-weight: 700; color: var(--text-muted); text-transform: uppercase;">Monthly Freight Revenue</span>
          <span class="material-icons" style="color: #D97706;">currency_rupee</span>
        </div>
        <h2 style="font-size: 26px; font-weight: 900; color: #D97706; margin: 0;">₹ 48.5 Lakhs</h2>
        <p style="color: #059669; font-size: 11px; margin-top: 6px; font-weight: 700;">↑ 18.4% Revenue Growth YoY</p>
      </div>
    </div>

    <!-- 2-Column Split: Active Indian Bilties + Live Dispatch Feed -->
    <div style="display: grid; grid-template-columns: 1fr 1fr; gap: 24px; margin-bottom: 24px;">
      <!-- Active Indian Bilty Consignments -->
      <div class="card" style="padding: 22px;">
        <div style="display: flex; justify-content: space-between; align-items: center; margin-bottom: 16px;">
          <h3 style="font-size: 16px; font-weight: 800; margin: 0; display: flex; align-items: center; gap: 8px;">
            <span class="material-icons" style="color: #059669;">receipt_long</span> Active Indian Bilty (LR) Transits
          </h3>
          <span class="badge" style="background: #DCFCE7; color: #15803D;">GST RCM COMPLIANT</span>
        </div>

        <div *ngFor="let b of bilties" style="padding: 12px; background: #F8FAFC; border: 1px solid var(--border-light); border-radius: 8px; margin-bottom: 10px;">
          <div style="display: flex; justify-content: space-between; align-items: center;">
            <strong style="color: var(--primary); font-size: 13px;">{{ b.biltyNumber }}</strong>
            <span class="badge" style="background: #E0E7FF; color: #3730A3; font-size: 9px;">{{ b.status }}</span>
          </div>
          <div style="font-size: 12px; color: var(--text-secondary); margin-top: 4px;">
            {{ b.vehicleNumber }} ({{ b.driverName }}) • <strong>{{ b.netWeightMt }} MT {{ b.commodityType }}</strong>
          </div>
          <div style="font-size: 11px; color: var(--text-muted); margin-top: 2px;">
            Route: {{ b.originLocation }} → {{ b.destinationLocation }}
          </div>
        </div>
      </div>

      <!-- Live Transporter Spot Bidding & Cost Savings -->
      <div class="card" style="padding: 22px;">
        <div style="display: flex; justify-content: space-between; align-items: center; margin-bottom: 16px;">
          <h3 style="font-size: 16px; font-weight: 800; margin: 0; display: flex; align-items: center; gap: 8px;">
            <span class="material-icons" style="color: var(--primary);">gavel</span> Transporter Spot Auctions & Savings
          </h3>
          <span class="badge" style="background: #FEF3C7; color: #92400E;">₹ 1.45L SAVED</span>
        </div>

        <div style="background: #F8FAFC; border: 1px solid var(--border-light); border-radius: 8px; padding: 14px; margin-bottom: 12px;">
          <div style="display: flex; justify-content: space-between; font-size: 13px; font-weight: 700;">
            <span>Bengaluru → Chennai (240 Cartons)</span>
            <span style="color: #059669;">L1 Bid: ₹ 35,000</span>
          </div>
          <div style="font-size: 11px; color: var(--text-muted); margin-top: 2px;">Carrier: Royal India Transports (GTA) • Saved ₹ 4,200</div>
        </div>

        <div style="background: #F8FAFC; border: 1px solid var(--border-light); border-radius: 8px; padding: 14px;">
          <div style="display: flex; justify-content: space-between; font-size: 13px; font-weight: 700;">
            <span>Pune Chakan → Ahmedabad (18 Pallets)</span>
            <span style="color: #059669;">L1 Bid: ₹ 60,000</span>
          </div>
          <div style="font-size: 11px; color: var(--text-muted); margin-top: 2px;">Carrier: VRL Logistics Ltd • Saved ₹ 6,800</div>
        </div>
      </div>
    </div>

    <!-- Active Multi-Industry Logistics Feed -->
    <div class="card" style="padding: 0; overflow: hidden;">
      <div style="padding: 18px 24px; border-bottom: 1px solid var(--border-light); background: #FAF5FF;">
        <h3 style="font-size: 16px; font-weight: 800; margin: 0; display: flex; align-items: center; gap: 8px;">
          <span class="material-icons" style="color: var(--primary);">dynamic_feed</span>
          Unified Dispatch & Security Gate Inbound/Outbound Weighbridge Stream
        </h3>
      </div>

      <table class="data-table" style="margin-top: 0;">
        <thead>
          <tr>
            <th>Order / Bilty Ref</th>
            <th>Industry Sector</th>
            <th>Shipper (Consignor) → Receiver (Consignee)</th>
            <th>Carrier & Vehicle No</th>
            <th>Gate Net Weight</th>
            <th>GST & E-Way Status</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <td><strong style="color: var(--primary);">ORD-2026-BLR-8841</strong></td>
            <td><span class="badge" style="background: #E0E7FF; color: #3730A3;">Pharma & FMCG</span></td>
            <td>ABC Pharma Ltd (Bengaluru) → XYZ Healthcare (Chennai)</td>
            <td>KA-01-EQ-4491 (Ramesh Kumar)</td>
            <td><strong style="color: #059669;">4,500 Kg (Tare: 14,000 Kg)</strong></td>
            <td><span style="color: #059669; font-weight: 700;">5% RCM & E-Way Approved</span></td>
          </tr>
          <tr>
            <td><strong style="color: var(--primary);">ORD-2026-BOM-9912</strong></td>
            <td><span class="badge" style="background: #FEF3C7; color: #92400E;">Automotive</span></td>
            <td>Tata Motors Components (Pune) → Sanand Depot (Gujarat)</td>
            <td>MH-12-PQ-9876 (Suresh Patil)</td>
            <td><strong style="color: #059669;">8,900 Kg (Tare: 16,000 Kg)</strong></td>
            <td><span style="color: #059669; font-weight: 700;">Tax Invoice Paid</span></td>
          </tr>
          <tr>
            <td><strong style="color: var(--primary);">BLT-2026-IND-9041</strong></td>
            <td><span class="badge" style="background: #DCFCE7; color: #15803D;">Industrial & Heavy</span></td>
            <td>Tata Steel Logistics → Jindal Infrastructure Complex</td>
            <td>OD-09-EQ-4491 (Rajesh Mohanty)</td>
            <td><strong style="color: #059669;">32.30 MT (Tare: 16.20 MT)</strong></td>
            <td><span style="color: #059669; font-weight: 700;">Geofence Cleared</span></td>
          </tr>
        </tbody>
      </table>
    </div>
  `
})
export class DashboardComponent implements OnInit {
  bilties: IndianBilty[] = [];

  constructor(private tmsService: TmsService) {}

  ngOnInit(): void {
    this.tmsService.getBilties().subscribe(data => {
      this.bilties = data;
    });
  }
}
