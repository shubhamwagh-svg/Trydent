import { CommonModule } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute } from '@angular/router';
import { GpAuditDrawerComponent } from '../grower-procurement/components/audit-drawer/audit-drawer.component';
import { GpQrModalComponent } from '../grower-procurement/components/qr-modal/qr-modal.component';
import { GpStatusModalComponent } from '../grower-procurement/components/status-modal/status-modal.component';
import { GpGrnComponent } from '../grower-procurement/pages/grn/grn.component';
import { GpPackingComponent } from '../grower-procurement/pages/packing/packing.component';
import { GpQcHoldComponent } from '../grower-procurement/pages/qc-hold/qc-hold.component';
import { GpSettlementComponent } from '../grower-procurement/pages/settlement/settlement.component';
import { GpStoreService } from '../grower-procurement/services/gp-store.service';
import { statusBadgeClass } from '../grower-procurement/utils/format.util';

type WmsTab =
  | 'rooms'
  | 'inbound'
  | 'outbound'
  | 'stock'
  | 'packing'
  | 'qc'
  | 'vision'
  | 'bins'
  | 'gst'
  | 'ops'
  | 'masters';

@Component({
  selector: 'app-warehouse-cold-chain',
  standalone: true,
  imports: [
    CommonModule,
    FormsModule,
    GpGrnComponent,
    GpPackingComponent,
    GpQcHoldComponent,
    GpSettlementComponent,
    GpStatusModalComponent,
    GpAuditDrawerComponent,
    GpQrModalComponent,
  ],
  changeDetection: ChangeDetectionStrategy.Default,
  styles: `
    .wms-wrap { display: flex; flex-direction: column; gap: 13px; }
    .wms-tabs {
      display: flex; flex-wrap: wrap; gap: 5px; padding: 8px 10px;
      background: #fff; border: 1px solid #e2e8f0; border-radius: 12px;
      box-shadow: 0 1px 2px rgba(15, 23, 42, .04);
    }
    .wms-tab {
      padding: 6px 11px; border-radius: 8px; border: none; background: transparent;
      font-size: 11.5px; font-weight: 600; color: #475569; cursor: pointer; white-space: nowrap;
    }
    .wms-tab:hover { background: #f1f5f9; color: #071d36; }
    .wms-tab.active { background: #071d36; color: #ffcf00; }
    .hold-pill {
      display: inline-flex; align-items: center; justify-content: center;
      min-width: 17px; height: 17px; padding: 0 5px; margin-left: 3px;
      border-radius: 999px; background: #e11d48; color: #fff; font-size: 9.5px; font-weight: 700;
    }
  `,
  template: `
    <div class="wms-wrap">
      <!-- COMPLETE 11-MODULE WMS & ERP NAVIGATION -->
      <nav class="wms-tabs no-print">
        <button type="button" class="wms-tab" [class.active]="tab() === 'rooms'" (click)="tab.set('rooms')">1. Cold Rooms &amp; IoT</button>
        <button type="button" class="wms-tab" [class.active]="tab() === 'inbound'" (click)="tab.set('inbound')">2. Inbound ERP &amp; Bilty</button>
        <button type="button" class="wms-tab" [class.active]="tab() === 'packing'" (click)="tab.set('packing')">3. Packing &amp; Pallets ({{ store.pallets().length }})</button>
        <button type="button" class="wms-tab" [class.active]="tab() === 'qc'" (click)="tab.set('qc')">
          4. QC &amp; Holds
          @if (store.activeHoldsCount() > 0) { <span class="hold-pill">{{ store.activeHoldsCount() }}</span> }
        </button>
        <button type="button" class="wms-tab" [class.active]="tab() === 'vision'" (click)="tab.set('vision')">5. Vision AI Forklift</button>
        <button type="button" class="wms-tab" [class.active]="tab() === 'bins'" (click)="tab.set('bins')">6. Chambers &amp; Bins</button>
        <button type="button" class="wms-tab" [class.active]="tab() === 'stock'" (click)="tab.set('stock')">7. Inventory &amp; FEFO</button>
        <button type="button" class="wms-tab" [class.active]="tab() === 'outbound'" (click)="tab.set('outbound')">8. Outbound CFS ERP</button>
        <button type="button" class="wms-tab" [class.active]="tab() === 'gst'" (click)="tab.set('gst')">9. GST &amp; Tax Invoices</button>
        <button type="button" class="wms-tab" [class.active]="tab() === 'ops'" (click)="tab.set('ops')">10. Cycle Count &amp; Returns</button>
        <button type="button" class="wms-tab" [class.active]="tab() === 'masters'" (click)="tab.set('masters')">11. Masters &amp; Settlement</button>
      </nav>

      @if (banner) {
        <div class="tm-banner">{{ banner }}</div>
      }

      <!-- 1. COLD ROOMS & IOT -->
      @if (tab() === 'rooms') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">Cold Chain WMS — Chambers, IoT &amp; Live Stock</h2>
            <p class="tm-sub">Live temperature/humidity monitoring synced with Grower GRNs, Packhouse pallets &amp; QC Hold locks</p>
          </div>
          <div class="tm-actions">
            <button class="tm-btn tm-btn-outline" (click)="loadAll()">Refresh API</button>
            <button class="tm-btn tm-btn-amber" (click)="tab.set('inbound')">+ Inbound ERP / GRN</button>
          </div>
        </div>

        <div class="tm-kpis">
          <div class="tm-kpi blue"><div class="tm-kpi-val">{{ store.batches().length }}</div><div class="tm-kpi-lbl">Live GRN Batches</div></div>
          <div class="tm-kpi green"><div class="tm-kpi-val">{{ totalNetMt().toFixed(2) }} MT</div><div class="tm-kpi-lbl">Total Net Weight</div></div>
          <div class="tm-kpi yellow"><div class="tm-kpi-val">{{ store.pallets().length }}</div><div class="tm-kpi-lbl">Pallets Built</div></div>
          <div class="tm-kpi cyan"><div class="tm-kpi-val">{{ stocks.length }}</div><div class="tm-kpi-lbl">WMS Stock Lots</div></div>
          <div class="tm-kpi red"><div class="tm-kpi-val">{{ store.activeHoldsCount() }}</div><div class="tm-kpi-lbl">QC Hold (Blocked)</div></div>
          <div class="tm-kpi purple"><div class="tm-kpi-val">{{ gstInvoices.length }}</div><div class="tm-kpi-lbl">GST / Export Invoices</div></div>
        </div>

        <div class="tm-grid-4">
          @for (r of rooms; track r.roomCode) {
            <div class="tm-card" style="border-top:3px solid #0f766e;">
              <div style="display:flex; justify-content:space-between; align-items:center;">
                <span class="tm-code">{{ r.roomCode }}</span>
                <span class="tm-badge" [ngClass]="r.status === 'Nominal' ? 'success' : 'danger'">{{ r.status }}</span>
              </div>
              <div style="font-size:26px; font-weight:800; margin:8px 0 2px;" [style.color]="r.status === 'Nominal' ? '#071d36' : '#dc2626'">{{ r.currentTempC }}°C</div>
              <div style="font-size:11px; color:#475569;">Target: {{ r.minTempC }} to {{ r.maxTempC }}°C • {{ r.currentHumidityPct }}% RH</div>
              <div style="font-size:10.5px; color:#64748b; margin-top:4px;">{{ r.storedProducts }}</div>
              <div class="tm-bar-bg"><div class="tm-bar-fill" [style.width.%]="(r.occupiedPallets / r.capacityPallets) * 100"></div></div>
              <div style="font-size:10.5px; color:#475569; margin-top:4px;">{{ r.occupiedPallets }} / {{ r.capacityPallets }} Pallets</div>
            </div>
          }
        </div>

        <div class="tm-card">
          <div class="tm-card-head"><h3>7-Step Cold-Chain Warehouse Flow</h3></div>
          <div class="tm-flow">
            @for (f of flow; track f.step) {
              <div class="tm-step" [class.done]="f.step < 3" [class.active]="f.step >= 3 && f.step <= 5">
                <div class="tm-step-n">{{ f.step }}</div>
                <div class="tm-step-t">{{ f.name }}</div>
                <div class="tm-step-s"><strong>{{ f.count }}</strong> • {{ f.desc }}</div>
              </div>
            }
          </div>
        </div>

        <div class="tm-card">
          <div class="tm-card-head"><h3>Live Connected Grower &amp; Cold Store Batches</h3></div>
          <div class="tm-table-wrap">
            <table class="tm-table">
              <thead><tr><th>Batch / GRN</th><th>Grower</th><th>Crop</th><th>Chamber</th><th>Net MT</th><th>Remaining</th><th>Temp</th><th>Status</th><th>Actions</th></tr></thead>
              <tbody>
                @for (b of store.batches(); track b.id) {
                  <tr>
                    <td><span class="tm-code">{{ b.id }}</span><div style="font-size:10px;color:#64748b;">{{ b.grnNo }}</div></td>
                    <td>{{ growName(b.growerId) }}</td>
                    <td><strong>{{ b.crop }}</strong> ({{ b.variety }})</td>
                    <td>{{ b.coldRoom }}</td>
                    <td><strong>{{ b.netMt.toFixed(2) }}</strong></td>
                    <td>{{ store.getRemainingBatchKg(b.id) }} kg</td>
                    <td>{{ b.arrivalTempC }}°C</td>
                    <td><span class="tm-badge" [ngClass]="badge(b.status) === 'rose' ? 'danger' : (badge(b.status) === 'emerald' ? 'success' : 'info')">{{ b.status }}</span></td>
                    <td style="display:flex; gap:4px;">
                      <button class="tm-btn tm-btn-outline" (click)="store.traceDrawerBatchId.set(b.id)">Audit</button>
                      <button class="tm-btn tm-btn-primary" (click)="store.statusModalBatchId.set(b.id)">Status</button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      }

      <!-- 2. INBOUND ERP (PO -> BILTY -> WEIGHBRIDGE -> GATE BC -> GRN -> HANDHELD -> CAMERA -> INVOICE) -->
      @if (tab() === 'inbound') {
        <div class="tm-head">
          <div>
            <h2 class="tm-title">Inbound Warehouse ERP, Bilty (LR), Weighbridge &amp; GRN</h2>
            <p class="tm-sub">PO → Bilty/LR &amp; E-Way → Gate Pass &amp; Weighbridge → GRN → Handheld Gate-to-Pallet Sync → Forklift Camera Putaway → Vendor GST Invoice</p>
          </div>
          <div class="tm-actions">
            <button class="tm-btn tm-btn-primary" (click)="showWeigh = true">+ Log Weighbridge</button>
            <button class="tm-btn tm-btn-amber" (click)="showBilty = true">+ Generate Bilty / LR</button>
          </div>
        </div>

        <div class="tm-card">
          <div class="tm-flow">
            <div class="tm-step done"><div class="tm-step-n">1</div><div class="tm-step-t">PO / Booking</div><div class="tm-step-s">Supplier order</div></div>
            <div class="tm-step active"><div class="tm-step-n">2</div><div class="tm-step-t">Bilty / LR</div><div class="tm-step-s">Consignment &amp; E-Way</div></div>
            <div class="tm-step active"><div class="tm-step-n">3</div><div class="tm-step-t">Weighbridge</div><div class="tm-step-s">Gross/Tare/Net</div></div>
            <div class="tm-step active"><div class="tm-step-n">4</div><div class="tm-step-t">GRN / ASN</div><div class="tm-step-s">Tally &amp; variance</div></div>
            <div class="tm-step active"><div class="tm-step-n">5</div><div class="tm-step-t">Handheld Map</div><div class="tm-step-s">Gate BC → Pallet BC</div></div>
            <div class="tm-step active"><div class="tm-step-n">6</div><div class="tm-step-t">Camera Putaway</div><div class="tm-step-s">Pallet + Location BC</div></div>
            <div class="tm-step done"><div class="tm-step-n">7</div><div class="tm-step-t">GST Invoice</div><div class="tm-step-s">Vendor bill</div></div>
          </div>
        </div>

        <div class="tm-tabs">
          <button class="tm-tab" [class.active]="inSub === 'grn'" (click)="inSub = 'grn'">Live GRN (Grower Sync)</button>
          <button class="tm-tab" [class.active]="inSub === 'bilty'" (click)="inSub = 'bilty'">Bilty / LR Register ({{ bilties.length }})</button>
          <button class="tm-tab" [class.active]="inSub === 'weigh'" (click)="inSub = 'weigh'">Weighbridge &amp; Gate Pass ({{ weighSlips.length }})</button>
          <button class="tm-tab" [class.active]="inSub === 'sync'" (click)="inSub = 'sync'">Barcode &amp; Handheld Sync ({{ stickers.length }})</button>
          <button class="tm-tab" [class.active]="inSub === 'asn'" (click)="inSub = 'asn'">ASN Orders 1→5 ({{ asns.length }})</button>
        </div>

        @if (inSub === 'grn') { <app-gp-grn /> }

        @if (inSub === 'bilty') {
          <div class="tm-card">
            <div class="tm-table-wrap">
              <table class="tm-table">
                <thead><tr><th>Bilty / LR</th><th>Dir</th><th>E-Way Bill</th><th>Consignor → Consignee</th><th>Transporter / Truck</th><th>Pkgs / Wt</th><th>Freight</th><th>Status</th><th>Action</th></tr></thead>
                <tbody>
                  @for (b of bilties; track b.id) {
                    <tr>
                      <td><span class="tm-code">{{ b.biltyNo }}</span></td>
                      <td><span class="tm-badge" [ngClass]="b.direction === 'Inbound' ? 'info' : 'purple'">{{ b.direction }}</span></td>
                      <td>{{ b.eWayBillNo }}</td>
                      <td><strong>{{ b.consignor }}</strong> → {{ b.consignee }}</td>
                      <td>{{ b.transporter }} • {{ b.vehicleNo }}</td>
                      <td>{{ b.packages }} / {{ b.actualWeightKg }} kg</td>
                      <td><strong>\${{ b.freightAmount }}</strong> ({{ b.freightBasis }})</td>
                      <td><span class="tm-badge success">{{ b.status }}</span></td>
                      <td><button class="tm-btn tm-btn-outline" (click)="viewBilty = b">Print LR</button></td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          </div>
        }

        @if (inSub === 'weigh') {
          <div class="tm-card">
            <table class="tm-table">
              <thead><tr><th>Slip No</th><th>Gate Pass</th><th>Bilty</th><th>Vehicle</th><th>Dir</th><th>Gross kg</th><th>Tare kg</th><th>Net kg</th></tr></thead>
              <tbody>
                @for (w of weighSlips; track w.id) {
                  <tr>
                    <td><span class="tm-code">{{ w.slipNo }}</span></td><td><span class="tm-code">{{ w.gatePassNo }}</span></td><td>{{ w.biltyNo }}</td>
                    <td><strong>{{ w.vehicleNo }}</strong></td><td>{{ w.direction }}</td><td>{{ w.grossWeightKg }}</td><td>{{ w.tareWeightKg }}</td>
                    <td><strong style="color:#0f766e;">{{ w.netWeightKg }}</strong></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }

        @if (inSub === 'sync') {
          <div class="tm-card">
            <p class="tm-sub" style="margin-bottom:8px;">Read-only live sync from Android Handheld Reader (Gate Barcode → Pallet Barcode) &amp; Forklift AI Camera (Pallet + Location Barcode scan).</p>
            <table class="tm-table">
              <thead><tr><th>Gate Barcode</th><th>ASN / Vehicle</th><th>Product &amp; Batch</th><th>Qty / Temp</th><th>Mapped Pallet BC</th><th>Location BC</th><th>Status</th></tr></thead>
              <tbody>
                @for (g of stickers; track g.id) {
                  <tr>
                    <td><span class="tm-code">{{ g.gateBarcode }}</span></td><td>{{ g.asnCode }} • {{ g.vehicleNo }}</td>
                    <td><strong>{{ g.goodsDesc }}</strong> ({{ g.batchNo }})</td><td>{{ g.boxQty }} Boxes • {{ g.arrivalTempC }}°C</td>
                    <td><span class="tm-code">{{ g.mappedPalletBarcode || 'Awaiting Handheld' }}</span></td>
                    <td><span class="tm-code">{{ g.storedLocationBarcode || 'Awaiting Camera' }}</span></td>
                    <td><span class="tm-badge" [ngClass]="g.status === 'Stored' ? 'success' : 'warning'">{{ g.status }}</span></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }

        @if (inSub === 'asn') {
          <div class="tm-card">
            <table class="tm-table">
              <thead><tr><th>ASN</th><th>Supplier</th><th>Product &amp; Batch</th><th>Recv / Exp</th><th>Temp</th><th>Bin</th><th>Status</th><th>Action</th></tr></thead>
              <tbody>
                @for (a of asns; track a.id) {
                  <tr>
                    <td><span class="tm-code">{{ a.asnCode }}</span></td><td><strong>{{ a.supplier }}</strong></td>
                    <td>{{ a.goodsDesc }} • {{ a.batchNo }}</td><td><strong>{{ a.receivedQty }}</strong> / {{ a.expectedQty }}</td>
                    <td>{{ a.arrivalTempC }}°C</td><td><span class="tm-code">{{ a.targetBin }}</span></td>
                    <td><span class="tm-badge info">{{ a.asnStatus }}/5 • {{ a.statusLabel }}</span></td>
                    <td><button class="tm-btn tm-btn-primary" [disabled]="a.asnStatus >= 5" (click)="advanceAsn(a.id)">Next Step</button></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      }

      <!-- 3. PACKING & PALLETS (LIVE SHARED COMPONENT) -->
      @if (tab() === 'packing') { <app-gp-packing /> }

      <!-- 4. QC & HOLDS (LIVE SHARED COMPONENT) -->
      @if (tab() === 'qc') { <app-gp-qc-hold /> }

      <!-- 5. VISION AI FORKLIFT -->
      @if (tab() === 'vision' && vision) {
        <div class="tm-kpis">
          <div class="tm-kpi green"><div class="tm-kpi-val">{{ vision.summary?.activeForklifts ?? vision.forklifts?.length ?? 0 }} / {{ vision.forklifts?.length ?? 0 }}</div><div class="tm-kpi-lbl">Active Forklifts</div></div>
          <div class="tm-kpi blue"><div class="tm-kpi-val">{{ vision.summary?.totalMovesToday ?? 0 }}</div><div class="tm-kpi-lbl">Moves Today</div></div>
          <div class="tm-kpi yellow"><div class="tm-kpi-val">{{ vision.summary?.inProgressTasks ?? 0 }}</div><div class="tm-kpi-lbl">In Progress Tasks</div></div>
          <div class="tm-kpi cyan"><div class="tm-kpi-val">{{ vision.summary?.completedTasks ?? 0 }}</div><div class="tm-kpi-lbl">Completed Tasks</div></div>
          <div class="tm-kpi purple"><div class="tm-kpi-val">{{ vision.summary?.avgConfidencePct ?? 99 }}%</div><div class="tm-kpi-lbl">Avg AI Confidence</div></div>
          <div class="tm-kpi red"><div class="tm-kpi-val">{{ vision.summary?.manualScanReductionPct ?? 87.5 }}%</div><div class="tm-kpi-lbl">Manual Scan Reduction</div></div>
        </div>

        <div class="tm-card">
          <strong style="display:block; margin-bottom:10px; font-size:13.5px;">All Forklifts &amp; Edge AI Fleet ({{ vision.forklifts?.length || 0 }})</strong>
          <div class="tm-grid-4">
            @for (fl of vision.forklifts; track fl.id) {
              <div class="tm-card" style="border-top:3px solid #0f766e; padding:12px;">
                <div style="display:flex; justify-content:space-between; align-items:center;">
                  <span class="tm-code">{{ fl.forkliftId }}</span>
                  <span class="tm-badge" [ngClass]="fl.status === 'Active' ? 'success' : (fl.status === 'Charging' ? 'warning' : 'info')">{{ fl.status }}</span>
                </div>
                <div style="font-weight:700; font-size:13px; margin-top:6px;">{{ fl.name }}</div>
                <div style="font-size:11px; color:#64748b;">{{ fl.type }}</div>
                <div style="font-size:11.5px; color:#334155; margin-top:6px;">Operator: <strong>{{ fl.operatorName }}</strong></div>
                <div style="font-size:11.5px; color:#334155;">Zone: <strong>{{ fl.assignedZone }}</strong></div>
                <div style="font-size:11px; color:#475569; margin-top:4px;">Camera: <b>{{ fl.cameraStatus }}</b> • Edge AI: <b>{{ fl.edgeAiStatus }}</b></div>
                <div class="tm-bar-bg" style="margin-top:6px;"><div class="tm-bar-fill" [style.width.%]="fl.batteryPct"></div></div>
                <div style="display:flex; justify-content:space-between; font-size:10.5px; color:#475569; margin-top:3px;">
                  <span>Battery {{ fl.batteryPct }}%</span>
                  <span><strong>{{ fl.movesToday }}</strong> moves today</span>
                </div>
              </div>
            }
          </div>
        </div>

        <div class="tm-card" style="background:linear-gradient(135deg,#071d36 0%,#123763 100%); color:#fff;">
          <div style="display:flex; justify-content:space-between; align-items:center; margin-bottom:10px;">
            <strong>LIVE AI VISION — FORKLIFT {{ featuredTask?.forkliftId || 'FL-01' }}</strong>
            <span class="tm-badge success">Confidence {{ featuredTask?.aiConfidencePct || 99.1 }}%</span>
          </div>
          <div class="tm-grid-2">
            <div>Pallet BC: <strong>{{ featuredTask?.palletId }}</strong> • Product: <strong>{{ featuredTask?.productName }}</strong> • Qty: <strong>{{ featuredTask?.boxQty }} Boxes</strong></div>
            <div>FROM <strong>{{ featuredTask?.fromLocation }}</strong> → TO <strong style="color:#ffcf00;">{{ featuredTask?.toLocation }}</strong> (Step {{ featuredTask?.currentStep }}/5)</div>
          </div>
        </div>

        <div class="tm-card">
          <strong style="display:block; margin-bottom:8px; font-size:13.5px;">Forklift Movement Tasks ({{ vision.tasks?.length || 0 }})</strong>
          <div class="tm-table-wrap">
            <table class="tm-table">
              <thead><tr><th>Task</th><th>Forklift</th><th>Pallet BC</th><th>Product</th><th>Route</th><th>Step (1–5)</th><th>Status</th><th>Action</th></tr></thead>
              <tbody>
                @for (t of vision.tasks; track t.id) {
                  <tr>
                    <td><span class="tm-code">{{ t.taskCode }}</span></td><td>{{ t.forkliftId }}</td><td><span class="tm-code">{{ t.palletId }}</span></td>
                    <td>{{ t.productName }} ({{ t.boxQty }})</td><td>{{ t.fromLocation }} → <strong>{{ t.toLocation }}</strong></td>
                    <td><span class="tm-badge info">{{ t.currentStep }}/5 • {{ t.stepLabel }}</span></td>
                    <td><span class="tm-badge" [ngClass]="t.status === 'Completed' ? 'success' : 'warning'">{{ t.status }}</span></td>
                    <td><button class="tm-btn tm-btn-primary" [disabled]="t.currentStep >= 5" (click)="advanceTask(t.id)">Verify Next</button></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>

        @if (vision.events?.length) {
          <div class="tm-card">
            <strong style="display:block; margin-bottom:8px; font-size:13.5px;">Recent AI Camera Detection Events ({{ vision.events.length }})</strong>
            <div class="tm-table-wrap">
              <table class="tm-table">
                <thead><tr><th>Camera</th><th>Forklift</th><th>Pallet</th><th>Product</th><th>Location</th><th>Event</th><th>Confidence</th></tr></thead>
                <tbody>
                  @for (ev of vision.events; track ev.id) {
                    <tr>
                      <td><span class="tm-code">{{ ev.cameraId }}</span></td>
                      <td>{{ ev.forkliftId }}</td>
                      <td><span class="tm-code">{{ ev.palletId }}</span></td>
                      <td>{{ ev.productName }} ({{ ev.boxCount }})</td>
                      <td>{{ ev.detectedLocation }}</td>
                      <td>{{ ev.eventType }}</td>
                      <td><span class="tm-badge success">{{ ev.confidencePct }}%</span></td>
                    </tr>
                  }
                </tbody>
              </table>
            </div>
          </div>
        }
      }

      <!-- 6. CHAMBERS & BINS (MASTER LOCATION BARCODES) -->
      @if (tab() === 'bins') {
        <div class="tm-card">
          <div class="tm-card-head">
            <h3>Cold Storage Location Barcodes (Master Data)</h3>
            <button class="tm-btn tm-btn-outline" (click)="onlyEmpty = !onlyEmpty">{{ onlyEmpty ? 'Show All' : 'Empty Only' }}</button>
          </div>
          <table class="tm-table">
            <thead><tr><th>Location Barcode</th><th>Room</th><th>Property</th><th>Current Pallet</th><th>Product</th><th>Qty</th><th>RFID EPC</th><th>Status</th></tr></thead>
            <tbody>
              @for (b of visibleBins; track b.id) {
                <tr>
                  <td><span class="tm-code">{{ b.binName }}</span></td><td><strong>{{ b.roomCode }}</strong></td><td>{{ b.binProperty }}</td>
                  <td>{{ b.currentPalletId || '—' }}</td><td>{{ b.currentGoods || '—' }}</td><td>{{ b.currentQty || '—' }}</td>
                  <td style="font-size:10px;color:#64748b;">{{ b.rfidEpc }}</td>
                  <td><span class="tm-badge" [ngClass]="b.emptyLabel ? 'success' : 'info'">{{ b.emptyLabel ? 'Empty' : 'Occupied' }}</span></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      <!-- 7. INVENTORY & FEFO -->
      @if (tab() === 'stock') {
        <div class="tm-card">
          <div class="tm-card-head">
            <h3>GreaterWMS Stock Buckets (FEFO Expiry Order)</h3>
            <div class="tm-actions">
              <input class="tm-input" style="width:220px;" [(ngModel)]="stockQuery" placeholder="Search product, pallet, bin...">
              <button class="tm-btn tm-btn-success" (click)="exportStockCsv()">Export CSV</button>
            </div>
          </div>
          <div class="tm-table-wrap">
            <table class="tm-table">
              <thead><tr><th>Pallet BC</th><th>Product</th><th>Batch</th><th>Room / Location BC</th><th>Expiry</th><th>On Hand</th><th>Can Order</th><th>Ordered</th><th>Pick</th><th>Hold</th><th>Damage</th></tr></thead>
              <tbody>
                @for (s of filteredStocks; track s.id) {
                  <tr>
                    <td><span class="tm-code">{{ s.palletId }}</span></td><td><strong>{{ s.goodsDesc }}</strong></td><td>{{ s.batchNo }}</td>
                    <td>{{ s.roomCode }} / <span class="tm-code">{{ s.binName }}</span></td><td>{{ s.expiryDate | date:'mediumDate' }}</td>
                    <td><strong>{{ s.onhandStock }}</strong></td><td style="color:#0f766e;font-weight:700;">{{ s.canOrderStock }}</td>
                    <td>{{ s.orderedStock }}</td><td>{{ s.pickStock }}</td><td>{{ s.holdStock }}</td><td>{{ s.damageStock }}</td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      }

      <!-- 8. OUTBOUND EXPORT CFS ERP -->
      @if (tab() === 'outbound') {
        <div class="tm-card">
          <div class="tm-flow">
            <div class="tm-step done"><div class="tm-step-n">1</div><div class="tm-step-t">Sales Order</div><div class="tm-step-s">Export booking</div></div>
            <div class="tm-step active"><div class="tm-step-n">2</div><div class="tm-step-t">FEFO Locate</div><div class="tm-step-s">Search by name</div></div>
            <div class="tm-step active"><div class="tm-step-n">3</div><div class="tm-step-t">Wave Pick</div><div class="tm-step-s">Forklift verify</div></div>
            <div class="tm-step active"><div class="tm-step-n">4</div><div class="tm-step-t">Bilty &amp; E-Way</div><div class="tm-step-s">LR generated</div></div>
            <div class="tm-step active"><div class="tm-step-n">5</div><div class="tm-step-t">Container Seal</div><div class="tm-step-s">LEO &amp; Reefer</div></div>
            <div class="tm-step done"><div class="tm-step-n">6</div><div class="tm-step-t">GST Invoice</div><div class="tm-step-s">LUT / Tax bill</div></div>
            <div class="tm-step done"><div class="tm-step-n">7</div><div class="tm-step-t">Dispatch &amp; POD</div><div class="tm-step-s">Gate out</div></div>
          </div>
        </div>

        <div class="tm-card" style="border-top:3px solid #0891b2;">
          <div class="tm-card-head">
            <h3>Search Inventory by Product Name → Exact Cold Storage Location (FEFO)</h3>
            <div class="tm-actions">
              <input class="tm-input" style="width:230px;" [(ngModel)]="locQuery" (input)="searchLoc()" placeholder="Apples, Grapes, Oranges, Peas...">
              <button class="tm-btn tm-btn-primary" (click)="searchLoc()">Find Location</button>
            </div>
          </div>
          <table class="tm-table">
            <thead><tr><th>FEFO#</th><th>Product</th><th>Pallet BC</th><th>Batch</th><th>Location BC</th><th>Room</th><th>Available</th><th>Expiry</th></tr></thead>
            <tbody>
              @for (f of foundLocs; track f.palletId) {
                <tr>
                  <td><span class="tm-badge" [ngClass]="f.fefoRank === 1 ? 'danger' : 'info'">#{{ f.fefoRank }}</span></td>
                  <td><strong>{{ f.goodsDesc }}</strong></td><td><span class="tm-code">{{ f.palletId }}</span></td><td>{{ f.batchNo }}</td>
                  <td><span class="tm-code">{{ f.locationBarcode }}</span></td><td>{{ f.roomCode }}</td>
                  <td style="color:#0f766e;font-weight:700;">{{ f.canOrderStock }}</td><td>{{ f.expiryDate | date:'mediumDate' }} ({{ f.daysToExpiry }}d)</td>
                </tr>
              }
            </tbody>
          </table>
        </div>

        <div class="tm-card">
          <div class="tm-card-head"><h3>Export Delivery Notices (DN Status 1→6)</h3></div>
          <table class="tm-table">
            <thead><tr><th>DN Code</th><th>Customer</th><th>Goods</th><th>Qty</th><th>FEFO Batch / Location</th><th>Driver / Truck</th><th>Status</th><th>Action</th></tr></thead>
            <tbody>
              @for (d of dns; track d.id) {
                <tr>
                  <td><span class="tm-code">{{ d.dnCode }}</span></td><td><strong>{{ d.customer }}</strong></td><td>{{ d.goodsDesc }}</td>
                  <td>{{ d.pickedQty }} / {{ d.orderedQty }}</td>
                  <td>{{ d.allocatedBatch || 'Pending' }} {{ d.allocatedBin ? '→ ' + d.allocatedBin : '' }}</td>
                  <td>{{ d.driverName }} • {{ d.vehicleNo }}</td>
                  <td><span class="tm-badge info">{{ d.dnStatus }}/6 • {{ d.statusLabel }}</span></td>
                  <td><button class="tm-btn tm-btn-primary" [disabled]="d.dnStatus >= 6" (click)="advanceDn(d.id)">Next Step</button></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }

      <!-- 9. GST & EXPORT TAX INVOICES -->
      @if (tab() === 'gst') {
        <div class="tm-head">
          <div><h3 style="margin:0;">Indian GST &amp; Export LUT Commercial Invoices</h3><p class="tm-sub">CGST, SGST, IGST, CESS, TCS, RCM, HSN/SAC, Cold Storage/Lab/Freight charges &amp; Printable Tax Invoice</p></div>
          <button class="tm-btn tm-btn-amber" (click)="showGstCreate = true">+ Create Tax Invoice</button>
        </div>
        <div class="tm-card">
          <div class="tm-table-wrap">
            <table class="tm-table">
              <thead><tr><th>Invoice No</th><th>Type / Mode</th><th>Party &amp; GSTIN</th><th>Taxable</th><th>CGST</th><th>SGST</th><th>IGST</th><th>TCS</th><th>Grand Total</th><th>Status</th><th>Action</th></tr></thead>
              <tbody>
                @for (i of gstInvoices; track i.id) {
                  <tr>
                    <td><span class="tm-code">{{ i.invoiceNo }}</span></td><td>{{ i.invoiceType }} ({{ i.taxMode }})</td>
                    <td><strong>{{ i.partyName }}</strong><div style="font-size:10px;color:#64748b;">{{ i.partyGstin }}</div></td>
                    <td>{{ i.totalTaxable | number:'1.2-2' }}</td><td>{{ i.totalCgst | number:'1.2-2' }}</td><td>{{ i.totalSgst | number:'1.2-2' }}</td>
                    <td>{{ i.totalIgst | number:'1.2-2' }}</td><td>{{ i.tcsAmount | number:'1.2-2' }}</td>
                    <td><strong>{{ i.currency }} {{ i.grandTotal | number:'1.2-2' }}</strong></td>
                    <td><span class="tm-badge" [ngClass]="i.paymentStatus === 'Paid' ? 'success' : 'warning'">{{ i.paymentStatus }}</span></td>
                    <td style="display:flex; gap:4px;">
                      <button class="tm-btn tm-btn-outline" (click)="viewInv = i">Print</button>
                      @if (i.paymentStatus !== 'Paid') { <button class="tm-btn tm-btn-success" (click)="markPaid(i.id)">Pay</button> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      }

      <!-- 10. CYCLE COUNT & RETURNS -->
      @if (tab() === 'ops') {
        <div class="tm-grid-2">
          <div class="tm-card">
            <div class="tm-card-head"><h3>Cycle Count Reconciliation</h3></div>
            <table class="tm-table">
              <thead><tr><th>Code</th><th>Bin</th><th>Goods</th><th>Sys / Phy</th><th>Var</th><th>Status</th><th>Action</th></tr></thead>
              <tbody>
                @for (c of counts; track c.id) {
                  <tr>
                    <td><span class="tm-code">{{ c.countCode }}</span></td><td>{{ c.binName }}</td><td>{{ c.goodsDesc }}</td>
                    <td>{{ c.systemQty }} / {{ c.physicalQty }}</td><td>{{ c.variance }}</td>
                    <td><span class="tm-badge" [ngClass]="c.status === 'Reconciled' ? 'success' : 'info'">{{ c.status }}</span></td>
                    <td><button class="tm-btn tm-btn-success" [disabled]="c.status === 'Reconciled'" (click)="reconcile(c.id)">Reconcile</button></td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
          <div class="tm-card">
            <div class="tm-card-head"><h3>Customer Returns</h3></div>
            <table class="tm-table">
              <thead><tr><th>Return</th><th>Customer</th><th>Goods</th><th>Qty</th><th>Reason</th><th>Status</th></tr></thead>
              <tbody>
                @for (r of returns; track r.id) {
                  <tr><td><span class="tm-code">{{ r.returnCode }}</span></td><td>{{ r.customer }}</td><td>{{ r.goodsDesc }}</td><td>{{ r.totalQty }}</td><td>{{ r.reason }}</td><td><span class="tm-badge warning">{{ r.status }}</span></td></tr>
                }
              </tbody>
            </table>
          </div>
        </div>
      }

      <!-- 11. MASTERS & SETTLEMENT -->
      @if (tab() === 'masters') {
        <div class="tm-card" *ngIf="masters">
          <div class="tm-card-head"><h3>Goods Master SKUs, Suppliers &amp; Customers</h3></div>
          <table class="tm-table">
            <thead><tr><th>SKU</th><th>Description</th><th>Class</th><th>Temp Band</th><th>Shelf Life</th><th>Supplier</th><th>Price</th></tr></thead>
            <tbody>
              @for (g of masters.goods; track g.id) {
                <tr><td><span class="tm-code">{{ g.sku }}</span></td><td><strong>{{ g.goodsDesc }}</strong></td><td>{{ g.goodsClass }}</td><td>{{ g.storageTempBand }}</td><td>{{ g.shelfLifeDays }}d</td><td>{{ g.goodsSupplier }}</td><td>\${{ g.goodsPrice }}</td></tr>
              }
            </tbody>
          </table>
        </div>
        <app-gp-settlement />
      }

      <!-- SHARED MODALS / DRAWERS -->
      <app-gp-status-modal />
      <app-gp-audit-drawer />
      <app-gp-qr-modal />

      <!-- BILTY MODAL (FULL REAL-LIFE ERP CONSIGNMENT NOTE) -->
      @if (showBilty) {
        <div class="tm-modal-bg">
          <div class="tm-modal" style="max-width:780px;">
            <div class="tm-modal-head"><span>Generate Bilty / LR (Consignment Note — Full ERP)</span><button class="tm-btn tm-btn-outline" (click)="showBilty = false">Close</button></div>
            <div class="tm-modal-body tm-form-grid" style="grid-template-columns:repeat(3,1fr);">
              <div class="tm-field"><label>Direction</label><select class="tm-select" [(ngModel)]="biltyForm.direction"><option>Inbound</option><option>Outbound</option></select></div>
              <div class="tm-field"><label>Ref PO / ASN / DN</label><input class="tm-input" [(ngModel)]="biltyForm.refDocCode"></div>
              <div class="tm-field"><label>E-Way Bill No</label><input class="tm-input" [(ngModel)]="biltyForm.eWayBillNo" placeholder="EWB-24100..."></div>
              <div class="tm-field"><label>Consignor (Sender)</label><input class="tm-input" [(ngModel)]="biltyForm.consignor"></div>
              <div class="tm-field"><label>Consignor GSTIN</label><input class="tm-input" [(ngModel)]="biltyForm.consignorGstin" placeholder="27AAACS..."></div>
              <div class="tm-field"><label>From City / Hub</label><input class="tm-input" [(ngModel)]="biltyForm.fromCity"></div>
              <div class="tm-field"><label>Consignee (Receiver)</label><input class="tm-input" [(ngModel)]="biltyForm.consignee"></div>
              <div class="tm-field"><label>Consignee GSTIN</label><input class="tm-input" [(ngModel)]="biltyForm.consigneeGstin" placeholder="27AAACT..."></div>
              <div class="tm-field"><label>To City / Port</label><input class="tm-input" [(ngModel)]="biltyForm.toCity"></div>
              <div class="tm-field"><label>Transporter (GTA)</label><input class="tm-input" [(ngModel)]="biltyForm.transporter"></div>
              <div class="tm-field"><label>Vehicle No</label><input class="tm-input" [(ngModel)]="biltyForm.vehicleNo"></div>
              <div class="tm-field"><label>Driver Name</label><input class="tm-input" [(ngModel)]="biltyForm.driverName"></div>
              <div class="tm-field"><label>Driver Phone</label><input class="tm-input" [(ngModel)]="biltyForm.driverPhone" placeholder="+91 ..."></div>
              <div class="tm-field"><label>Driver License (DL)</label><input class="tm-input" [(ngModel)]="biltyForm.driverDl" placeholder="DL-MH15-..."></div>
              <div class="tm-field"><label>Goods Description</label><input class="tm-input" [(ngModel)]="biltyForm.goodsDesc"></div>
              <div class="tm-field"><label>Packages / Boxes</label><input class="tm-input" type="number" [(ngModel)]="biltyForm.packages"></div>
              <div class="tm-field"><label>Actual Weight (kg)</label><input class="tm-input" type="number" [(ngModel)]="biltyForm.actualWeightKg"></div>
              <div class="tm-field"><label>Charged Weight (kg)</label><input class="tm-input" type="number" [(ngModel)]="biltyForm.chargedWeightKg"></div>
              <div class="tm-field"><label>Declared Value (₹)</label><input class="tm-input" type="number" [(ngModel)]="biltyForm.declaredValue"></div>
              <div class="tm-field"><label>Freight Amount (₹)</label><input class="tm-input" type="number" [(ngModel)]="biltyForm.freightAmount"></div>
              <div class="tm-field"><label>Freight Basis</label><select class="tm-select" [(ngModel)]="biltyForm.freightBasis"><option>To Pay</option><option>Paid</option><option>TBB</option></select></div>
              <div class="tm-field"><label>Hamali / Loading (₹)</label><input class="tm-input" type="number" [(ngModel)]="biltyForm.hamaliCharges"></div>
              <div class="tm-field"><label>Toll &amp; Bilty Chg (₹)</label><input class="tm-input" type="number" [(ngModel)]="biltyForm.tollCharges"></div>
              <div class="tm-field"><label>Advance Paid (₹)</label><input class="tm-input" type="number" [(ngModel)]="biltyForm.advancePaid"></div>
            </div>
            <div style="display:flex; justify-content:space-between; align-items:center; padding:8px 14px; background:#f8fafc; border-top:1px solid #e2e8f0; font-size:12px;">
              <label style="display:flex; align-items:center; gap:6px; font-weight:600;"><input type="checkbox" [(ngModel)]="biltyForm.gstRcmApplicable"> 5% GST Reverse Charge (RCM)</label>
              <div><strong>Balance To Pay: ₹{{ (biltyForm.freightAmount + biltyForm.hamaliCharges + biltyForm.tollCharges - biltyForm.advancePaid) | number }}</strong></div>
            </div>
            <div class="tm-modal-foot"><button class="tm-btn tm-btn-amber" (click)="saveBilty()">Generate Bilty / LR</button></div>
          </div>
        </div>
      }

      <!-- WEIGHBRIDGE MODAL (FULL) -->
      @if (showWeigh) {
        <div class="tm-modal-bg">
          <div class="tm-modal" style="max-width:640px;">
            <div class="tm-modal-head"><span>Log Weighbridge Slip &amp; Gate Pass</span><button class="tm-btn tm-btn-outline" (click)="showWeigh = false">Close</button></div>
            <div class="tm-modal-body tm-form-grid">
              <div class="tm-field"><label>Direction</label><select class="tm-select" [(ngModel)]="weighForm.direction"><option>Inbound</option><option>Outbound</option></select></div>
              <div class="tm-field"><label>Bilty / LR No</label><input class="tm-input" [(ngModel)]="weighForm.biltyNo"></div>
              <div class="tm-field"><label>Vehicle No</label><input class="tm-input" [(ngModel)]="weighForm.vehicleNo"></div>
              <div class="tm-field"><label>Driver Name</label><input class="tm-input" [(ngModel)]="weighForm.driverName"></div>
              <div class="tm-field"><label>Weighbridge Bay</label><select class="tm-select" [(ngModel)]="weighForm.weighBay"><option>WB-01 (Main In-Gate)</option><option>WB-02 (Out-Gate Export)</option></select></div>
              <div class="tm-field"><label>Commodity / Boxes</label><input class="tm-input" [(ngModel)]="weighForm.commodity"></div>
              <div class="tm-field"><label>Gross Weight (kg)</label><input class="tm-input" type="number" [(ngModel)]="weighForm.grossWeightKg"></div>
              <div class="tm-field"><label>Tare Weight (kg)</label><input class="tm-input" type="number" [(ngModel)]="weighForm.tareWeightKg"></div>
              <div class="tm-field" style="grid-column:span 2;"><label>Seal / Inspection Remarks</label><input class="tm-input" [(ngModel)]="weighForm.remarks" placeholder="ANPR verified, seal checked"></div>
            </div>
            <div style="padding:8px 14px; background:#f0fdfa; border-top:1px solid #b2dcd8; font-size:13px; font-weight:700; color:#0f766e;">
              Calculated Net Weight: {{ (weighForm.grossWeightKg - weighForm.tareWeightKg) | number }} kg ({{ ((weighForm.grossWeightKg - weighForm.tareWeightKg) / 1000).toFixed(2) }} MT)
            </div>
            <div class="tm-modal-foot"><button class="tm-btn tm-btn-primary" (click)="saveWeigh()">Save Weighbridge Slip &amp; Gate Pass</button></div>
          </div>
        </div>
      }

      <!-- PRINT BILTY -->
      @if (viewBilty) {
        <div class="tm-modal-bg">
          <div class="tm-modal">
            <div class="tm-modal-head"><span>Bilty / Lorry Receipt — {{ viewBilty.biltyNo }}</span><button class="tm-btn tm-btn-outline" (click)="viewBilty = null">Close</button></div>
            <div class="tm-modal-body tm-form-grid">
              <div><strong>Transporter:</strong> {{ viewBilty.transporter }}</div><div><strong>E-Way Bill:</strong> {{ viewBilty.eWayBillNo }}</div>
              <div><strong>Consignor:</strong> {{ viewBilty.consignor }}</div><div><strong>Consignee:</strong> {{ viewBilty.consignee }}</div>
              <div><strong>Vehicle / Driver:</strong> {{ viewBilty.vehicleNo }} • {{ viewBilty.driverName }}</div><div><strong>Freight:</strong> \${{ viewBilty.freightAmount }} ({{ viewBilty.freightBasis }})</div>
            </div>
            <div class="tm-modal-foot"><button class="tm-btn tm-btn-primary" (click)="printPage()">Print LR</button></div>
          </div>
        </div>
      }

      <!-- PRINT GST INVOICE -->
      @if (viewInv) {
        <div class="tm-modal-bg">
          <div class="tm-modal">
            <div class="tm-modal-head"><span>{{ viewInv.invoiceType }} — {{ viewInv.invoiceNo }}</span><button class="tm-btn tm-btn-outline" (click)="viewInv = null">Close</button></div>
            <div class="tm-modal-body">
              <div><strong>{{ viewInv.supplierName }}</strong> • GSTIN: {{ viewInv.supplierGstin }} • PAN: {{ viewInv.supplierPan }}</div>
              <div style="margin:6px 0;"><strong>Bill To:</strong> {{ viewInv.partyName }} ({{ viewInv.partyGstin }})</div>
              <table class="tm-table">
                <thead><tr><th>Description</th><th>HSN/SAC</th><th>Qty</th><th>Rate</th><th>Taxable</th><th>GST%</th><th>Total</th></tr></thead>
                <tbody>
                  @for (l of viewInv.lines; track l.description) {
                    <tr><td>{{ l.description }}</td><td>{{ l.hsnSac }}</td><td>{{ l.qty }}</td><td>{{ l.rate }}</td><td>{{ l.taxableValue }}</td><td>{{ l.gstRatePct }}%</td><td><strong>{{ l.lineTotal }}</strong></td></tr>
                  }
                </tbody>
              </table>
              <div style="text-align:right; margin-top:10px; font-weight:700;">
                Taxable: {{ viewInv.totalTaxable }} • CGST: {{ viewInv.totalCgst }} • SGST: {{ viewInv.totalSgst }} • IGST: {{ viewInv.totalIgst }} • TCS: {{ viewInv.tcsAmount }} • Grand Total: {{ viewInv.currency }} {{ viewInv.grandTotal }}
              </div>
            </div>
            <div class="tm-modal-foot"><button class="tm-btn tm-btn-primary" (click)="printPage()">Print / Save PDF</button></div>
          </div>
        </div>
      }

      <!-- CREATE GST INVOICE MODAL (FULL) -->
      @if (showGstCreate) {
        <div class="tm-modal-bg">
          <div class="tm-modal" style="max-width:740px;">
            <div class="tm-modal-head"><span>Create GST / Export Tax Invoice (Full ERP)</span><button class="tm-btn tm-btn-outline" (click)="showGstCreate = false">Close</button></div>
            <div class="tm-modal-body tm-form-grid" style="grid-template-columns:repeat(3,1fr);">
              <div class="tm-field"><label>Invoice Type</label><select class="tm-select" [(ngModel)]="gstForm.invoiceType"><option>Intra-State Tax Invoice</option><option>Inter-State Tax Invoice</option><option>Export Invoice (LUT)</option><option>Cold Storage Service Bill</option><option>CFS Handling &amp; Stuffing Bill</option></select></div>
              <div class="tm-field"><label>Tax Mode</label><select class="tm-select" [(ngModel)]="gstForm.taxMode"><option value="INTRA">INTRA (CGST+SGST)</option><option value="INTER">INTER (IGST)</option><option value="EXPORT">EXPORT (0% LUT)</option></select></div>
              <div class="tm-field"><label>Currency</label><select class="tm-select" [(ngModel)]="gstForm.currency"><option>INR</option><option>USD</option><option>EUR</option></select></div>
              <div class="tm-field"><label>Party / Customer Name</label><input class="tm-input" [(ngModel)]="gstForm.partyName"></div>
              <div class="tm-field"><label>Party GSTIN / Tax ID</label><input class="tm-input" [(ngModel)]="gstForm.partyGstin"></div>
              <div class="tm-field"><label>Place of Supply / State</label><input class="tm-input" [(ngModel)]="gstForm.placeOfSupply"></div>
              <div class="tm-field"><label>Ref DN / Booking / SB</label><input class="tm-input" [(ngModel)]="gstForm.refDocCode"></div>
              <div class="tm-field"><label>LUT / Bond No (Export)</label><input class="tm-input" [(ngModel)]="gstForm.lutNo"></div>
              <div class="tm-field"><label>Payment Terms / Due</label><select class="tm-select" [(ngModel)]="gstForm.paymentTerms"><option>Net 15 Days</option><option>Net 30 Days</option><option>Immediate</option><option>Against B/L (LC)</option></select></div>
              <div class="tm-field"><label>Cold Storage Rent</label><input class="tm-input" type="number" [(ngModel)]="gstForm.coldStorageCharge"></div>
              <div class="tm-field"><label>Handling / Stuffing Fee</label><input class="tm-input" type="number" [(ngModel)]="gstForm.handlingCharge"></div>
              <div class="tm-field"><label>Lab / QC Testing Fee</label><input class="tm-input" type="number" [(ngModel)]="gstForm.labQcCharge"></div>
              <div class="tm-field"><label>Freight / Reefer Charge</label><input class="tm-input" type="number" [(ngModel)]="gstForm.freightCharge"></div>
              <div class="tm-field"><label>Transit Insurance</label><input class="tm-input" type="number" [(ngModel)]="gstForm.insuranceCharge"></div>
              <div class="tm-field"><label>TCS %</label><input class="tm-input" type="number" step="0.1" [(ngModel)]="gstForm.tcsPct"></div>
            </div>
            <div style="padding:8px 14px; background:#f8fafc; border-top:1px solid #e2e8f0; display:flex; justify-content:space-between; font-size:12px;">
              <label style="display:flex; align-items:center; gap:6px; font-weight:600;"><input type="checkbox" [(ngModel)]="gstForm.reverseCharge"> Reverse Charge Applicable (RCM)</label>
              <strong>Pre-Tax Total: {{ gstForm.currency }} {{ (gstForm.coldStorageCharge + gstForm.handlingCharge + gstForm.labQcCharge + gstForm.freightCharge + gstForm.insuranceCharge) | number }}</strong>
            </div>
            <div class="tm-modal-foot"><button class="tm-btn tm-btn-primary" (click)="saveGst()">Generate GST Invoice</button></div>
          </div>
        </div>
      }
    </div>
  `,
})
export class WarehouseColdChainComponent implements OnInit {
  private http = inject(HttpClient);
  readonly store = inject(GpStoreService);
  private api = 'http://localhost:5000/api/trident';

  readonly tab = signal<WmsTab>('rooms');
  inSub: 'grn' | 'bilty' | 'weigh' | 'sync' | 'asn' = 'grn';
  onlyEmpty = false;
  stockQuery = '';
  locQuery = '';
  banner = '';

  rooms: any[] = [];
  flow: any[] = [];
  bilties: any[] = [];
  weighSlips: any[] = [];
  stickers: any[] = [];
  asns: any[] = [];
  dns: any[] = [];
  stocks: any[] = [];
  bins: any[] = [];
  counts: any[] = [];
  returns: any[] = [];
  masters: any = null;
  vision: any = null;
  featuredTask: any = null;
  gstInvoices: any[] = [];
  foundLocs: any[] = [];

  showBilty = false;
  showWeigh = false;
  showGstCreate = false;
  viewBilty: any = null;
  viewInv: any = null;

  biltyForm = { direction: 'Inbound', refDocCode: 'ASN2026122804', eWayBillNo: 'EWB-24100994120', consignor: 'Kaveri Agro Produce', consignorGstin: '27AAACK4412L1Z4', consignee: 'Trident Cold Store C-02', consigneeGstin: '27AAACT9912K1Z1', transporter: 'Bharat Cold Carriers', vehicleNo: 'MH13KL9012', driverName: 'Vikram Kale', driverPhone: '+91 98220 44120', driverDl: 'DL-MH13-2019-8812', goodsDesc: 'Pomegranates (Bhagwa)', packages: 90, actualWeightKg: 450, chargedWeightKg: 500, declaredValue: 99000, freightAmount: 9500, hamaliCharges: 1200, tollCharges: 850, advancePaid: 3000, gstRcmApplicable: true, freightBasis: 'To Pay', fromCity: 'Solapur', toCity: 'JNPA CFS' };
  weighForm = { biltyNo: 'LR-IN-2026-002', vehicleNo: 'MH12AB1234', driverName: 'Rajesh Verma', weighBay: 'WB-01 (Main In-Gate)', commodity: 'Nagpur Mandarin Oranges (80 Boxes)', direction: 'Inbound', grossWeightKg: 13800, tareWeightKg: 12950, remarks: 'ANPR verified, seal checked' };
  gstForm = { invoiceType: 'Cold Storage Service Bill', taxMode: 'INTRA', currency: 'INR', partyName: 'Sahyadri Farms', partyGstin: '27AAACS9988K1Z2', placeOfSupply: 'Maharashtra (27)', refDocCode: 'DN2026122801', lutNo: 'AD270326001234X', paymentTerms: 'Net 15 Days', reverseCharge: false, coldStorageCharge: 12000, handlingCharge: 4500, labQcCharge: 3200, freightCharge: 0, insuranceCharge: 0, tcsPct: 0, lines: [{ description: 'Cold Storage Rent (C-01)', hsnSac: '996721', qty: 20, unit: 'Pallet-Day', rate: 650, discountPct: 0, gstRatePct: 18, cessRatePct: 0 }] };

  readonly totalNetMt = computed(() => this.store.batches().reduce((s, b) => s + b.netMt, 0));

  get visibleBins(): any[] { return this.onlyEmpty ? this.bins.filter(b => b.emptyLabel) : this.bins; }
  get filteredStocks(): any[] {
    const q = this.stockQuery.trim().toLowerCase();
    return this.stocks.filter(s => !q || [s.palletId, s.goodsDesc, s.batchNo, s.binName, s.roomCode].some(v => String(v || '').toLowerCase().includes(q)));
  }

  private readonly route = inject(ActivatedRoute);

  ngOnInit(): void {
    this.route.queryParams.subscribe((params) => {
      const t = params['tab'] as WmsTab | undefined;
      if (t) this.tab.set(t);
    });
    this.loadAll();
  }

  loadAll(): void {
    this.http.get<any[]>(`${this.api}/cold-chain/rooms`).subscribe(r => (this.rooms = r));
    this.http.get<any[]>(`${this.api}/cold-chain/flow`).subscribe(f => (this.flow = f));
    this.http.get<any[]>(`${this.api}/erp/bilty`).subscribe(b => (this.bilties = b));
    this.http.get<any[]>(`${this.api}/erp/bilty/weighbridge`).subscribe(w => (this.weighSlips = w));
    this.http.get<any[]>(`${this.api}/erp/gate-stickers`).subscribe(s => (this.stickers = s));
    this.http.get<any[]>(`${this.api}/wms/asn`).subscribe(a => (this.asns = a));
    this.http.get<any[]>(`${this.api}/wms/dn`).subscribe(d => (this.dns = d));
    this.http.get<any[]>(`${this.api}/wms/stock`).subscribe(s => (this.stocks = s));
    this.http.get<any[]>(`${this.api}/wms/bins`).subscribe(b => (this.bins = b));
    this.http.get<any[]>(`${this.api}/wms/cycle-counts`).subscribe(c => (this.counts = c));
    this.http.get<any[]>(`${this.api}/wms/returns`).subscribe(r => (this.returns = r));
    this.http.get(`${this.api}/wms/masters`).subscribe(m => (this.masters = m));
    this.http.get<any>(`${this.api}/vision-ai/overview`).subscribe(v => {
      this.vision = v;
      this.featuredTask = v.tasks?.find((t: any) => t.palletId === 'TRD78432') || v.tasks?.[0];
    });
    this.http.get<any[]>(`${this.api}/erp/gst-invoices`).subscribe(i => (this.gstInvoices = i));
    this.searchLoc();
  }

  growName(id: string): string { return this.store.getGrower(id)?.name || id; }
  badge(status: string): string { return statusBadgeClass(status); }
  searchLoc(): void { this.http.get<any[]>(`${this.api}/erp/search-inventory?query=${encodeURIComponent(this.locQuery)}`).subscribe(r => (this.foundLocs = r)); }
  advanceAsn(id: number): void { this.http.post(`${this.api}/wms/asn/${id}/advance`, {}).subscribe(() => this.loadAll()); }
  advanceDn(id: number): void { this.http.post(`${this.api}/wms/dn/${id}/advance`, {}).subscribe(() => this.loadAll()); }
  advanceTask(id: number): void { this.http.post(`${this.api}/vision-ai/tasks/${id}/advance`, {}).subscribe(() => this.loadAll()); }
  reconcile(id: number): void { this.http.post(`${this.api}/wms/cycle-counts/${id}/reconcile`, {}).subscribe(() => this.loadAll()); }
  saveBilty(): void { this.http.post<any>(`${this.api}/erp/bilty`, this.biltyForm).subscribe(b => { this.showBilty = false; this.banner = `Bilty / LR ${b.biltyNo} generated!`; this.inSub = 'bilty'; this.loadAll(); }); }
  saveWeigh(): void { this.http.post<any>(`${this.api}/erp/bilty/weighbridge`, this.weighForm).subscribe(w => { this.showWeigh = false; this.banner = `Weighbridge ${w.slipNo} / Gate Pass ${w.gatePassNo} saved!`; this.inSub = 'weigh'; this.loadAll(); }); }
  saveGst(): void { this.http.post<any>(`${this.api}/erp/gst-invoices`, this.gstForm).subscribe(inv => { this.showGstCreate = false; this.viewInv = inv; this.loadAll(); }); }
  markPaid(id: number): void { this.http.post(`${this.api}/erp/gst-invoices/${id}/mark-paid`, {}).subscribe(() => this.loadAll()); }
  exportStockCsv(): void {
    const csv = ['Pallet,Product,Batch,Room,Bin,Expiry,Onhand,CanOrder,Ordered,Pick,Hold,Damage', ...this.filteredStocks.map(s => `${s.palletId},"${s.goodsDesc}",${s.batchNo},${s.roomCode},${s.binName},${s.expiryDate},${s.onhandStock},${s.canOrderStock},${s.orderedStock},${s.pickStock},${s.holdStock},${s.damageStock}`)].join('\n');
    const a = document.createElement('a'); a.href = URL.createObjectURL(new Blob([csv], { type: 'text/csv' })); a.download = 'trident-wms-fefo-stock.csv'; a.click();
  }
  printPage(): void { window.print(); }
}
