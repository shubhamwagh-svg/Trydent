import { Component } from '@angular/core';

@Component({
  selector: 'app-zones',
  template: `
    <div class="page-header">
      <div>
        <h1>Warehouse Zones & Storage Bins</h1>
        <p class="page-subtitle">Manage aisles, rack structures, shelf positions & bin weight limits</p>
      </div>
    </div>

    <table class="data-table">
      <thead>
        <tr>
          <th>Bin Location Code</th>
          <th>Zone Name</th>
          <th>Bin Type</th>
          <th>Aisle - Rack - Shelf</th>
          <th>Weight Limit (Kg)</th>
          <th>Current Status</th>
        </tr>
      </thead>
      <tbody>
        <tr>
          <td><strong>Z1-A03-R02-B11</strong></td>
          <td>ZONE-A1 (High Density Racks)</td>
          <td>Pallet Bin</td>
          <td>Aisle 03 - Rack 02 - Shelf 04</td>
          <td>1,000 Kg</td>
          <td><span style="color: var(--warning); font-weight: 700;">OCCUPIED</span></td>
        </tr>
        <tr>
          <td><strong>Z2-B01-R04-B02</strong></td>
          <td>ZONE-COLD (Pharma Vault)</td>
          <td>Shelf Bin</td>
          <td>Aisle 01 - Rack 04 - Shelf 01</td>
          <td>500 Kg</td>
          <td><span style="color: var(--warning); font-weight: 700;">OCCUPIED</span></td>
        </tr>
        <tr>
          <td><strong>Z1-A01-R01-B01</strong></td>
          <td>ZONE-A1 (High Density Racks)</td>
          <td>Pallet Bin</td>
          <td>Aisle 01 - Rack 01 - Shelf 01</td>
          <td>1,000 Kg</td>
          <td><span style="color: var(--success); font-weight: 700;">AVAILABLE</span></td>
        </tr>
      </tbody>
    </table>
  `
})
export class ZonesComponent {}
