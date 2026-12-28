import { Component } from '@angular/core';

@Component({
  selector: 'app-carrier-bidding',
  template: `
    <div class="page-header">
      <div>
        <h1>Transporter Spot Freight Bidding</h1>
        <p class="page-subtitle">Auction freight lanes & award loads to Indian GTA fleet owners</p>
      </div>
      <button class="btn">+ Create New Freight Auction</button>
    </div>

    <table class="data-table">
      <thead>
        <tr>
          <th>Lane Route</th>
          <th>Vehicle Type</th>
          <th>Target Rate</th>
          <th>Lowest Bid</th>
          <th>Bidding Carrier</th>
          <th>Status</th>
        </tr>
      </thead>
      <tbody>
        <tr>
          <td><strong>Bengaluru Peenya → Chennai Guindy</strong></td>
          <td>32ft Multi-Axle Container</td>
          <td>₹ 38,000</td>
          <td><strong style="color: var(--success);">₹ 35,000</strong></td>
          <td>Royal India Transports (GTA)</td>
          <td><span style="color: var(--success); font-weight: 700;">AWARDED</span></td>
        </tr>
        <tr>
          <td><strong>Pune Chakan → Ahmedabad Sanand</strong></td>
          <td>20ft Dedicated Container</td>
          <td>₹ 65,000</td>
          <td><strong style="color: var(--warning);">₹ 60,000</strong></td>
          <td>VRL Logistics Ltd</td>
          <td><span style="color: var(--warning); font-weight: 700;">BIDDING_OPEN</span></td>
        </tr>
      </tbody>
    </table>
  `
})
export class CarrierBiddingComponent {}
