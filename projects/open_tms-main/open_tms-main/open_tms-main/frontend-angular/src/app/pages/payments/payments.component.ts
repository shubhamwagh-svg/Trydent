import { Component } from '@angular/core';

@Component({
  selector: 'app-payments',
  template: `
    <div class="page-header">
      <div>
        <h1>Record Payments & Driver Cash Advances</h1>
        <p class="page-subtitle">Driver fuel card advances, diesel expense deductions & UPI/NEFT settlement ledgers</p>
      </div>
      <button class="btn">+ Record Payment Entry</button>
    </div>

    <table class="data-table">
      <thead>
        <tr>
          <th>Payment Voucher ID</th>
          <th>Beneficiary (Driver / GTA)</th>
          <th>Gross Amount</th>
          <th>Fuel Advance Deduction</th>
          <th>Net Paid Settlement</th>
          <th>Payment Mode</th>
        </tr>
      </thead>
      <tbody>
        <tr>
          <td><strong>PMT-2026-BLR-001</strong></td>
          <td>Ramesh Kumar (Royal India Transports)</td>
          <td>₹ 28,000</td>
          <td>₹ 10,000 (HPCL Diesel Card)</td>
          <td><strong>₹ 18,000</strong></td>
          <td><span style="color: var(--success); font-weight: 700;">NEFT Bank Transfer</span></td>
        </tr>
        <tr>
          <td><strong>PMT-2026-PUN-002</strong></td>
          <td>Suresh Patil (VRL Logistics Ltd)</td>
          <td>₹ 48,000</td>
          <td>₹ 15,000 (BPCL Fleet Card)</td>
          <td><strong>₹ 33,000</strong></td>
          <td><span style="color: var(--success); font-weight: 700;">UPI Direct Credit</span></td>
        </tr>
      </tbody>
    </table>
  `
})
export class PaymentsComponent {}
