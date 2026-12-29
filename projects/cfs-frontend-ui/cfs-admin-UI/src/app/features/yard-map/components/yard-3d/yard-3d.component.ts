import { AfterViewInit, ChangeDetectionStrategy, Component, computed, effect, ElementRef, inject, input, NgZone, OnDestroy, output, signal, untracked, viewChild } from '@angular/core';
import { TranslatePipe } from 'shared/pipes';
import { CanvasRowLabel, Warehouse } from '../../canvas-layout';
import { GpsPoint, ParkingSlot } from '../../yard-map.models';
import { slotUsage, tierName } from '../../yard-map.service';
import { YardGl } from './yard-3d.gl';
import { Box, buildStacks, Camera, Faces, gps, halls, hitBox, Lens, metresPerPixel, pickStack, PITCH, PITCH_MAX, PITCH_MIN, RIDGE_H, spot, Stack, streetTiles, TIER_H, tierColor, V3, xy, yardFaces } from './yard-3d.scene';

/** A sign on a pole: a gate, or the yard event being shown. */
export interface Yard3dSign { text: string; color: string; at: GpsPoint }
export interface Yard3dView { center: GpsPoint; zoom: number }
/** A zone of Zone & Category: its slots, boundary on the ground and label. `color` '' = the zone has no map colour. */
export interface Yard3dZone {
  id: string;
  zoneId: string;
  zoneName: string;
  category: string;
  categoryColor: string;
  color: string;
  /** Middle of its slots, where the label stands. */
  at: GpsPoint;
  outlines: GpsPoint[][];
  slots: number;
  has: (s: ParkingSlot) => boolean;
}

/** A zone colour mixed with white: the fill of an empty slot in the zone, so its outline still shows. */
export const lighter = (hex: string, k = 0.45): string =>
  '#' + [1, 3, 5].map((i) => Math.round(parseInt(hex.slice(i, i + 2), 16) * (1 - k) + 255 * k).toString(16).padStart(2, '0')).join('');

/** The zones grouped by category, for the legend: category name and colour, then its zones. */
export function zoneLegend(zones: readonly Yard3dZone[]): { category: string; color: string; zones: Yard3dZone[] }[] {
  const by = new Map<string, { category: string; color: string; zones: Yard3dZone[] }>();
  for (const z of zones) {
    const g = by.get(z.category) ?? { category: z.category, color: z.categoryColor, zones: [] };
    g.zones.push(z);
    by.set(z.category, g);
  }
  return [...by.values()].sort((a, b) => a.category.localeCompare(b.category)).map((g) => ({ ...g, zones: g.zones.sort((a, b) => a.zoneId.localeCompare(b.zoneId)) }));
}

const MIN_ZOOM = 17;
const MAX_ZOOM = 23;
/** Google draws the street map up to zoom 20 (21 looks the same); this level is always there under the finer ones. */
const COARSE = 17;
const FINE = 20;
/** One full turn takes this long, ms. */
const TURN_TIME = 24_000;
const FONT = 'Inter, ui-sans-serif, system-ui, sans-serif';
/** Zoomed in this far or more: each zone's full label (ID, name, category); further out only its symbol. */
export const ZONE_LABEL_ZOOM = 19.6;
const clamp = (v: number, lo: number, hi: number): number => Math.max(lo, Math.min(hi, v));

/**
 * Yard Map, 3D view: the street map as the ground, the straight black slots of the Canvas view, and the containers
 * stacked on them at their real tiers, one colour per tier. Left-click drag rotates 360° and tilts (like 3D Twin),
 * right-click (or Shift / middle-click) drag pans, scroll wheel zooms, the 360 button turns the yard automatically;
 * on a touch screen two fingers zoom and turn.
 */
@Component({
  selector: 'app-yard-3d',
  imports: [TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <canvas #scene class="scene" tabindex="0" [attr.aria-label]="'YARD.VIEW_3D' | translate" (keydown)="key($event)" [class.over]="hover()"
      (pointerdown)="down($event)" (pointermove)="move($event)" (pointerup)="up($event)" (pointercancel)="up($event)"
      (pointerleave)="hover.set(null)" (wheel)="wheel($event)" (contextmenu)="$event.preventDefault()"></canvas>
    <canvas #names class="names" aria-hidden="true"></canvas>
    @if (failed()) {
      <p class="note">{{ 'YARD.VIEW_3D_UNAVAILABLE' | translate }}</p>
    } @else {
      <div class="bar">
        <div class="pad" role="group" [attr.aria-label]="'YARD.VIEW_3D_MOVE' | translate">
          @for (m of moves; track m.icon) {
            <button type="button" class="step" [title]="m.label | translate" [attr.aria-label]="m.label | translate"
              (pointerdown)="hold(m.x, m.z, $event)" (pointerup)="release()" (pointerleave)="release()" (pointercancel)="release()" (keydown.enter)="nudge(m.x, m.z)" (keydown.space)="$event.preventDefault(); nudge(m.x, m.z)">
              <span class="material-icons" aria-hidden="true">{{ m.icon }}</span>
            </button>
          }
        </div>
        <button type="button" [class.on]="spinning()" [attr.aria-pressed]="spinning()" (click)="toggleSpin()">
          <span class="material-icons" aria-hidden="true">{{ spinning() ? 'pause' : '360' }}</span>{{ (spinning() ? 'YARD.VIEW_3D_STOP' : 'YARD.VIEW_3D_SPIN') | translate }}
        </button>
        <span class="hint">{{ 'YARD.VIEW_3D_HINT' | translate }}</span>
      </div>
    }
    <div class="top-left">
      @if (legend().length) {
        <div class="zones" data-zone-legend>
          @if (legendOpen()) {
            <button type="button" class="zones-head" aria-expanded="true" (click)="legendOpen.set(false)">
              <span class="material-icons" aria-hidden="true">category</span>{{ 'YARD.ZONES' | translate }} · {{ 'YARD.CATEGORY' | translate }}
              <span class="material-icons" aria-hidden="true">expand_less</span>
            </button>
          } @else {
            <button type="button" class="zones-icon" aria-expanded="false" data-zone-symbol [title]="('YARD.ZONES' | translate) + ' · ' + ('YARD.CATEGORY' | translate)"
              [attr.aria-label]="('YARD.ZONES' | translate) + ' · ' + ('YARD.CATEGORY' | translate)" (click)="legendOpen.set(true)">
              <span class="material-icons" aria-hidden="true">category</span><b>{{ zones().length }}</b>
            </button>
          }
          @if (legendOpen()) {
            <div class="zones-list">
              @for (g of legend(); track g.category) {
                <p class="cat"><i [style.background]="g.color || '#64748b'"></i>{{ g.category || '—' }}</p>
                @for (z of g.zones; track z.id) {
                  <div class="zone" data-zone-item><i [style.background]="z.color || 'transparent'" [style.border-color]="z.color || '#64748b'"></i><b>{{ z.zoneId }}</b> {{ z.zoneName }} <span>{{ z.slots }}</span></div>
                }
              }
            </div>
          }
        </div>
      }
      @if (!failed()) {
        <button type="button" class="top-view-btn" data-yard-3d-top-view [class.on]="topView()" [attr.aria-pressed]="topView()" (click)="toggleTopView()"
          [title]="topView() ? 'Switch to 3D View' : 'Switch to Top View'">
          <span class="material-icons" aria-hidden="true">{{ topView() ? 'view_in_ar' : 'map' }}</span>{{ topView() ? '3D View' : 'Top View' }}
        </button>
      }
    </div>
    @if (showHover() && hover(); as h) {
      <div class="tip" [style.left.px]="h.x" [style.top.px]="h.y">
        <b>{{ h.slot.name }}</b> <span [style.color]="use(h.slot).color">{{ use(h.slot).label }}</span>
        @if (zoneOf(h.slot); as z) {
          <div class="tip-zone"><i [style.background]="z.color || '#64748b'"></i>{{ 'YARD.ZONE_SINGLE' | translate }} {{ z.zoneId }} · {{ z.zoneName }} · {{ z.category }}</div>
        }
        @for (t of tiers(h.slot); track $index) { <div><i [style.background]="tierColor(t.tier)"></i>{{ tierName(t.tier) }} · {{ t.containerNo }} · {{ t.size }} ft</div> }
      </div>
    }
  `,
  styles: `
    :host { position: absolute; inset: 0; display: block; overflow: hidden; background: #f0f1f2; }
    canvas { position: absolute; inset: 0; width: 100%; height: 100%; }
    .scene { cursor: grab; touch-action: none; } .scene:active { cursor: grabbing; } .scene.over { cursor: pointer; }
    .names { pointer-events: none; }
    .bar { position: absolute; left: 50%; bottom: 12px; transform: translateX(-50%); display: flex; align-items: center; gap: 10px; white-space: nowrap; background: rgba(255, 255, 255, .94); border: 1px solid #e2e8f0; padding: 4px 12px 4px 4px; border-radius: 12px; box-shadow: 0 4px 14px rgba(15, 23, 42, .12); }
    .bar button { display: flex; align-items: center; gap: 5px; border: 0; border-radius: 9px; padding: 6px 11px; font-size: 12px; font-weight: 700; color: #fff; background: #0066b3; cursor: pointer; }
    .bar button:hover, .bar button.on { background: #004f8a; } .bar button:focus-visible { outline: 2px solid #0f172a; outline-offset: 2px; }
    .bar .material-icons { font-size: 18px; }
    .pad { display: flex; gap: 3px; padding-right: 8px; border-right: 1px solid #e2e8f0; }
    .bar .step { padding: 6px; background: #f1f5f9; color: #0f172a; } .bar .step:hover { background: #dbe4ee; }
    .bar .step .material-icons { font-size: 20px; }
    .scene:focus-visible { outline: 3px solid #0066b3; outline-offset: -3px; }
    .hint { font-size: 12px; font-weight: 600; color: #475569; }
    @media (max-width: 900px) { .hint { display: none; } .bar { padding: 4px; } }
    .note { position: absolute; left: 50%; top: 50%; transform: translate(-50%, -50%); margin: 0; font-size: 14px; font-weight: 600; color: #475569; }
    .tip { position: absolute; z-index: 2; transform: translate(-50%, calc(-100% - 14px)); background: #fff; color: #0f172a; border: 1px solid #cbd5e1; border-radius: 8px; padding: 6px 9px; font-size: 12px; white-space: nowrap; pointer-events: none; box-shadow: 0 6px 18px rgba(15, 23, 42, .18); }
    .tip span { font-weight: 700; } .tip i { display: inline-block; width: 9px; height: 9px; border-radius: 2px; margin-right: 5px; }
    .tip-zone { font-weight: 700; margin: 2px 0; }
    .top-left { position: absolute; left: 12px; top: 12px; z-index: 1; display: flex; align-items: flex-start; gap: 8px; }
    .top-view-btn { display: inline-flex; align-items: center; gap: 5px; height: 34px; padding: 0 11px; border: 1px solid #e2e8f0; border-radius: 12px; background: rgba(255, 255, 255, .95); color: #0f172a; font-size: 12px; font-weight: 700; white-space: nowrap; cursor: pointer; box-shadow: 0 4px 14px rgba(15, 23, 42, .12); }
    .top-view-btn .material-icons { font-size: 18px; color: #0066b3; }
    .top-view-btn:hover { background: #f8fafc; }
    .top-view-btn.on { background: #0066b3; border-color: #0066b3; color: #fff; }
    .top-view-btn.on .material-icons { color: #fff; }
    .top-view-btn:focus-visible { outline: 2px solid #0066b3; outline-offset: 2px; }
    .zones { max-width: 300px; background: rgba(255, 255, 255, .95); border: 1px solid #e2e8f0; border-radius: 12px; box-shadow: 0 4px 14px rgba(15, 23, 42, .12); font-size: 12px; color: #0f172a; }
    .zones-head { display: flex; align-items: center; gap: 6px; width: 100%; border: 0; background: none; padding: 8px 10px; font-size: 12px; font-weight: 800; color: #0f172a; cursor: pointer; }
    .zones-icon { display: flex; align-items: center; gap: 4px; border: 0; background: none; padding: 7px 9px; cursor: pointer; color: #0066b3; }
    .zones-icon .material-icons { font-size: 20px; } .zones-icon b { font-size: 11px; color: #0f172a; }
    .zones-icon:focus-visible { outline: 2px solid #0066b3; outline-offset: -2px; border-radius: 12px; }
    .zones-head .material-icons { font-size: 17px; } .zones-head .material-icons:last-child { margin-left: auto; color: #64748b; }
    .zones-head:focus-visible { outline: 2px solid #0066b3; outline-offset: -2px; border-radius: 12px; }
    .zones-list { max-height: 260px; overflow-y: auto; padding: 0 10px 8px; border-top: 1px solid #e2e8f0; }
    .cat { margin: 8px 0 3px; font-size: 11px; font-weight: 800; color: #475569; display: flex; align-items: center; gap: 6px; }
    .cat i { width: 8px; height: 8px; border-radius: 999px; }
    .zone { display: flex; align-items: center; gap: 6px; padding: 2px 0 2px 4px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .zone i { flex: none; width: 12px; height: 12px; border-radius: 3px; border: 2px solid; }
    .zone b { font-family: ui-monospace, SFMono-Regular, Menlo, monospace; }
    .zone span { margin-left: auto; color: #64748b; padding-left: 6px; }
  `,
})
export class Yard3dComponent implements AfterViewInit, OnDestroy {
  /** The slots as drawn (40 ft blocks joined), and the 20 ft slots. */
  public readonly slots = input.required<ParkingSlot[]>();
  public readonly rawSlots = input.required<ParkingSlot[]>();
  /** Where the map under this view is, and how far it is turned from its default rotation, degrees. */
  public readonly start = input.required<Yard3dView>();
  public readonly startTurn = input(0);
  public readonly selectedId = input<string | undefined>();
  /** Slots with the yellow mark (searched block) and the names of the ones picked for a task. */
  public readonly marked = input<(s: ParkingSlot) => boolean>(() => false);
  public readonly picked = input<string[]>([]);
  public readonly blocks = input<{ block: string; title: string; centerLat: number; centerLng: number }[]>([]);
  public readonly warehouse = input<Warehouse | null>(null);
  public readonly warehouseName = input('');
  /** The row letters beside the straight rows. */
  public readonly rows = input<CanvasRowLabel[]>([]);
  public readonly signs = input<Yard3dSign[]>([]);
  public readonly showSlots = input(true);
  public readonly showNames = input(true);
  /** Container numbers on top instead of slot names. */
  public readonly showContainers = input(false);
  public readonly showHover = input(true);
  /** Zones of Zone & Category (empty when the Zones layer is off). */
  public readonly zones = input<Yard3dZone[]>([]);

  public readonly slotClick = output<ParkingSlot>();
  public readonly moved = output<Yard3dView>();

  protected readonly hover = signal<{ slot: ParkingSlot; x: number; y: number } | null>(null);
  protected readonly failed = signal(false);
  protected readonly spinning = signal(false);
  protected readonly topView = signal(false);
  protected readonly tierName = tierName;
  protected readonly tierColor = tierColor;
  protected readonly use = slotUsage;
  protected readonly tiers = (s: ParkingSlot) => [...(s.tiers ?? [])].sort((a, b) => b.tier - a.tier);
  /** The legend starts folded into its symbol. */
  protected readonly legendOpen = signal(false);
  protected readonly legend = computed(() => zoneLegend(this.zones()));
  protected readonly zoneOf = (s: ParkingSlot): Yard3dZone | undefined => this.zones().find((z) => z.has(s));

  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly zone = inject(NgZone);
  private readonly scene = viewChild.required<ElementRef<HTMLCanvasElement>>('scene');
  private readonly names = viewChild.required<ElementRef<HTMLCanvasElement>>('names');
  private readonly allStacks = computed(() => buildStacks(this.slots(), this.rawSlots()));
  private readonly walls = computed(() => halls(this.warehouse()));
  private readonly stacks = computed(() => (this.showSlots() ? this.allStacks() : []));
  private readonly faces = computed((): Faces => {
    const [selected, marked, picked] = [this.selectedId(), this.marked(), new Set(this.picked())];
    const special = (s: Stack) => (picked.has(s.slot.name) ? '#22d3ee' : s.slot.id === selected || marked(s.slot) ? '#facc15' : '');
    const zones = this.zones();
    const slot = (s: Stack) => {
      const mark = special(s);
      if (mark) return { line: '#0f172a', fill: mark };
      const use = slotUsage(s.slot);
      if (use.state === 'reserved' || use.state === 'maintenance') return { line: use.color, fill: use.color };
      // A slot in a zone with a colour: the zone colour as its outline, and lighter as the fill while it is empty (as on the map).
      const zone = zones.find((z) => z.color && z.has(s.slot));
      return zone ? { line: zone.color, fill: use.state === 'available' ? lighter(zone.color) : '#dbe2ea' } : { line: '#64748b', fill: '#dbe2ea' };
    };
    // Zone boundaries on the ground: the zone colour, slate for a zone without one.
    const ground = this.showSlots() ? zones.flatMap((z) => z.outlines.map((points) => ({ points, color: z.color || '#64748b' }))) : [];
    return yardFaces(this.stacks(), this.warehouse(), { slot, box: (s, c) => special(s) || tierColor(c.tier), ground });
  });

  private gl: YardGl | null = null;
  private cam: Camera = { x: 0, z: 0, zoom: 19, yaw: 0, pitch: PITCH };
  private size = { w: 0, h: 0 };
  private frame = 0;
  private last = 0;
  private loaded: Faces | null = null;
  private watch?: ResizeObserver;
  private readonly fingers = new Map<number, { x: number; y: number }>();
  private travelled = 0;
  /** A zoom, turn or tilt on its way: where it ends, and the pixel and height that stay in place while zooming. */
  private glide: { zoom?: number; px: number; py: number; y: number; yaw?: number; pitch?: number } | null = null;

  public constructor() {
    // Anything shown has changed: draw again.
    effect(() => {
      this.faces();
      this.blocks();
      this.signs();
      this.showNames();
      this.showContainers();
      this.zones();
      untracked(() => this.redraw());
    });
  }

  /** This device cannot draw 3D. */
  public readonly unsupported = output<void>();

  /** The arrow buttons: which way on the screen they move the yard (x right, z down the screen). */
  protected readonly moves = [
    { icon: 'keyboard_arrow_left', label: 'YARD.VIEW_3D_LEFT', x: -1, z: 0 },
    { icon: 'keyboard_arrow_up', label: 'YARD.VIEW_3D_UP', x: 0, z: -1 },
    { icon: 'keyboard_arrow_down', label: 'YARD.VIEW_3D_DOWN', x: 0, z: 1 },
    { icon: 'keyboard_arrow_right', label: 'YARD.VIEW_3D_RIGHT', x: 1, z: 0 },
  ];
  private holding = 0;
  /** Pressed and held: keeps moving until let go. */
  protected hold(x: number, z: number, e: PointerEvent): void {
    if (e.button !== 0) return;
    this.release();
    this.nudge(x, z);
    this.holding = window.setInterval(() => this.nudge(x, z), 180);
  }
  protected release(): void {
    clearInterval(this.holding);
    this.holding = 0;
  }
  /** Arrow keys move, + and - zoom. */
  protected key(e: KeyboardEvent): void {
    const m = ({ ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] } as Record<string, [number, number]>)[e.key];
    if (m) this.nudge(...m);
    else if (e.key === '+' || e.key === '=') this.zoomStep(0.5);
    else if (e.key === '-') this.zoomStep(-0.5);
    else return;
    e.preventDefault();
  }
  /** Moves the view a fifth of the screen that way, gliding; up is away from the viewer, whichever way the yard is turned. */
  public nudge(right: number, down: number): void {
    const step = (this.size.h || 400) * metresPerPixel(this.cam.zoom) * 0.2;
    const [cy, sy] = [Math.cos((this.cam.yaw * Math.PI) / 180), Math.sin((this.cam.yaw * Math.PI) / 180)];
    const [x, z] = [(right * cy + down * sy) * step, (-right * sy + down * cy) * step];
    const d = this.drift ?? { x: 0, z: 0 };
    this.drift = { x: d.x + x, z: d.z + z };
    this.redraw();
  }
  /** What an arrow move still has to go, metres. */
  private drift: { x: number; z: number } | null = null;

  public ngAfterViewInit(): void {
    this.gl = YardGl.create(this.scene().nativeElement, () => this.redraw());
    if (!this.gl) {
      this.failed.set(true);
      queueMicrotask(() => this.unsupported.emit());
      return;
    }
    this.cam.yaw = this.startTurn();
    this.show(this.start());
    this.watch = new ResizeObserver(() => this.redraw());
    this.watch.observe(this.host.nativeElement);
  }

  public ngOnDestroy(): void {
    cancelAnimationFrame(this.frame);
    this.release();
    this.watch?.disconnect();
    this.gl?.release();
  }

  /** Looks at a place of the map under this view (search and lists move that map). */
  public show(v: Yard3dView): void {
    const [x, z] = xy(v.center);
    this.glide = null;
    this.cam = { ...this.cam, x, z, zoom: clamp(v.zoom, MIN_ZOOM, MAX_ZOOM) };
    this.redraw();
  }

  /** Turns the view clockwise by `step` degrees; with no step, back to the starting angle. */
  public turn(step?: number): void {
    this.spinning.set(false);
    if (step === undefined) {
      this.glide = null;
      this.cam = { ...this.cam, yaw: 0, pitch: PITCH };
      this.topView.set(false);
    } else this.glide = { px: 0, py: 0, y: 0, ...this.glide, yaw: (this.glide?.yaw ?? this.cam.yaw) + step };
    this.redraw();
  }

  /** Toggles between straight-down top view (PITCH_MAX) and angled 3D view (PITCH). */
  public toggleTopView(): void {
    this.spinning.set(false);
    this.hover.set(null);
    const next = !this.topView();
    this.topView.set(next);
    this.glide = { px: 0, py: 0, y: 0, ...this.glide, pitch: next ? PITCH_MAX : PITCH };
    this.redraw();
  }

  /** The zoom buttons: the middle of the view stays in place. */
  public zoomStep(by: number): void {
    this.glideZoom(by, this.size.w / 2, this.size.h / 2);
  }

  protected toggleSpin(): void {
    this.spinning.update((v) => !v);
    this.hover.set(null);
    this.redraw();
  }

  // ---------- Mouse and touch ----------

  /** Where the pointer is on the scene, in the scene's own pixels: the app shell is shown at 88%, so screen pixels are smaller. */
  private spotOf(e: MouseEvent): { x: number; y: number } {
    const el = this.host.nativeElement;
    const r = el.getBoundingClientRect();
    return { x: (e.clientX - r.left) * (el.clientWidth / r.width || 1), y: (e.clientY - r.top) * (el.clientHeight / r.height || 1) };
  }

  protected down(e: PointerEvent): void {
    this.scene().nativeElement.setPointerCapture(e.pointerId);
    if (!this.fingers.size) this.travelled = 0;
    this.fingers.set(e.pointerId, this.spotOf(e));
    this.glide = null;
    this.hover.set(null);
  }

  protected move(e: PointerEvent): void {
    const was = this.fingers.get(e.pointerId);
    const now = this.spotOf(e);
    if (!was) return this.point(now);
    this.travelled += Math.hypot(now.x - was.x, now.y - was.y);
    const other = [...this.fingers].find(([id]) => id !== e.pointerId)?.[1];
    this.fingers.set(e.pointerId, now);
    if (other) {
      const [a, b] = [was, now].map((p) => ({ far: Math.hypot(p.x - other.x, p.y - other.y), angle: Math.atan2(p.y - other.y, p.x - other.x) }));
      let twist = ((b.angle - a.angle) * 180) / Math.PI;
      if (Math.abs(twist) > 180) twist -= Math.sign(twist) * 360;
      this.cam.yaw += twist;
      this.zoomAt(this.cam.zoom + Math.log2(Math.max(b.far, 1) / Math.max(a.far, 1)), (now.x + other.x) / 2, (now.y + other.y) / 2, 0);
    } else if (e.buttons & 2 || e.buttons & 4 || e.shiftKey) {
      // Right-click / middle-click / Shift+drag pans (matches 3D Twin OrbitControls).
      const lens = this.lens();
      const [p, q] = [lens.ground(was.x, was.y), lens.ground(now.x, now.y)];
      if (p && q) this.pan(p[0] - q[0], p[1] - q[1]);
    } else {
      // Left-click drag rotates 360° and tilts freely (matches 3D Twin OrbitControls).
      this.spinning.set(false);
      this.cam.yaw -= (now.x - was.x) * 0.35;
      this.cam.pitch = clamp(this.cam.pitch + (now.y - was.y) * 0.25, PITCH_MIN, PITCH_MAX);
      this.topView.set(this.cam.pitch >= PITCH_MAX - 2);
    }
    this.redraw();
  }

  protected up(e: PointerEvent): void {
    if (!this.fingers.delete(e.pointerId) || this.fingers.size) return;
    if (this.travelled > 5) return this.tell();
    if (e.type !== 'pointerup' || e.button !== 0) return;
    const { x, y } = this.spotOf(e);
    const hit = this.under(x, y);
    if (hit) this.slotClick.emit(hit.stack.slot);
  }

  protected wheel(e: WheelEvent): void {
    e.preventDefault();
    this.hover.set(null);
    const { x, y } = this.spotOf(e);
    this.glideZoom(clamp(-e.deltaY / 240, -0.6, 0.6), x, y);
  }

  private point(p: { x: number; y: number }): void {
    if (this.spinning()) return;
    const hit = this.under(p.x, p.y);
    if (hit || this.hover()) this.hover.set(hit ? { slot: hit.stack.slot, ...p } : null);
  }
  private under(x: number, y: number): ReturnType<typeof pickStack> {
    return this.gl ? pickStack(this.lens(), x, y, this.stacks(), this.walls()) : null;
  }

  private glideZoom(by: number, px: number, py: number): void {
    const zoom = clamp((this.glide?.zoom ?? this.cam.zoom) + by, MIN_ZOOM, MAX_ZOOM);
    const same = this.glide?.zoom !== undefined && this.glide.px === px && this.glide.py === py;
    // What is under the pointer stays there, also when that is the top of a stack.
    this.glide = { ...this.glide, zoom, px, py, y: same ? this.glide!.y : (this.under(px, py)?.y ?? 0) };
    this.redraw();
  }
  private zoomAt(zoom: number, px: number, py: number, y: number): void {
    const before = this.lens().ground(px, py, y);
    this.cam.zoom = clamp(zoom, MIN_ZOOM, MAX_ZOOM);
    const after = this.lens().ground(px, py, y);
    if (before && after) this.pan(before[0] - after[0], before[1] - after[1]);
  }
  /** Moves over the yard, but not out of it. */
  private pan(x: number, z: number): void {
    this.cam.x = clamp(this.cam.x + x, -250, 250);
    this.cam.z = clamp(this.cam.z + z, -200, 200);
  }
  private tell(): void {
    this.zone.run(() => this.moved.emit({ center: gps([this.cam.x, this.cam.z]), zoom: this.cam.zoom }));
  }

  // ---------- Drawing ----------

  private lens(): Lens {
    return new Lens(this.cam, this.size.w || 1, this.size.h || 1);
  }

  private redraw(): void {
    if (!this.gl || this.frame) return;
    this.zone.runOutsideAngular(() => {
      this.frame = requestAnimationFrame((now) => {
        this.frame = 0;
        const passed = Math.min(50, now - this.last);
        this.last = now;
        const more = this.advance(passed);
        this.draw();
        if (more) this.redraw();
      });
    });
  }

  /** One step of a zoom, a turn or the 360 turn; true while there is more to come. */
  private advance(ms: number): boolean {
    if (this.spinning() && !this.fingers.size) this.cam.yaw = (this.cam.yaw + (ms * 360) / TURN_TIME) % 360;
    const g = this.glide;
    if (g) {
      const part = 1 - Math.exp(-ms / 70);
      const [zoomLeft, yawLeft, pitchLeft] = [(g.zoom ?? this.cam.zoom) - this.cam.zoom, (g.yaw ?? this.cam.yaw) - this.cam.yaw, (g.pitch ?? this.cam.pitch) - this.cam.pitch];
      const done = Math.abs(zoomLeft) < 0.004 && Math.abs(yawLeft) < 0.1 && Math.abs(pitchLeft) < 0.1;
      if (zoomLeft) this.zoomAt(this.cam.zoom + zoomLeft * (done ? 1 : part), g.px, g.py, g.y);
      this.cam.yaw += yawLeft * (done ? 1 : part);
      this.cam.pitch += pitchLeft * (done ? 1 : part);
      if (done) {
        this.glide = null;
        this.tell();
      }
    }
    const d = this.drift;
    if (d) {
      const part = Math.abs(d.x) + Math.abs(d.z) < 0.05 ? 1 : 1 - Math.exp(-ms / 90);
      this.pan(d.x * part, d.z * part);
      this.drift = part === 1 ? null : { x: d.x * (1 - part), z: d.z * (1 - part) };
      if (!this.drift) this.tell();
    }
    return !!this.glide || !!this.drift || this.spinning();
  }

  private draw(): void {
    const { clientWidth: w, clientHeight: h } = this.host.nativeElement;
    if (!this.gl || !w || !h) return;
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    this.size = { w, h };
    for (const c of [this.scene().nativeElement, this.names().nativeElement])
      if (c.width !== Math.round(w * dpr) || c.height !== Math.round(h * dpr)) [c.width, c.height] = [Math.round(w * dpr), Math.round(h * dpr)];
    const faces = this.faces();
    if (faces !== this.loaded) {
      this.gl.load(faces);
      this.loaded = faces;
    }
    const lens = this.lens();
    const corners = ([[0, 0], [w, 0], [w, h], [0, h]] as const).map(([x, y]) => lens.ground(x, y)).filter((p): p is [number, number] => !!p);
    const all: [number, number][] = [[-420, -420], [420, 420], [-420, 420], [420, -420]];
    const fine = clamp(Math.round(this.cam.zoom), COARSE, FINE);
    const reach = Math.max(80, lens.distance * 1.2);
    const near = corners.map(([x, z]): [number, number] => [clamp(x, this.cam.x - reach, this.cam.x + reach), clamp(z, this.cam.z - reach, this.cam.z + reach)]);
    const tiles = [...streetTiles(COARSE, all), ...(fine > COARSE && corners.length === 4 ? streetTiles(fine, near) : [])];
    this.gl.draw(lens.matrix, metresPerPixel(this.cam.zoom), tiles);

    const ctx = this.names().nativeElement.getContext('2d');
    if (!ctx) return;
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.clearRect(0, 0, w, h);
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.lineJoin = 'round';
    if (this.showNames()) this.drawLabels(ctx, lens, dpr);
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    if (this.showNames() && this.showSlots()) this.drawRowNames(ctx, lens);
    this.drawBlockNames(ctx, lens);
    this.drawZoneNames(ctx, lens);
    this.drawSigns(ctx, lens);
  }

  /**
   * Each zone above the middle of its slots. Zoomed out: its symbol (a pin in the zone colour) and its title on a plate like the block names. Zoomed in
   * (ZONE_LABEL_ZOOM): its label, zone ID in its colour, the zone name, and its category under them.
   */
  private drawZoneNames(ctx: CanvasRenderingContext2D, lens: Lens): void {
    const zones = this.zones();
    if (!zones.length) return;
    const high = Math.max(TIER_H, ...this.allStacks().map((s) => s.boxes.at(-1)?.y1 ?? 0)) + 3;
    const close = this.cam.zoom >= ZONE_LABEL_ZOOM;
    for (const z of zones) {
      const [x, zz] = xy(z.at);
      const at = lens.toScreen([x, high, zz]);
      if (!this.inside(at, 0)) continue;
      const color = z.color || '#334155';
      if (!close) {
        this.drawZoneSymbol(ctx, at.x, at.y, color);
        this.drawZoneTitle(ctx, at.x, at.y - 36, z, color);
        continue;
      }
      ctx.font = `800 11px ui-monospace, SFMono-Regular, Menlo, monospace`;
      const idW = ctx.measureText(z.zoneId).width + 12;
      ctx.font = `700 12px ${FONT}`;
      const nameW = ctx.measureText(z.zoneName).width;
      ctx.font = `600 10px ${FONT}`;
      const catW = ctx.measureText(z.category).width;
      const wide = Math.max(idW + 6 + nameW, catW) + 16;
      const [left, top, tall] = [at.x - wide / 2, at.y - 38, 36];
      ctx.beginPath();
      ctx.roundRect(left, top, wide, tall, 10);
      ctx.fillStyle = '#ffffff';
      ctx.fill();
      ctx.lineWidth = 2;
      ctx.strokeStyle = color;
      ctx.stroke();
      // The pointer down to the zone.
      ctx.beginPath();
      ctx.moveTo(at.x - 5, top + tall);
      ctx.lineTo(at.x, at.y);
      ctx.lineTo(at.x + 5, top + tall);
      ctx.fillStyle = color;
      ctx.fill();
      ctx.beginPath();
      ctx.roundRect(left + 6, top + 4, idW, 16, 8);
      ctx.fill();
      ctx.textAlign = 'left';
      ctx.fillStyle = '#ffffff';
      ctx.font = `800 11px ui-monospace, SFMono-Regular, Menlo, monospace`;
      ctx.fillText(z.zoneId, left + 12, top + 12.5);
      ctx.fillStyle = '#0f172a';
      ctx.font = `700 12px ${FONT}`;
      ctx.fillText(z.zoneName, left + 12 + idW, top + 12.5);
      ctx.fillStyle = '#475569';
      ctx.font = `600 10px ${FONT}`;
      ctx.fillText(z.category, left + 8, top + 28);
      ctx.textAlign = 'center';
    }
  }

  /** Zoomed out: the zone title on a plate like the block names (dark, white text), with the zone ID in its colour. */
  private drawZoneTitle(ctx: CanvasRenderingContext2D, x: number, y: number, z: Yard3dZone, color: string): void {
    ctx.font = `800 11px ui-monospace, SFMono-Regular, Menlo, monospace`;
    const idW = ctx.measureText(z.zoneId).width + 10;
    ctx.font = `800 12px ${FONT}`;
    const nameW = ctx.measureText(z.zoneName).width;
    const wide = idW + nameW + 18;
    const left = x - wide / 2;
    ctx.beginPath();
    ctx.roundRect(left, y - 11, wide, 22, 6);
    ctx.fillStyle = 'rgba(15, 23, 42, .86)';
    ctx.fill();
    ctx.beginPath();
    ctx.roundRect(left + 4, y - 7.5, idW, 15, 4);
    ctx.fillStyle = color;
    ctx.fill();
    ctx.textAlign = 'left';
    ctx.fillStyle = '#ffffff';
    ctx.font = `800 11px ui-monospace, SFMono-Regular, Menlo, monospace`;
    ctx.fillText(z.zoneId, left + 9, y + 0.5);
    ctx.font = `800 12px ${FONT}`;
    ctx.fillText(z.zoneName, left + idW + 10, y + 0.5);
    ctx.textAlign = 'center';
  }

  /** A zone's symbol: a pin in the zone colour with a white ring and a white mark, its point on the zone. */
  private drawZoneSymbol(ctx: CanvasRenderingContext2D, x: number, y: number, color: string): void {
    const [r, cy] = [9, y - 16];
    ctx.beginPath();
    ctx.moveTo(x - 6, cy + 5);
    ctx.lineTo(x, y);
    ctx.lineTo(x + 6, cy + 5);
    ctx.fillStyle = color;
    ctx.fill();
    ctx.beginPath();
    ctx.arc(x, cy, r, 0, Math.PI * 2);
    ctx.fill();
    ctx.lineWidth = 2;
    ctx.strokeStyle = '#ffffff';
    ctx.stroke();
    // The mark: a small square and a small circle, as the category icon.
    ctx.fillStyle = '#ffffff';
    ctx.fillRect(x - 5, cy - 1, 4, 4);
    ctx.beginPath();
    ctx.arc(x + 2.5, cy + 1, 2.2, 0, Math.PI * 2);
    ctx.fill();
    ctx.beginPath();
    ctx.moveTo(x - 1.5, cy - 6);
    ctx.lineTo(x + 1.5, cy - 2.5);
    ctx.lineTo(x - 4.5, cy - 2.5);
    ctx.closePath();
    ctx.fill();
  }

  private inside(p: { x: number; y: number; far: number }, by = 30): boolean {
    return p.far > 0 && p.x > -by && p.y > -by && p.x < this.size.w + by && p.y < this.size.h + by;
  }

  /** Zoomed in: the slot name painted on top of each stack, and from nearer the container numbers on the walls. */
  private drawLabels(ctx: CanvasRenderingContext2D, lens: Lens, dpr: number): void {
    const perMetre = 1 / metresPerPixel(this.cam.zoom);
    const tilt = Math.sin((this.cam.pitch * Math.PI) / 180);
    if (perMetre * Math.max(tilt, 0.5) < 5) return;
    const [stacks, walls] = [this.stacks(), this.walls()];
    const flat = 1 / Math.tan((this.cam.pitch * Math.PI) / 180);
    const highest = Math.max(TIER_H, ...stacks.map((s) => s.boxes.at(-1)?.y1 ?? 0));
    /** Something stands between the camera and the point. Only stacks near enough to reach into the line of sight are checked. */
    const hidden = (p: V3, ground: boolean): boolean => {
      const limit = ground ? Infinity : 0.9999; // every stack is drawn over the ground
      const d = lens.from(p);
      const near = (highest - p[1]) * flat + 8;
      return walls.some((b) => hitBox(lens.eye, d, b) < limit) || stacks.some((s) => Math.abs(s.pad.x - p[0]) < near && Math.abs(s.pad.z - p[2]) < near && s.boxes.some((b) => hitBox(lens.eye, d, b) < limit));
    };
    /** Paints text on a face: `u` runs along the text and `v` down, both one metre long. */
    const paint = (text: string, mid: V3, u: V3, v: V3, room: number, tall: number, color: string, most = 13, ground = false) => {
      const at = lens.toScreen(mid);
      if (!this.inside(at)) return;
      const size = Math.min(tall, room / (text.length * 0.64), most / perMetre); // small text: never over `most` pixels
      const [a, b] = [u, v].map((d) => lens.toScreen([mid[0] + d[0], mid[1] + d[1], mid[2] + d[2]]));
      const k = (size / 100) * dpr;
      if (Math.hypot(b.x - at.x, b.y - at.y) * size < 5.5 || Math.hypot(a.x - at.x, a.y - at.y) * size < 5.5) return;
      const half = text.length * size * 0.28;
      if ([0, half, -half].some((by) => hidden([mid[0] + u[0] * by, mid[1] + u[1] * by, mid[2] + u[2] * by], ground))) return; // whole or not at all
      ctx.setTransform((a.x - at.x) * k, (a.y - at.y) * k, (b.x - at.x) * k, (b.y - at.y) * k, at.x * dpr, at.y * dpr);
      ctx.fillStyle = color;
      ctx.fillText(text, 0, 0);
    };
    /** Along a box in the direction that reads from left to right (or upwards) on the screen. */
    const reading = (b: Box): 1 | -1 => {
      const [p, q] = [lens.toScreen(spot(b, 0, 0, b.y1)), lens.toScreen(spot(b, 1, 0, b.y1))];
      const angle = Math.atan2(q.y - p.y, q.x - p.x);
      return angle > 1.4 || angle < -1.75 ? -1 : 1;
    };

    ctx.font = `700 100px ${FONT}`;
    const picked = new Set(this.picked());
    for (const s of stacks) {
      if (!this.inside(lens.toScreen([s.pad.x, 0, s.pad.z]), 160)) continue;
      const mark = picked.has(s.slot.name) || s.slot.id === this.selectedId() || this.marked()(s.slot);
      const top = s.boxes.at(-1);
      const on: Box = top ? { ...s.pad, y1: top.y1 } : s.pad;
      const way = reading(on);
      const text = (this.showContainers() && top?.no) || s.slot.name;
      // Zoomed in far enough for two lines: the container number under the slot name.
      const no = top && text !== top.no && perMetre >= 18 ? top.no : '';
      const line = (c: number) => spot(on, 0, c * way, on.y1 + 0.03);
      if (no) paint(no, line(0.5), [on.cos * way, 0, on.sin * way], [-on.sin * way, 0, on.cos * way], on.l * 1.7, 0.5, mark ? '#0f172a' : '#ffffff', 11);
      paint(text, line(no ? -0.35 : 0), [on.cos * way, 0, on.sin * way], [-on.sin * way, 0, on.cos * way], on.l * 1.5, 0.85, mark || !top ? '#0f172a' : '#ffffff', 13, !top);
    }
  }

  /** Zoomed in: the row letters (A, B, C ...) on the ground beside each row. */
  private drawRowNames(ctx: CanvasRenderingContext2D, lens: Lens): void {
    if (this.cam.zoom < 19.8) return;
    ctx.font = `800 12px ${FONT}`;
    ctx.lineWidth = 3;
    ctx.strokeStyle = '#ffffff';
    ctx.fillStyle = '#0f172a';
    const solid = [...this.walls(), ...this.stacks().flatMap((s) => s.boxes)];
    for (const r of this.rows()) {
      const [x, z] = xy(r.at);
      const at = lens.toScreen([x, 0, z]);
      if (!this.inside(at)) continue;
      const d = lens.from([x, 0.1, z]);
      if (solid.some((b) => hitBox(lens.eye, d, b) < Infinity)) continue;
      ctx.strokeText(r.text, at.x, at.y);
      ctx.fillText(r.text, at.x, at.y);
    }
  }

  private drawBlockNames(ctx: CanvasRenderingContext2D, lens: Lens): void {
    ctx.font = `800 13px ${FONT}`;
    const plate = (text: string, p: V3) => {
      const at = lens.toScreen(p);
      if (!text || !this.inside(at)) return;
      const wide = ctx.measureText(text).width + 16;
      ctx.beginPath();
      ctx.roundRect(at.x - wide / 2, at.y - 11, wide, 22, 6);
      ctx.fillStyle = 'rgba(15, 23, 42, .86)';
      ctx.fill();
      ctx.fillStyle = '#ffffff';
      ctx.fillText(text, at.x, at.y + 0.5);
    };
    // On the ground beside the block, where Canvas has them.
    for (const b of this.blocks()) {
      const [x, z] = xy({ lat: b.centerLat, lng: b.centerLng });
      plate(b.title, [x, 0, z]);
    }
    const hall = this.walls()[0];
    if (hall) plate(this.warehouseName(), [hall.x, RIDGE_H, hall.z]);
  }

  private drawSigns(ctx: CanvasRenderingContext2D, lens: Lens): void {
    ctx.font = `800 11px ${FONT}`;
    ctx.lineWidth = 3;
    for (const s of this.signs()) {
      const [x, z] = xy(s.at);
      const [foot, top] = [lens.toScreen([x, 0, z]), lens.toScreen([x, 7, z])];
      if (!this.inside(top)) continue;
      ctx.strokeStyle = ctx.fillStyle = s.color;
      ctx.beginPath();
      ctx.moveTo(foot.x, foot.y);
      ctx.lineTo(top.x, top.y);
      ctx.stroke();
      const wide = ctx.measureText(s.text).width + 14;
      ctx.beginPath();
      ctx.roundRect(top.x - wide / 2, top.y - 18, wide, 20, 5);
      ctx.fill();
      ctx.fillStyle = '#ffffff';
      ctx.fillText(s.text, top.x, top.y - 7.5);
    }
  }
}
