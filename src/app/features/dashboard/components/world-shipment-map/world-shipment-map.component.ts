import { ChangeDetectionStrategy, Component, input } from '@angular/core';

@Component({
  selector: 'app-world-shipment-map',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="map-visual" aria-label="Global shipment routes map">
      <svg viewBox="0 0 360 120" fill="none" class="map-svg" aria-hidden="true">
        <rect width="360" height="120" fill="#f5f3ff" />
        <!-- Subtle grid -->
        <g stroke="#e9d5ff" stroke-width="0.6" stroke-dasharray="3 4">
          <line x1="0" y1="30" x2="360" y2="30" />
          <line x1="0" y1="60" x2="360" y2="60" />
          <line x1="0" y1="90" x2="360" y2="90" />
          <line x1="90" y1="0" x2="90" y2="120" />
          <line x1="180" y1="0" x2="180" y2="120" />
          <line x1="270" y1="0" x2="270" y2="120" />
        </g>
        <!-- Simplified stylized continents -->
        <g fill="#ddd6fe">
          <!-- North America -->
          <path d="M26 24 L78 20 L92 36 L78 52 L60 54 L46 66 L38 52 L28 40 Z" />
          <!-- South America -->
          <path d="M68 68 L90 72 L96 88 L82 108 L70 96 L64 80 Z" />
          <!-- Europe -->
          <path d="M156 22 L192 18 L202 32 L188 42 L162 40 Z" />
          <!-- Africa -->
          <path d="M158 48 L194 46 L208 66 L194 98 L174 98 L160 72 Z" />
          <!-- Asia -->
          <path d="M204 20 L282 18 L302 38 L292 60 L256 64 L228 56 L208 42 Z" />
          <!-- Australia -->
          <path d="M276 76 L312 74 L322 92 L298 100 L278 90 Z" />
        </g>
        <!-- Shipment Arcs from India/Asia Hub -->
        <g stroke="#7c3aed" stroke-width="1.5" stroke-dasharray="3 3" opacity="0.85">
          <path d="M236 52 Q204 20 176 30" />
          <path d="M236 52 Q150 6 70 36" />
          <path d="M236 52 Q278 44 294 82" />
          <path d="M236 52 Q212 66 184 72" />
          <path d="M176 30 Q128 32 82 80" />
        </g>
        <!-- Origin & Destination Hubs -->
        <g>
          <circle cx="236" cy="52" r="5" fill="#7c3aed" opacity="0.25" />
          <circle cx="236" cy="52" r="3" fill="#6d28d9" />
          <circle cx="176" cy="30" r="2.6" fill="#2563eb" />
          <circle cx="70" cy="36" r="2.6" fill="#2563eb" />
          <circle cx="294" cy="82" r="2.6" fill="#0d9488" />
          <circle cx="184" cy="72" r="2.6" fill="#0d9488" />
          <circle cx="82" cy="80" r="2.6" fill="#2563eb" />
        </g>
      </svg>

      @if (bars().length > 0) {
        <div class="activity-bars" aria-hidden="true">
          @for (h of bars(); track $index) {
            <span class="bar" [style.height.%]="h"></span>
          }
        </div>
      }
    </div>
  `,
  styles: `
    .map-visual {
      position: relative;
      width: 100%;
      height: 128px;
      border-radius: 8px;
      overflow: hidden;
      background: #f5f3ff;
      border: 1px solid #ede9fe;
    }

    .map-svg {
      display: block;
      width: 100%;
      height: 100%;
    }

    .activity-bars {
      position: absolute;
      right: 8px;
      bottom: 8px;
      height: 30px;
      display: flex;
      align-items: flex-end;
      gap: 3px;
      padding: 4px 6px;
      border-radius: 6px;
      background: rgba(255, 255, 255, 0.88);
      border: 1px solid #e9d5ff;
    }

    .bar {
      width: 4px;
      border-radius: 2px 2px 0 0;
      background: #7c3aed;
      min-height: 4px;
    }
  `,
})
export class WorldShipmentMapComponent {
  readonly bars = input<readonly number[]>([]);
}
