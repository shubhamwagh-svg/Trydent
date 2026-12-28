import { Component, OnInit } from '@angular/core';
import { TridentApiService } from '../../services/trident-api.service';

@Component({
  selector: 'app-wms-stock',
  template: `
    <div class="page-header-row">
      <div>
        <h2 class="page-title">Inventory &amp; FEFO Stock Control</h2>
        <p class="page-subtitle">Sorted by First-Expired, First-Out (FEFO) • Full GreaterWMS stock bucket visibility (On Hand, Available, Ordered, Pick, Hold, Damage)</p>
      </div>
      <div style="display:flex; gap:8px;">
        <input class="t-input" style="width:240px;" [(ngModel)]="search" (input)="filter()" placeholder="Search product, pallet, batch, bin...">
        <button class="t-btn t-btn-success t-btn-sm" (click)="exportCsv()"><i class="fa-solid fa-file-excel"></i> Export CSV</button>
      </div>
    </div>

    <div class="panel-card">
      <div class="table-wrap">
        <table class="t-table">
          <thead>
            <tr>
              <th>Pallet</th><th>Product</th><th>Batch</th><th>Room / Bin</th><th>FEFO Expiry</th>
              <th>On Hand</th><th>Can Order</th><th>Ordered</th><th>Pick</th><th>Picked</th><th>Hold</th><th>Damage</th>
            </tr>
          </thead>
          <tbody>
            <tr *ngFor="let s of filtered">
              <td><code class="code-pill">{{ s.palletId }}</code></td>
              <td><strong>{{ s.goodsDesc }}</strong><div style="font-size:10px;color:#64748b;">{{ s.goodsCode }}</div></td>
              <td>{{ s.batchNo }}</td>
              <td><span class="t-badge info">{{ s.roomCode }}</span> {{ s.binName }}</td>
              <td>
                <span class="t-badge" [ngClass]="daysUntil(s.expiryDate) <= 10 ? 'danger' : (daysUntil(s.expiryDate) <= 30 ? 'warning' : 'success')">
                  {{ s.expiryDate | date:'mediumDate' }} ({{ daysUntil(s.expiryDate) }}d)
                </span>
              </td>
              <td><strong>{{ s.onhandStock }}</strong></td>
              <td style="color:#059669;font-weight:700;">{{ s.canOrderStock }}</td>
              <td>{{ s.orderedStock }}</td>
              <td>{{ s.pickStock }}</td>
              <td>{{ s.pickedStock }}</td>
              <td><span [style.color]="s.holdStock > 0 ? '#d97706' : '#94a3b8'" style="font-weight:700;">{{ s.holdStock }}</span></td>
              <td><span [style.color]="s.damageStock > 0 ? '#dc2626' : '#94a3b8'" style="font-weight:700;">{{ s.damageStock }}</span></td>
            </tr>
          </tbody>
        </table>
      </div>
    </div>
  `
})
export class WmsStockComponent implements OnInit {
  stocks: any[] = [];
  filtered: any[] = [];
  search = '';

  constructor(private api: TridentApiService) {}
  ngOnInit(): void {
    this.api.getStock().subscribe(res => {
      this.stocks = res;
      this.filtered = res;
    });
  }
  filter(): void {
    const q = this.search.toLowerCase().trim();
    this.filtered = this.stocks.filter(s =>
      !q || [s.palletId, s.goodsDesc, s.goodsCode, s.batchNo, s.binName, s.roomCode].some(v => (v || '').toLowerCase().includes(q))
    );
  }
  daysUntil(d: string): number {
    return Math.ceil((new Date(d).getTime() - Date.now()) / (1000 * 60 * 60 * 24));
  }
  exportCsv(): void {
    const header = 'PalletId,GoodsCode,GoodsDesc,BatchNo,RoomCode,BinName,ExpiryDate,Onhand,CanOrder,Ordered,Pick,Picked,Hold,Damage\n';
    const rows = this.filtered.map(s => `${s.palletId},${s.goodsCode},"${s.goodsDesc}",${s.batchNo},${s.roomCode},${s.binName},${s.expiryDate},${s.onhandStock},${s.canOrderStock},${s.orderedStock},${s.pickStock},${s.pickedStock},${s.holdStock},${s.damageStock}`).join('\n');
    const blob = new Blob([header + rows], { type: 'text/csv;charset=utf-8;' });
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = 'trident-one-fefo-inventory.csv';
    a.click();
  }
}
