import { Component } from '@angular/core';

@Component({
  selector: 'app-receiving-appointments',
  template: `
    <div class="page-header">
      <div>
        <h1>WMS Dock Receiving Appointments</h1>
        <p class="page-subtitle">Time-slot booking for inbound supplier trucks and cold chain deliveries</p>
      </div>
      <button class="btn">+ Book Dock Appointment</button>
    </div>

    <table class="data-table">
      <thead>
        <tr>
          <th>Appointment ID</th>
          <th>Supplier Name</th>
          <th>Expected Time Slot</th>
          <th>Vehicle No</th>
          <th>Assigned Dock</th>
          <th>Status</th>
        </tr>
      </thead>
      <tbody>
        <tr>
          <td><strong>APT-2026-001</strong></td>
          <td>ABC Pharma Manufacturing Ltd</td>
          <td>10:30 AM - 11:30 AM</td>
          <td>KA-01-EQ-4491</td>
          <td>DOCK-A01 (Cold Vault)</td>
          <td><span style="color: var(--success); font-weight: 700;">ARRIVED</span></td>
        </tr>
        <tr>
          <td><strong>APT-2026-002</strong></td>
          <td>Tata Components Supply</td>
          <td>02:00 PM - 03:00 PM</td>
          <td>MH-12-PQ-9876</td>
          <td>DOCK-B04</td>
          <td><span style="color: var(--primary); font-weight: 700;">SCHEDULED</span></td>
        </tr>
      </tbody>
    </table>
  `
})
export class ReceivingAppointmentsComponent {}
