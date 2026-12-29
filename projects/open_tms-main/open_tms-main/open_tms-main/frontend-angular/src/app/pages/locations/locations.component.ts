import { Component } from '@angular/core';

@Component({
  selector: 'app-locations',
  template: `
    <div class="page-header">
      <div>
        <h1>Locations Master</h1>
        <p class="page-subtitle">Warehouse locations, regional distribution hubs & cross-dock facilities</p>
      </div>
      <button class="btn">+ Add New Master Location</button>
    </div>

    <table class="data-table">
      <thead>
        <tr>
          <th>Location Name</th>
          <th>Type</th>
          <th>City & State</th>
          <th>GPS Coordinates</th>
          <th>Capacity (Pallets)</th>
        </tr>
      </thead>
      <tbody>
        <tr>
          <td><strong>Bengaluru Peenya Hub</strong></td>
          <td>Warehouse / Fulfillment</td>
          <td>Bengaluru, Karnataka</td>
          <td>13.0334° N, 77.5141° E</td>
          <td>5,000 Pallets</td>
        </tr>
        <tr>
          <td><strong>Chennai Guindy Warehouse</strong></td>
          <td>Regional Distribution Center</td>
          <td>Chennai, Tamil Nadu</td>
          <td>13.0067° N, 80.2206° E</td>
          <td>3,500 Pallets</td>
        </tr>
        <tr>
          <td><strong>Pune Chakan MIDC Zone</strong></td>
          <td>Cross-Dock Terminal</td>
          <td>Pune, Maharashtra</td>
          <td>18.7606° N, 73.8636° E</td>
          <td>2,000 Pallets</td>
        </tr>
      </tbody>
    </table>
  `
})
export class LocationsComponent {}
