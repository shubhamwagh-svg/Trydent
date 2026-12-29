import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { WorldShipmentMapComponent } from '../world-shipment-map/world-shipment-map.component';

@Component({
  selector: 'app-module-visual',
  standalone: true,
  imports: [WorldShipmentMapComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styles: `
    .vis-panel {
      position: relative;
      width: 100%;
      height: 128px;
      border-radius: 10px;
      overflow: hidden;
      border: 1px solid #e2ebe6;
      background:
        radial-gradient(circle at 90% 10%, var(--vis-glow, rgba(16, 185, 129, 0.14)), transparent 55%),
        linear-gradient(135deg, #f8faf9 0%, #f1f6f4 100%);
      padding: 12px;
      display: flex;
      flex-direction: column;
      justify-content: space-between;
      font-variant-numeric: tabular-nums;
    }

    .vis-top {
      display: flex;
      align-items: center;
      justify-content: space-between;
      gap: 8px;
    }

    .vis-tag {
      font-size: 10px;
      font-weight: 700;
      letter-spacing: 0.05em;
      text-transform: uppercase;
      color: var(--vis-accent, #059669);
    }

    .vis-chip {
      display: inline-flex;
      align-items: center;
      gap: 5px;
      padding: 2px 7px;
      border-radius: 999px;
      background: rgba(255, 255, 255, 0.85);
      border: 1px solid #dce6e1;
      font-size: 10px;
      font-weight: 600;
      color: #334e48;
    }

    .dot {
      width: 6px;
      height: 6px;
      border-radius: 50%;
      background: var(--vis-accent, #059669);
    }

    /* Segmented crop bars */
    .crop-bars {
      display: flex;
      flex-direction: column;
      gap: 7px;
    }
    .cb-row {
      display: grid;
      grid-template-columns: 62px 1fr 28px;
      align-items: center;
      gap: 8px;
      font-size: 10.5px;
      color: #435c56;
    }
    .cb-track { height: 6px; background: #e2eae6; border-radius: 999px; overflow: hidden; }
    .cb-fill { height: 100%; border-radius: 999px; background: linear-gradient(90deg, #059669, #34d399); }
    .cb-val { text-align: right; font-weight: 600; color: #0c221e; }

    /* Column bar chart */
    .col-chart {
      display: flex;
      align-items: flex-end;
      gap: 6px;
      height: 68px;
      padding-top: 6px;
    }
    .col-bar {
      flex: 1;
      border-radius: 4px 4px 2px 2px;
      background: linear-gradient(180deg, var(--vis-accent, #0284c7) 0%, rgba(2, 132, 199, 0.32) 100%);
      min-height: 10px;
    }

    /* Smooth SVG area chart */
    .wave-svg { width: 100%; height: 68px; display: block; }

    /* Quality radial ring */
    .ring-layout {
      display: flex;
      align-items: center;
      gap: 14px;
      height: 74px;
    }
    .ring-meta {
      display: flex;
      flex-direction: column;
      gap: 5px;
      font-size: 11px;
      color: #435c56;
      strong { color: #0c221e; }
    }

    /* Cold chain temperature range */
    .temp-range {
      display: flex;
      flex-direction: column;
      gap: 6px;
    }
    .temp-band {
      position: relative;
      height: 16px;
      border-radius: 999px;
      background: linear-gradient(90deg, #bae6fd 0%, #6ee7b7 35%, #6ee7b7 70%, #fde68a 100%);
    }
    .temp-marker {
      position: absolute;
      top: -3px;
      left: 52%;
      width: 6px;
      height: 22px;
      border-radius: 3px;
      background: #0b2622;
      box-shadow: 0 0 0 2px #fff;
    }
    .temp-scale {
      display: flex;
      justify-content: space-between;
      font-size: 10px;
      color: #647c76;
    }

    /* Yard bay slot matrix */
    .yard-grid {
      display: grid;
      grid-template-columns: repeat(10, 1fr);
      gap: 4px;
      height: 68px;
      align-content: center;
    }
    .slot {
      height: 14px;
      border-radius: 3px;
      background: #e1eae6;
      &.is-full { background: #0284c7; }
      &.is-reefer { background: #059669; }
      &.is-hold { background: #f59e0b; }
    }

    /* Route progress timeline */
    .route-track {
      display: flex;
      flex-direction: column;
      gap: 10px;
      justify-content: center;
      height: 70px;
    }
    .route-line {
      position: relative;
      display: flex;
      justify-content: space-between;
      align-items: center;
      &::before {
        content: '';
        position: absolute;
        left: 8px;
        right: 8px;
        top: 50%;
        height: 2px;
        background: #cbd8d2;
        transform: translateY(-50%);
      }
      &::after {
        content: '';
        position: absolute;
        left: 8px;
        width: 68%;
        top: 50%;
        height: 2px;
        background: #059669;
        transform: translateY(-50%);
      }
    }
    .node {
      position: relative;
      z-index: 1;
      width: 12px;
      height: 12px;
      border-radius: 50%;
      background: #fff;
      border: 2.5px solid #cbd8d2;
      &.is-done { background: #059669; border-color: #059669; }
      &.is-active { background: #fff; border-color: #059669; box-shadow: 0 0 0 3px rgba(16, 185, 129, 0.25); }
    }
    .route-labels {
      display: flex;
      justify-content: space-between;
      font-size: 10.5px;
      font-weight: 600;
      color: #435c56;
    }
  `,
  template: `
    @switch (moduleId()) {
      @case ('commercial') {
        <app-world-shipment-map [bars]="shipmentBars()" />
      }
      @case ('grower-procurement') {
        <div class="vis-panel" style="--vis-accent:#059669;--vis-glow:rgba(16,185,129,0.16);">
          <div class="vis-top">
            <span class="vis-tag">Crop Intake Mix</span>
            <span class="vis-chip"><span class="dot"></span>APEDA Ready</span>
          </div>
          <div class="crop-bars">
            <div class="cb-row"><span>Grapes</span><div class="cb-track"><div class="cb-fill" style="width:82%"></div></div><span class="cb-val">30T</span></div>
            <div class="cb-row"><span>Pom.</span><div class="cb-track"><div class="cb-fill" style="width:54%"></div></div><span class="cb-val">19T</span></div>
            <div class="cb-row"><span>Banana</span><div class="cb-track"><div class="cb-fill" style="width:36%"></div></div><span class="cb-val">12T</span></div>
          </div>
        </div>
      }
      @case ('gate-appointments') {
        <div class="vis-panel" style="--vis-accent:#0284c7;--vis-glow:rgba(2,132,199,0.15);">
          <div class="vis-top">
            <span class="vis-tag">Hourly Gate Flow</span>
            <span class="vis-chip"><span class="dot"></span>28m Avg</span>
          </div>
          <div class="col-chart" aria-hidden="true">
            <div class="col-bar" style="height:42%"></div>
            <div class="col-bar" style="height:68%"></div>
            <div class="col-bar" style="height:88%"></div>
            <div class="col-bar" style="height:72%"></div>
            <div class="col-bar" style="height:95%"></div>
            <div class="col-bar" style="height:60%"></div>
            <div class="col-bar" style="height:78%"></div>
            <div class="col-bar" style="height:52%"></div>
          </div>
        </div>
      }
      @case ('processing-packhouse') {
        <div class="vis-panel" style="--vis-accent:#10b981;--vis-glow:rgba(16,185,129,0.16);">
          <div class="vis-top">
            <span class="vis-tag">Line Output Curve</span>
            <span class="vis-chip"><span class="dot"></span>4 Lines Active</span>
          </div>
          <svg viewBox="0 0 240 68" preserveAspectRatio="none" class="wave-svg" aria-hidden="true">
            <defs>
              <linearGradient id="pk-grad" x1="0" y1="0" x2="0" y2="1">
                <stop offset="0%" stop-color="#10b981" stop-opacity="0.28"/>
                <stop offset="100%" stop-color="#10b981" stop-opacity="0.02"/>
              </linearGradient>
            </defs>
            <path d="M0 54 L34 44 L68 48 L102 32 L136 36 L170 20 L204 24 L240 12 L240 68 L0 68 Z" fill="url(#pk-grad)"/>
            <path d="M0 54 L34 44 L68 48 L102 32 L136 36 L170 20 L204 24 L240 12" fill="none" stroke="#059669" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"/>
            <circle cx="240" cy="12" r="3.5" fill="#059669"/>
          </svg>
        </div>
      }
      @case ('quality-lab') {
        <div class="vis-panel" style="--vis-accent:#6366f1;--vis-glow:rgba(99,102,241,0.14);">
          <div class="vis-top">
            <span class="vis-tag">Compliance Score</span>
            <span class="vis-chip"><span class="dot"></span>EU MRL</span>
          </div>
          <div class="ring-layout">
            <svg width="68" height="68" viewBox="0 0 36 36" aria-hidden="true">
              <circle cx="18" cy="18" r="14.5" fill="none" stroke="#e2e6f5" stroke-width="4"/>
              <circle cx="18" cy="18" r="14.5" fill="none" stroke="#6366f1" stroke-width="4" stroke-dasharray="87.5 100" stroke-linecap="round" transform="rotate(-90 18 18)"/>
              <text x="18" y="21" text-anchor="middle" font-size="8.2" font-weight="700" fill="#0c221e">96%</text>
            </svg>
            <div class="ring-meta">
              <span>Passed: <strong>48 lots</strong></span>
              <span>On Hold: <strong style="color:#e11d48;">2 lots</strong></span>
              <span>Pending: <strong>4 labs</strong></span>
            </div>
          </div>
        </div>
      }
      @case ('warehouse-cold-chain') {
        <div class="vis-panel" style="--vis-accent:#0d9488;--vis-glow:rgba(13,148,136,0.15);">
          <div class="vis-top">
            <span class="vis-tag">Chamber Stability</span>
            <span class="vis-chip"><span class="dot"></span>Optimal</span>
          </div>
          <div class="temp-range">
            <div style="display:flex;justify-content:space-between;font-size:11px;color:#435c56;">
              <span>Target: <strong>2.0°C – 4.0°C</strong></span>
              <span style="color:#059669;font-weight:700;">3.2°C</span>
            </div>
            <div class="temp-band"><span class="temp-marker"></span></div>
            <div class="temp-scale"><span>0°C</span><span>2°C</span><span>4°C</span><span>6°C</span></div>
          </div>
        </div>
      }
      @case ('cfs-yard') {
        <div class="vis-panel" style="--vis-accent:#0284c7;--vis-glow:rgba(2,132,199,0.14);">
          <div class="vis-top">
            <span class="vis-tag">Yard Block Matrix</span>
            <span class="vis-chip"><span class="dot"></span>78% Full</span>
          </div>
          <div class="yard-grid" aria-hidden="true">
            @for (s of yardSlots; track $index) {
              <span class="slot" [class.is-full]="s === 1" [class.is-reefer]="s === 2" [class.is-hold]="s === 3"></span>
            }
          </div>
        </div>
      }
      @case ('transportation') {
        <div class="vis-panel" style="--vis-accent:#059669;--vis-glow:rgba(5,150,105,0.14);">
          <div class="vis-top">
            <span class="vis-tag">Active Corridor</span>
            <span class="vis-chip"><span class="dot"></span>In Transit</span>
          </div>
          <div class="route-track">
            <div class="route-line">
              <span class="node is-done"></span>
              <span class="node is-done"></span>
              <span class="node is-active"></span>
              <span class="node"></span>
            </div>
            <div class="route-labels">
              <span>Farm</span>
              <span>Hub</span>
              <span>Highway</span>
              <span>JNPT</span>
            </div>
          </div>
        </div>
      }
    }
  `,
})
export class ModuleVisualComponent {
  readonly moduleId = input.required<string>();
  readonly shipmentBars = input<readonly number[]>([]);

  readonly yardSlots = [
    2, 2, 1, 1, 1, 2, 1, 1, 0, 0,
    1, 2, 2, 1, 3, 1, 1, 2, 1, 0,
    1, 1, 1, 2, 1, 1, 2, 0, 0, 0,
  ];
}
