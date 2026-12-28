import { Component } from '@angular/core';

@Component({
  selector: 'app-putaway',
  template: `
    <div class="page-header">
      <div>
        <h1>WMS Stock Putaway & Bin Allocation</h1>
        <p class="page-subtitle">Pallet allocation to high-density racks and cold storage vaults</p>
      </div>
    </div>

    <table class="data-table">
      <thead>
        <tr>
          <th>Putaway Task ID</th>
          <th>LPN Barcode</th>
          <th>Source Dock</th>
          <th>Destination Bin Location</th>
          <th>Storage Zone</th>
          <th>Status</th>
        </tr>
      </thead>
      <tbody>
        <tr>
          <td><strong>PUT-BLR-001</strong></td>
          <td>LPN-2901-8841-001</td>
          <td>DOCK-A01</td>
          <td>Z1-A03-R02-B11</td>
          <td>ZONE-A1 (High Density Racks)</td>
          <td><span style="color: var(--success); font-weight: 700;">COMPLETED</span></td>
        </tr>
        <tr>
          <td><strong>PUT-BLR-002</strong></td>
          <td>LPN-2702-9912-004</td>
          <td>DOCK-B04</td>
          <td>Z2-B01-R04-B02</td>
          <td>ZONE-COLD (Pharma Vault 2-8°C)</td>
          <td><span style="color: var(--primary); font-weight: 700;">IN_PROGRESS</span></td>
        </tr>
      </tbody>
    </table>
  `
})
export class PutawayComponent {}
