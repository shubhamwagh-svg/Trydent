import { Component } from '@angular/core';

@Component({
  selector: 'app-packing',
  template: `
    <div class="page-header">
      <div>
        <h1>WMS Carton Packing Station & Shipping Labels</h1>
        <p class="page-subtitle">Packing counter item verification and barcode label printing</p>
      </div>
    </div>

    <table class="data-table">
      <thead>
        <tr>
          <th>Pack Task ID</th>
          <th>Order Reference</th>
          <th>Verified Items</th>
          <th>Outbound Shipping Carton</th>
          <th>Barcode Label Status</th>
        </tr>
      </thead>
      <tbody>
        <tr>
          <td><strong>PACK-BLR-001</strong></td>
          <td>ORD-2026-BLR-8841</td>
          <td>240 / 240 Cartons</td>
          <td>Master Pallet Box #01</td>
          <td><span style="color: var(--success); font-weight: 700;">PRINTED_LABELS</span></td>
        </tr>
        <tr>
          <td><strong>PACK-BLR-002</strong></td>
          <td>ORD-2026-BOM-9912</td>
          <td>18 / 18 Pallets</td>
          <td>Heavy Wooden Crate #04</td>
          <td><span style="color: var(--primary); font-weight: 700;">VERIFYING</span></td>
        </tr>
      </tbody>
    </table>
  `
})
export class PackingComponent {}
