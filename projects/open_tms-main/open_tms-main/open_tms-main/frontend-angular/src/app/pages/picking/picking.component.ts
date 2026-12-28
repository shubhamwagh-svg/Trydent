import { Component } from '@angular/core';

@Component({
  selector: 'app-picking',
  template: `
    <div class="page-header">
      <div>
        <h1>WMS RF Mobile Handheld Scanner Picking</h1>
        <p class="page-subtitle">Warehouse picker handheld RF scanner interface with FIFO stock rotation</p>
      </div>
    </div>

    <table class="data-table">
      <thead>
        <tr>
          <th>Pick Task ID</th>
          <th>Bin Location</th>
          <th>Item Code & Description</th>
          <th>Pick Qty</th>
          <th>Picker Operator</th>
          <th>Rotation Rule</th>
        </tr>
      </thead>
      <tbody>
        <tr>
          <td><strong>PICK-BLR-8801</strong></td>
          <td>Z1-A03-R02-B11</td>
          <td>SKU-PH-9901 (Paracetamol 650mg Bulk)</td>
          <td>120 Cartons</td>
          <td>Rajesh Sharma (RF-04)</td>
          <td><span style="color: var(--success); font-weight: 700;">FIFO (Expiry: Nov 2027)</span></td>
        </tr>
        <tr>
          <td><strong>PICK-BLR-8802</strong></td>
          <td>Z2-B01-R04-B02</td>
          <td>SKU-PH-4402 (Vaccine Cold Vials)</td>
          <td>45 Boxes</td>
          <td>Anil Kumar (RF-09)</td>
          <td><span style="color: var(--warning); font-weight: 700;">FEFO (Expiry: Dec 2026)</span></td>
        </tr>
      </tbody>
    </table>
  `
})
export class PickingComponent {}
