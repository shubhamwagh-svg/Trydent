import { Component } from '@angular/core';

@Component({
  selector: 'app-carrier-invoices',
  template: `
    <div class="page-header">
      <div>
        <h1>Transporter Freight Bills (5% GST RCM Audit)</h1>
        <p class="page-subtitle">POD signature verification & Goods Transport Agency Reverse Charge Mechanism (RCM)</p>
      </div>
    </div>

    <table class="data-table">
      <thead>
        <tr>
          <th>Transporter Freight Bill No</th>
          <th>GTA Fleet Operator</th>
          <th>LR Bilty Match</th>
          <th>Billed Freight Amount</th>
          <th>GST 5% RCM Flag</th>
          <th>Approval Status</th>
        </tr>
      </thead>
      <tbody>
        <tr>
          <td><strong>CAR-INV-ROYAL-9041</strong></td>
          <td>Royal India Transports (GTA)</td>
          <td>LR-BLR-2026-9041 (POD Verified)</td>
          <td>₹ 28,000</td>
          <td><span style="color: var(--success); font-weight: 700;">RCM Applicable (5%)</span></td>
          <td><span style="color: var(--success); font-weight: 700;">APPROVED</span></td>
        </tr>
        <tr>
          <td><strong>CAR-INV-VRL-8812</strong></td>
          <td>VRL Logistics Ltd</td>
          <td>LR-PUN-2026-8812 (POD Verified)</td>
          <td>₹ 48,000</td>
          <td><span style="color: var(--success); font-weight: 700;">RCM Applicable (5%)</span></td>
          <td><span style="color: var(--success); font-weight: 700;">APPROVED</span></td>
        </tr>
      </tbody>
    </table>
  `
})
export class CarrierInvoicesComponent {}
