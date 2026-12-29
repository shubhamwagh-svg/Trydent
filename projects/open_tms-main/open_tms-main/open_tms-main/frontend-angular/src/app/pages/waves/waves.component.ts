import { Component } from '@angular/core';

@Component({
  selector: 'app-waves',
  template: `
    <div class="page-header">
      <div>
        <h1>WMS Outbound Wave Picking</h1>
        <p class="page-subtitle">Batch customer orders by regional transport truck cutoff times</p>
      </div>
      <button class="btn">+ Release New Pick Wave</button>
    </div>

    <table class="data-table">
      <thead>
        <tr>
          <th>Wave Number</th>
          <th>Order Batch Count</th>
          <th>Dispatch Carrier</th>
          <th>Truck Cutoff Time</th>
          <th>Pick Progress</th>
          <th>Status</th>
        </tr>
      </thead>
      <tbody>
        <tr>
          <td><strong>WAVE-2026-BLR-01</strong></td>
          <td>12 Orders</td>
          <td>Royal India Transports</td>
          <td>06:00 PM Today</td>
          <td>100% (240 / 240)</td>
          <td><span style="color: var(--success); font-weight: 700;">RELEASED</span></td>
        </tr>
        <tr>
          <td><strong>WAVE-2026-PUN-02</strong></td>
          <td>8 Orders</td>
          <td>VRL Logistics Ltd</td>
          <td>08:30 PM Today</td>
          <td>65% (110 / 170)</td>
          <td><span style="color: var(--warning); font-weight: 700;">PICKING_ACTIVE</span></td>
        </tr>
      </tbody>
    </table>
  `
})
export class WavesComponent {}
