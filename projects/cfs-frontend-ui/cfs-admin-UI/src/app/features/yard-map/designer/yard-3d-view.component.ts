import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  NgZone,
  OnDestroy,
  effect,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import * as THREE from 'three';
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js';
import { ParkingSlot } from '../yard-map.models';
import { SLOT_TIERS, slotUsage, tierName } from '../yard-map.service';
import { YardLayoutStore } from './yard-layout.store';
import { YardRenderSlot, YardStructure } from './yard-layout.models';

const BLOCK_COLORS: Record<string, string> = {
  A: '#0072B2',
  B: '#E69F00',
  C: '#009E73',
  D: '#D55E00',
  E: '#CC79A7',
  F: '#56B4E9',
  G: '#ca8a04',
  H: '#7851A9',
  I: '#5a85b0',
};

const TIER_CONTAINER_COLORS = ['#0ea5e9', '#10b981', '#f59e0b', '#6366f1'];

@Component({
  selector: 'app-yard-3d-view',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="relative h-full w-full overflow-hidden bg-slate-950 select-none">
      <div
        #host3d
        class="h-full w-full"
        [class.cursor-crosshair]="addSpotMode() || deleteMode()"
        (pointerdown)="onPointerDown($event)"
        (pointermove)="onPointerMove($event)"
        (pointerup)="onPointerUp($event)"
        (pointerleave)="hoveredInfo.set(null)">
      </div>

      <!-- TOP 3D CONTROLS BAR -->
      @if (!compact()) {
        <div
          (pointerdown)="$event.stopPropagation()"
          class="absolute left-3 top-3 z-20 flex flex-wrap items-center gap-1.5 rounded-2xl border border-slate-700/80 bg-slate-900/90 px-2.5 py-1.5 text-xs text-slate-100 shadow-2xl backdrop-blur-md">
          <button type="button" (click)="setPreset('iso')" class="rounded-xl bg-slate-800 px-2.5 py-1 font-bold hover:bg-slate-700 cursor-pointer flex items-center gap-1">
            <span class="material-icons text-sm text-sky-400">view_in_ar</span>Iso 3D
          </button>
          <button type="button" (click)="setPreset('top')" class="rounded-xl bg-slate-800 px-2.5 py-1 font-bold hover:bg-slate-700 cursor-pointer flex items-center gap-1">
            <span class="material-icons text-sm text-emerald-400">vertical_align_top</span>Top View
          </button>
          <button type="button" (click)="setPreset('gate')" class="rounded-xl bg-slate-800 px-2.5 py-1 font-bold hover:bg-slate-700 cursor-pointer flex items-center gap-1">
            <span class="material-icons text-sm text-amber-400">door_front</span>Gate View
          </button>
          <span class="mx-0.5 h-5 w-px bg-slate-700"></span>
          <button
            type="button"
            (click)="toggleAddMode()"
            class="flex items-center gap-1 rounded-xl px-2.5 py-1 font-bold transition cursor-pointer"
            [class.bg-emerald-500]="addSpotMode()"
            [class.text-slate-950]="addSpotMode()"
            [class.bg-slate-800]="!addSpotMode()"
            [class.text-emerald-300]="!addSpotMode()"
            title="Click anywhere on 3D yard floor to add a new parking spot">
            <span class="material-icons text-sm">add_box</span>
            <span>{{ addSpotMode() ? 'Click Floor to Place' : '+ Add Spot' }}</span>
          </button>
          <button
            type="button"
            (click)="toggleDeleteMode()"
            class="flex items-center gap-1 rounded-xl px-2.5 py-1 font-bold transition cursor-pointer"
            [class.bg-rose-500]="deleteMode()"
            [class.text-white]="deleteMode()"
            [class.bg-slate-800]="!deleteMode()"
            [class.text-rose-300]="!deleteMode()"
            title="Click any spot or building in 3D to delete it">
            <span class="material-icons text-sm">delete_forever</span>
            <span>{{ deleteMode() ? 'Click to Delete' : 'Delete' }}</span>
          </button>
          <button
            type="button"
            [disabled]="!layoutStore.canUndo()"
            (click)="undo()"
            class="flex items-center gap-1 rounded-xl bg-slate-800 px-2 py-1 font-bold text-slate-200 hover:bg-slate-700 disabled:opacity-40 disabled:cursor-not-allowed cursor-pointer"
            title="Undo last layout change">
            <span class="material-icons text-sm">undo</span>
            <span>Undo</span>
          </button>
          @if (layoutStore.customSlotCount() > 0) {
            <button
              type="button"
              (click)="clearCustomSpots()"
              class="flex items-center gap-1 rounded-xl bg-amber-950/70 border border-amber-500/40 px-2 py-1 font-bold text-amber-300 hover:bg-amber-900/70 cursor-pointer">
              <span class="material-icons text-sm">layers_clear</span>
              <span>Clear Added ({{ layoutStore.customSlotCount() }})</span>
            </button>
          }
          @if (addSpotMode()) {
            <input type="text" [(ngModel)]="quickBlock" placeholder="Block" class="w-12 rounded-lg border border-slate-700 bg-slate-800 px-1.5 py-1 text-center text-xs font-bold uppercase text-white" />
            <button type="button" (click)="quickSize = quickSize === '20FT' ? '40FT' : '20FT'"
              class="rounded-lg bg-sky-600 px-2 py-1 text-[11px] font-bold text-white cursor-pointer">{{ quickSize }}</button>
          }
        </div>
      }

      <!-- BOTTOM CONTROLS HINT -->
      <div class="pointer-events-none absolute bottom-3 right-3 z-10 rounded-xl border border-slate-800 bg-slate-900/80 px-3 py-1.5 text-[10.5px] font-semibold text-slate-300 backdrop-blur-md">
        Drag: Orbit 3D · Right-Drag: Pan · Scroll: Zoom · Click Container/Slot: Inspect
      </div>

      <!-- HOVER TOOLTIP -->
      @if (layerHover() && hoveredInfo(); as h) {
        <div
          class="pointer-events-none fixed z-50 rounded-xl border border-slate-700 bg-slate-900/95 px-3 py-2 text-xs text-slate-100 shadow-2xl backdrop-blur-md"
          [style.left.px]="h.screenX + 14"
          [style.top.px]="h.screenY + 14">
          <div class="font-mono font-black text-sky-300">{{ h.title }}</div>
          @if (h.subtitle) {
            <div class="text-[11px] font-semibold text-slate-300">{{ h.subtitle }}</div>
          }
          @if (h.containers.length) {
            <div class="mt-1 flex flex-col gap-0.5">
              @for (c of h.containers; track c) {
                <span class="rounded bg-sky-950/80 border border-sky-700/60 px-1.5 py-0.5 font-mono text-[10px] font-bold text-sky-200">{{ c }}</span>
              }
            </div>
          }
        </div>
      }
    </div>
  `,
})
export class Yard3dViewComponent implements AfterViewInit, OnDestroy {
  public readonly layoutStore = inject(YardLayoutStore);
  private readonly ngZone = inject(NgZone);
  public readonly host3d = viewChild<ElementRef<HTMLDivElement>>('host3d');

  public readonly compact = input(false);
  public readonly selectedSlotId = input<string | null>(null);
  public readonly selectedSlotName = input('');
  public readonly searchedBlock = input('');
  public readonly taskSlotNames = input<string[]>([]);
  public readonly layerBlocks = input(true);
  public readonly layerSlots = input(true);
  public readonly layerGate = input(true);
  public readonly layerHover = input(true);

  public readonly slotSelected = output<ParkingSlot>();
  public readonly tierSelected = output<number>();
  public readonly toastMessage = output<string>();

  public readonly addSpotMode = signal(false);
  public readonly deleteMode = signal(false);
  public readonly hoveredInfo = signal<{ screenX: number; screenY: number; title: string; subtitle?: string; containers: string[] } | null>(null);
  public quickBlock = 'J';
  public quickSize: '20FT' | '40FT' = '20FT';

  public toggleAddMode(): void {
    const next = !this.addSpotMode();
    this.addSpotMode.set(next);
    if (next) this.deleteMode.set(false);
  }

  public toggleDeleteMode(): void {
    const next = !this.deleteMode();
    this.deleteMode.set(next);
    if (next) this.addSpotMode.set(false);
  }

  public undo(): void {
    if (this.layoutStore.undo()) this.toastMessage.emit('Undid last layout change');
  }

  public clearCustomSpots(): void {
    const n = this.layoutStore.clearCustomSlots();
    if (n > 0) this.toastMessage.emit(`Removed ${n} added parking spot(s)`);
  }

  private scene!: THREE.Scene;
  private camera!: THREE.PerspectiveCamera;
  private renderer!: THREE.WebGLRenderer;
  private controls!: OrbitControls;
  private yardGroup = new THREE.Group();
  private structuresGroup = new THREE.Group();
  private slotsGroup = new THREE.Group();
  private badgesGroup = new THREE.Group();
  private groundPlane!: THREE.Mesh;
  private ghostMesh: THREE.Mesh | null = null;
  private resizeObserver?: ResizeObserver;
  private animId = 0;
  private pulseRing: THREE.Mesh | null = null;
  private raycaster = new THREE.Raycaster();
  private pointerDownPos = { x: 0, y: 0 };
  private pickables: THREE.Object3D[] = [];

  // Shared geometries & cached textures
  private box20Geo = new THREE.BoxGeometry(6.06, 2.59, 2.44);
  private box40Geo = new THREE.BoxGeometry(12.19, 2.59, 2.44);
  private pad20Geo = new THREE.PlaneGeometry(6.06, 2.44);
  private pad40Geo = new THREE.PlaneGeometry(12.19, 2.44);
  private containerTex: THREE.CanvasTexture | null = null;
  private solarTex: THREE.CanvasTexture | null = null;

  constructor() {
    effect(() => {
      this.layoutStore.renderSlots();
      this.layoutStore.structures();
      this.selectedSlotId();
      this.selectedSlotName();
      this.searchedBlock();
      this.taskSlotNames();
      this.layerBlocks();
      this.layerSlots();
      this.layerGate();
      if (this.scene && this.renderer) this.rebuildScene();
    });
  }

  public ngAfterViewInit(): void {
    this.initThree();
    if (this.renderer) this.rebuildScene();
  }

  public ngOnDestroy(): void {
    if (this.animId) cancelAnimationFrame(this.animId);
    this.resizeObserver?.disconnect();
    this.controls?.dispose();
    this.renderer?.dispose();
    this.containerTex?.dispose();
    this.solarTex?.dispose();
  }

  public zoomIn(): void {
    if (!this.camera || !this.controls) return;
    const dir = new THREE.Vector3().subVectors(this.controls.target, this.camera.position).multiplyScalar(0.22);
    this.camera.position.add(dir);
    this.controls.update();
  }

  public zoomOut(): void {
    if (!this.camera || !this.controls) return;
    const dir = new THREE.Vector3().subVectors(this.controls.target, this.camera.position).multiplyScalar(-0.25);
    this.camera.position.add(dir);
    this.controls.update();
  }

  public setPreset(preset: 'iso' | 'top' | 'gate'): void {
    if (!this.camera || !this.controls) return;
    if (preset === 'iso') {
      this.controls.target.set(30, 0, -10);
      this.camera.position.set(30, 220, 240);
    } else if (preset === 'top') {
      this.controls.target.set(30, 0, -10);
      this.camera.position.set(30, 320, 0);
    } else if (preset === 'gate') {
      this.controls.target.set(-96, 2, -90);
      this.camera.position.set(-165, 45, -35);
    }
    this.controls.update();
  }

  public fitToYard(): void {
    this.setPreset('iso');
  }

  public focusPoint(x: number, y: number): void {
    if (!this.camera || !this.controls) return;
    this.controls.target.set(x, 2, y);
    this.camera.position.set(x + 18, 42, y + 48);
    this.controls.update();
  }

  public focusSlot(id: string, name = ''): void {
    const clean = name.trim().toUpperCase();
    const match = this.layoutStore.renderSlots().find(
      (s) =>
        (!!id && (s.id === id || s.sourceSlot?.id === id)) ||
        (!!clean && ((s.name || '').trim().toUpperCase() === clean || s.tiers?.some((t) => (t.location || '').trim().toUpperCase() === clean))),
    );
    if (match) this.focusPoint(match.x, match.y);
  }

  public focusBlock(block: string): void {
    const b = block.toUpperCase();
    const matches = this.layoutStore.renderSlots().filter((s) => s.block === b);
    if (!matches.length || !this.camera || !this.controls) return;
    const cx = matches.reduce((s, m) => s + m.x, 0) / matches.length;
    const cy = matches.reduce((s, m) => s + m.y, 0) / matches.length;
    this.controls.target.set(cx, 2, cy);
    this.camera.position.set(cx + 25, 75, cy + 85);
    this.controls.update();
  }

  private initThree(): void {
    const el = this.host3d()?.nativeElement;
    if (!el) return;

    this.scene = new THREE.Scene();
    this.scene.background = new THREE.Color('#0b1220');
    this.scene.fog = new THREE.Fog('#0b1220', 340, 760);

    const w = Math.max(1, el.clientWidth);
    const h = Math.max(1, el.clientHeight);
    this.camera = new THREE.PerspectiveCamera(45, w / h, 1, 1200);
    this.camera.position.set(8, 175, 195);

    try {
      this.renderer = new THREE.WebGLRenderer({ antialias: true, powerPreference: 'high-performance' });
    } catch {
      return;
    }
    this.renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
    this.renderer.setSize(w, h);
    this.renderer.shadowMap.enabled = true;
    this.renderer.shadowMap.type = THREE.PCFSoftShadowMap;
    el.appendChild(this.renderer.domElement);

    this.controls = new OrbitControls(this.camera, this.renderer.domElement);
    this.controls.enableDamping = true;
    this.controls.dampingFactor = 0.08;
    this.controls.maxPolarAngle = Math.PI / 2 - 0.05;
    this.controls.minDistance = 18;
    this.controls.maxDistance = 520;
    this.controls.target.set(8, 0, -4);
    this.controls.update();

    // Lighting
    const hemi = new THREE.HemisphereLight('#e2e8f0', '#1e293b', 0.95);
    this.scene.add(hemi);

    const sun = new THREE.DirectionalLight('#fff7ed', 1.35);
    sun.position.set(110, 190, 120);
    sun.castShadow = true;
    sun.shadow.mapSize.set(2048, 2048);
    sun.shadow.camera.left = -180;
    sun.shadow.camera.right = 180;
    sun.shadow.camera.top = 180;
    sun.shadow.camera.bottom = -180;
    sun.shadow.camera.near = 20;
    sun.shadow.camera.far = 520;
    this.scene.add(sun);

    // Asphalt Yard Ground + subtle Grid
    const groundGeo = new THREE.PlaneGeometry(500, 500);
    const groundMat = new THREE.MeshStandardMaterial({ color: '#141e30', roughness: 0.92, metalness: 0.05 });
    this.groundPlane = new THREE.Mesh(groundGeo, groundMat);
    this.groundPlane.rotation.x = -Math.PI / 2;
    this.groundPlane.receiveShadow = true;
    this.scene.add(this.groundPlane);

    const grid = new THREE.GridHelper(400, 80, '#334155', '#1e293b');
    grid.position.set(39, 0.02, -16);
    this.scene.add(grid);

    // Perimeter Fence / Curb Line
    const borderGeo = new THREE.EdgesGeometry(new THREE.BoxGeometry(344, 0.8, 338));
    const borderLine = new THREE.LineSegments(borderGeo, new THREE.LineBasicMaterial({ color: '#475569' }));
    borderLine.position.set(39, 0.4, -16);
    this.scene.add(borderLine);

    this.yardGroup.add(this.structuresGroup, this.slotsGroup, this.badgesGroup);
    this.scene.add(this.yardGroup);

    // Ghost box for "+ Add Spot" mode
    this.ghostMesh = new THREE.Mesh(
      this.box20Geo,
      new THREE.MeshBasicMaterial({ color: '#10b981', transparent: true, opacity: 0.45, wireframe: false }),
    );
    this.ghostMesh.visible = false;
    this.scene.add(this.ghostMesh);

    this.containerTex = this.makeCorrugatedTexture();
    this.solarTex = this.makeSolarTexture();

    if (typeof ResizeObserver !== 'undefined') {
      this.resizeObserver = new ResizeObserver(() => {
        if (!el || !this.renderer || !this.camera) return;
        const cw = Math.max(1, el.clientWidth);
        const ch = Math.max(1, el.clientHeight);
        this.camera.aspect = cw / ch;
        this.camera.updateProjectionMatrix();
        this.renderer.setSize(cw, ch);
      });
      this.resizeObserver.observe(el);
    }

    this.ngZone.runOutsideAngular(() => {
      const tick = () => {
        this.animId = requestAnimationFrame(tick);
        if (this.pulseRing) {
          const t = (performance.now() % 1600) / 1600;
          const s = 1 + t * 0.55;
          this.pulseRing.scale.set(s, s, 1);
          (this.pulseRing.material as THREE.MeshBasicMaterial).opacity = (1 - t) * 0.55;
        }
        this.controls.update();
        this.renderer.render(this.scene, this.camera);
      };
      tick();
    });
  }

  private rebuildScene(): void {
    this.clearGroup(this.structuresGroup);
    this.clearGroup(this.slotsGroup);
    this.clearGroup(this.badgesGroup);
    this.pickables = [];
    this.pulseRing = null;

    // 1. Structures (Warehouses, Offices, Canteen, Gates, Roads, Hold)
    for (const st of this.layoutStore.structures()) {
      if ((st.type === 'gate-in' || st.type === 'gate-out') && !this.layerGate()) continue;
      this.buildStructureMesh(st);
    }

    // 2. Slots & Stacked 3D Containers
    const slots = this.layoutStore.renderSlots();
    if (this.layerSlots()) {
      const selId = this.selectedSlotId();
      const selName = this.selectedSlotName().trim().toUpperCase();
      const searchBlk = this.searchedBlock().toUpperCase();
      const picked = new Set(this.taskSlotNames());

      for (const s of slots) {
        const sName = (s.name || '').trim().toUpperCase();
        const isSel =
          (!!selId && (s.id === selId || s.sourceSlot?.id === selId)) ||
          (!!selName && (sName === selName || s.tiers?.some((t) => (t.location || '').trim().toUpperCase() === selName)));
        const isHighlighted = isSel || (!!searchBlk && s.block === searchBlk) || picked.has(s.name);
        this.buildSlotAndContainers(s, isSel, isHighlighted, picked.has(s.name));
      }
    }

    // 3. Block Labels (group sub-blocks BX/CX/DX/EX/HS under A–I just like Overview)
    if (this.layerBlocks()) {
      const parentOf: Record<string, string> = {
        BX: 'B', CX: 'C', ED: 'C', DX: 'D', HS: 'D', EX: 'E', E9: 'E', '14': 'F',
      };
      const groups = new Map<string, YardRenderSlot[]>();
      for (const s of slots) {
        const raw = (s.block || 'YARD').toUpperCase();
        const b = parentOf[raw] ?? raw;
        const arr = groups.get(b) ?? [];
        arr.push(s);
        groups.set(b, arr);
      }
      for (const [block, list] of groups) {
        const isMain = ['A', 'B', 'C', 'D', 'E', 'F', 'G', 'H', 'I'].includes(block);
        const hasCustom = list.some((s) => s.isCustom);
        if (!isMain && !hasCustom) continue;
        const mainList = isMain ? list.filter((s) => s.block === block) : list;
        const anchor = mainList.length ? mainList : list;
        const cx = anchor.reduce((sum, s) => sum + s.x, 0) / anchor.length;
        const cy = anchor.reduce((sum, s) => sum + s.y, 0) / anchor.length;
        const occ = list.filter((s) => s.status === 'occupied' || s.tiers.length > 0).length;
        const pct = Math.round((occ / list.length) * 100);
        const sprite = this.makeLabelSprite(`Block ${block} (${pct}%)`, BLOCK_COLORS[block] ?? '#0ea5e9');
        sprite.position.set(cx, 15.5, cy);
        this.badgesGroup.add(sprite);
      }
    }
  }

  private buildStructureMesh(st: YardStructure): void {
    const g = new THREE.Group();
    g.position.set(st.x, 0, st.y);
    g.rotation.y = -(st.angleDeg * Math.PI) / 180;

    if (st.type === 'road') {
      const road = new THREE.Mesh(
        new THREE.BoxGeometry(st.width, 0.08, st.length),
        new THREE.MeshStandardMaterial({ color: '#273549', roughness: 0.9 }),
      );
      road.position.y = 0.04;
      road.receiveShadow = true;
      g.add(road);
    } else if (st.type === 'hold-zone') {
      const pad = new THREE.Mesh(
        new THREE.PlaneGeometry(st.width, st.length),
        new THREE.MeshBasicMaterial({ color: '#dc2626', transparent: true, opacity: 0.25, side: THREE.DoubleSide }),
      );
      pad.rotation.x = -Math.PI / 2;
      pad.position.y = 0.06;
      g.add(pad);
      const border = new THREE.LineSegments(
        new THREE.EdgesGeometry(new THREE.BoxGeometry(st.width, 0.35, st.length)),
        new THREE.LineBasicMaterial({ color: '#ef4444' }),
      );
      border.position.y = 0.18;
      g.add(border);
      const lbl = this.makeLabelSprite(st.label, '#dc2626');
      lbl.position.set(0, 6, 0);
      g.add(lbl);
    } else if (st.type === 'warehouse') {
      const h = st.heightMeters || 9.5;
      const body = new THREE.Mesh(
        new THREE.BoxGeometry(st.width, h, st.length),
        new THREE.MeshStandardMaterial({ color: '#64748b', roughness: 0.65, metalness: 0.2 }),
      );
      body.position.y = h / 2;
      body.castShadow = true;
      body.receiveShadow = true;
      body.userData = { structure: st };
      g.add(body);
      this.pickables.push(body);

      // Roof cap
      const roof = new THREE.Mesh(
        new THREE.BoxGeometry(st.width + 0.8, 0.6, st.length + 0.8),
        new THREE.MeshStandardMaterial({
          color: st.hasSolarPanels ? '#1e3a8a' : '#94a3b8',
          map: st.hasSolarPanels ? this.solarTex : null,
          roughness: 0.45,
          metalness: 0.35,
        }),
      );
      roof.position.y = h + 0.3;
      roof.castShadow = true;
      g.add(roof);

      const lbl = this.makeLabelSprite(st.label, '#475569');
      lbl.position.set(0, h + 6.5, 0);
      g.add(lbl);
    } else if (st.type === 'office' || st.type === 'canteen' || st.type === 'reefer-station' || st.type === 'custom') {
      const h = st.heightMeters || 5;
      const body = new THREE.Mesh(
        new THREE.BoxGeometry(st.width, h, st.length),
        new THREE.MeshStandardMaterial({ color: st.color, roughness: 0.5, metalness: 0.15 }),
      );
      body.position.y = h / 2;
      body.castShadow = true;
      body.receiveShadow = true;
      body.userData = { structure: st };
      g.add(body);
      this.pickables.push(body);

      // Glass window strip for Office & Canteen
      if (st.type === 'office' || st.type === 'canteen') {
        const glass = new THREE.Mesh(
          new THREE.BoxGeometry(st.width + 0.15, h * 0.32, st.length + 0.15),
          new THREE.MeshStandardMaterial({ color: '#bae6fd', roughness: 0.15, metalness: 0.6 }),
        );
        glass.position.y = h * 0.58;
        g.add(glass);
      }

      if (st.label.trim()) {
        const lbl = this.makeLabelSprite(st.label, st.color);
        lbl.position.set(0, h + 4.5, 0);
        g.add(lbl);
      }
    } else if (st.type === 'weighbridge') {
      const deck = new THREE.Mesh(
        new THREE.BoxGeometry(st.width, 0.55, st.length),
        new THREE.MeshStandardMaterial({ color: '#0284c7', roughness: 0.4, metalness: 0.5 }),
      );
      deck.position.y = 0.28;
      deck.castShadow = true;
      g.add(deck);
      const lbl = this.makeLabelSprite(st.label, '#0284c7');
      lbl.position.set(0, 4.5, 0);
      g.add(lbl);
    } else if (st.type === 'gate-in' || st.type === 'gate-out') {
      const isIn = st.type === 'gate-in';
      const col = isIn ? '#16a34a' : '#dc2626';
      // Security post + barrier arm
      const post = new THREE.Mesh(
        new THREE.BoxGeometry(1.4, 3.2, 1.4),
        new THREE.MeshStandardMaterial({ color: '#e2e8f0', roughness: 0.5 }),
      );
      post.position.set(-st.width / 2 + 1, 1.6, 0);
      post.castShadow = true;
      g.add(post);

      const arm = new THREE.Mesh(
        new THREE.BoxGeometry(st.width - 1.5, 0.22, 0.22),
        new THREE.MeshStandardMaterial({ color: col, emissive: col, emissiveIntensity: 0.35 }),
      );
      arm.position.set(0.5, 1.3, 0);
      g.add(arm);

      const pad = new THREE.Mesh(
        new THREE.PlaneGeometry(st.width, st.length),
        new THREE.MeshBasicMaterial({ color: col, transparent: true, opacity: 0.35, side: THREE.DoubleSide }),
      );
      pad.rotation.x = -Math.PI / 2;
      pad.position.y = 0.09;
      g.add(pad);

      const lbl = this.makeLabelSprite(st.label, col);
      lbl.position.set(0, 5.5, 0);
      g.add(lbl);
    }

    this.structuresGroup.add(g);
  }

  private buildSlotAndContainers(slot: YardRenderSlot, isSelected: boolean, isHighlighted: boolean, isPicked: boolean): void {
    const use = slotUsage(slot.sourceSlot);
    const group = new THREE.Group();
    group.position.set(slot.x, 0, slot.y);
    group.rotation.y = -(slot.angleDeg * Math.PI) / 180;

    // Ground slot pad + painted outline
    const padColor = isPicked ? '#2563eb' : isHighlighted ? '#facc15' : use.state === 'available' ? '#38bdf8' : use.color;
    const pad = new THREE.Mesh(
      slot.isForty ? this.pad40Geo : this.pad20Geo,
      new THREE.MeshBasicMaterial({
        color: padColor,
        transparent: true,
        opacity: isHighlighted || isPicked ? 0.72 : use.state === 'available' ? 0.14 : 0.28,
        side: THREE.DoubleSide,
      }),
    );
    pad.rotation.x = -Math.PI / 2;
    pad.position.y = 0.05;
    pad.scale.set(slot.lengthMeters / (slot.isForty ? 12.19 : 6.06), slot.widthMeters / 2.44, 1);
    pad.userData = { slot: slot.sourceSlot, renderSlot: slot };
    group.add(pad);
    this.pickables.push(pad);

    const outline = new THREE.LineSegments(
      new THREE.EdgesGeometry(new THREE.PlaneGeometry(slot.lengthMeters, slot.widthMeters)),
      new THREE.LineBasicMaterial({ color: isHighlighted && !isPicked ? '#facc15' : padColor }),
    );
    outline.rotation.x = -Math.PI / 2;
    outline.position.y = 0.07;
    group.add(outline);

    // Stacked 3D Containers: render strictly at each container's exact API tier height (`t.tier`),
    // matching Google Map 3D (`PAD_Y + t.tier * TIER_H`) so a Tier 3 container renders at Tier 3, never on the ground.
    const tiers = [...(slot.tiers ?? [])].sort((a, b) => a.tier - b.tier);
    for (const t of tiers) {
      const tierIdx = Math.max(0, Number.isFinite(t.tier) ? t.tier : 0);
      const is40 = t.size === 40 || slot.isForty;
      const geo = is40 ? this.box40Geo : this.box20Geo;
      const baseColor = isHighlighted && !isPicked
        ? '#facc15'
        : isPicked
          ? '#3b82f6'
          : BLOCK_COLORS[slot.block] ?? TIER_CONTAINER_COLORS[t.tier % TIER_CONTAINER_COLORS.length];

      const mat = new THREE.MeshStandardMaterial({
        color: baseColor,
        map: this.containerTex,
        roughness: 0.55,
        metalness: 0.28,
        emissive: isHighlighted && !isPicked ? '#854d0e' : '#000000',
        emissiveIntensity: isSelected ? 0.55 : isHighlighted && !isPicked ? 0.35 : 0,
      });

      const box = new THREE.Mesh(geo, mat);
      box.position.y = 0.08 + tierIdx * 2.63 + 1.295;
      box.castShadow = true;
      box.receiveShadow = true;
      box.userData = { slot: slot.sourceSlot, renderSlot: slot, tier: t.tier };
      group.add(box);
      this.pickables.push(box);
    }

    // Bright yellow border + animated pulsing glow ring (matching Street View highlight)
    if (isHighlighted && !isPicked) {
      const borderMat = new THREE.MeshBasicMaterial({ color: '#facc15', transparent: true, opacity: isSelected ? 0.95 : 0.7, side: THREE.DoubleSide });
      const bThick = isSelected ? 0.42 : 0.22;
      const hl = slot.lengthMeters / 2 + bThick / 2;
      const hw = slot.widthMeters / 2 + bThick / 2;
      const borderBars: [number, number, number, number][] = [
        [0, hw, slot.lengthMeters + bThick * 2, bThick],
        [0, -hw, slot.lengthMeters + bThick * 2, bThick],
        [hl, 0, bThick, slot.widthMeters],
        [-hl, 0, bThick, slot.widthMeters],
      ];
      for (const [bx, bz, bw, bd] of borderBars) {
        const bar = new THREE.Mesh(new THREE.PlaneGeometry(bw, bd), borderMat);
        bar.rotation.x = -Math.PI / 2;
        bar.position.set(bx, 0.11, bz);
        group.add(bar);
      }
    }

    if (isSelected) {
      const innerR = Math.max(slot.lengthMeters, slot.widthMeters) * 0.55;
      const ring = new THREE.Mesh(
        new THREE.RingGeometry(innerR * 0.82, innerR * 1.15, 48),
        new THREE.MeshBasicMaterial({ color: '#facc15', transparent: true, opacity: 0.45, side: THREE.DoubleSide }),
      );
      ring.rotation.x = -Math.PI / 2;
      ring.position.y = 0.12;
      group.add(ring);
      this.pulseRing = ring;

      const glowPad = new THREE.Mesh(
        new THREE.PlaneGeometry(slot.lengthMeters + 1.8, slot.widthMeters + 1.8),
        new THREE.MeshBasicMaterial({ color: '#fde047', transparent: true, opacity: 0.28, side: THREE.DoubleSide }),
      );
      glowPad.rotation.x = -Math.PI / 2;
      glowPad.position.y = 0.04;
      group.add(glowPad);

      const topY = tiers.length ? 0.08 + (Math.max(...tiers.map((t) => Math.max(0, Number.isFinite(t.tier) ? t.tier : 0))) + 1) * 2.63 : 0.2;
      const pole = new THREE.Mesh(
        new THREE.CylinderGeometry(0.14, 0.14, 5.5, 10),
        new THREE.MeshBasicMaterial({ color: '#facc15' }),
      );
      pole.position.y = topY + 2.75;
      group.add(pole);
      const beacon = new THREE.Mesh(
        new THREE.SphereGeometry(0.85, 14, 14),
        new THREE.MeshBasicMaterial({ color: '#facc15' }),
      );
      beacon.position.y = topY + 5.7;
      group.add(beacon);
    }

    this.slotsGroup.add(group);
  }

  // Pointer Events (Click to select or place spot + Hover tooltip)
  public onPointerDown(ev: PointerEvent): void {
    this.pointerDownPos = { x: ev.clientX, y: ev.clientY };
  }

  public onPointerMove(ev: PointerEvent): void {
    const hit = this.raycastGroundOrPickables(ev);
    if (this.addSpotMode() && this.ghostMesh) {
      if (hit.groundPoint) {
        this.ghostMesh.visible = true;
        this.ghostMesh.geometry = this.quickSize === '40FT' ? this.box40Geo : this.box20Geo;
        this.ghostMesh.position.set(Math.round(hit.groundPoint.x), 1.35, Math.round(hit.groundPoint.z));
      } else {
        this.ghostMesh.visible = false;
      }
      return;
    }
    if (this.ghostMesh) this.ghostMesh.visible = false;

    if (this.layerHover() && hit.slot) {
      const rs = hit.renderSlot;
      const use = slotUsage(hit.slot);
      const containers = (hit.slot.tiers ?? []).slice().sort((a, b) => b.tier - a.tier).map((t) => `T${tierName(t.tier)} · ${t.containerNo} (${t.size}ft)`);
      this.hoveredInfo.set({
        screenX: ev.clientX,
        screenY: ev.clientY,
        title: `${hit.slot.name}${hit.tier != null ? ' · Tier ' + tierName(hit.tier) : ''}`,
        subtitle: `${use.label}${rs ? (rs.isForty ? ' · 40ft' : ' · 20ft') : ''}`,
        containers,
      });
    } else if (this.hoveredInfo()) {
      this.hoveredInfo.set(null);
    }
  }

  public onPointerUp(ev: PointerEvent): void {
    const moved = Math.hypot(ev.clientX - this.pointerDownPos.x, ev.clientY - this.pointerDownPos.y);
    if (moved > 5) return; // was an orbit/pan drag

    const hit = this.raycastGroundOrPickables(ev);
    if (this.deleteMode()) {
      if (hit.renderSlot) {
        this.layoutStore.deleteSlot(hit.renderSlot);
        this.toastMessage.emit(`Deleted spot ${hit.renderSlot.name}`);
        return;
      }
      if (hit.structure) {
        this.layoutStore.deleteStructure(hit.structure.id);
        this.toastMessage.emit(`Deleted ${hit.structure.label}`);
        return;
      }
      return;
    }

    if (this.addSpotMode() && hit.groundPoint) {
      const created = this.layoutStore.addCustomSlot({
        x: Math.round(hit.groundPoint.x),
        y: Math.round(hit.groundPoint.z),
        block: this.quickBlock || 'J',
        slotType: this.quickSize,
        angleDeg: 0,
      });
      this.toastMessage.emit(`Added 3D parking spot ${created.name}`);
      return;
    }

    if (hit.slot) {
      this.slotSelected.emit(hit.slot);
      if (hit.tier != null) this.tierSelected.emit(hit.tier);
    }
  }

  private raycastGroundOrPickables(ev: PointerEvent): {
    slot?: ParkingSlot;
    renderSlot?: YardRenderSlot;
    structure?: YardStructure;
    tier?: number;
    groundPoint?: THREE.Vector3;
  } {
    const el = this.host3d()?.nativeElement;
    if (!el || !this.camera) return {};
    const rect = el.getBoundingClientRect();
    const ndc = new THREE.Vector2(
      ((ev.clientX - rect.left) / rect.width) * 2 - 1,
      -((ev.clientY - rect.top) / rect.height) * 2 + 1,
    );
    this.raycaster.setFromCamera(ndc, this.camera);

    const hits = this.raycaster.intersectObjects(this.pickables, false);
    if (hits.length > 0) {
      const ud = hits[0].object.userData as {
        slot?: ParkingSlot;
        renderSlot?: YardRenderSlot;
        structure?: YardStructure;
        tier?: number;
      };
      return { slot: ud.slot, renderSlot: ud.renderSlot, structure: ud.structure, tier: ud.tier };
    }
    const groundHits = this.raycaster.intersectObject(this.groundPlane, false);
    if (groundHits.length > 0) {
      return { groundPoint: groundHits[0].point };
    }
    return {};
  }

  // Helpers for textures & floating sprites
  private makeCorrugatedTexture(): THREE.CanvasTexture {
    const c = document.createElement('canvas');
    c.width = 128;
    c.height = 64;
    const ctx = c.getContext('2d')!;
    ctx.fillStyle = '#ffffff';
    ctx.fillRect(0, 0, 128, 64);
    for (let x = 0; x < 128; x += 8) {
      ctx.fillStyle = 'rgba(0,0,0,0.16)';
      ctx.fillRect(x, 0, 3, 64);
      ctx.fillStyle = 'rgba(255,255,255,0.12)';
      ctx.fillRect(x + 3, 0, 2, 64);
    }
    ctx.strokeStyle = 'rgba(0,0,0,0.35)';
    ctx.lineWidth = 4;
    ctx.strokeRect(0, 0, 128, 64);
    const tex = new THREE.CanvasTexture(c);
    tex.wrapS = THREE.RepeatWrapping;
    tex.wrapT = THREE.ClampToEdgeWrapping;
    return tex;
  }

  private makeSolarTexture(): THREE.CanvasTexture {
    const c = document.createElement('canvas');
    c.width = 256;
    c.height = 128;
    const ctx = c.getContext('2d')!;
    ctx.fillStyle = '#334155';
    ctx.fillRect(0, 0, 256, 128);
    ctx.fillStyle = '#1d4ed8';
    for (let r = 0; r < 4; r++) {
      for (let col = 0; col < 10; col++) {
        ctx.fillRect(14 + col * 23, 14 + r * 26, 19, 20);
        ctx.strokeStyle = '#93c5fd';
        ctx.lineWidth = 0.8;
        ctx.strokeRect(14 + col * 23, 14 + r * 26, 19, 20);
      }
    }
    return new THREE.CanvasTexture(c);
  }

  private makeLabelSprite(text: string, borderColor: string): THREE.Sprite {
    const c = document.createElement('canvas');
    c.width = 320;
    c.height = 84;
    const ctx = c.getContext('2d')!;
    ctx.fillStyle = 'rgba(255, 255, 255, 0.96)';
    ctx.strokeStyle = borderColor;
    ctx.lineWidth = 6;
    ctx.beginPath();
    ctx.roundRect(8, 8, 304, 68, 18);
    ctx.fill();
    ctx.stroke();

    ctx.fillStyle = '#0f172a';
    ctx.font = '800 28px Inter, system-ui, sans-serif';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(text, 160, 44, 280);

    const tex = new THREE.CanvasTexture(c);
    const mat = new THREE.SpriteMaterial({ map: tex, transparent: true, depthTest: false });
    const sp = new THREE.Sprite(mat);
    sp.scale.set(18, 4.7, 1);
    return sp;
  }

  private clearGroup(g: THREE.Group): void {
    while (g.children.length > 0) {
      const child = g.children[0];
      g.remove(child);
      child.traverse((obj: any) => {
        if (obj.material) {
          if (Array.isArray(obj.material)) obj.material.forEach((m: any) => m.dispose());
          else obj.material.dispose();
        }
      });
    }
  }
}
