import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';

@Component({
  selector: 'app-sparkline',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <svg
      class="sparkline-svg"
      [attr.viewBox]="'0 0 ' + width() + ' ' + height()"
      preserveAspectRatio="none"
      aria-hidden="true"
    >
      <defs>
        <linearGradient [attr.id]="gradientId()" x1="0" y1="0" x2="0" y2="1">
          <stop offset="0%" [attr.stop-color]="color()" stop-opacity="0.22" />
          <stop offset="100%" [attr.stop-color]="color()" stop-opacity="0.01" />
        </linearGradient>
      </defs>
      <path [attr.d]="areaPath()" [attr.fill]="'url(#' + gradientId() + ')'" />
      <path
        [attr.d]="linePath()"
        fill="none"
        [attr.stroke]="color()"
        stroke-width="1.8"
        stroke-linecap="round"
        stroke-linejoin="round"
      />
      @if (lastPoint(); as pt) {
        <circle [attr.cx]="pt.x" [attr.cy]="pt.y" r="2.4" [attr.fill]="color()" />
      }
    </svg>
  `,
  styles: `
    :host {
      display: block;
      width: 100%;
      line-height: 0;
    }

    .sparkline-svg {
      display: block;
      width: 100%;
      height: 100%;
      overflow: visible;
    }
  `,
})
export class SparklineComponent {
  readonly data = input.required<readonly number[]>();
  readonly color = input<string>('#2563eb');
  readonly id = input.required<string>();
  readonly width = input<number>(120);
  readonly height = input<number>(32);

  readonly gradientId = computed(() => `sp-grad-${this.id()}`);

  private readonly coords = computed(() => {
    const values = this.data();
    const w = this.width();
    const h = this.height();
    const padY = 4;
    if (values.length === 0) {
      return [];
    }
    const min = Math.min(...values);
    const max = Math.max(...values);
    const range = max - min || 1;
    const step = values.length > 1 ? w / (values.length - 1) : 0;

    return values.map((val, i) => ({
      x: Number((i * step).toFixed(2)),
      y: Number((h - padY - ((val - min) / range) * (h - padY * 2)).toFixed(2)),
    }));
  });

  readonly linePath = computed(() => {
    const pts = this.coords();
    if (pts.length === 0) {
      return '';
    }
    return pts.map((p, i) => `${i === 0 ? 'M' : 'L'} ${p.x} ${p.y}`).join(' ');
  });

  readonly areaPath = computed(() => {
    const pts = this.coords();
    if (pts.length === 0) {
      return '';
    }
    const h = this.height();
    const first = pts[0];
    const last = pts[pts.length - 1];
    return `${this.linePath()} L ${last.x} ${h} L ${first.x} ${h} Z`;
  });

  readonly lastPoint = computed(() => {
    const pts = this.coords();
    return pts.length > 0 ? pts[pts.length - 1] : null;
  });
}
