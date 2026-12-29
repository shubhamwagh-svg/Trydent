import { Component } from '@angular/core';

@Component({
  selector: 'app-quotes',
  template: `
    <div class="page-header">
      <div>
        <h1>Freight Billing Quotes</h1>
        <p class="page-subtitle">Distance-based freight rate estimates and margin audits</p>
      </div>
      <button class="btn">+ Create Freight Quote</button>
    </div>

    <table class="data-table">
      <thead>
        <tr>
          <th>Quote Number</th>
          <th>Customer Name</th>
          <th>Freight Route & Service</th>
          <th>Total Revenue</th>
          <th>Transport Cost</th>
          <th>Profit Margin</th>
        </tr>
      </thead>
      <tbody>
        <tr>
          <td><strong>QTE-2026-BLR-881</strong></td>
          <td>ABC Pharma & FMCG India Pvt Ltd</td>
          <td>Bengaluru to Chennai (Dedicated 32ft Container)</td>
          <td>₹ 35,000</td>
          <td>₹ 28,000</td>
          <td><span style="color: var(--success); font-weight: 700;">₹ 7,000 (20%)</span></td>
        </tr>
        <tr>
          <td><strong>QTE-2026-PUN-902</strong></td>
          <td>Tata Motors Component Supply</td>
          <td>Pune to Ahmedabad (Dedicated 20ft Container)</td>
          <td>₹ 60,000</td>
          <td>₹ 48,000</td>
          <td><span style="color: var(--success); font-weight: 700;">₹ 12,000 (20%)</span></td>
        </tr>
      </tbody>
    </table>
  `
})
export class QuotesComponent {}
