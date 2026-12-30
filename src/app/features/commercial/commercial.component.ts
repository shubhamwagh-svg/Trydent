import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectorRef, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';

type CommercialTab =
  | 'overview'
  | 'bookings'
  | 'shipments'
  | 'inventory'
  | 'documents'
  | 'approvals'
  | 'tariff'
  | 'invoices'
  | 'reports';

@Component({
  selector: 'app-commercial',
  standalone: true,
  imports: [CommonModule, FormsModule],
  styles: `
    .com-wrap { display: flex; flex-direction: column; gap: 13px; }
    .com-tabs {
      display: flex; flex-wrap: wrap; gap: 5px; padding: 8px 10px;
      background: #fff; border: 1px solid #e2e8f0; border-radius: 12px;
      box-shadow: 0 1px 2px rgba(15, 23, 42, .04);
    }
    .com-tab {
      padding: 6px 11px; border-radius: 8px; border: none; background: transparent;
      font-size: 11.5px; font-weight: 600; color: #475569; cursor: pointer; white-space: nowrap;
    }
    .com-tab:hover { background: #f1f5f9; color: #071d36; }
    .com-tab.active { background: #071d36; color: #ffcf00; }
    .badge-cnt {
      display: inline-flex; align-items: center; justify-content: center;
      min-width: 17px; height: 17px; padding: 0 5px; margin-left: 3px;
      border-radius: 999px; background: #d97706; color: #fff; font-size: 9.5px; font-weight: 700;
    }
    .portal-tiles {
      display: grid; grid-template-columns: repeat(3, 1fr); gap: 12px;
    }
    .portal-tile {
      background: #fff; border: 1px solid #e2e8f0; border-radius: 12px; padding: 14px 16px;
      cursor: pointer; transition: transform 140ms ease, box-shadow 140ms ease;
      display: flex; justify-content: space-between; align-items: center; gap: 10px;
      border-left: 4px solid #0f766e;
    }
    .portal-tile:hover { transform: translateY(-2px); box-shadow: 0 8px 20px rgba(7,29,54,0.08); }
    .portal-tile.t-blue { border-left-color: #2563eb; background: linear-gradient(135deg,#fff,#eff6ff); }
    .portal-tile.t-teal { border-left-color: #0f766e; background: linear-gradient(135deg,#fff,#f0fdfa); }
    .portal-tile.t-amber { border-left-color: #d97706; background: linear-gradient(135deg,#fff,#fffbeb); }
    .portal-tile.t-red { border-left-color: #dc2626; background: linear-gradient(135deg,#fff,#fef2f2); }
    .portal-tile.t-purple { border-left-color: #7c3aed; background: linear-gradient(135deg,#fff,#f5f3ff); }
    .portal-tile.t-indigo { border-left-color: #4f46e5; background: linear-gradient(135deg,#fff,#eef2ff); }
    .tile-title { font-size: 14px; font-weight: 800; color: #071d36; }
    .tile-sub { font-size: 11.5px; color: #475569; margin-top: 2px; }
    .tile-val { font-size: 22px; font-weight: 800; color: #071d36; }
    .flow-strip {
      display: grid; grid-template-columns: repeat(7, 1fr); gap: 8px;
      background: #fff; border: 1px solid #e2e8f0; border-radius: 12px; padding: 12px;
    }
    .flow-step {
      background: #f8fafc; border: 1px solid #e2e8f0; border-top: 3px solid #0f766e;
      border-radius: 8px; padding: 8px 10px; text-align: center;
    }
    .flow-step b { display: block; font-size: 11.5px; color: #071d36; }
    .flow-step small { font-size: 10px; color: #64748b; }
    .filter-bar { display: flex; gap: 8px; flex-wrap: wrap; align-items: center; }
    .search-inp {
      padding: 6px 10px; border: 1px solid #cbd5e1; border-radius: 8px; font-size: 12px;
      min-width: 220px; background: #fff; color: #0f172a;
    }
    .modal-backdrop {
      position: fixed; inset: 0; background: rgba(7, 29, 54, 0.45);
      display: flex; align-items: center; justify-content: center; z-index: 1000; padding: 16px;
    }
    .modal-card {
      background: #fff; border-radius: 14px; padding: 18px; width: 100%; max-width: 560px;
      box-shadow: 0 20px 50px rgba(15, 23, 42, .25); display: flex; flex-direction: column; gap: 12px;
    }
    .form-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 10px; }
    .form-lbl { display: block; font-size: 11px; font-weight: 600; color: #475569; margin-bottom: 3px; }
    .form-inp {
      width: 100%; padding: 7px 10px; border: 1px solid #cbd5e1; border-radius: 7px;
      font-size: 12.5px; color: #0f172a; background: #fff;
    }
    .calc-box {
      background: #071d36; color: #fff; border-radius: 12px; padding: 16px;
      display: flex; flex-direction: column; gap: 8px;
    }
    .calc-row { display: flex; justify-content: space-between; font-size: 12.5px; color: #cbd5e1; }
    .calc-total {
      display: flex; justify-content: space-between; font-size: 18px; font-weight: 800;
      color: #ffcf00; border-top: 1px solid rgba(255,255,255,0.2); padding-top: 10px; margin-top: 4px;
    }
    .milestone-row { display: flex; gap: 4px; flex-wrap: wrap; margin-top: 4px; }
    .ms-dot {
      font-size: 9.5px; font-weight: 700; padding: 2px 6px; border-radius: 999px;
      background: #e2e8f0; color: #64748b;
    }
    .ms-dot.done { background: #dcfce7; color: #166534; }
    .ms-dot.cur { background: #071d36; color: #ffcf00; }
    @media (max-width: 960px) {
      .portal-tiles { grid-template-columns: 1fr; }
      .flow-strip { grid-template-columns: repeat(2, 1fr); }
    }
  `,
  template: `
    <div class="com-wrap">
      @if (banner) {
        <div class="tm-banner">{{ banner }}</div>
      }

      <!-- 1. HOME / PORTAL OVERVIEW -->
      @if (tab() === 'overview') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">Trident One — Customer, CHA, Documentation &amp; Commercial Portal</h2>
            <p class="tm-sub">One digital front door for bookings, trade documents, live cold-store inventory, shipment milestones, approvals &amp; GST/Export billing</p>
          </div>
          <div class="tm-actions">
            <button class="tm-btn tm-btn-outline" (click)="loadAll()">Refresh All</button>
            <button class="tm-btn tm-btn-amber" (click)="showBookingModal = true">+ New Booking / Order</button>
          </div>
        </div>

        <div class="tm-kpis">
          <div class="tm-kpi blue"><div class="tm-kpi-val">{{ bookings.length }}</div><div class="tm-kpi-lbl">Bookings &amp; Orders</div></div>
          <div class="tm-kpi cyan"><div class="tm-kpi-val">{{ shipments.length }}</div><div class="tm-kpi-lbl">Active Shipments</div></div>
          <div class="tm-kpi green"><div class="tm-kpi-val">\${{ (overview?.exportValueUsd ?? totalExportValue) | number }}</div><div class="tm-kpi-lbl">Export Pipeline Value</div></div>
          <div class="tm-kpi yellow"><div class="tm-kpi-val">{{ pendingApprovalsCount }}</div><div class="tm-kpi-lbl">Pending Approvals</div></div>
          <div class="tm-kpi purple"><div class="tm-kpi-val">{{ invoices.length }}</div><div class="tm-kpi-lbl">GST / Export Invoices</div></div>
          <div class="tm-kpi red"><div class="tm-kpi-val">{{ overview?.avgSlaPct ?? 96.4 }}%</div><div class="tm-kpi-lbl">Avg Partner SLA</div></div>
        </div>

        <!-- EXACT 6 TILES FROM PPT SLIDE 11 LAPTOP UI -->
        <div class="portal-tiles">
          <div class="portal-tile t-blue" (click)="tab.set('bookings')">
            <div><div class="tile-title">Bookings &amp; Orders</div><div class="tile-sub">Export/Domestic orders &amp; CHA collaboration</div></div>
            <div class="tile-val">{{ bookings.length }} →</div>
          </div>
          <div class="portal-tile t-teal" (click)="tab.set('documents')">
            <div><div class="tile-title">Documents</div><div class="tile-sub">SB, Phyto, COA, B/L, Packing List, COO</div></div>
            <div class="tile-val">{{ overview?.verifiedDocs ?? 0 }}/{{ documents.length }} →</div>
          </div>
          <div class="portal-tile t-amber" (click)="tab.set('inventory')">
            <div><div class="tile-title">Inventory (Live WMS)</div><div class="tile-sub">Customer pallets, cold chambers &amp; FEFO</div></div>
            <div class="tile-val">{{ wmsStock.length }} →</div>
          </div>
          <div class="portal-tile t-red" (click)="tab.set('shipments')">
            <div><div class="tile-title">Shipment Status</div><div class="tile-sub">Stuffing, Customs LEO, Vessel &amp; ETA</div></div>
            <div class="tile-val">{{ shipments.length }} →</div>
          </div>
          <div class="portal-tile t-purple" (click)="tab.set('invoices')">
            <div><div class="tile-title">Invoices &amp; Billing</div><div class="tile-sub">CGST/SGST/IGST &amp; 0% Export LUT</div></div>
            <div class="tile-val">{{ invoices.length }} →</div>
          </div>
          <div class="portal-tile t-indigo" (click)="tab.set('reports')">
            <div><div class="tile-title">Reports &amp; Controls</div><div class="tile-sub">SLA scorecards, CSV exports &amp; gates</div></div>
            <div class="tile-val">{{ controls.length }} →</div>
          </div>
        </div>

        <div class="flow-strip">
          <div class="flow-step"><b>1. Booking</b><small>Customer / CHA</small></div>
          <div class="flow-step"><b>2. Documents</b><small>SB, Phyto, COA</small></div>
          <div class="flow-step"><b>3. Operations</b><small>Pack &amp; Cold Store</small></div>
          <div class="flow-step"><b>4. Service Events</b><small>Stuffing &amp; Plug-in</small></div>
          <div class="flow-step"><b>5. Tariff Calc</b><small>Contract Rates</small></div>
          <div class="flow-step"><b>6. Invoice</b><small>GST / Export LUT</small></div>
          <div class="flow-step"><b>7. Reports</b><small>SLA &amp; Settlement</small></div>
        </div>

        <div class="tm-card" style="overflow-x:auto;">
          <div style="display:flex; justify-content:space-between; align-items:center; margin-bottom:10px;">
            <strong style="font-size:13.5px;">Live Export Shipments &amp; Customs Status</strong>
            <button class="tm-btn tm-btn-outline" (click)="tab.set('shipments')">View Full Tracker →</button>
          </div>
          <table class="tm-table">
            <thead>
              <tr><th>Shipment / Order</th><th>Container &amp; Vessel</th><th>POL → POD</th><th>Customs / LEO</th><th>Stage</th><th>ETD / ETA</th></tr>
            </thead>
            <tbody>
              @for (s of shipments; track s.id) {
                <tr>
                  <td><span class="tm-code">{{ s.shipmentNo }}</span><br /><small>{{ s.bookingNo }} • {{ s.orderRef }}</small></td>
                  <td><strong>{{ s.containerNo }}</strong> ({{ s.currentTempC }}°C)<br /><small>{{ s.vesselVoyage }}</small></td>
                  <td>{{ s.pol }} → {{ s.pod }}</td>
                  <td><span class="tm-badge" [ngClass]="s.customsStatus === 'LEO Granted' ? 'success' : 'warn'">{{ s.customsStatus }}</span><br /><small>{{ s.shippingBillNo }}</small></td>
                  <td><span class="tm-badge info">{{ s.currentStage }}</span> ({{ s.progressPct }}%)</td>
                  <td><small>ETD: {{ s.etd }}<br />ETA: {{ s.eta }}</small></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      <!-- 2. BOOKINGS & ORDERS -->
      @if (tab() === 'bookings') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">Customer &amp; CHA Bookings / Orders</h2>
            <p class="tm-sub">Manage export and domestic orders with container allocation, CHA assignment &amp; workflow progression</p>
          </div>
          <div class="tm-actions filter-bar">
            <input class="search-inp" [(ngModel)]="bookingSearch" placeholder="Search booking, customer, commodity..." />
            <button class="tm-btn tm-btn-amber" (click)="showBookingModal = true">+ New Booking</button>
          </div>
        </div>
        <div class="tm-card" style="overflow-x:auto;">
          <table class="tm-table">
            <thead>
              <tr>
                <th>Booking</th><th>Customer &amp; CHA</th><th>Commodity &amp; Qty</th><th>Container</th>
                <th>Destination &amp; Line</th><th>Est. Value</th><th>Stage</th><th>Action</th>
              </tr>
            </thead>
            <tbody>
              @for (b of filteredBookings; track b.id) {
                <tr>
                  <td><span class="tm-code">{{ b.bookingNo }}</span><br /><small>{{ b.tradeType }}</small></td>
                  <td><strong>{{ b.customerName }}</strong><br /><small>CHA: {{ b.chaPartner }}</small></td>
                  <td>{{ b.commodity }}<br /><small>{{ b.quantityMt }} MT</small></td>
                  <td>{{ b.containers }}× {{ b.containerType }}</td>
                  <td>{{ b.destinationMarket }}<br /><small>{{ b.shippingLine }}</small></td>
                  <td><strong>\${{ b.estimatedValueUsd | number }}</strong></td>
                  <td><span class="tm-badge" [ngClass]="b.stage === 'Closed' ? 'success' : 'info'">{{ b.stage }}</span></td>
                  <td>
                    @if (b.stage !== 'Closed') {
                      <button class="tm-btn tm-btn-outline" (click)="advanceBooking(b)">Next Stage →</button>
                    } @else {
                      <small style="color:#0f766e; font-weight:700;">Completed</small>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      <!-- 3. SHIPMENTS & CUSTOMS MILESTONES -->
      @if (tab() === 'shipments') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">End-to-End Shipments &amp; Customs (ICEGATE / LEO) Tracking</h2>
            <p class="tm-sub">Full export lifecycle: Booked → Stuffed → Sealed → Gate-Out → Customs LEO → Vessel Loaded → In Transit → Delivered</p>
          </div>
          <div class="tm-actions filter-bar">
            <input class="search-inp" [(ngModel)]="shipmentSearch" placeholder="Search shipment, container, SB, BL..." />
          </div>
        </div>
        <div style="display:flex; flex-direction:column; gap:12px;">
          @for (s of filteredShipments; track s.id) {
            <div class="tm-card" style="border-left:4px solid #0f766e;">
              <div style="display:flex; justify-content:space-between; flex-wrap:wrap; gap:10px; align-items:flex-start;">
                <div>
                  <span class="tm-code">{{ s.shipmentNo }}</span>
                  <span class="tm-badge" style="margin-left:6px;" [ngClass]="s.customsStatus === 'LEO Granted' ? 'success' : 'warn'">Customs: {{ s.customsStatus }}</span>
                  <span class="tm-badge info" style="margin-left:6px;">{{ s.incoterms }}</span>
                  <div style="font-size:14px; font-weight:800; color:#071d36; margin-top:4px;">{{ s.customerName }} — {{ s.commodity }}</div>
                  <div style="font-size:11.5px; color:#475569;">
                    Order: <b>{{ s.orderRef }}</b> • CHA: <b>{{ s.chaPartner }}</b> • Container: <b>{{ s.containerNo }}</b> (Seal: {{ s.sealNo }}) • {{ s.cartons }} Cartons ({{ s.netWeightMt }} MT)
                  </div>
                </div>
                <div style="text-align:right;">
                  <div style="font-size:16px; font-weight:800; color:#071d36;">\${{ s.fobValueUsd | number }}</div>
                  <small style="color:#64748b;">SB: {{ s.shippingBillNo }} • B/L: {{ s.blNo }}</small><br />
                  <small style="color:#0f766e; font-weight:700;">Temp: {{ s.currentTempC }}°C (Set {{ s.setTempC }}°C)</small>
                </div>
              </div>

              <div style="margin-top:8px; font-size:11.5px; color:#334155;">
                <strong>{{ s.pol }}</strong> → <strong>{{ s.pod }}</strong> • {{ s.shippingLine }} ({{ s.vesselVoyage }}) • ETD: {{ s.etd }} • ETA: {{ s.eta }}
              </div>
              <div class="tm-bar-bg" style="margin-top:6px;"><div class="tm-bar-fill" [style.width.%]="s.progressPct"></div></div>
              <div class="milestone-row">
                @for (ms of shipmentStages; track ms; let idx = $index) {
                  <span class="ms-dot" [class.done]="stageIndex(s.currentStage) > idx" [class.cur]="stageIndex(s.currentStage) === idx">{{ ms }}</span>
                }
              </div>
              <div style="display:flex; justify-content:space-between; align-items:center; margin-top:8px; flex-wrap:wrap; gap:8px;">
                <small style="color:#475569;">Latest Event: <strong>{{ s.lastEvent }}</strong></small>
                @if (s.currentStage !== 'Delivered') {
                  <button class="tm-btn tm-btn-amber" (click)="advanceShipment(s)">Advance Milestone →</button>
                } @else {
                  <span class="tm-badge success">✓ Delivered &amp; ePOD Closed</span>
                }
              </div>
            </div>
          }
        </div>
      }

      <!-- 4. CUSTOMER INVENTORY (LIVE FROM WMS) -->
      @if (tab() === 'inventory') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">Customer Cold-Chain Inventory Visibility (Live WMS Sync)</h2>
            <p class="tm-sub">Real-time pallet/lot quantities held across cold storage chambers with temperature &amp; FEFO shelf-life</p>
          </div>
          <div class="tm-actions">
            <button class="tm-btn tm-btn-outline" (click)="loadAll()">Sync WMS Stock</button>
          </div>
        </div>
        <div class="tm-grid-4">
          @for (r of coldRooms; track r.roomCode) {
            <div class="tm-card" style="border-top:3px solid #0f766e;">
              <div style="display:flex; justify-content:space-between;">
                <span class="tm-code">{{ r.roomCode }}</span>
                <span class="tm-badge" [ngClass]="r.status === 'Nominal' ? 'success' : 'danger'">{{ r.status }}</span>
              </div>
              <div style="font-size:22px; font-weight:800; margin:6px 0 2px;">{{ r.currentTempC }}°C</div>
              <small style="color:#475569;">{{ r.occupiedPallets }}/{{ r.capacityPallets }} Pallets • {{ r.currentHumidityPct }}% RH</small>
            </div>
          }
        </div>
        <div class="tm-card" style="overflow-x:auto;">
          <table class="tm-table">
            <thead>
              <tr><th>SKU / Product</th><th>Bin / Chamber</th><th>Batch / Lot</th><th>Available Qty</th><th>On Hold</th><th>Status</th></tr>
            </thead>
            <tbody>
              @for (s of wmsStock; track s.id ?? s.goodsCode) {
                <tr>
                  <td><span class="tm-code">{{ s.goodsCode }}</span><br /><strong>{{ s.goodsDesc }}</strong></td>
                  <td>{{ s.binName || s.chamber || 'C-01' }}</td>
                  <td>{{ s.batchNo || s.supplier || 'LOT-2026' }}</td>
                  <td><strong>{{ s.goodsQty ?? s.canOrderStock ?? 0 }}</strong> boxes</td>
                  <td>{{ s.holdStock ?? 0 }}</td>
                  <td><span class="tm-badge success">FEFO Ready</span></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      <!-- 5. DOCUMENT REPOSITORY -->
      @if (tab() === 'documents') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">Trade &amp; Export Document Repository</h2>
            <p class="tm-sub">Shipping Bills, Phytosanitary Certificates, Lab COAs, Bills of Lading, Packing Lists &amp; Certificates of Origin</p>
          </div>
          <div class="tm-actions filter-bar">
            <select class="search-inp" style="min-width:155px;" [(ngModel)]="docBookingFilter">
              <option value="">All Bookings</option>
              @for (bk of uniqueDocBookings; track bk) {
                <option [value]="bk">{{ bk }}</option>
              }
            </select>
            <select class="search-inp" style="min-width:165px;" [(ngModel)]="docTypeFilter">
              <option value="">All Document Types</option>
              <option>Shipping Bill</option>
              <option>Phytosanitary Certificate</option>
              <option>Bill of Lading</option>
              <option>Lab COA (Residue/MRL)</option>
              <option>Certificate of Origin</option>
              <option>Packing List</option>
              <option>Commercial Invoice</option>
              <option>E-Way Bill</option>
            </select>
            <button class="tm-btn tm-btn-amber" (click)="showDocModal = true">+ Upload Document</button>
          </div>
        </div>
        <div class="tm-card" style="overflow-x:auto;">
          <table class="tm-table">
            <thead>
              <tr><th>Booking ↑</th><th>Doc No</th><th>Document Type</th><th>Uploaded File</th><th>Issued By</th><th>Valid Until</th><th>Status</th><th>Action</th></tr>
            </thead>
            <tbody>
              @for (d of filteredDocs; track d.id) {
                <tr>
                  <td><span class="tm-code">{{ d.bookingNo }}</span>@if (d.containerNo) { <br /><small style="color:#64748b;">{{ d.containerNo }}</small> }</td>
                  <td><span class="tm-code">{{ d.docNo }}</span></td>
                  <td><strong>{{ d.docType }}</strong>@if (d.remarks) { <br /><small style="color:#64748b;">{{ d.remarks }}</small> }</td>
                  <td>
                    @if (d.fileName) {
                      <span style="color:#0f766e; font-weight:600;">📎 {{ d.fileName }}</span>
                    } @else {
                      <small style="color:#94a3b8;">No file attached</small>
                    }
                  </td>
                  <td>{{ d.issuedBy }}</td>
                  <td>{{ d.validUntil }}</td>
                  <td><span class="tm-badge" [ngClass]="d.status === 'Verified' ? 'success' : 'warn'">{{ d.status }}</span></td>
                  <td>
                    @if (d.status !== 'Verified') {
                      <button class="tm-btn tm-btn-outline" (click)="verifyDoc(d)">Verify ✓</button>
                    } @else {
                      <small style="color:#0f766e; font-weight:700;">Verified</small>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      <!-- 6. APPROVAL WORKFLOW -->
      @if (tab() === 'approvals') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">Commercial Approval Workflow</h2>
            <p class="tm-sub">Digital approvals for tariff discounts, demurrage waivers, credit exceptions, QC release overrides &amp; export sign-offs</p>
          </div>
        </div>
        <div class="tm-card" style="overflow-x:auto;">
          <table class="tm-table">
            <thead>
              <tr><th>Ref</th><th>Type</th><th>Customer &amp; Requestor</th><th>Summary</th><th>Impact (₹)</th><th>Status</th><th>Decision</th></tr>
            </thead>
            <tbody>
              @for (a of approvals; track a.id) {
                <tr>
                  <td><span class="tm-code">{{ a.refNo }}</span></td>
                  <td><strong>{{ a.approvalType }}</strong></td>
                  <td>{{ a.customerName }}<br /><small>By: {{ a.requestedBy }}</small></td>
                  <td>{{ a.summary }}</td>
                  <td>₹{{ a.impactAmountInr | number }}</td>
                  <td><span class="tm-badge" [ngClass]="a.status === 'Approved' ? 'success' : (a.status === 'Rejected' ? 'danger' : 'warn')">{{ a.status }}</span></td>
                  <td>
                    @if (a.status === 'Pending') {
                      <div style="display:flex; gap:6px;">
                        <button class="tm-btn tm-btn-amber" (click)="decide(a, 'Approved')">Approve</button>
                        <button class="tm-btn tm-btn-outline" (click)="decide(a, 'Rejected')">Reject</button>
                      </div>
                    } @else {
                      <small style="color:#64748b;">{{ a.decisionNote || a.status }}</small>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      <!-- 7. TARIFF & BILLING ENGINE -->
      @if (tab() === 'tariff') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">Tariff &amp; Billing Engine</h2>
            <p class="tm-sub">Contract rate cards &amp; instant multi-service billing estimator with GST / Export LUT calculation</p>
          </div>
        </div>
        <div class="tm-grid-2">
          <div class="tm-card">
            <strong style="display:block; margin-bottom:10px; font-size:13.5px;">Active Rate Card (INR)</strong>
            <table class="tm-table">
              <thead><tr><th>Code</th><th>Service</th><th>Unit</th><th>Rate</th><th>GST</th></tr></thead>
              <tbody>
                @for (r of tariffs; track r.id) {
                  <tr>
                    <td><span class="tm-code">{{ r.serviceCode }}</span></td>
                    <td>{{ r.serviceName }}<br /><small>SAC: {{ r.hsnSac }}</small></td>
                    <td>{{ r.unit }}</td>
                    <td><strong>₹{{ r.rateInr }}</strong></td>
                    <td>{{ r.gstPct }}%</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          <div class="tm-card" style="display:flex; flex-direction:column; gap:12px;">
            <strong style="font-size:13.5px;">Interactive Quote Calculator</strong>
            <div class="form-grid">
              <div><label class="form-lbl">Cold Storage Pallets</label><input class="form-inp" type="number" [(ngModel)]="calc.pallets" /></div>
              <div><label class="form-lbl">Storage Days</label><input class="form-inp" type="number" [(ngModel)]="calc.storageDays" /></div>
              <div><label class="form-lbl">Packed Quantity (MT)</label><input class="form-inp" type="number" [(ngModel)]="calc.packedMt" /></div>
              <div><label class="form-lbl">Lab MRL Samples</label><input class="form-inp" type="number" [(ngModel)]="calc.labSamples" /></div>
              <div><label class="form-lbl">Reefer Containers</label><input class="form-inp" type="number" [(ngModel)]="calc.containers" /></div>
              <div><label class="form-lbl">Transport Distance (KM)</label><input class="form-inp" type="number" [(ngModel)]="calc.transportKm" /></div>
            </div>
            <label style="display:flex; align-items:center; gap:6px; font-size:12px; font-weight:600;">
              <input type="checkbox" [(ngModel)]="calc.isExportLut" /> Apply Export 0% GST (Under Active LUT)
            </label>
            <button class="tm-btn tm-btn-amber" (click)="runCalc()">Calculate Estimate</button>
            @if (calcResult) {
              <div class="calc-box">
                <div class="calc-row"><span>Cold Storage</span><span>₹{{ calcResult.storageInr | number }}</span></div>
                <div class="calc-row"><span>Grading &amp; Packing</span><span>₹{{ calcResult.packingInr | number }}</span></div>
                <div class="calc-row"><span>Quality Lab Testing</span><span>₹{{ calcResult.labInr | number }}</span></div>
                <div class="calc-row"><span>CFS Handling &amp; Plug-in</span><span>₹{{ calcResult.cfsInr | number }}</span></div>
                <div class="calc-row"><span>Reefer Transport</span><span>₹{{ calcResult.transportInr | number }}</span></div>
                <div class="calc-row"><span>{{ calcResult.taxMode }}</span><span>₹{{ calcResult.gstInr | number }}</span></div>
                <div class="calc-total"><span>Total Estimate</span><span>₹{{ calcResult.grandTotalInr | number }}</span></div>
              </div>
            }
          </div>
        </div>
      }

      <!-- 8. LIVE GST & EXPORT INVOICES -->
      @if (tab() === 'invoices') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">GST Tax &amp; Export LUT Invoices (Live Billing Ledger)</h2>
            <p class="tm-sub">Synced with WMS/ERP invoicing: CGST+SGST, IGST, 0% Export LUT, CESS, TCS &amp; payment status</p>
          </div>
          <div class="tm-actions">
            <button class="tm-btn tm-btn-outline" (click)="exportInvoicesCsv()">Export CSV</button>
          </div>
        </div>
        <div class="tm-card" style="overflow-x:auto;">
          <table class="tm-table">
            <thead>
              <tr><th>Invoice No</th><th>Customer / Party</th><th>Supply Type</th><th>Taxable (₹)</th><th>GST / Tax (₹)</th><th>Grand Total (₹)</th><th>Status</th><th>Action</th></tr>
            </thead>
            <tbody>
              @for (inv of invoices; track inv.id) {
                <tr>
                  <td><span class="tm-code">{{ inv.invoiceNo }}</span><br /><small>{{ inv.refDocCode || 'ERP' }}</small></td>
                  <td><strong>{{ inv.customerName || inv.partyName }}</strong><br /><small>{{ inv.gstin || inv.buyerGstin || 'Export' }}</small></td>
                  <td><span class="tm-badge info">{{ inv.supplyType || inv.taxType || 'EXPORT' }}</span></td>
                  <td>₹{{ (inv.taxableAmount ?? inv.subTotal ?? 0) | number }}</td>
                  <td>₹{{ (inv.totalTax ?? inv.gstAmount ?? 0) | number }}</td>
                  <td><strong>₹{{ (inv.grandTotal ?? inv.totalAmount ?? 0) | number }}</strong></td>
                  <td><span class="tm-badge" [ngClass]="inv.status === 'Paid' ? 'success' : 'warn'">{{ inv.status }}</span></td>
                  <td>
                    @if (inv.status !== 'Paid') {
                      <button class="tm-btn tm-btn-amber" (click)="markInvoicePaid(inv.id)">Mark Paid</button>
                    } @else {
                      <small style="color:#0f766e; font-weight:700;">✓ Paid</small>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      <!-- 9. REPORTS, PARTNERS & CONTROLS -->
      @if (tab() === 'reports') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">Customer Reports, CHA Partners &amp; Commercial Controls</h2>
            <p class="tm-sub">Downloadable CSV operational registers, credit utilization, SLA scorecards &amp; automated gate rules</p>
          </div>
          <div class="tm-actions">
            <button class="tm-btn tm-btn-outline" (click)="exportBookingsCsv()">Export Bookings CSV</button>
            <button class="tm-btn tm-btn-amber" (click)="exportShipmentsCsv()">Export Shipments CSV</button>
          </div>
        </div>

        <div class="tm-card" style="overflow-x:auto;">
          <strong style="display:block; margin-bottom:10px; font-size:13.5px;">Customer &amp; CHA Partner Scorecards</strong>
          <table class="tm-table">
            <thead><tr><th>Partner</th><th>Role &amp; Country</th><th>Credit Utilized / Limit</th><th>Active Bookings</th><th>SLA Score</th></tr></thead>
            <tbody>
              @for (c of customers; track c.id) {
                <tr>
                  <td><span class="tm-code">{{ c.code }}</span><br /><strong>{{ c.name }}</strong></td>
                  <td>{{ c.role }}<br /><small>{{ c.country }}</small></td>
                  <td style="min-width:180px;">
                    ₹{{ c.utilizedInr | number }} / ₹{{ c.creditLimitInr | number }}
                    <div class="tm-bar-bg"><div class="tm-bar-fill" [style.width.%]="(c.utilizedInr / c.creditLimitInr) * 100"></div></div>
                  </td>
                  <td>{{ c.activeBookings }}</td>
                  <td><strong style="color:#0f766e;">{{ c.slaScorePct }}%</strong></td>
                </tr>
              }
            </tbody>
          </table>
        </div>

        <div class="tm-card">
          <strong style="display:block; margin-bottom:10px; font-size:13.5px;">Commercial Control Rules &amp; Audit Gates</strong>
          <div class="tm-grid-2">
            @for (ctrl of controls; track ctrl.id) {
              <div style="border:1px solid #e2e8f0; border-radius:10px; padding:12px; display:flex; justify-content:space-between; align-items:center; gap:10px;">
                <div>
                  <span class="tm-code">{{ ctrl.ruleCode }}</span> <span class="tm-badge info">{{ ctrl.scope }}</span>
                  <div style="font-weight:700; margin-top:4px;">{{ ctrl.name }}</div>
                  <small style="color:#64748b;">{{ ctrl.description }}</small>
                </div>
                <button class="tm-btn" [ngClass]="ctrl.enabled ? 'tm-btn-amber' : 'tm-btn-outline'" (click)="toggleControl(ctrl)">
                  {{ ctrl.enabled ? 'Enabled' : 'Disabled' }}
                </button>
              </div>
            }
          </div>
        </div>
      }

      <!-- NEW BOOKING MODAL (FULL REAL-LIFE ERP ORDER FORM) -->
      @if (showBookingModal) {
        <div class="modal-backdrop" (click)="showBookingModal = false">
          <div class="modal-card" style="max-width:740px;" (click)="$event.stopPropagation()">
            <h3 style="margin:0; font-size:16px;">Create Commercial Booking / Export Order</h3>
            <div class="form-grid" style="grid-template-columns:repeat(3,1fr);">
              <div><label class="form-lbl">Customer / Buyer</label><input class="form-inp" [(ngModel)]="newBooking.customerName" /></div>
              <div><label class="form-lbl">PO / Order Ref No</label><input class="form-inp" [(ngModel)]="newBooking.orderRef" placeholder="PO-EU-2026-..." /></div>
              <div><label class="form-lbl">CHA Partner</label><input class="form-inp" [(ngModel)]="newBooking.chaPartner" /></div>
              <div><label class="form-lbl">Trade Type</label>
                <select class="form-inp" [(ngModel)]="newBooking.tradeType"><option>Export</option><option>Domestic</option></select>
              </div>
              <div><label class="form-lbl">Commodity &amp; Grade</label><input class="form-inp" [(ngModel)]="newBooking.commodity" /></div>
              <div><label class="form-lbl">Quantity (MT)</label><input class="form-inp" type="number" [(ngModel)]="newBooking.quantityMt" /></div>
              <div><label class="form-lbl">Containers Count</label><input class="form-inp" type="number" [(ngModel)]="newBooking.containers" /></div>
              <div><label class="form-lbl">Container No</label><input class="form-inp" [(ngModel)]="newBooking.containerNo" placeholder="e.g. MSCU7841209" /></div>
              <div><label class="form-lbl">Container Type</label>
                <select class="form-inp" [(ngModel)]="newBooking.containerType"><option>40ft Reefer HC</option><option>20ft Reefer</option><option>40ft Dry HC</option></select>
              </div>
              <div><label class="form-lbl">Incoterms</label>
                <select class="form-inp" [(ngModel)]="newBooking.incoterms"><option>CIF</option><option>FOB</option><option>CFR</option><option>DDP</option></select>
              </div>
              <div><label class="form-lbl">Port of Loading (POL)</label><input class="form-inp" [(ngModel)]="newBooking.pol" /></div>
              <div><label class="form-lbl">Destination / POD</label><input class="form-inp" [(ngModel)]="newBooking.destinationMarket" /></div>
              <div><label class="form-lbl">Shipping Line</label><input class="form-inp" [(ngModel)]="newBooking.shippingLine" /></div>
              <div><label class="form-lbl">Vessel / Voyage</label><input class="form-inp" [(ngModel)]="newBooking.vesselVoyage" placeholder="MV Maersk..." /></div>
              <div><label class="form-lbl">ETD Date</label><input class="form-inp" type="date" [(ngModel)]="newBooking.etdDate" /></div>
              <div><label class="form-lbl">Set Temp (°C)</label><input class="form-inp" type="number" step="0.5" [(ngModel)]="newBooking.setTempC" /></div>
              <div><label class="form-lbl">Estimated Value (USD)</label><input class="form-inp" type="number" [(ngModel)]="newBooking.estimatedValueUsd" /></div>
              <div><label class="form-lbl">Payment Terms</label>
                <select class="form-inp" [(ngModel)]="newBooking.paymentTerms"><option>LC at Sight</option><option>TT Advance</option><option>Credit 30 Days</option><option>DA 60 Days</option></select>
              </div>
              <div><label class="form-lbl">Special / MRL Notes</label><input class="form-inp" [(ngModel)]="newBooking.notes" placeholder="EU MRL Pass, Pre-cool" /></div>
            </div>
            <div style="display:flex; justify-content:flex-end; gap:8px;">
              <button class="tm-btn tm-btn-outline" (click)="showBookingModal = false">Cancel</button>
              <button class="tm-btn tm-btn-amber" (click)="createBooking()">Create Booking</button>
            </div>
          </div>
        </div>
      }

      <!-- UPLOAD DOC MODAL (FULL) -->
      @if (showDocModal) {
        <div class="modal-backdrop" (click)="showDocModal = false">
          <div class="modal-card" style="max-width:620px;" (click)="$event.stopPropagation()">
            <h3 style="margin:0; font-size:16px;">Register Trade Document</h3>
            <div class="form-grid">
              <div><label class="form-lbl">Booking No</label><input class="form-inp" [(ngModel)]="newDoc.bookingNo" /></div>
              <div><label class="form-lbl">Shipment / Container No</label><input class="form-inp" [(ngModel)]="newDoc.containerNo" placeholder="MSKU..." /></div>
              <div><label class="form-lbl">Document No</label><input class="form-inp" [(ngModel)]="newDoc.docNo" placeholder="Auto if blank" /></div>
              <div><label class="form-lbl">Document Type</label>
                <select class="form-inp" [(ngModel)]="newDoc.docType">
                  <option>Phytosanitary Certificate</option>
                  <option>Shipping Bill</option>
                  <option>Bill of Lading</option>
                  <option>Lab COA (Residue/MRL)</option>
                  <option>Certificate of Origin</option>
                  <option>Packing List</option>
                  <option>Commercial Invoice</option>
                  <option>E-Way Bill</option>
                </select>
              </div>
              <div><label class="form-lbl">Issued By / Authority</label><input class="form-inp" [(ngModel)]="newDoc.issuedBy" /></div>
              <div><label class="form-lbl">Issue Date</label><input class="form-inp" type="date" [(ngModel)]="newDoc.issueDate" /></div>
              <div><label class="form-lbl">Valid Until</label><input class="form-inp" type="date" [(ngModel)]="newDoc.validUntil" /></div>
              <div><label class="form-lbl">Remarks / Verification Note</label><input class="form-inp" [(ngModel)]="newDoc.remarks" placeholder="Signed original uploaded" /></div>
              <div style="grid-column:1 / -1;">
                <label class="form-lbl">Upload Document File (PDF, JPG, PNG, XLSX)</label>
                <input
                  class="form-inp"
                  type="file"
                  accept=".pdf,.jpg,.jpeg,.png,.xlsx,.doc,.docx"
                  (change)="onDocFileSelected($event)"
                />
                @if (selectedDocFileName) {
                  <div style="font-size:11.5px; color:#047857; font-weight:600; margin-top:4px;">
                    Selected file: {{ selectedDocFileName }} ({{ selectedDocFileSize }})
                  </div>
                }
              </div>
            </div>
            <label style="display:flex; align-items:center; gap:6px; font-size:12px; font-weight:600;">
              <input type="checkbox" [(ngModel)]="newDoc.mandatoryForLeo" /> Mandatory for ICEGATE / Customs LEO Gate Check
            </label>
            <div style="display:flex; justify-content:flex-end; gap:8px;">
              <button class="tm-btn tm-btn-outline" (click)="showDocModal = false">Cancel</button>
              <button class="tm-btn tm-btn-amber" (click)="addDoc()">Save Document</button>
            </div>
          </div>
        </div>
      }
    </div>
  `,
})
export class CommercialComponent implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly route = inject(ActivatedRoute);
  private readonly cdr = inject(ChangeDetectorRef);
  private readonly api = 'http://localhost:5000/api/trident/commercial';
  private readonly rootApi = 'http://localhost:5000/api/trident';

  tab = signal<CommercialTab>('overview');
  banner = '';
  overview: any = null;
  bookings: any[] = [];
  shipments: any[] = [];
  wmsStock: any[] = [];
  coldRooms: any[] = [];
  documents: any[] = [];
  approvals: any[] = [];
  tariffs: any[] = [];
  invoices: any[] = [];
  customers: any[] = [];
  controls: any[] = [];

  bookingSearch = '';
  shipmentSearch = '';
  docTypeFilter = '';
  docBookingFilter = '';

  shipmentStages = ['Booked', 'Stuffed', 'Sealed', 'Gate-Out', 'Customs LEO', 'Loaded on Vessel', 'In Transit', 'Delivered'];

  showBookingModal = false;
  showDocModal = false;

  newBooking = {
    customerName: 'EuroFresh Imports BV',
    orderRef: 'PO-EU-2026-991',
    chaPartner: 'Skyline Customs & CHA',
    commodity: 'Thompson Seedless Grapes',
    quantityMt: 18,
    containers: 1,
    containerNo: '',
    containerType: '40ft Reefer HC',
    incoterms: 'CIF',
    pol: 'INNSA (JNPA NSFT)',
    tradeType: 'Export',
    destinationMarket: 'Rotterdam, NL',
    shippingLine: 'Maersk Line',
    vesselVoyage: 'MV Maersk Sentosa / 612W',
    etdDate: '2027-01-03',
    setTempC: 1.5,
    estimatedValueUsd: 42000,
    paymentTerms: 'LC at Sight',
    notes: 'EU MRL Pass, Pre-cool to 1.5°C',
  };

  newDoc = {
    bookingNo: 'BKG-2026-902',
    containerNo: 'HLXU4412098',
    docNo: '',
    docType: 'Phytosanitary Certificate',
    issuedBy: 'NPQS Plant Quarantine',
    issueDate: '2026-12-29',
    validUntil: '2027-03-31',
    mandatoryForLeo: true,
    remarks: 'Original verified copy',
    fileName: '',
  };

  selectedDocFileName = '';
  selectedDocFileSize = '';

  calc = { pallets: 20, storageDays: 10, packedMt: 18, labSamples: 4, containers: 1, transportKm: 165, isExportLut: true };
  calcResult: any = null;

  get pendingApprovalsCount(): number {
    return this.approvals.filter((a) => a.status === 'Pending').length;
  }

  get totalExportValue(): number {
    return this.bookings.filter((b) => b.tradeType === 'Export').reduce((s, b) => s + (b.estimatedValueUsd || 0), 0);
  }

  get filteredBookings(): any[] {
    const q = this.bookingSearch.trim().toLowerCase();
    if (!q) return this.bookings;
    return this.bookings.filter((b) => JSON.stringify(b).toLowerCase().includes(q));
  }

  get filteredShipments(): any[] {
    const q = this.shipmentSearch.trim().toLowerCase();
    if (!q) return this.shipments;
    return this.shipments.filter((s) => JSON.stringify(s).toLowerCase().includes(q));
  }

  get uniqueDocBookings(): string[] {
    return Array.from(new Set(this.documents.map((d) => String(d.bookingNo || '')).filter(Boolean))).sort();
  }

  get filteredDocs(): any[] {
    return this.documents
      .filter((d) => !this.docTypeFilter || d.docType === this.docTypeFilter)
      .filter((d) => !this.docBookingFilter || d.bookingNo === this.docBookingFilter)
      .slice()
      .sort((a, b) => String(a.bookingNo || '').localeCompare(String(b.bookingNo || '')) || String(a.docNo || '').localeCompare(String(b.docNo || '')));
  }

  stageIndex(stage: string): number {
    return this.shipmentStages.indexOf(stage);
  }

  ngOnInit(): void {
    this.route.queryParams.subscribe((params) => {
      const t = params['tab'] as CommercialTab | undefined;
      if (t) this.tab.set(t);
    });
    this.loadAll();
    this.runCalc();
  }

  loadAll(): void {
    const refresh = () => this.cdr.detectChanges();
    this.http.get(`${this.api}/overview`).subscribe({ next: (d) => { this.overview = d; refresh(); }, error: () => {} });
    this.http.get<any[]>(`${this.api}/bookings`).subscribe({ next: (d) => { this.bookings = d; refresh(); }, error: () => { this.banner = 'Backend API offline — start .NET server on port 5000.'; refresh(); } });
    this.http.get<any[]>(`${this.api}/shipments`).subscribe({ next: (d) => { this.shipments = d; refresh(); }, error: () => {} });
    this.http.get<any[]>(`${this.api}/documents`).subscribe({ next: (d) => { this.documents = d; refresh(); }, error: () => {} });
    this.http.get<any[]>(`${this.api}/approvals`).subscribe({ next: (d) => { this.approvals = d; refresh(); }, error: () => {} });
    this.http.get<any[]>(`${this.api}/tariffs`).subscribe({ next: (d) => { this.tariffs = d; refresh(); }, error: () => {} });
    this.http.get<any[]>(`${this.api}/customers`).subscribe({ next: (d) => { this.customers = d; refresh(); }, error: () => {} });
    this.http.get<any[]>(`${this.api}/controls`).subscribe({ next: (d) => { this.controls = d; refresh(); }, error: () => {} });
    this.http.get<any[]>(`${this.rootApi}/wms/stock`).subscribe({ next: (d) => { this.wmsStock = d; refresh(); }, error: () => {} });
    this.http.get<any[]>(`${this.rootApi}/cold-chain/rooms`).subscribe({ next: (d) => { this.coldRooms = d; refresh(); }, error: () => {} });
    this.http.get<any[]>(`${this.rootApi}/erp/gst-invoices`).subscribe({ next: (d) => { this.invoices = d; refresh(); }, error: () => {} });
  }

  createBooking(): void {
    this.http.post<any>(`${this.api}/bookings`, this.newBooking).subscribe({
      next: () => { this.showBookingModal = false; this.banner = 'New commercial booking created.'; this.loadAll(); },
    });
  }

  advanceBooking(b: any): void {
    this.http.post<any>(`${this.api}/bookings/${b.id}/advance`, {}).subscribe({
      next: (u) => { this.banner = `Booking ${u.bookingNo} moved to ${u.stage}.`; this.loadAll(); },
    });
  }

  advanceShipment(s: any): void {
    this.http.post<any>(`${this.api}/shipments/${s.id}/advance`, {}).subscribe({
      next: (u) => { this.banner = `Shipment ${u.shipmentNo} advanced to ${u.currentStage}.`; this.loadAll(); },
    });
  }

  onDocFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) {
      this.selectedDocFileName = '';
      this.selectedDocFileSize = '';
      this.newDoc.fileName = '';
      return;
    }
    this.selectedDocFileName = file.name;
    this.selectedDocFileSize = file.size >= 1024 * 1024
      ? `${(file.size / (1024 * 1024)).toFixed(2)} MB`
      : `${Math.max(1, Math.round(file.size / 1024))} KB`;
    this.newDoc.fileName = file.name;
  }

  addDoc(): void {
    const payload = { ...this.newDoc };
    this.http.post<any>(`${this.api}/documents`, payload).subscribe({
      next: (saved) => {
        const docRow = {
          ...saved,
          fileName: saved?.fileName || payload.fileName,
          containerNo: saved?.containerNo || payload.containerNo,
          remarks: saved?.remarks || payload.remarks,
        };
        this.documents = [docRow, ...this.documents.filter((d) => d.id !== docRow.id)];
        this.docTypeFilter = '';
        this.docBookingFilter = '';
        this.showDocModal = false;
        this.banner = payload.fileName
          ? `Document "${payload.fileName}" uploaded under ${payload.bookingNo}.`
          : `Document uploaded under ${payload.bookingNo}.`;
        this.selectedDocFileName = '';
        this.selectedDocFileSize = '';
        this.newDoc.fileName = '';
        this.newDoc.docNo = '';
        this.loadAll();
      },
      error: () => {
        this.documents = [
          {
            id: Date.now(),
            docNo: payload.docNo || `DOC-${Math.floor(1000 + Math.random() * 9000)}`,
            bookingNo: payload.bookingNo,
            containerNo: payload.containerNo,
            docType: payload.docType,
            issuedBy: payload.issuedBy,
            validUntil: payload.validUntil,
            status: 'Pending',
            fileName: payload.fileName,
            remarks: payload.remarks,
          },
          ...this.documents,
        ];
        this.showDocModal = false;
        this.banner = payload.fileName
          ? `Document "${payload.fileName}" added to repository.`
          : 'Document added to repository.';
        this.selectedDocFileName = '';
        this.selectedDocFileSize = '';
      },
    });
  }

  verifyDoc(d: any): void {
    this.http.post<any>(`${this.api}/documents/${d.id}/verify`, {}).subscribe({
      next: (u) => { this.banner = `Document ${u.docNo} verified.`; this.loadAll(); },
    });
  }

  decide(a: any, decision: string): void {
    this.http.post<any>(`${this.api}/approvals/${a.id}/decide`, { decision, note: `${decision} via Commercial Portal` }).subscribe({
      next: (u) => { this.banner = `Approval ${u.refNo} marked ${u.status}.`; this.loadAll(); },
    });
  }

  runCalc(): void {
    this.http.post<any>(`${this.api}/tariffs/calculate`, this.calc).subscribe({
      next: (res) => (this.calcResult = res),
      error: () => {},
    });
  }

  markInvoicePaid(id: number): void {
    this.http.post<any>(`${this.rootApi}/erp/gst-invoices/${id}/mark-paid`, {}).subscribe({
      next: () => { this.banner = 'Invoice marked Paid.'; this.loadAll(); },
    });
  }

  toggleControl(ctrl: any): void {
    this.http.post<any>(`${this.api}/controls/${ctrl.id}/toggle`, {}).subscribe({
      next: (u) => { this.banner = `Control ${u.ruleCode} ${u.enabled ? 'enabled' : 'disabled'}.`; this.loadAll(); },
    });
  }

  private downloadCsv(filename: string, rows: any[]): void {
    if (!rows.length) return;
    const keys = Object.keys(rows[0]);
    const csv = [keys.join(','), ...rows.map((r) => keys.map((k) => `"${String(r[k] ?? '').replace(/"/g, '""')}"`).join(','))].join('\n');
    const blob = new Blob([csv], { type: 'text/csv' });
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = filename;
    a.click();
    this.banner = `Downloaded ${filename}`;
  }

  exportBookingsCsv(): void { this.downloadCsv('trident-bookings.csv', this.bookings); }
  exportShipmentsCsv(): void { this.downloadCsv('trident-shipments.csv', this.shipments); }
  exportInvoicesCsv(): void { this.downloadCsv('trident-gst-invoices.csv', this.invoices); }
}
