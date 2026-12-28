import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  HostListener,
  NgZone,
  OnDestroy,
  OnInit,
  ViewEncapsulation,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { buildGateLayer } from './gate-layer';
import { canvasLayout, screenMetres } from './canvas-layout';
import { tierColor } from './components/yard-3d/yard-3d.scene';
import { Yard3dComponent, Yard3dSign, Yard3dView, Yard3dZone } from './components/yard-3d/yard-3d.component';
import { YARD_KPIS, YardPrefs } from './yard-prefs';
import { YardEvent } from '../tasks/pages/yard-events/yard-events.component';
import { dropSlots, footOf, mergeFortyFootSlots, SLOT_TIERS, slotUsage, tierName, tierRowsOf, TOP_TIER, YARD_VIEW, YardMapService } from './yard-map.service';
import {
  ParkingSlot,
  ParkingSlotStatus,
  YardLabelZoomConfig,
  DEFAULT_YARD_LABEL_CONFIG,
} from './yard-map.models';
import { AuthService } from 'core/services/auth/auth.service';
import { AdminRepository } from 'core/services/admin.repository';
import { LocalizationService } from 'core/services/localization.service';
import { TranslatePipe } from 'shared/pipes';
import * as L from 'leaflet';
import 'leaflet-rotate'; // adds map rotation (setBearing) to Leaflet; must load after leaflet
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';

import { LocationMasterComponent } from './components/location-master/location-master.component';
import { LocationMasterRecord } from './components/location-master/location-master.models';
import { ZoneCategoryMasterComponent } from './components/zone-category-master/zone-category-master.component';
import { YardZoneRecord, zoneHasSlot, zoneOutlines } from './components/zone-category-master/zone-category-master.models';
import { ZoneStore } from './components/zone-category-master/zone-store.service';

/** Text from a user-typed field, safe inside map tooltip / label HTML. */
const escHtml = (v: string) => v.replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]!);
import { EquipmentRecord } from './components/equipment-master/equipment-master.models';
import {
  YardSettingsComponent,
  SettingsSection,
} from './components/yard-settings/yard-settings.component';
import { UtilizationHeatmapComponent } from './components/utilization-heatmap/utilization-heatmap.component';
import { GateMasterRecord } from './components/gate-master/gate-master.models';
import { YardMapFocus } from './yard-map-focus';
import { MapTaskComponent } from './components/map-task/map-task.component';
import { boxesOf, MAX_TASK_SLOTS, slotCount } from './components/map-task/map-task';
import { BLOCK_SLOTS_20FT, EXTRA_SLOTS_20FT, TIERS_PER_SLOT, TOTAL_SLOTS_20FT } from './yard-slot-counts';
import { Yard3dViewComponent } from './designer/yard-3d-view.component';
import { YardLayoutStore } from './designer/yard-layout.store';
import { YardViewMode } from './designer/yard-layout.models';

type RotatableMap = L.Map & { setBearing(degrees: number): void; getBearing(): number };

interface BlockCluster {
  block: string;
  title: string;
  icon: string;
  color: string;
  centerLat: number;
  centerLng: number;
  totalSlots: number;
  occupiedSlots: number;
}

/** Tab id -> its ?tab= value in the address ('' = the overview, no parameter). The top bar links use the same values. */
const YARD_TAB_SLUGS: Record<string, string> = {
  'Yard Map Overview': '', 'Location Master': 'locations', 'Zone & Category': 'zones', 'Utilization & Heatmap': 'heatmap', Setting: 'settings',
};
/** Old ?tab= values of screens that moved to the Equipment module (Gate Master, Equipment Master): opened there. */
const MOVED_TABS: Record<string, string> = { gates: '/equipment/gates', equipment: '/equipment/master' };


/** A quick-search suggestion on the Yard Map. */
export interface SearchHit { kind: 'container' | 'slot' | 'block' | 'drop'; no: string; slot: ParkingSlot; tier?: number; size?: number; slots?: ParkingSlot[]; drop?: YardEvent }

/** What is under the slots: a Google / Esri map, or the plain Canvas drawing. */
type BaseLayer = 'google-satellite' | 'google-hybrid' | 'esri-satellite' | 'google-street' | 'canvas' | '3d';
/**
 * A polygon drawn at its exact place. Leaflet rounds every corner to a whole pixel, which makes straight rows look
 * ragged on a rotated map.
 */
class ExactPolygon extends L.Polygon {
  public constructor(at: L.LatLngExpression[], options: L.PolylineOptions) {
    super(at, { ...options, smoothFactor: 0, noClip: true });
  }
  protected _projectLatlngs(latlngs: L.LatLng[] | L.LatLng[][], result: L.Point[][], bounds: L.Bounds): void {
    if (Array.isArray(latlngs[0])) return (latlngs as L.LatLng[][]).forEach((l) => this._projectLatlngs(l, result, bounds));
    const map = (this as unknown as { _map: L.Map })._map;
    const ring = (latlngs as L.LatLng[]).map((l) => map.project(l).subtract(map.getPixelOrigin()));
    ring.forEach((p) => bounds.extend(p));
    result.push(ring);
  }
}
/** Middle of the straight drawing (Canvas and 3D), which is a bit taller than the real yard. */
const STRAIGHT_CENTER = screenMetres(YARD_VIEW.bearing).gps([8, 2]);
/** Canvas view: row letters show from this zoom. */
const ROW_NAME_ZOOM = 19.4;

@Component({
  selector: 'app-yard-map',
  standalone: true,
  imports: [
    DecimalPipe,
    FormsModule,
    RouterLink,
    TranslatePipe,
    LocationMasterComponent,
    ZoneCategoryMasterComponent,
    YardSettingsComponent,
    UtilizationHeatmapComponent,
    MapTaskComponent,
    Yard3dComponent,
    Yard3dViewComponent,
  ],
  templateUrl: './yard-map.component.html',
  styleUrls: ['./yard-map.component.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  encapsulation: ViewEncapsulation.None,
})
export class YardMapComponent implements OnInit, AfterViewInit, OnDestroy {
  public readonly hostElement = inject(ElementRef);
  private readonly ngZone = inject(NgZone);
  private readonly router = inject(Router);
  private readonly i18n = inject(LocalizationService);
  private readonly route = inject(ActivatedRoute);
  public readonly yardService = inject(YardMapService);
  /** "View on map" from the Equipment module, waiting for this map. */
  private readonly focus = inject(YardMapFocus);
  private readonly prefs = inject(YardPrefs);
  /** KPI card switched on in Yard Map > Settings > Display. */
  public kpi = (k: string): boolean => this.prefs.shows(k);
  /** TEMPORARY, hard-coded 20 ft slot counts (yard-slot-counts.ts) for the 20 ft Slots card; remove with that file. */
  public readonly slots20 = { blocks: BLOCK_SLOTS_20FT, extra: EXTRA_SLOTS_20FT, total: TOTAL_SLOTS_20FT, tiers: TIERS_PER_SLOT };
  public readonly showBlockSlots = signal(false);
  public readonly kpiCount = computed(() => YARD_KPIS.filter((c) => this.prefs.shows(c.key)).length);
  public readonly auth = inject(AuthService);
  public readonly repository = inject(AdminRepository);

  public readonly mapContainer = viewChild<ElementRef<HTMLDivElement>>('leafletMapContainer');
  public readonly view3dDesigner = viewChild(Yard3dViewComponent);
  public readonly layoutStore = inject(YardLayoutStore);

  // Leaflet map instance
  private map: L.Map | null = null;
  private polygonLayerGroup: L.LayerGroup | null = null;
  private markerLayerGroup: L.LayerGroup | null = null;
  private blockBadgeLayerGroup: L.LayerGroup | null = null;
  private highlightCircleGroup: L.LayerGroup | null = null;
  /** Zones from Zone & Category: their slots take the zone colour and a label shows the zone ID. */
  private readonly zoneStore = inject(ZoneStore);
  private zoneLabelLayer: L.LayerGroup | null = null;
  private currentTileLayer: L.TileLayer | null = null;

  // Configurable zoom thresholds and minimum pixel dimensions for Level of Detail
  public readonly labelConfig: YardLabelZoomConfig = { ...DEFAULT_YARD_LABEL_CONFIG };
  private lodUpdateTimer: ReturnType<typeof setTimeout> | null = null;

  // Mockup Sub-Navigation Tabs
  public readonly activeTab = signal<string>('Yard Map Overview');
  public readonly tabsList = [
    { id: 'Yard Map Overview', label: 'YARD.TAB_OVERVIEW', icon: 'menu_book' },
    { id: 'Location Master', label: 'YARD.TAB_LOCATION_MASTER', icon: 'crop_free' },
    { id: 'Zone & Category', label: 'YARD.TAB_ZONE_CATEGORY', icon: 'category' },
    { id: 'Utilization & Heatmap', label: 'YARD.TAB_UTILIZATION_HEATMAP', icon: 'whatshot' },
    { id: 'Setting', label: 'SHELL.SETTINGS', icon: 'settings' },
  ];

  // Mockup Controls Bar (Site, View, Search, Actions)
  // Sites: the same backend list and selection as the topbar (sites of the selected client).
  public readonly siteOptions = computed(() => this.repository.sitesForSelectedClient());
  public readonly selectedSiteId = computed(() => {
    const sid = this.auth.selectedSiteId();
    const sites = this.siteOptions();
    return sites.some((s) => s.id === sid) ? sid : (sites[0]?.id ?? '');
  });
  public readonly siteSelection = computed(() => this.siteOptions().find((s) => s.id === this.selectedSiteId())?.name || this.i18n.translate('COMMON.SELECT_SITE'));
  public readonly siteDropdownOpen = signal<boolean>(false);

  public readonly viewDropdownOpen = signal<boolean>(false);
  /**
   * The Yard Map page itself, not the map inside a Stacker Operator screen: those draw driving routes at real GPS points,
   * which would not fit the straight drawing, so they have no Canvas / 3D view.
   */
  private readonly ownPage = this.route.snapshot?.component === YardMapComponent;
  public readonly yardViewMode = signal<YardViewMode>('satellite');
  public readonly viewOptions = computed(() => [
    { id: 'google-satellite' as const, label: this.i18n.translate('YARD.VIEW_SATELLITE') },
    { id: 'google-hybrid' as const, label: this.i18n.translate('YARD.VIEW_HYBRID') },
    { id: 'google-street' as const, label: this.i18n.translate('YARD.VIEW_STREET') },
    ...(this.ownPage
      ? [
          { id: 'canvas' as const, label: this.i18n.translate('YARD.VIEW_CANVAS') },
          { id: '3d' as const, label: this.i18n.translate('YARD.VIEW_3D') },
          { id: '3d-twin' as const, label: '3D Twin' },
        ]
      : []),
  ]);

  public readonly searchQuery = signal<string>('');

  // Filter Popover Dropdown State
  public readonly filterDropdownOpen = signal<boolean>(false);
  public readonly activeFilterCount = computed<number>(() => {
    let count = 0;
    if (this.filterLocation()) count++;
    if (this.filterContainerNo()) count++;
    if (this.filterCycle() && this.filterCycle() !== 'all') count++;
    if (this.searchQuery().trim()) count++;
    return count;
  });

  // Floating Overlays State (Map Layers & Legend)
  public readonly mapLayersExpanded = signal<boolean>(true);
  public readonly legendExpanded = signal<boolean>(true);
  public readonly gpsExpanded = signal<boolean>(true);
  /** Embedded (Stacker Operator): Map Layers, Legend and GPS card start as icons and open on click. */
  public readonly compact = input(false);
  public readonly isMapMaximized = signal<boolean>(false);
  /** Map rotation in degrees clockwise from north (0 = north up). */
  /** Default view (matches the agreed screenshot): Block A on top, Block I at the bottom, warehouse level. */
  public readonly defaultBearing = YARD_VIEW.bearing;
  private readonly defaultCenter: L.LatLngTuple = YARD_VIEW.center;
  public readonly bearing = signal(this.defaultBearing);

  // Layer Visibility Toggles
  public readonly layerBlocks = signal<boolean>(true);
  /** Map Layers > Zones: zone colours, boundaries and labels from Zone & Category. */
  public readonly layerZones = signal<boolean>(true);
  /** Map Layers > Slots: the slot squares (parking locations) themselves. */
  public readonly layerSlots = signal<boolean>(true);
  public readonly layerLocations = signal<boolean>(true);
  public readonly layerContainers = signal<boolean>(false);
  public readonly layerEquipment = signal<boolean>(false);
  public readonly layerGate = signal<boolean>(true);
  public readonly layerRoutes = signal<boolean>(false);
  /** Show the info tooltip when hovering blocks and slots. */
  public readonly layerHover = signal<boolean>(true);
  public readonly layerGpsLive = signal<boolean>(true);

  /** The view a map inside another screen opens in (Stacker Operator: satellite). The Yard Map page itself opens in 3D. */
  public readonly defaultBaseLayer = input<BaseLayer>('google-street');
  public readonly activeBaseLayer = signal<BaseLayer>(this.ownPage ? '3d' : 'google-street');
  /** Canvas view: black slots on white, every row of a block on one straight line (canvas-layout.ts). */
  public readonly canvasView = computed(() => this.activeBaseLayer() === 'canvas');
  /** Canvas and 3D: the slots stand in straight rows instead of at their GPS place. */
  private readonly straight = computed(() => this.canvasView() || this.view3d());
  /** 3D view: app-yard-3d draws the street map, the straight Canvas slots and the stacks over the (then empty) map. The map still holds the place and zoom. */
  public readonly view3d = computed(() => this.activeBaseLayer() === '3d');
  private readonly scene3d = viewChild(Yard3dComponent);
  public start3d: Yard3dView = { center: STRAIGHT_CENTER, zoom: 19 };
  public readonly tierColor = tierColor;
  public readonly tierColors3d = [3, 2, 1, 0];
  private following3d = false;
  /** Zones for the 3D view (Zones layer on): active zones with slots on the map, their boundaries, labels and categories. */
  public readonly zones3d = computed<Yard3dZone[]>(() => {
    if (!this.layerZones()) return [];
    const slots = this.placed();
    const catColor = new Map(this.zoneStore.categories().map((c) => [c.id, c.colorHex]));
    return this.zoneStore.zones().flatMap((z): Yard3dZone[] => {
      if (z.status !== 'Active') return [];
      const inZone = slots.filter((s) => zoneHasSlot(z, s) && Number.isFinite(s.lat) && Number.isFinite(s.lng));
      if (!inZone.length) return [];
      const at = { lat: inZone.reduce((t, s) => t + s.lat, 0) / inZone.length, lng: inZone.reduce((t, s) => t + s.lng, 0) / inZone.length };
      return [{ id: z.id, zoneId: z.zoneId, zoneName: z.zoneName, category: z.category, categoryColor: catColor.get(z.categoryId) ?? '', color: z.colorHex, at, outlines: zoneOutlines(z, slots), slots: inZone.length, has: (s) => zoneHasSlot(z, s) }];
    });
  });

  public readonly signs3d = computed<Yard3dSign[]>(() => {
    const gates = this.layerGate() ? this.yardService.gates().map((g) => ({ text: g.type === 'GATE_IN' ? 'GATE IN' : 'GATE OUT', color: g.type === 'GATE_IN' ? '#16a34a' : '#dc2626', at: g.center })) : [];
    const d = this.searchedDrop();
    if (d?.lat == null || d.lng == null) return gates;
    const [lat, lng] = this.at(d.lat, d.lng);
    return [...gates, { text: d.container || d.spot || '?', color: '#1d4ed8', at: { lat, lng } }];
  });
  /** Slots marked in 3D: the searched block, the opened block, and the slot of the shown event. */
  public readonly marked3d = computed(() => {
    const block = this.searchedBlock() || (this.selectedBlockCluster()?.block ?? '').toUpperCase();
    const eventSlot = this.slotOfEvent(this.searchedDrop())?.id;
    return (s: ParkingSlot) => (!!block && (s.block ?? '').toUpperCase() === block) || (!!eventSlot && s.id === eventSlot);
  });
  /** The user moved the 3D view: the map under it goes along, so the buttons and a change of view start from there. */
  /** The page opens in 3D by itself: a device that cannot draw it gets Canvas (picked by hand, 3D says why it is empty). */
  public no3d(): void {
    if (!this.viewPicked) this.selectView('canvas');
  }
  private viewPicked = false;
  public pickView(view: BaseLayer | '3d-twin'): void {
    this.viewPicked = true;
    this.viewDropdownOpen.set(false);
    if (view === '3d-twin') {
      this.setYardViewMode('view3d');
      return;
    }
    this.yardViewMode.set('satellite');
    this.selectView(view);
  }
  public isViewSelected(id: BaseLayer | '3d-twin'): boolean {
    if (this.yardViewMode() === 'view3d') return id === '3d-twin';
    return id !== '3d-twin' && this.activeBaseLayer() === id;
  }
  public setYardViewMode(mode: YardViewMode): void {
    this.yardViewMode.set(mode);
    if (mode === 'satellite') {
      setTimeout(() => this.map?.invalidateSize(), 100);
    } else if (mode === 'view3d') {
      setTimeout(() => this.view3dDesigner()?.fitToYard(), 100);
    }
  }
  public onDesignerSlotSelected(slot: ParkingSlot): void {
    this.clickSlot(slot);
  }
  public onDesignerBlockSelected(block: string): void {
    const found = this.blockClusters().find((c) => c.block.toUpperCase() === block.toUpperCase());
    if (found) {
      this.selectedBlockCluster.set(found);
      this.triggerToast(`Viewing Block ${found.block}`);
    }
  }
  public moved3d(v: Yard3dView): void {
    this.following3d = true;
    this.map?.setView([v.center.lat, v.center.lng], v.zoom, { animate: false });
    this.following3d = false;
  }
  public click3d(slot: ParkingSlot): void {
    this.clickSlot(slot);
  }
  public readonly actionToast = signal<string>('');
  public readonly hoveredSlot = signal<ParkingSlot | null>(null);
  public readonly currentZoomLevel = signal<number>(19);
  public readonly liveCoordinates = signal<{ lat: number; lng: number }>({ lat: 18.9031, lng: 73.0466 });

  // Dropdown filter signals
  public readonly filterLocation = signal<string>('');
  public readonly filterContainerNo = signal<string>('');
  public readonly filterCycle = signal<string>('all');
  public readonly selectedTier = signal<number>(1);
  /** Tier as shown: 0 = G (ground). */
  protected readonly tierName = tierName;

  // Draft filter signals (staged inside the popover until user clicks 'Apply & Close')
  public readonly draftSearchQuery = signal<string>('');
  public readonly draftLocation = signal<string>('');
  public readonly draftContainerNo = signal<string>('');
  public readonly draftCycle = signal<string>('all');

  // Filter Popover Sub-Dropdown States (Custom selectors replacing native <select>)
  public readonly filterLocationOpen = signal<boolean>(false);
  public readonly filterContainerOpen = signal<boolean>(false);
  public readonly filterCycleOpen = signal<boolean>(false);
  public readonly locationSearch = signal<string>('');
  public readonly containerSearch = signal<string>('');

  // Block Cluster Dropdown State
  public readonly blockDropdownOpen = signal<boolean>(false);
  public readonly selectedBlockCluster = signal<BlockCluster | null>(null);

  // Master slots from service
  /** Only containers of completed tasks are drawn (open drop tasks appear once completed). */
  public readonly allSlots = this.yardService.placedSlots;
  public readonly selectedSlot = this.yardService.selectedSlot;

  // Yard Summary KPI metrics bound strictly to API endpoint response (no dummy data)
  public readonly yardSummary = this.yardService.yardSummary;
  public readonly yardSummaryLoading = this.yardService.yardSummaryLoading;

  public readonly totalArea = '286,500 m²';
  public readonly totalBlocks = computed(() => {
    const clusters = this.blockClusters().length;
    return clusters || (this.yardSummary()?.totalBlocks ?? 0);
  });
  public readonly totalSlotsCount = computed(() => {
    const slots = this.allSlots();
    return slots.length || (this.yardSummary()?.totalSlots ?? 0);
  });
  public readonly occupiedCount = computed(() => {
    const slots = this.allSlots();
    if (slots.length) {
      return slots.filter((s) => s.status === 'occupied' || (s.tiers?.length ?? 0) > 0).length;
    }
    return this.yardSummary()?.occupied ?? 0;
  });
  public readonly occupiedPercentage = computed(() => {
    const total = this.totalSlotsCount();
    if (this.allSlots().length && total > 0) {
      return ((this.occupiedCount() / total) * 100).toFixed(1);
    }
    const pct = this.yardSummary()?.occupiedPercentage;
    return pct !== undefined && pct !== null ? Number(pct).toFixed(1) : '0.0';
  });
  public readonly availableCount = computed(() => {
    const slots = this.allSlots();
    if (slots.length) {
      return Math.max(0, slots.length - this.occupiedCount());
    }
    return this.yardSummary()?.available ?? 0;
  });
  public readonly availablePercentage = computed(() => {
    const total = this.totalSlotsCount();
    if (this.allSlots().length && total > 0) {
      return ((this.availableCount() / total) * 100).toFixed(1);
    }
    const pct = this.yardSummary()?.availablePercentage;
    return pct !== undefined && pct !== null ? Number(pct).toFixed(1) : '0.0';
  });
  public readonly reservedCount = computed(() => {
    const slots = this.allSlots();
    return slots.length ? slots.filter((s) => s.status === 'reserved').length : 0;
  });
  public readonly reservedPercentage = computed(() => {
    const total = this.totalSlotsCount();
    return total > 0 ? ((this.reservedCount() / total) * 100).toFixed(1) : '0.0';
  });

  public readonly activeViewLabel = computed(() => {
    if (this.yardViewMode() === 'view3d') return '3D Twin';
    const v = this.activeBaseLayer();
    if (v === 'google-satellite') return 'Satellite';
    if (v === 'google-hybrid') return 'Hybrid';
    if (v === 'google-street') return 'Street';
    if (v === 'canvas') return this.i18n.translate('YARD.VIEW_CANVAS');
    if (v === '3d') return this.i18n.translate('YARD.VIEW_3D');
    return 'Satellite';
  });

  public toggleBlockDropdown(): void {
    this.blockDropdownOpen.update((v) => !v);
  }

  public selectBlockCluster(cluster: BlockCluster): void {
    this.selectedBlockCluster.set(cluster);
    this.yardService.selectSlot(null);
    this.filterLocation.set('');
    this.renderGpsPolygons();
    this.initBlockBadges();
    this.flyToBlockCluster(cluster);
    this.blockDropdownOpen.set(false);
  }

  public resetBlockClusterSelection(): void {
    this.selectedBlockCluster.set(null);
    this.renderGpsPolygons();
    this.initBlockBadges();
    this.resetZoom();
    this.blockDropdownOpen.set(false);
  }

  /** "A-1-A + A-3-A" for a 40 ft container (the two odd slots it lies across). */
  private spanNames(_: unknown, real: { location: string }, slot: { name: string }): string {
    const m = /^([A-Z0-9]+)-(\d+)-([A-Z])/i.exec(real.location);
    return m ? `${m[1].toUpperCase()}-${+m[2] - 1}-${m[3].toUpperCase()} + ${m[1].toUpperCase()}-${+m[2] + 1}-${m[3].toUpperCase()}` : slot.name;
  }

  // Active Tier Dynamic Information (updates when user clicks Tier 1, 2, 3, or 4)
  public readonly activeTierInfo = computed<{
    tier: number;
    tierLabel: string;
    containerNumber: string;
    cycle: string;
    isOccupied: boolean;
    shippingLine?: string;
    isoCode?: string;
    grossWeightKg?: number;
  }>(() => {
    const slot = this.selectedSlot();
    const tier = this.selectedTier();
    if (!slot) {
      return {
        tier: 1,
        tierLabel: this.i18n.translate('YARD.TIER_1_GROUND'),
        containerNumber: this.i18n.translate('YARD.NO_SELECTION'),
        cycle: 'N/A',
        isOccupied: false,
      };
    }

    // Real containers for this tier strictly from /yard-events/recent?Count=2500.
    const onTier = (slot.tiers ?? []).filter((t) => t.tier === tier);
    const tierLabel = tier === 0 ? this.i18n.translate('YARD.GROUND_G') : `${this.i18n.translate('FILTER.TIER')} ${tier}`;
    if (onTier.length) {
      const real = onTier[0];
      const span = real.size === 40 ? ` • 40 ft across ${this.spanNames(slot.tiers, real, slot)}` : ' • 20 ft';
      return {
        tier,
        tierLabel,
        containerNumber: onTier.map((t) => t.containerNo).join(', '),
        cycle: `${real.cycle || this.i18n.translate('YARD.YARD_CYCLE')} • ${real.location}${span}`,
        isOccupied: true,
        isoCode: real.size === 40 ? '40FT' : '20FT',
      };
    }
    return {
      tier,
      tierLabel,
      containerNumber: this.i18n.translate('YARD.AVAILABLE_VACANT_LEVEL'),
      cycle: this.i18n.translate('YARD.NO_CONTAINER_TIER'),
      isOccupied: false,
    };
  });

  // Distinct dropdown options reflecting the live map slots & /yard-events/recent?Count=2500 placements
  public readonly locationOptions = computed<string[]>(() => {
    const names = this.mappedSlots().map((s) => s.name);
    return Array.from(new Set(names)).sort((a, b) => a.localeCompare(b, undefined, { numeric: true }));
  });

  public readonly containerOptions = computed<string[]>(() => {
    let slots = this.mappedSlots();
    const loc = this.draftLocation();
    if (loc) {
      slots = slots.filter((s) => s.name === loc || s.name.replace(/\s+/g, ' ') === loc.replace(/\s+/g, ' '));
    }
    const containers = slots.flatMap((s) => this.containersOn(s));
    return Array.from(new Set(containers)).sort();
  });

  public readonly cycleOptions = computed<{ id: string; name: string }[]>(() => {
    return [
      { id: 'all', name: 'All Operations Cycles' },
      { id: 'Import Clearance Cycle', name: 'Import Clearance Cycle' },
      { id: 'Export Buffer Cycle', name: 'Export Buffer Cycle' },
      { id: 'Empty Storage Cycle', name: 'Empty Storage Cycle' },
      { id: 'General Staging Cycle', name: 'General Staging Cycle' },
      { id: 'Trailer Marshalling Cycle', name: 'Trailer Marshalling Cycle' },
      { id: 'Reefer Cold Chain Cycle', name: 'Reefer Cold Chain Cycle' },
      { id: 'Customs Examination Cycle', name: 'Customs Examination Cycle' },
      { id: 'Hazardous Cargo Cycle', name: 'Hazardous Cargo Cycle' },
    ];
  });

  public readonly filteredLocationOptions = computed<string[]>(() => {
    const raw = this.locationSearch().trim();
    const all = this.locationOptions();
    if (!raw) return all;

    const query = raw.toUpperCase();
    const cleanQuery = query.replace(/[\s_,]+/g, '-');
    const compactQuery = query.replace(/[-\s_,]/g, '');

    return all.filter((loc) => {
      const u = loc.toUpperCase();
      const locCompact = u.replace(/[-\s_,]/g, '');

      // 1. Single letter block query (e.g. "B" or "b"):
      // Match ONLY locations in block B (starts with "B-" or is "B"), NEVER matching "A-1-B-1"
      if (/^[A-Z]$/.test(query)) {
        return u.startsWith(query + '-') || u === query;
      }

      // 2. Exact prefix match with normalized dashes (e.g. "B-25" -> matches "B-25-...")
      if (u.startsWith(cleanQuery)) {
        return true;
      }

      // 3. Compact prefix match (e.g. user typed "B25" or "B25F" -> matches "B-25-F-1")
      if (locCompact.startsWith(compactQuery)) {
        return true;
      }

      // 4. Hierarchical progressive token matching (Block -> Bay -> Row -> Tier)
      const locTokens = u.split('-');
      const queryTokens = cleanQuery.split('-').filter(Boolean);

      if (queryTokens.length <= locTokens.length) {
        let isMatch = true;
        for (let i = 0; i < queryTokens.length; i++) {
          const qTok = queryTokens[i];
          const lTok = locTokens[i];
          if (i === queryTokens.length - 1) {
            // Last typed token is allowed to be a prefix or numeric equivalent
            const numQ = Number(qTok);
            const numL = Number(lTok);
            const numericMatch = !isNaN(numQ) && !isNaN(numL) && parseInt(qTok, 10) === parseInt(lTok, 10);
            if (!lTok.startsWith(qTok) && !numericMatch) {
              isMatch = false;
              break;
            }
          } else {
            // Preceding tokens must match fully or match numeric equivalent (e.g. "01" vs "1")
            const numQ = Number(qTok);
            const numL = Number(lTok);
            const numericMatch = !isNaN(numQ) && !isNaN(numL) && parseInt(qTok, 10) === parseInt(lTok, 10);
            if (lTok !== qTok && !numericMatch) {
              isMatch = false;
              break;
            }
          }
        }
        if (isMatch) return true;
      }

      return false;
    });
  });

  public readonly filteredContainerOptions = computed<string[]>(() => {
    const query = this.containerSearch().trim().toLowerCase();
    const all = this.containerOptions();
    if (!query) return all;
    return all.filter((cont) => cont.toLowerCase().includes(query));
  });

  public readonly selectedLocationLabel = computed<string>(() => {
    const loc = this.draftLocation();
    return loc ? `${this.i18n.translate('TABLE.LOCATION')}: ${loc}` : this.i18n.translate('YARD.ALL_LOCATIONS_COUNT', { count: this.locationOptions().length });
  });

  public readonly selectedContainerLabel = computed<string>(() => {
    const cont = this.draftContainerNo();
    if (cont) return cont;
    const count = this.containerOptions().length;
    return count > 0 ? this.i18n.translate('YARD.ALL_CONTAINERS_COUNT', { count }) : this.i18n.translate('YARD.NO_CONTAINERS_ZERO');
  });

  public readonly selectedCycleLabel = computed<string>(() => {
    const cycleId = this.draftCycle();
    const found = this.cycleOptions().find((c) => c.id === cycleId);
    return found ? (found.id === 'all' ? this.i18n.translate('YARD.ALL_CYCLES') : found.name) : this.i18n.translate('YARD.ALL_CYCLES');
  });

  // Filtered slots based on active dropdowns & search
  /** Every container on a slot, all tiers, top first (the slot's own number when it has no tier list). */
  private containersOn(s: ParkingSlot): string[] {
    const onTiers = (s.tiers ?? []).slice().sort((a, b) => b.tier - a.tier).map((t) => t.containerNo);
    return onTiers.length ? [...new Set(onTiers)] : s.containerNumber ? [s.containerNumber] : [];
  }
  /** True when the container is on this slot, on any tier. */
  private holdsContainer(s: ParkingSlot, no: string): boolean {
    return this.containersOn(s).includes(no);
  }
  private readonly norm = (v: string): string => v.replace(/[\s-]+/g, '').toUpperCase();

  // ---- Quick search (magnifier next to the filter): containers on any tier and slot names, with suggestions
  public readonly searchOpen = signal(false);
  public readonly quickSearch = signal('');
  /**
   * Quick search suggestions: blocks ("B", "Block B"), slots (name or code, with or without dashes: B-2-B, B2B) and
   * containers on any tier. A query that looks like a block / slot lists those first, else containers first.
   */
  public readonly searchSuggestions = computed(() => {
    const q = this.norm(this.quickSearch());
    if (!q) return [] as SearchHit[];
    const blockQ = q.replace(/^BLOCK/, '');
    const containers: SearchHit[] = [];
    const slots: SearchHit[] = [];
    const blocks = new Map<string, ParkingSlot[]>();
    for (const s of this.mappedSlots()) {
      for (const t of (s.tiers ?? []).slice().sort((a, b) => b.tier - a.tier)) {
        if (this.norm(t.containerNo).includes(q)) containers.push({ kind: 'container', no: t.containerNo, slot: s, tier: t.tier, size: t.size });
      }
      if (!s.tiers?.length && s.containerNumber && this.norm(s.containerNumber).includes(q)) containers.push({ kind: 'container', no: s.containerNumber, slot: s });
      if (this.norm(s.name).includes(q) || (s.code && this.norm(s.code).includes(q))) slots.push({ kind: 'slot', no: s.name, slot: s });
      const b = (s.block ?? '').toUpperCase();
      if (b && blockQ && b.startsWith(blockQ)) blocks.set(b, [...(blocks.get(b) ?? []), s]);
    }
    // Also include the currently opened Yard Events drop and any raw recent eventDrops not already placed into slot tiers.
    const seen = new Set(containers.map((c) => this.norm(c.no)));
    const activeDrop = this.searchedDrop();
    if (activeDrop && this.norm(activeDrop.container).includes(q) && !seen.has(this.norm(activeDrop.container))) {
      const slot = this.slotOfEvent(activeDrop) ?? this.mappedSlots()[0];
      if (slot) {
        seen.add(this.norm(activeDrop.container));
        containers.push({ kind: 'drop', no: activeDrop.container, slot, drop: activeDrop });
      }
    }
    for (const d of this.yardService.eventDrops()) {
      const key = this.norm(d.containerNo);
      if (!key || seen.has(key) || !key.includes(q)) continue;
      const at = dropSlots(d.location, footOf(d.containerSize));
      const slot = at
        ? this.findSlot((s) => at.names.includes((s.name || '').trim().toUpperCase()) || (s.code && at.names.includes(s.code.trim().toUpperCase())))
        : undefined;
      if (slot) {
        seen.add(key);
        containers.push({ kind: 'container', no: d.containerNo, slot, tier: at?.tier });
      }
    }
    // Exact / starts-with matches first, then the rest.
    const rank = (v: string) => (this.norm(v) === q ? 0 : this.norm(v).startsWith(q) ? 1 : 2);
    containers.sort((a, b) => rank(a.no) - rank(b.no) || a.no.localeCompare(b.no));
    slots.sort((a, b) => rank(a.no) - rank(b.no) || a.no.localeCompare(b.no, undefined, { numeric: true }));
    const blockHits: SearchHit[] = [...blocks]
      .sort(([a], [b]) => Number(a !== blockQ) - Number(b !== blockQ) || a.localeCompare(b, undefined, { numeric: true }))
      .map(([b, list]) => ({ kind: 'block', no: `Block ${b}`, slot: list[0], slots: list }));
    // "B", "Block B", "B-2", "B-2-B": blocks and slots first; a container number: containers first.
    const placeLike = /^BLOCK/.test(q) || /^[A-Z]{1,2}\d{0,3}[A-Z]?\d?$/.test(q);
    return (placeLike ? [...blockHits, ...slots, ...containers] : [...containers, ...blockHits, ...slots]).slice(0, 12);
  });

  /** Block picked in the quick search ('' = none): all its slots are drawn with the highlight border. */
  public readonly searchedBlock = signal('');
  /** Yard event shown on the map (its "View on map"): a pin on its GPS point and the highlight border on its parking spot, if it has one. */
  public readonly searchedDrop = signal<YardEvent | null>(null);
  /** ✕ in the search field: clears the text and the block highlight. */
  public clearSearch(): void {
    this.quickSearch.set('');
    this.searchOpen.set(false);
    if (this.searchedBlock() || this.searchedDrop()) {
      this.searchedBlock.set('');
      this.searchedDrop.set(null);
      this.renderGpsPolygons();
    }
  }

  /** Enter picks the first suggestion. */
  public searchEnter(): void {
    const first = this.searchSuggestions()[0];
    if (first) this.pickSuggestion(first);
    else if (this.quickSearch().trim()) this.triggerToast(`Nothing on the map matches "${this.quickSearch().trim()}".`);
  }

  public pickSuggestion(s: SearchHit): void {
    if (s.kind === 'drop' && s.drop) {
      // A yellow dot: fly to its GPS point and open its details card, as a click on the dot does.
      this.searchedBlock.set('');
      this.searchedDrop.set(s.drop);
      this.renderGpsPolygons(); // highlight its spot and put the beacon on the dot
      this.map?.flyTo(this.at(s.drop.lat!, s.drop.lng!), 20.5, { duration: 1.0 });
      this.openDrop(s.drop);
      this.triggerToast(`Drop of ${s.no}${s.drop.spot ? ' at ' + s.drop.spot : ''}`);
      this.quickSearch.set(s.no);
      this.searchOpen.set(false);
      return;
    }
    this.searchedBlock.set(s.kind === 'block' ? (s.slot.block ?? '').toUpperCase() : '');
    this.searchedDrop.set(null);
    this.renderGpsPolygons(); // draw (or clear) the block's highlight border
    if (s.kind === 'block') {
      // A whole block: zoom to it and outline all its slots; no single slot selected.
      this.map?.flyToBounds(L.latLngBounds((s.slots ?? [s.slot]).map((x) => [x.lat, x.lng] as [number, number])), { padding: [40, 40], maxZoom: 19.5, duration: 1.0 });
      const blk = (s.slot.block ?? '').toUpperCase();
      this.view3dDesigner()?.focusBlock(blk);
      this.triggerToast(`${s.no}: ${s.slots?.length ?? 1} slots`);
      this.quickSearch.set(s.no);
      this.searchOpen.set(false);
      return;
    }
    this.selectAndHighlightSlot(s.slot);
    if (s.tier != null) this.selectedTier.set(s.tier); // open the tier the container is on (0 = G)
    this.map?.flyTo([s.slot.lat, s.slot.lng], 20.5, { duration: 1.0 });
    this.view3dDesigner()?.focusSlot(s.slot.id, s.slot.name);
    this.triggerToast(s.kind === 'container' ? `Container ${s.no} at ${s.slot.name}${s.tier != null ? ', tier ' + tierName(s.tier) : ''}` : `Locked onto ${s.no}`);
    this.quickSearch.set(s.no);
    this.searchOpen.set(false);
  }

  /** Level / Tier panel of the selected slot, top level first (see tierRowsOf). */
  public readonly tierRows = computed(() => tierRowsOf(this.selectedSlot()));
  public readonly topTier = computed(() => Math.max(0, ...(this.selectedSlot()?.tiers ?? []).map((t) => t.tier)));

  /** Changes only when the slots themselves do, not with every container update: the layout is worked out once. */
  private readonly surveyed = computed(() => this.allSlots(), {
    equal: (a, b) => a.length === b.length && a.every((s, i) => s.id === b[i].id && s.polygonPoints === b[i].polygonPoints),
  });
  public readonly layout = computed(() =>
    this.straight() ? canvasLayout(this.surveyed().map((s) => ({ id: s.id, name: s.name, points: s.polygonPoints ?? [] })), this.defaultBearing, this.yardService.gates().map((g) => g.center)) : null,
  );
  /** The 20 ft slots where the map draws them: their GPS position, or their straight place in the Canvas and 3D views. */
  public readonly placed = computed<ParkingSlot[]>(() => {
    const layout = this.layout();
    if (!layout) return this.allSlots();
    return this.allSlots().map((s) => {
      const at = layout.slots.get(s.id);
      return at ? { ...s, polygonPoints: at.points, lat: at.center.lat, lng: at.center.lng, orientationAngle: undefined, gps: { lat: s.lat, lng: s.lng } } : s;
    });
  });
  /** Where a real GPS point is on the map as drawn. */
  private at(lat: number, lng: number): [number, number] {
    const p = this.layout()?.place({ lat, lng }) ?? { lat, lng };
    return [p.lat, p.lng];
  }
  /** The slot as drawn now (a slot picked in another view has that view's position). */
  private drawn(slot: ParkingSlot | null): ParkingSlot | null {
    return slot ? (this.findSlot((s) => s.id === slot.id) ?? slot) : null;
  }

  /** The slots as drawn: a 40 ft container's two 20 ft slots become one block named by the even stack (B-23-F + B-25-F = B-24-F). */
  public readonly mappedSlots = computed<ParkingSlot[]>(() => mergeFortyFootSlots(this.placed()));

  /** Finds a slot as drawn (so B-24-F and 40 ft containers resolve to their block), else in the raw 20 ft list. */
  private findSlot(match: (s: ParkingSlot) => unknown): ParkingSlot | undefined {
    return this.mappedSlots().find(match) ?? this.placed().find(match);
  }

  public readonly displayedSlots = computed<ParkingSlot[]>(() => {
    let list = this.mappedSlots();

    const cycle = this.filterCycle();
    if (cycle && cycle !== 'all') {
      list = list.filter((s) => (s.cycle || '').toLowerCase() === cycle.toLowerCase());
    }

    const q = this.searchQuery().trim().toLowerCase();
    if (q) {
      list = list.filter(
        (s) =>
          s.name.toLowerCase().includes(q) ||
          s.code.toLowerCase().includes(q) ||
          this.containersOn(s).some((c) => c.toLowerCase().includes(q)) ||
          (s.block && s.block.toLowerCase().includes(q)) ||
          (s.zoneLabel && s.zoneLabel.toLowerCase().includes(q)),
      );
    }

    return list;
  });

  // Compute Block Clusters for clean zoomed-out navigation (Active blocks strictly from API)
  public readonly blockClusters = computed<BlockCluster[]>(() => {
    const slots = this.allSlots();
    if (!slots || slots.length === 0) return [];

    const apiBlocks = (this.yardSummary()?.blocks ?? [])
      .map((b) => String(b).trim().toUpperCase())
      .filter(Boolean);
    const slotBlocks = Array.from(
      new Set(slots.map((s) => (s.block ?? '').trim().toUpperCase()).filter(Boolean)),
    );
    const parentSubBlocks: Record<string, string[]> = {
      B: ['BX'],
      C: ['ED', 'CX'],
      D: ['HS', 'DX'],
      E: ['EX', 'E9'],
      F: ['14'],
    };
    const groupedChildren = new Set<string>();
    for (const [parent, children] of Object.entries(parentSubBlocks)) {
      if (apiBlocks.includes(parent) || slotBlocks.includes(parent)) {
        for (const ch of children) groupedChildren.add(ch);
      }
    }

    const orderedBlocks: string[] = [];
    for (const b of apiBlocks) {
      if (!orderedBlocks.includes(b)) orderedBlocks.push(b);
    }
    for (const b of slotBlocks) {
      if (!orderedBlocks.includes(b) && !groupedChildren.has(b)) {
        orderedBlocks.push(b);
      }
    }

    const meta: Record<string, { title: string; icon: string; color: string }> = {
      A: { title: 'Block A', icon: 'apartment', color: '#0072B2' },
      B: { title: 'Block B', icon: 'directions_boat', color: '#E69F00' },
      C: { title: 'Block C', icon: 'inventory_2', color: '#009E73' },
      D: { title: 'Block D', icon: 'warehouse', color: '#D55E00' },
      E: { title: 'Block E', icon: 'layers', color: '#CC79A7' },
      F: { title: 'Block F', icon: 'local_shipping', color: '#56B4E9' },
      G: { title: 'Block G', icon: 'grid_view', color: '#ca8a04' },
      H: { title: 'Block H', icon: 'ac_unit', color: '#7851A9' },
      I: { title: 'Block I', icon: 'policy', color: '#5a85b0' },
    };

    // Preserved user-marked block card anchor locations matching reference layout:
    const userMarkedBlockCoords: Record<string, { lat: number; lng: number }> = {
      F: { lat: 18.90410, lng: 73.04588 },
      C: { lat: 18.90374, lng: 73.04668 },
      I: { lat: 18.90295, lng: 73.04520 },
      G: { lat: 18.90315, lng: 73.04578 },
      E: { lat: 18.90265, lng: 73.04608 },
      D: { lat: 18.90239, lng: 73.04640 },
      B: { lat: 18.90305, lng: 73.04698 },
      A: { lat: 18.90270, lng: 73.04742 },
      H: { lat: 18.90183, lng: 73.04683 },
    };
    const dynamicPalette = ['#0072B2', '#E69F00', '#009E73', '#D55E00', '#CC79A7', '#56B4E9', '#ca8a04', '#7851A9', '#0ea5e9', '#14b8a6'];

    const clusters: BlockCluster[] = [];

    for (const b of orderedBlocks) {
      const sub = parentSubBlocks[b] ?? [];
      const bSlots = slots.filter((s) => {
        const sb = (s.block ?? '').trim().toUpperCase();
        return sb === b || sub.includes(sb);
      });
      if (bSlots.length === 0) continue;

      const usable = bSlots.filter((s) => Number.isFinite(s.lat) && Number.isFinite(s.lng) && (s.lat !== 0 || s.lng !== 0));
      const marked = userMarkedBlockCoords[b];
      if (!marked && usable.length === 0) continue;

      const named = this.layout()?.blocks.find((x) => x.block === b)?.at;
      const centerLat = named?.lat ?? marked?.lat ?? usable.reduce((acc, s) => acc + s.lat, 0) / (usable.length || 1);
      const centerLng = named?.lng ?? marked?.lng ?? usable.reduce((acc, s) => acc + s.lng, 0) / (usable.length || 1);
      const occupied = bSlots.filter((s) => s.status === 'occupied').length;
      const fallbackColor = dynamicPalette[clusters.length % dynamicPalette.length];

      clusters.push({
        block: b,
        title: meta[b]?.title || `Block ${b}`,
        icon: meta[b]?.icon || 'grid_view',
        color: meta[b]?.color || fallbackColor,
        centerLat,
        centerLng,
        totalSlots: bSlots.length,
        occupiedSlots: occupied,
      });
    }

    return clusters;
  });

  /** Container asked for in the address (?q=...), until it has been shown. */
  private askedContainer = '';
  private readonly wantedContainer = signal('');
  private readonly mapReady = signal(false);

  constructor() {
    // Live data: containers placed / moved elsewhere show without a Refresh click (saves, task events, every 30 s).
    this.yardService.watchLive?.();
    // "View on map" from the Equipment module: shown once the map is up (equipment also needs the slots).
    effect(() => {
      if (this.focus.pending()) this.allSlots();
      untracked(() => this.showRequestedFocus());
    });
    // The tab named in the address (?tab=...) is the one shown; no tab means the overview.
    // Subscribed here, not as a field: the route emits at once, before later fields such as activeTab exist.
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe((q) => {
      // Inventory > view in yard (?q=container): found once the map and its containers are there.
      const no = q.get('q') ?? '';
      if (no !== this.askedContainer) {
        this.askedContainer = no;
        this.wantedContainer.set(no);
      }
      const slug = q.get('tab') ?? '';
      if (MOVED_TABS[slug]) return void this.router.navigateByUrl(MOVED_TABS[slug], { replaceUrl: true });
      this.showTab(Object.keys(YARD_TAB_SLUGS).find((id) => YARD_TAB_SLUGS[id] === slug) ?? 'Yard Map Overview');
    });
    effect(() => {
      const no = this.wantedContainer();
      if (!no || !this.mapReady() || !this.allSlots().length) return;
      const loaded = this.yardService.eventDropsState() !== 'loading';
      untracked(() => {
        this.showStreet();
        if (this.locateContainer(no)) this.wantedContainer.set('');
        else if (loaded) {
          this.wantedContainer.set('');
          this.triggerToast(`Nothing on the map matches "${no}".`);
        }
      });
    });
    // Reactively refresh Leaflet layers when slots data updates from API
    effect(() => {
      const slots = this.allSlots();
      if (this.map && slots.length > 0) {
        this.renderGpsPolygons();
        this.initBlockBadges();
        this.debouncedUpdateZoomLevelOfDetail();
      }
    });
    // A zone created, edited or deleted in Zone & Category is redrawn on the map at once.
    effect(() => {
      this.zoneStore.zones();
      untracked(() => {
        if (this.map) this.renderGpsPolygons();
      });
    });
    // Switching site from topbar or Yard Map refreshes slots/drops/summary once context token is updated.
    this.auth.contextRefreshed$.pipe(takeUntilDestroyed()).subscribe(() => this.reloadYard());
  }

  public ngOnInit(): void {
    this.zoneStore.load();
    this.layoutStore.loadForSite(this.selectedSiteId(), this.yardService.gates());
    if (this.compact()) {
      this.mapLayersExpanded.set(false);
      this.legendExpanded.set(false);
      this.gpsExpanded.set(false);
    }
    this.yardService.loadEventDrops(); // strictly live placements from GET /yard-events/recent?Count=2500
    this.yardService.loadYardSummary().subscribe({
      next: () => {
        if (this.map) {
          this.initBlockBadges();
          this.updateZoomLevelOfDetail();
        }
      },
    });

    this.yardService.loadParkingSpots().subscribe({
      next: () => {
        if (this.map) {
          this.renderGpsPolygons();
          this.initBlockBadges();
          this.debouncedUpdateZoomLevelOfDetail();
        }
      },
    });
  }

  public ngAfterViewInit(): void {
    this.initializeLeafletMap();
  }

  public ngOnDestroy(): void {
    if (this.lodUpdateTimer) {
      clearTimeout(this.lodUpdateTimer);
      this.lodUpdateTimer = null;
    }
    if (this.map) {
      this.map.remove();
      this.map = null;
    }
  }

  private initializeLeafletMap(): void {
    const container = this.mapContainer()?.nativeElement;
    if (!container) return;

    this.ngZone.runOutsideAngular(() => {
      this.map = L.map(container, {
        center: this.home(),
        zoom: 19,
        bearing: this.defaultBearing,
        minZoom: 15,
        maxZoom: 22,
        zoomControl: false,
        scrollWheelZoom: true,
        // leaflet-rotate: our own buttons rotate the map; two-finger twist and Shift+drag also work
        rotate: true,
        rotateControl: false,
        touchRotate: true,
        // Slots are drawn well beyond the visible area, so panning / zooming / a rotated view does not show them
        // popping in at the edges while Leaflet redraws (default padding is 0.1 = 10%).
        renderer: L.svg({ padding: 1 }),
      } as L.MapOptions);
      this.map.on('rotate', () => {
        const nextBearing = Math.round((this.map as RotatableMap).getBearing());
        if (nextBearing !== this.bearing()) {
          this.ngZone.run(() => this.bearing.set(nextBearing));
        }
        this.debouncedUpdateZoomLevelOfDetail(); // label angles follow the new view
      });

      this.setTileLayer(this.ownPage ? this.activeBaseLayer() : this.defaultBaseLayer());

      this.polygonLayerGroup = L.layerGroup().addTo(this.map);
      this.blockBadgeLayerGroup = L.layerGroup().addTo(this.map);
      this.markerLayerGroup = L.layerGroup().addTo(this.map);
      this.highlightCircleGroup = L.layerGroup().addTo(this.map);
      this.zoneLabelLayer = L.layerGroup().addTo(this.map);

      // Gate In / Gate Out from api/yard/geofences (shared helper, same look on every map); follows the Gate checkbox
      this.yardService.loadGates().subscribe((gates) => {
        this.layoutStore.loadForSite(this.selectedSiteId(), gates);
        if (!this.map) return;
        this.gateLayer = buildGateLayer(this.map, gates, this.labelConfig.overviewMaxZoom);
        this.syncGateLayer();
      });

      // Keep block cards visually proportional across zoom levels
      // Runs every zoom animation frame: only the CSS variable here; the zoom number (a template signal) is set on zoomend,
      // so the whole Yard Map template is not re-checked on every frame.
      const updateCardScale = () => {
        const z = this.map?.getZoom() ?? 19;
        const scale = Math.max(0.70, Math.min(1.50, Math.pow(1.15, z - 19)));
        const el = this.mapContainer()?.nativeElement;
        if (el) {
          el.style.setProperty('--block-card-scale', scale.toFixed(2));
        }
      };

      updateCardScale();
      this.initBlockBadges();

      // Zoom and pan listeners for clean Dynamic Level of Detail (LOD) & card scale
      this.map.on('zoom', updateCardScale);
      this.map.on('move', () => {
        // Search, buttons and lists move the map: the 3D view follows it.
        if (!this.following3d && this.map) this.scene3d()?.show({ center: this.map.getCenter(), zoom: this.map.getZoom() });
      });
      this.map.on('zoomend moveend', () => {
        updateCardScale();
        const nextZoom = Math.round((this.map?.getZoom() ?? 19) * 10) / 10;
        if (nextZoom !== this.currentZoomLevel()) {
          this.ngZone.run(() => this.currentZoomLevel.set(nextZoom));
        }
        this.debouncedUpdateZoomLevelOfDetail();
      });

      // Clicking map background resets any active block selection
      this.map.on('click', () => {
        if (this.selectedBlockCluster()) {
          this.ngZone.run(() => {
            this.selectedBlockCluster.set(null);
            this.renderGpsPolygons();
            this.initBlockBadges();
          });
        }
      });

      // Mouse movement listener for live GPS coordinate telemetry
      // At most once per frame (mousemove fires far more often), and only while the GPS card is open to show it.
      let coordFrame = 0;
      this.map.on('mousemove', (e: L.LeafletMouseEvent) => {
        if (coordFrame || !this.gpsExpanded()) return;
        coordFrame = requestAnimationFrame(() => {
          coordFrame = 0;
          const p = { lat: e.latlng.lat, lng: e.latlng.lng };
          this.ngZone.run(() => this.liveCoordinates.set(this.layout()?.real(p) ?? p));
        });
      });

      this.renderGpsPolygons();

      // Default focus directly on Sarveshwar CFS core container stacks
      this.map.setView(this.home(), 19);

      setTimeout(() => {
        this.map?.invalidateSize();
      }, 100);

      setTimeout(() => {
        this.map?.invalidateSize();
      }, 500);
    });
    this.mapReady.set(true);
    this.showRequestedFocus();
  }

  /** A gate / equipment / yard event sent here by "View on map" on another screen, shown as from this page's own tabs. */
  private showRequestedFocus(): void {
    const r = this.focus.pending();
    if (!r || !this.map || (r.kind === 'equipment' && !this.allSlots().length)) return;
    this.focus.take();
    if (r.kind === 'gate') this.openGateOnMap(r.gate);
    else if (r.kind === 'event') this.openEventOnMap(r.event);
    else this.openEquipmentOnMap(r.equipment);
  }

  @HostListener('window:resize')
  public onWindowResize(): void {
    this.map?.invalidateSize();
    this.debouncedUpdateZoomLevelOfDetail();
  }

  @HostListener('document:click', ['$event'])
  public onDocumentClick(event: MouseEvent): void {
    const target = event.target as HTMLElement;
    if (!target.closest('.block-cluster-dropdown-container')) {
      this.blockDropdownOpen.set(false);
    }
    if (!target.closest('.site-dropdown-container')) {
      this.siteDropdownOpen.set(false);
    }
    if (!target.closest('.view-dropdown-container')) {
      this.viewDropdownOpen.set(false);
    }
    if (!target.closest('.filter-dropdown-container')) {
      this.filterDropdownOpen.set(false);
    }
    if (!target.closest('.yard-quick-search')) {
      this.searchOpen.set(false);
    }
    if (!target.closest('.filter-location-dropdown')) {
      this.filterLocationOpen.set(false);
    }
    if (!target.closest('.filter-container-dropdown')) {
      this.filterContainerOpen.set(false);
    }
    if (!target.closest('.filter-cycle-dropdown')) {
      this.filterCycleOpen.set(false);
    }
    if (!target.closest('.settings-dropdown-container')) {
      this.settingsDropdownOpen.set(false);
    }
  }

  // Settings sub-navigation state
  public readonly activeSettingsSection = signal<SettingsSection>('display');
  public readonly settingsDropdownOpen = signal<boolean>(false);

  public toggleSettingsDropdown(event?: Event): void {
    if (event) event.stopPropagation();
    this.settingsDropdownOpen.update((v) => !v);
  }

  public openSettingsOption(section: SettingsSection): void {
    this.activeSettingsSection.set(section);
    this.settingsDropdownOpen.set(false);
    this.selectTab('Setting');
  }

  /** Switches the app's site context, as the topbar does, then reloads the yard for that site. */
  public selectSite(siteId: string): void {
    this.siteDropdownOpen.set(false);
    if (!siteId || siteId === this.selectedSiteId()) return;
    const clientId = this.auth.getActiveClientId() || this.auth.selectedClientId();
    this.auth.selectedSiteId.set(siteId);
    try { sessionStorage.setItem('cfs_selected_site_id', siteId); } catch { /* storage blocked */ }
    if (!clientId) return;
    this.auth.switchContext(clientId, siteId).subscribe({
      next: () => {
        this.repository.loadAll(clientId, siteId);
      },
      error: () => undefined,
    });
  }

  private reloadYard(): void {
    this.layoutStore.loadForSite(this.selectedSiteId(), this.yardService.gates());
    this.yardService.loadEventDrops(true);
    this.yardService.loadParkingSpots().subscribe({
      next: () => {
        if (this.map) {
          this.renderGpsPolygons();
          this.initBlockBadges();
          this.debouncedUpdateZoomLevelOfDetail();
        }
      },
    });
    this.yardService.loadYardSummary().subscribe({
      next: () => {
        if (this.map) {
          this.initBlockBadges();
          this.updateZoomLevelOfDetail();
        }
      },
    });
  }

  /** Where the whole yard is in view. */
  private home(): L.LatLngTuple {
    return this.straight() ? [STRAIGHT_CENTER.lat, STRAIGHT_CENTER.lng] : this.defaultCenter;
  }

  /** "View on map" from Inventory or Yard Events: the real place on the street map. */
  private showStreet(): void {
    if (this.straight()) this.selectView('google-street');
  }

  public selectView(view: BaseLayer): void {
    const [canvas, in3d, straight] = [this.canvasView(), this.view3d(), this.straight()];
    this.setTileLayer(view);
    // Whole yard in view: put it in the middle as this view draws it.
    if (straight !== this.straight() && !this.selectedSlot() && this.map && this.map.getZoom() <= 19) this.map.setView(this.home(), this.map.getZoom(), { animate: false });
    if (in3d && !this.view3d() && this.map) this.map.setView(this.map.getCenter(), Math.round(this.map.getZoom()), { animate: false });
    if (view === '3d' && this.map) this.start3d = { center: this.map.getCenter(), zoom: this.map.getZoom() };
    if (canvas !== this.canvasView() || in3d !== this.view3d()) {
      // The slots are drawn in other places now.
      const selected = this.drawn(this.selectedSlot());
      if (selected) this.yardService.selectSlot(selected);
      this.renderGpsPolygons();
      this.initBlockBadges();
    }
    this.viewDropdownOpen.set(false);
  }

  /** Opens a tab by putting it in the address (?tab=...), so the top-bar tabs stay in step. */
  public selectTab(tab: string): void {
    const slug = YARD_TAB_SLUGS[tab];
    if (slug === undefined) return void this.showTab(tab);
    void this.router.navigate([], { relativeTo: this.route, queryParams: { tab: slug || null }, queryParamsHandling: 'merge' });
  }

  private showTab(tab: string): void {
    this.activeTab.set(tab);
    if (tab === 'Yard Map Overview') {
      setTimeout(() => {
        this.map?.invalidateSize();
      }, 100);
    }
  }

  public onSearchInput(term: string): void {
    this.searchQuery.set(term);
    const q = term.trim().toLowerCase();
    if (!q) {
      this.renderGpsPolygons();
      return;
    }
    const match = this.findSlot(
      (s) =>
        s.name.toLowerCase().includes(q) ||
        this.containersOn(s).some((c) => c.toLowerCase().includes(q)),
    );
    if (match) {
      this.selectAndHighlightSlot(match);
      this.map?.flyTo([match.lat, match.lng], 20, { duration: 1.2 });
      this.view3dDesigner()?.focusSlot(match.id, match.name);
    } else {
      this.renderGpsPolygons();
    }
  }

  public toggleLayer(
    layer:
      | 'slots'
      | 'blocks'
      | 'zones'
      | 'locations'
      | 'containers'
      | 'equipment'
      | 'gate'
      | 'routes'
      | 'gpsLive'
      | 'hover',
  ): void {
    switch (layer) {
      case 'blocks':
        this.layerBlocks.update((v) => !v);
        if (this.map && this.blockBadgeLayerGroup) {
          if (this.layerBlocks()) {
            if (!this.map.hasLayer(this.blockBadgeLayerGroup)) {
              this.map.addLayer(this.blockBadgeLayerGroup);
            }
          } else {
            if (this.map.hasLayer(this.blockBadgeLayerGroup)) {
              this.map.removeLayer(this.blockBadgeLayerGroup);
            }
          }
        }
        break;
      case 'slots':
        this.layerSlots.update((v) => !v);
        this.renderGpsPolygons();
        break;
      case 'zones':
        this.layerZones.update((v) => !v);
        this.renderGpsPolygons();
        break;
      case 'locations':
        this.layerLocations.update((v) => !v);
        this.updateZoomLevelOfDetail();
        break;
      case 'containers':
        this.layerContainers.update((v) => !v);
        this.updateZoomLevelOfDetail();
        break;
      case 'equipment':
        this.layerEquipment.update((v) => !v);
        break;
      case 'gate':
        this.layerGate.update((v) => !v);
        this.syncGateLayer();
        break;
      case 'routes':
        this.layerRoutes.update((v) => !v);
        break;
      case 'gpsLive':
        this.layerGpsLive.update((v) => !v);
        break;
      case 'hover':
        this.layerHover.update((v) => !v);
        break;
    }
  }

  public toggleFullscreen(): void {
    this.isMapMaximized.update((v) => !v);
    this.triggerToast(this.isMapMaximized() ? 'Map maximized to full view' : 'Restored default map view');
    setTimeout(() => {
      this.map?.invalidateSize();
    }, 120);
  }

  @HostListener('document:keydown.escape')
  public handleEscape(): void {
    if (this.isMapMaximized()) {
      this.isMapMaximized.set(false);
      setTimeout(() => {
        this.map?.invalidateSize();
      }, 120);
    }
  }

  public setTileLayer(type: BaseLayer): void {
    if (!this.map) return;
    if (this.currentTileLayer) {
      this.map.removeLayer(this.currentTileLayer);
      this.currentTileLayer = null;
    }

    this.activeBaseLayer.set(type);
    this.map.getContainer().classList.toggle('cfs-canvas-view', this.canvasView());
    // 3D needs zoom steps in between; the other views use whole ones.
    this.map.options.zoomSnap = this.view3d() ? 0 : 1;
    if (this.canvasView() || this.view3d()) return; // a plain white sheet, no map tiles

    let url = '';
    let attribution = '';
    let subdomains: string[] = ['mt0', 'mt1', 'mt2', 'mt3'];

    if (type === 'google-satellite') {
      url = 'https://{s}.google.com/vt/lyrs=s&x={x}&y={y}&z={z}';
      attribution = 'Google Satellite (Pure)';
    } else if (type === 'google-hybrid') {
      url = 'https://{s}.google.com/vt/lyrs=y&x={x}&y={y}&z={z}';
      attribution = 'Google Satellite (Hybrid)';
    } else if (type === 'esri-satellite') {
      url = 'https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}';
      attribution = 'Esri Satellite';
      subdomains = [];
    } else {
      url = 'https://{s}.google.com/vt/lyrs=m&x={x}&y={y}&z={z}';
      attribution = 'Google Street';
    }

    this.currentTileLayer = L.tileLayer(url, {
      maxZoom: 22,
      maxNativeZoom: 20,
      attribution,
      ...(subdomains.length ? { subdomains } : {}),
    }).addTo(this.map);
  }

  // Vibrant, high-visibility Terminal Operating System (TOS) palette:
  // - Top clusters (F, E, 14): Bright Industrial Orange / Amber
  // A–I Bay Layout Color Scheme (User specified color palette):
  // Bay A: Blue — #0072B2
  // Bay B: Orange — #E69F00
  // Bay C: Green — #009E73
  // Bay D: Vermilion — #D55E00
  // Bay E: Pink — #CC79A7
  // Bay F: Sky Blue — #56B4E9
  // Bay G: Yellow — #F0E442
  // Bay H: Purple — #7851A9
  // Bay I: Grey — #62666A
  private readonly blockBorderColorMap: Record<string, { stroke: string; fill: string }> = {
    A: { stroke: '#0072B2', fill: '#0072B2' }, // Bay A: Blue
    B: { stroke: '#E69F00', fill: '#E69F00' }, // Bay B: Orange
    BX: { stroke: '#E69F00', fill: '#E69F00' }, // Bay BX: Orange
    C: { stroke: '#009E73', fill: '#009E73' }, // Bay C: Green
    CX: { stroke: '#009E73', fill: '#009E73' }, // Bay CX: Green
    ED: { stroke: '#009E73', fill: '#009E73' }, // Bay C/ED: Green
    D: { stroke: '#D55E00', fill: '#D55E00' }, // Bay D: Vermilion
    E: { stroke: '#CC79A7', fill: '#CC79A7' }, // Bay E: Pink
    EX: { stroke: '#CC79A7', fill: '#CC79A7' }, // Bay EX: Pink
    E9: { stroke: '#CC79A7', fill: '#CC79A7' }, // Bay E9: Pink
    F: { stroke: '#56B4E9', fill: '#56B4E9' }, // Bay F: Sky Blue
    '14': { stroke: '#56B4E9', fill: '#56B4E9' }, // Bay F/14: Sky Blue
    G: { stroke: '#F0E442', fill: '#F0E442' }, // Bay G: Yellow
    H: { stroke: '#7851A9', fill: '#7851A9' }, // Bay H: Purple
    I: { stroke: '#5a85b0', fill: '#5a85b0' }, // Bay I: Grey/Steel Blue
    HS: { stroke: '#D55E00', fill: '#D55E00' }, // Hazardous: Vermilion
  };

  // Render high-accuracy surveyed GPS geofence polygons with clean, distinct styling
  public renderGpsPolygons(): void {
    if (!this.map || !this.polygonLayerGroup) return;

    this.polygonLayerGroup.clearLayers();
    const canvas = this.canvasView();
    if (this.view3d()) return this.updateZoomLevelOfDetail(); // app-yard-3d draws the slots
    if (canvas) this.renderWarehouse(this.polygonLayerGroup);

    const currentSelected = this.drawn(this.selectedSlot());
    const currentLoc = this.filterLocation();
    const activeCluster = this.selectedBlockCluster();
    const searchedBlock = this.searchedBlock();
    const eventSlotId = this.slotOfEvent(this.searchedDrop())?.id; // the shown event's parking spot gets the same border
    const slotsToRender = this.displayedSlots();
    const picked = new Set(this.taskSlotNames());
    const renderedSlotKeys = new Set<string>();

    for (const slot of slotsToRender) {
      if (!slot.polygonPoints || slot.polygonPoints.length === 0) continue;
      const slotKey = (slot.name || slot.code || slot.id).trim().toLowerCase();
      if (renderedSlotKeys.has(slotKey)) continue;
      renderedSlotKeys.add(slotKey);

      const latLngs: [number, number][] = slot.polygonPoints.map((p) => [p.lat, p.lng]);
      const isSlotSelected = currentSelected?.id === slot.id || (currentLoc && slot.name === currentLoc);
      // Block found with the quick search: every slot of the block gets the highlight border.
      const inSearchedBlock = (!!searchedBlock && (slot.block ?? '').toUpperCase() === searchedBlock) || (!!eventSlotId && slot.id === eventSlotId);

      const isOccupied = slot.status === 'occupied';
      const use = slotUsage(slot);

      // High-visibility parking location overlay with clear boundaries; the fill shows the Legend state.
      // Slots layer: the squares themselves. Zones layer: the zone colours on them (and the boundaries / labels).
      const showSlots = this.layerSlots();
      const showZones = this.layerZones();
      // Legend: Available = sky-blue slot boundary (no fill); Occupied = green; Partially Used / Reserved / Maintenance = their colour.
      const isFree = use.state === 'available';
      let strokeColor = !showSlots ? 'transparent' : isSlotSelected || inSearchedBlock ? '#facc15' : use.color;
      let fillColor = !showSlots ? 'transparent' : isSlotSelected ? '#facc15' : use.color;
      let fillOpacity = !showSlots ? 0 : isSlotSelected ? 0.70 : isFree ? 0 : 0.6;
      let weight = !showSlots ? 0 : isSlotSelected ? 3.5 : inSearchedBlock ? 3.0 : 2.0;
      let opacity = !showSlots ? 0 : isSlotSelected || inSearchedBlock ? 1.0 : 0.95;
      // Zone & Category: a slot in an active zone with a colour gets that colour (outline; fill while it is empty).
      const zone = this.zoneStore.zoneOf(slot);
      if (canvas && showSlots) {
        // Black slots; the ones with containers keep their Legend colour.
        if (!isSlotSelected && isFree) fillColor = '#000000';
        fillOpacity = 1;
        if (!isSlotSelected && !inSearchedBlock) [strokeColor, weight] = [fillColor, 0];
      } else if (showSlots && showZones && zone?.colorHex && !isSlotSelected) {
        if (!inSearchedBlock) strokeColor = zone.colorHex;
        if (use.state === 'available') {
          fillColor = zone.colorHex;
          fillOpacity = 0.45;
        }
      }

      if (picked.has(slot.name)) {
        [strokeColor, fillColor] = ['#ffffff', '#2563eb'];
        [fillOpacity, weight, opacity] = [0.85, 3.5, 1];
      }

      const polygon = new (canvas ? ExactPolygon : L.Polygon)(latLngs, {
        color: strokeColor,
        opacity,
        fillColor,
        fillOpacity,
        weight,
        interactive: showSlots, // hidden slots take no hover or click
        className: `cfs-enterprise-slot-polygon ${isSlotSelected ? 'slot-highlight-animated' : ''}`,
      });

      const statusPillStyle = `background: ${use.color}1a; color: ${use.color}; border: 1px solid ${use.color}66;`;

      polygon.bindTooltip(
        `<div class="cfs-compact-tooltip" style="display:flex;flex-direction:column;gap:3px;font-family:ui-sans-serif,system-ui,-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;color:#0f172a;">
          <div class="cfs-tip-title" style="display:flex;align-items:center;gap:6px;font-size:12px;font-weight:800;font-family:ui-monospace,monospace;color:#0f172a;">
            <span style="color:#0f172a;">📍 ${slot.name}</span>
            <span class="cfs-tip-pill ${isOccupied ? 'occ' : 'avail'}" style="font-size:9.5px;font-weight:800;padding:2px 7px;border-radius:4px;text-transform:uppercase;letter-spacing:0.05em;${statusPillStyle}">
              ${escHtml(use.label)}${use.used ? ` · ${use.used}/${SLOT_TIERS} ${escHtml(this.i18n.translate('YARD.TIERS_LOWER'))}` : ''}
            </span>
          </div>
          <div class="cfs-tip-coords" style="font-size:11px;font-family:ui-monospace,monospace;font-weight:700;color:#0284c7;margin-top:2px;letter-spacing:0.02em;">
            🌐 ${(slot.gps ?? slot).lat.toFixed(6)}° N, ${(slot.gps ?? slot).lng.toFixed(6)}° E
          </div>
          <div class="cfs-tip-sub" style="font-size:11px;color:#475569;font-weight:600;">
            ${slot.zoneLabel || (slot.block ? `${escHtml(this.i18n.translate('YARD.BLOCK'))} ${slot.block}` : '')}
          </div>
          ${zone && showZones
            ? `<div class="cfs-tip-zone" style="display:flex;align-items:center;gap:6px;font-size:11px;font-weight:700;color:#0f172a;"><span style="display:inline-block;width:9px;height:9px;border-radius:2px;background:${zone.colorHex || '#94a3b8'}"></span>${escHtml(this.i18n.translate('YARD.ZONE_SINGLE'))} ${escHtml(zone.zoneId)} · ${escHtml(zone.zoneName)} · ${escHtml(zone.category)}</div>`
            : ''}
          ${slot.tiers?.length
            ? slot.tiers
                .slice()
                .sort((x, y) => y.tier - x.tier)
                .map((x) => `<div class="cfs-tip-cont" style="font-size:11px;font-family:ui-monospace,monospace;font-weight:700;color:#0284c7;background:#f0f9ff;border:1px solid #bae6fd;padding:2px 6px;border-radius:4px;margin-top:3px;display:inline-block;">📦 T${tierName(x.tier)} · ${x.containerNo} · ${x.size} ${escHtml(this.i18n.translate('YARD.FT_LOWER'))}${x.size === 20 && slot.isoCode === '40FT' ? ' (' + x.location + ')' : ''}</div>`)
                .join('')
            : slot.containerNumber
              ? `<div class="cfs-tip-cont" style="font-size:11px;font-family:ui-monospace,monospace;font-weight:700;color:#0284c7;background:#f0f9ff;border:1px solid #bae6fd;padding:2px 6px;border-radius:4px;margin-top:3px;display:inline-block;">📦 ${slot.containerNumber}</div>`
              : ''}
        </div>`,
        {
          sticky: true,
          direction: 'top',
          className: 'cfs-standard-tooltip',
          offset: [0, -8],
        },
      );

      polygon.on('click', () => {
        this.ngZone.run(() => this.clickSlot(slot));
      });

      polygon.on('mouseover', () => {
        if (this.layerHover()) this.ngZone.run(() => this.hoveredSlot.set(slot));
      });

      polygon.on('mouseout', () => {
        if (this.hoveredSlot()) this.ngZone.run(() => this.hoveredSlot.set(null));
      });

      this.polygonLayerGroup.addLayer(polygon);
    }

    this.renderZoneLabels();
    // Update Level of Detail markers based on current zoom level
    this.updateZoomLevelOfDetail();
  }

  /** Each active zone: its boundary and a label (zone ID and name) at the middle of its slots, in the zone colour. Follows the Zones layer. */
  private renderZoneLabels(): void {
    const layer = this.zoneLabelLayer;
    if (!this.map || !layer) return;
    layer.clearLayers();
    if (!this.layerZones()) return;
    const slots = this.placed();
    for (const zone of this.zoneStore.zones()) {
      if (zone.status !== 'Active') continue;
      const inZone = slots.filter((s) => zoneHasSlot(zone, s) && Number.isFinite(s.lat) && Number.isFinite(s.lng));
      if (!inZone.length) continue;
      const lat = inZone.reduce((t, s) => t + s.lat, 0) / inZone.length;
      const lng = inZone.reduce((t, s) => t + s.lng, 0) / inZone.length;
      const color = zone.colorHex || '#334155';
      // Zone boundary: one outline per block, or per run of neighbouring stacks when the zone covers only some stacks.
      for (const outline of zoneOutlines(zone, slots)) {
        L.polygon(outline.map((p) => [p.lat, p.lng] as [number, number]), {
          color: zone.colorHex || '#e2e8f0', weight: 3.5, opacity: 1, dashArray: zone.colorHex ? undefined : '8 6', fill: false, interactive: false,
          className: 'cfs-zone-boundary',
        }).addTo(layer);
      }
      const html = `<div class="cfs-zone-label" style="position:absolute;top:0;left:0;transform:translate(-50%,calc(-100% - 30px)) scale(var(--block-card-scale, 1));transform-origin:bottom center;display:flex;align-items:center;gap:6px;white-space:nowrap;background:#ffffff;border:2px solid ${color};border-radius:999px;padding:2px 10px 2px 4px;box-shadow:0 2px 8px rgba(0,0,0,.35);font:800 11px/1.3 ui-monospace,SFMono-Regular,Menlo,monospace;color:#0f172a;pointer-events:auto;cursor:pointer;">
          <span style="background:${color};color:#fff;border-radius:999px;padding:1px 7px;">${escHtml(zone.zoneId)}</span>
          <span style="font-family:Inter,ui-sans-serif,system-ui,sans-serif;font-weight:700;">${escHtml(zone.zoneName)}</span>
        </div>`;
      L.marker([lat, lng], { icon: L.divIcon({ className: 'cfs-zone-div-icon', html, iconSize: [0, 0], iconAnchor: [0, 0] }), zIndexOffset: 400, keyboard: false })
        .bindTooltip(`${escHtml(zone.category)} · ${inZone.length} ${escHtml(this.i18n.translate('YARD.SLOTS_LOWER'))} · ${escHtml(this.i18n.translate('YARD.BLOCKS_LOWER'))} ${escHtml(zone.blocks.join(', '))}${zone.stacks?.length ? ' · ' + escHtml(this.i18n.translate('YARD.STACKS_LOWER')) + ' ' + escHtml(zone.stacks.join(', ')) : ''}`, { direction: 'top', offset: [0, -40] })
        .on('click', () => this.ngZone.run(() => this.openZoneOnMap(zone)))
        .addTo(layer);
    }
  }

  // Helper to compute slot orientation angle (degrees) aligned with container's long edge
  public getSlotOrientationAngle(slot: ParkingSlot): number {
    if (typeof slot.orientationAngle === 'number' && slot.orientationAngle !== 0) {
      return slot.orientationAngle;
    }
    if (!slot.polygonPoints || slot.polygonPoints.length < 3) return 86.6;
    const p1 = slot.polygonPoints[0];
    const p2 = slot.polygonPoints[1];
    const p3 = slot.polygonPoints[2];

    const dx12 = (p2.lng - p1.lng) * 104900;
    const dy12 = -(p2.lat - p1.lat) * 111000;
    const len12 = Math.hypot(dx12, dy12);

    const dx23 = (p3.lng - p2.lng) * 104900;
    const dy23 = -(p3.lat - p2.lat) * 111000;
    const len23 = Math.hypot(dx23, dy23);

    const dx = len12 >= len23 ? dx12 : dx23;
    const dy = len12 >= len23 ? dy12 : dy23;

    let angle = (Math.atan2(dy, dx) * 180) / Math.PI;
    while (angle < -45) angle += 180;
    while (angle > 135) angle -= 180;
    return Math.round(angle * 10) / 10;
  }

  // Helper to detect if container slot is vertically oriented (height > width)
  private isVerticalSlot(slot: ParkingSlot): boolean {
    const angle = this.getSlotOrientationAngle(slot);
    if (Math.abs(angle) > 40 && Math.abs(angle) < 140) return true;

    if (slot.polygonPoints && slot.polygonPoints.length >= 3) {
      let minLat = 90, maxLat = -90, minLng = 180, maxLng = -180;
      for (const p of slot.polygonPoints) {
        if (p.lat < minLat) minLat = p.lat;
        if (p.lat > maxLat) maxLat = p.lat;
        if (p.lng < minLng) minLng = p.lng;
        if (p.lng > maxLng) maxLng = p.lng;
      }
      const dLat = (maxLat - minLat) * 111000;
      const dLng = (maxLng - minLng) * 104900;
      return dLat > dLng * 1.15;
    }
    return true;
  }

  // Calculate actual screen-space bounding box and pixel dimensions of a slot
  private getSlotScreenMetrics(slot: ParkingSlot): {
    center: L.Point;
    length: number;
    thickness: number;
    isVertical: boolean;
  } {
    const center = this.map!.latLngToContainerPoint([slot.lat, slot.lng]);
    if (!slot.polygonPoints || slot.polygonPoints.length < 3) {
      return { center, length: 0, thickness: 0, isVertical: false };
    }
    let minX = Infinity, maxX = -Infinity, minY = Infinity, maxY = -Infinity;
    for (let i = 0; i < slot.polygonPoints.length; i++) {
      const p = slot.polygonPoints[i];
      const cp = this.map!.latLngToContainerPoint([p.lat, p.lng]);
      if (cp.x < minX) minX = cp.x;
      if (cp.x > maxX) maxX = cp.x;
      if (cp.y < minY) minY = cp.y;
      if (cp.y > maxY) maxY = cp.y;
    }
    const width = maxX - minX;
    const height = maxY - minY;
    const isVertical = height > width * 1.15;
    return {
      center,
      length: isVertical ? height : width,
      thickness: isVertical ? width : height,
      isVertical,
    };
  }

  // Collision detection between candidate label bounding box and already-placed label boxes
  private doesBoxCollide(
    candidate: { left: number; right: number; top: number; bottom: number },
    placed: { left: number; right: number; top: number; bottom: number }[],
    padding: number,
  ): boolean {
    for (let i = 0; i < placed.length; i++) {
      const b = placed[i];
      if (
        !(
          candidate.right + padding < b.left ||
          candidate.left - padding > b.right ||
          candidate.bottom + padding < b.top ||
          candidate.top - padding > b.bottom
        )
      ) {
        return true;
      }
    }
    return false;
  }

  // Debounced update to prevent expensive recalculations during fast continuous gestures
  public debouncedUpdateZoomLevelOfDetail(): void {
    if (this.lodUpdateTimer) {
      clearTimeout(this.lodUpdateTimer);
    }
    this.lodUpdateTimer = setTimeout(() => {
      this.updateZoomLevelOfDetail();
    }, 40);
  }

  // Recommended Number Colors according to spec chart & ground survey:
  // - Light Blue Blocks (F, 14): Dark navy / dark charcoal numbers with thin white outline
  // - Yellow Blocks (G): Black / very dark charcoal numbers with thin white outline
  // - Steel Gray Blocks (I): White numbers with thin dark outline
  // - Pink/Magenta Blocks (E): White numbers with thin dark outline
  // - Orange Blocks (B, D, HS): White numbers with thin dark outline
  // - Green Blocks (C, ED): White numbers with thin dark outline
  // - Deep Blue Blocks (A): White numbers with thin dark outline
  // - Purple Blocks (H): White numbers with thin dark outline
  public getSlotCoordinateStyle(blockKey: string): { color: string; textShadow: string; stroke: string } {
    switch (blockKey) {
      case 'F':
      case '14':
        return {
          color: '#0a192f',
          textShadow: '-1px -1px 0 #ffffff, 1px -1px 0 #ffffff, -1px 1px 0 #ffffff, 1px 1px 0 #ffffff, 0 0 2px #ffffff',
          stroke: '0.35px #ffffff',
        };
      case 'G':
        return {
          color: '#111827',
          textShadow: '-1px -1px 0 #ffffff, 1px -1px 0 #ffffff, -1px 1px 0 #ffffff, 1px 1px 0 #ffffff, 0 0 2px #ffffff',
          stroke: '0.35px #ffffff',
        };
      case 'I':
      case 'E':
      case 'B':
      case 'D':
      case 'HS':
      case 'C':
      case 'ED':
      case 'A':
      case 'H':
      default:
        return {
          color: '#ffffff',
          textShadow: '-1px -1px 0 #000000, 1px -1px 0 #000000, -1px 1px 0 #000000, 1px 1px 0 #000000, 0 0 2px #000000',
          stroke: '0.35px #000000',
        };
    }
  }

  // Initialize static block cards positioned exactly at user-marked locations from Images 1, 2, 3
  public initBlockBadges(): void {
    if (!this.blockBadgeLayerGroup) return;
    this.blockBadgeLayerGroup.clearLayers();
    if (this.view3d()) return;

    const activeCluster = this.selectedBlockCluster();

    for (const cluster of this.blockClusters()) {
      if (this.canvasView()) {
        this.addBlockName(cluster, activeCluster?.block === cluster.block);
        continue;
      }
      const isCardActive = activeCluster?.block === cluster.block;
      const pct = cluster.totalSlots > 0 ? Math.round((cluster.occupiedSlots / cluster.totalSlots) * 100) : 0;
      let statusColor = '#10b981'; // Green: Available (<55%)
      if (pct >= 85) statusColor = '#ef4444'; // Red: Occupied
      else if (pct >= 55) statusColor = '#f59e0b'; // Amber: Partially used

      const activeGlowStyle = isCardActive
        ? `box-shadow: 0 0 24px ${cluster.color}, 0 4px 18px rgba(0,0,0,0.55); border-width: 3px;`
        : `box-shadow: 0 4px 14px rgba(0,0,0,0.35); border-width: 2px;`;

      // White Theme Block Card matching user reference Images 1, 2, 3, 4:
      // Perfectly static: zero-size DivIcon with CSS translate(-50%, -50%) scale(var(--block-card-scale, 1))
      const blockBadgeHtml = `
        <div class="cfs-mockup-block-badge ${isCardActive ? 'active-block-card' : ''}"
             style="position:absolute;top:0;left:0;transform:translate(-50%,-50%) scale(var(--block-card-scale, 1));border:2px solid ${cluster.color};${activeGlowStyle}border-radius:10px;padding:5px 12px;text-align:center;cursor:pointer;min-width:76px;white-space:nowrap;user-select:none;">
          <div class="block-name" style="font-family:ui-monospace,SFMono-Regular,Menlo,Monaco,Consolas,monospace;font-weight:900;font-size:13px;line-height:1.2;letter-spacing:0.5px;">
            Block ${cluster.block}
          </div>
          <div class="block-pct" style="font-family:ui-monospace,SFMono-Regular,Menlo,Monaco,Consolas,monospace;font-size:11px;font-weight:800;margin-top:2px;display:flex;align-items:center;justify-content:center;gap:5px;">
            <span style="display:inline-block;width:7px;height:7px;border-radius:50%;background:${statusColor};flex-shrink:0;"></span>
            <span>(${pct}%)</span>
          </div>
        </div>
      `;

      const icon = L.divIcon({
        className: 'cfs-block-div-icon',
        html: blockBadgeHtml,
        iconSize: [0, 0],
        iconAnchor: [0, 0],
      });

      const marker = L.marker([cluster.centerLat, cluster.centerLng], {
        icon,
        interactive: true,
        bubblingMouseEvents: false,
      });

      marker.on('click', (e: L.LeafletMouseEvent) => {
        L.DomEvent.stopPropagation(e);
        this.ngZone.run(() => this.selectBlockCluster(cluster));
      });

      this.blockBadgeLayerGroup.addLayer(marker);
    }
  }

  /** Canvas view: the block's name as plain text beside the block; a click opens the block, like the cards. */
  private addBlockName(cluster: BlockCluster, active: boolean): void {
    const icon = L.divIcon({ className: 'cfs-block-div-icon', html: `<div class="cfs-canvas-block-name${active ? ' on' : ''}">${escHtml(cluster.title)}</div>`, iconSize: [0, 0], iconAnchor: [0, 0] });
    L.marker([cluster.centerLat, cluster.centerLng], { icon, bubblingMouseEvents: false })
      .on('click', (e: L.LeafletMouseEvent) => {
        L.DomEvent.stopPropagation(e);
        this.ngZone.run(() => this.selectBlockCluster(cluster));
      })
      .addTo(this.blockBadgeLayerGroup!);
  }

  /** Canvas view: the warehouse from above, as on the satellite photo: two halls, their roof ridge and the solar panels. */
  private renderWarehouse(layer: L.LayerGroup): void {
    const layout = this.layout();
    const w = layout?.warehouse;
    if (!layout || !w) return;
    const area = (x0: number, x1: number, y0: number, y1: number, fillColor: string) =>
      new ExactPolygon(([[x0, y0], [x1, y0], [x1, y1], [x0, y1]] as [number, number][]).map(layout.gps), { stroke: false, fillColor, fillOpacity: 1, interactive: false }).addTo(layer);
    const ridge = (w.y0 + w.y1) / 2;
    area(w.halls[0].x0, w.halls[1].x1, w.y0, w.y1, '#4b5563'); // the gap between the halls
    for (const h of w.halls) {
      area(h.x0, h.x1, w.y0, ridge - 0.25, '#a8a29a'); // the two slopes of the roof
      area(h.x0, h.x1, ridge + 0.25, w.y1, '#b8b2a9');
    }
    for (const p of w.panels) for (let x = p.x0; x < p.x1 - 0.1; x += 3.5) area(x, Math.min(x + 3.2, p.x1), p.y0, p.y1, '#26324a');
    const center = layout.gps([(w.halls[0].x0 + w.halls[0].x1) / 2, w.y0 + (w.y1 - w.y0) / 4]);
    const html = `<div class="cfs-canvas-block-name flat">${escHtml(this.i18n.translate('YARD.WAREHOUSE'))}</div>`;
    L.marker([center.lat, center.lng], { icon: L.divIcon({ className: 'cfs-block-div-icon', html, iconSize: [0, 0], iconAnchor: [0, 0] }), interactive: false, keyboard: false }).addTo(layer);
  }

  /** Canvas view, zoomed in: the row letters (A, B, C ...) at the start of each straight row. */
  private renderRowNames(zoom: number): void {
    const layout = this.layout();
    if (!layout || zoom < ROW_NAME_ZOOM || !this.layerSlots() || !this.layerLocations()) return;
    const view = this.map!.getBounds().pad(0.08);
    for (const r of layout.rows) {
      if (!view.contains([r.at.lat, r.at.lng])) continue;
      const icon = L.divIcon({ className: 'cfs-block-div-icon', html: `<div class="cfs-canvas-row-name">${escHtml(r.text)}</div>`, iconSize: [0, 0], iconAnchor: [0, 0] });
      L.marker([r.at.lat, r.at.lng], { icon, interactive: false, keyboard: false }).addTo(this.markerLayerGroup!);
    }
  }

  // Render individual slot label badge maintaining existing exact numbering and orientation
  private renderSlotLabelMarker(slot: ParkingSlot, isSelected: boolean, isVertical?: boolean): void {
    if (!this.markerLayerGroup) return;

    const isOccupied = slot.status === 'occupied';
    // Render slot label in horizontal orientation matching parking location shape without messy vertical tilting
    const orientationClass = 'horizontal-slot-badge';
    const stateClass = isSelected ? 'selected-beacon' : isOccupied ? 'occupied' : 'available';

    const baseTransform = 'translate(-50%, -50%)';
    const cssTransform = `${baseTransform} rotate(${this.labelAngle(slot)}deg)`;

    const blockKey = (slot.block || (slot.code ? slot.code.split('-')[0] : 'A')).toUpperCase();
    const showContainerNo = this.layerContainers() && !!slot.containerNumber;
    // Always use full coordinate name (e.g. A-9-E-1 or F-23-E-1)
    const labelText = (showContainerNo ? slot.containerNumber : slot.name) || slot.name || slot.code || '';
    // Canvas: plain white on a black slot, black on a coloured one. On a map: the block's own outlined style.
    const coordStyle = this.canvasView()
      ? { color: `${slot.status === 'available' ? '#ffffff' : '#000000'} !important`, textShadow: 'none !important', stroke: '0' }
      : this.getSlotCoordinateStyle(blockKey);

    if (isSelected) {
      // Selected/filtered slot matching user reference Image 2:
      // Shows full coordinate (whole number) with prominent yellow badge, black border and zero clipping
      const labelHtml = `
        <div class="dark-slot-centroid-badge block-${blockKey} ${orientationClass} selected-beacon"
             style="position:absolute;top:0;left:0;transform:${cssTransform};white-space:nowrap;user-select:none;z-index:9999;max-width:none;overflow:visible;">
          <span class="slot-code-text" style="color:#000000;font-weight:900;font-size:11px;line-height:1;letter-spacing:0.2px;display:inline-block;white-space:nowrap;">${labelText}</span>
        </div>
      `;

      const icon = L.divIcon({
        className: 'dark-slot-div-icon',
        html: labelHtml,
        iconSize: [0, 0],
        iconAnchor: [0, 0],
      });

      const marker = L.marker([slot.lat, slot.lng], { icon, zIndexOffset: 3000 } as L.MarkerOptions);
      marker.on('click', () => {
        this.ngZone.run(() => this.clickSlot(slot));
      });

      this.markerLayerGroup.addLayer(marker);
      return;
    }

    // Normal slot coordinates (never truncate or chop with overflow:hidden):
    const inlineTextStyle = `color: ${coordStyle.color}; text-shadow: ${coordStyle.textShadow}; -webkit-text-stroke: ${coordStyle.stroke}; font-weight: 900; font-size: 8.5px; line-height: 1; letter-spacing: -0.2px;`;

    const labelHtml = `
      <div class="dark-slot-centroid-badge block-${blockKey} ${orientationClass} ${stateClass}"
           style="position:absolute;top:0;left:0;transform:${cssTransform};white-space:nowrap;user-select:none;overflow:visible;">
        <span class="slot-code-text" style="${inlineTextStyle}white-space:nowrap;display:inline-block;">${labelText}</span>
      </div>
    `;

    const icon = L.divIcon({
      className: 'dark-slot-div-icon',
      html: labelHtml,
      iconSize: [0, 0],
      iconAnchor: [0, 0],
    });

    const marker = L.marker([slot.lat, slot.lng], { icon });
    marker.on('click', () => {
      this.ngZone.run(() => this.clickSlot(slot));
    });

    this.markerLayerGroup.addLayer(marker);
  }

  /**
   * Screen angle (deg) of the slot's long edge, kept between -90 and 90 so the text never reads upside down: a slot
   * drawn across the screen gets a horizontal label, one drawn up/down a vertical one, at any map rotation.
   * Labels are re-drawn after every move, zoom and rotation, so the angle follows the view.
   */
  private labelAngle(slot: ParkingSlot): number {
    const pts = slot.polygonPoints;
    if (!this.map || !pts || pts.length < 3) return 0;
    const [a, b, c] = pts.slice(0, 3).map((p) => this.map!.latLngToContainerPoint([p.lat, p.lng]));
    const [from, to] = a.distanceTo(b) >= b.distanceTo(c) ? [a, b] : [b, c];
    let deg = (Math.atan2(to.y - from.y, to.x - from.x) * 180) / Math.PI;
    const up = this.canvasView() ? 85 : 90; // Canvas slots stand exactly upright: keep them all reading the same way
    if (deg > up) deg -= 180;
    if (deg <= up - 180) deg += 180;
    return Math.round(deg);
  }

  // DYNAMIC LEVEL OF DETAIL (LOD) - PREVENTS TEXT CLUTTER AT FULL YARD VIEW
  // Zoomed Out (zoom < 18.5): Slot coordinates hidden to prevent overlapping text clutter across the yard.
  // Zoomed In (zoom >= 18.5): All slot coordinates in viewport render uniformly and consistently with exact IDs.
  // Selected / Searched Slot: Always prominently visible at all zoom levels with animated yellow beacon.
  public updateZoomLevelOfDetail(): void {
    if (!this.map || !this.markerLayerGroup || !this.highlightCircleGroup) return;

    this.markerLayerGroup.clearLayers();
    this.highlightCircleGroup.clearLayers();
    if (this.view3d()) return;

    const zoom = this.map.getZoom();
    this.renderRowNames(zoom);
    const currentSelected = this.drawn(this.selectedSlot());
    const currentLoc = this.filterLocation();
    const currentCont = this.filterContainerNo();
    const slotsToRender = this.displayedSlots();
    const mapBounds = this.map.getBounds();
    const paddedBounds = mapBounds.pad(0.08); // 8% screen buffer

    // Viewport culling: only process slots located within the current viewport
    const visibleSlots = slotsToRender.filter((slot) => paddedBounds.contains([slot.lat, slot.lng]));

    // Threshold: When zoomed out, coordinates are hidden to keep overview clean.
    // When zoomed in, coordinates show only if the slot is spacious enough (length >= minSlotLengthPx)
    // so adjacent rows never collide or overlap (matching single clean slot appearance).
    const showCoordinates = zoom >= this.labelConfig.overviewMaxZoom;

    if (showCoordinates && (this.layerLocations() || this.layerContainers())) {
      for (const slot of visibleSlots) {
        const isSelected =
          currentSelected?.id === slot.id ||
          (currentLoc && slot.name === currentLoc) ||
          (currentCont && this.holdsContainer(slot, currentCont));

        // Ensure slot is large enough on screen so coordinates do not collide with neighboring rows
        if (!isSelected) {
          const metrics = this.getSlotScreenMetrics(slot);
          if (metrics.length < this.labelConfig.minSlotLengthPx) {
            continue;
          }
        }

        const isVertical = this.isVerticalSlot(slot);
        this.renderSlotLabelMarker(slot, !!isSelected, isVertical);
      }
    }

    // Selected or searched slot highlight beacon is ALWAYS visible across all zoom levels
    if (currentSelected) {
      this.renderSingleSlotBeacon(currentSelected);
      if (!showCoordinates) {
        const isVert = this.isVerticalSlot(currentSelected);
        this.renderSlotLabelMarker(currentSelected, true, isVert);
      }
    } else if (currentLoc) {
      const searchedSlot = this.findSlot((s) => s.name === currentLoc);
      if (searchedSlot) {
        this.renderSingleSlotBeacon(searchedSlot);
        if (!showCoordinates) {
          const isVert = this.isVerticalSlot(searchedSlot);
          this.renderSlotLabelMarker(searchedSlot, true, isVert);
        }
      }
    } else if (currentCont) {
      const contSlot = this.findSlot((s) => this.holdsContainer(s, currentCont));
      if (contSlot) {
        this.renderSingleSlotBeacon(contSlot);
        if (!showCoordinates) {
          const isVert = this.isVerticalSlot(contSlot);
          this.renderSlotLabelMarker(contSlot, true, isVert);
        }
      }
    }
    // Shown yard event: a pin (and the pulsing beacon) on its GPS point, and its parking spot's label, at every zoom.
    const d = this.searchedDrop();
    if (d?.lat != null && d.lng != null) {
      const at = this.at(d.lat, d.lng);
      this.renderSingleSlotBeacon({ lat: at[0], lng: at[1] } as ParkingSlot);
      this.renderEventPin(d, at);
      const spot = this.slotOfEvent(d);
      if (spot && spot.id !== currentSelected?.id && !showCoordinates) this.renderSlotLabelMarker(spot, true, this.isVerticalSlot(spot));
    }
  }

  /** The slot, as drawn, of a yard event's parking spot; undefined for "UNKNOWN" or a spot that is not on the map. */
  private slotOfEvent(e: YardEvent | null): ParkingSlot | undefined {
    const spot = e?.spot.trim() ?? '';
    if (!spot || /^unknown/i.test(spot)) return undefined;
    const at = dropSlots(spot, footOf(e!.size)); // C-23-G-1 is slot C-23-G; a 40 ft container's two slots are drawn as one
    for (const name of [spot, at?.block, ...(at?.names ?? [])]) {
      const n = this.norm(name ?? '');
      const slot = n && this.findSlot((s) => this.norm(s.name) === n || (!!s.code && this.norm(s.code) === n));
      if (slot) return slot;
    }
    return undefined;
  }

  /** Location pin with the container number; a click opens the event's details again. */
  private renderEventPin(e: YardEvent, at: [number, number]): void {
    const no = e.container && e.container !== 'UNKNOWN' ? e.container.replace(/[^\w -]/g, '') : '';
    const icon = L.divIcon({
      className: 'cfs-event-pin',
      html: `<span class="material-icons">location_on</span>${no ? `<b>${no}</b>` : ''}`,
      iconSize: [40, 40],
      iconAnchor: [20, 38],
    });
    const pin = L.marker(at, { icon, zIndexOffset: 5000, keyboard: false });
    pin.on('click', () => this.ngZone.run(() => this.openDrop(e)));
    this.highlightCircleGroup?.addLayer(pin);
  }

  private renderSingleSlotBeacon(slot: ParkingSlot): void {
    if (!this.highlightCircleGroup) return;

    const pulseCircle = L.circleMarker([slot.lat, slot.lng], {
      radius: 26,
      color: '#facc15',
      weight: 2.5,
      fillColor: '#facc15',
      fillOpacity: 0.25,
      className: 'animated-pulse-marker',
    });
    this.highlightCircleGroup.addLayer(pulseCircle);
  }

  public flyToBlockCluster(cluster: BlockCluster): void {
    const target = cluster.block.toUpperCase();
    const bSlots = this.placed().filter((s) => {
      const sb = (s.block ?? '').toUpperCase();
      if (sb === target) return true;
      if (target === 'B' && sb === 'BX') return true;
      if (target === 'C' && (sb === 'ED' || sb === 'CX')) return true;
      if (target === 'D' && (sb === 'HS' || sb === 'DX')) return true;
      if (target === 'E' && (sb === 'EX' || sb === 'E9')) return true;
      if (target === 'F' && sb === '14') return true;
      return false;
    });
    if (bSlots.length > 0 && this.map) {
      const bounds = L.latLngBounds(bSlots.map((s) => [s.lat, s.lng]));
      this.map.flyToBounds(bounds, { padding: [45, 45], maxZoom: 20, duration: 1.0 });
      this.triggerToast(`Viewing Block ${cluster.block}`);
    }
  }

  public toggleFilterDropdown(event?: Event): void {
    if (event) event.stopPropagation();
    if (!this.filterDropdownOpen()) {
      // Sync draft state from active filters
      this.draftSearchQuery.set(this.searchQuery());
      this.draftLocation.set(this.filterLocation());
      this.draftContainerNo.set(this.filterContainerNo());
      this.draftCycle.set(this.filterCycle());

      this.filterLocationOpen.set(false);
      this.filterContainerOpen.set(false);
      this.filterCycleOpen.set(false);
      this.locationSearch.set('');
      this.containerSearch.set('');

      // Close slot detail dialog so both NEVER overlap or collide!
      this.closeDetailBox();
      this.filterDropdownOpen.set(true);
    } else {
      this.filterDropdownOpen.set(false);
      this.filterLocationOpen.set(false);
      this.filterContainerOpen.set(false);
      this.filterCycleOpen.set(false);
    }
  }

  public toggleFilterLocationDropdown(event?: Event): void {
    if (event) event.stopPropagation();
    this.filterLocationOpen.update((v) => !v);
    this.filterContainerOpen.set(false);
    this.filterCycleOpen.set(false);
  }

  public selectFilterLocation(loc: string): void {
    this.draftLocation.set(loc);
    const cont = this.draftContainerNo();
    if (loc && cont) {
      const slot = this.findSlot((s) => s.name === loc || s.name.replace(/\s+/g, ' ') === loc.replace(/\s+/g, ' '));
      if (!slot || !this.holdsContainer(slot, cont)) {
        this.draftContainerNo.set('');
      }
    }
    this.filterLocationOpen.set(false);
    this.locationSearch.set('');
  }

  public toggleFilterContainerDropdown(event?: Event): void {
    if (event) event.stopPropagation();
    this.filterContainerOpen.update((v) => !v);
    this.filterLocationOpen.set(false);
    this.filterCycleOpen.set(false);
  }

  public selectFilterContainer(cont: string): void {
    this.draftContainerNo.set(cont);
    this.filterContainerOpen.set(false);
    this.containerSearch.set('');
  }

  public toggleFilterCycleDropdown(event?: Event): void {
    if (event) event.stopPropagation();
    this.filterCycleOpen.update((v) => !v);
    this.filterLocationOpen.set(false);
    this.filterContainerOpen.set(false);
  }

  public selectFilterCycle(cycleId: string): void {
    this.draftCycle.set(cycleId);
    this.filterCycleOpen.set(false);
  }

  // Apply filters ONLY when user clicks 'Apply & Close'
  public applyFilters(): void {
    this.searchQuery.set(this.draftSearchQuery());
    this.filterLocation.set(this.draftLocation());
    this.filterContainerNo.set(this.draftContainerNo());
    this.filterCycle.set(this.draftCycle());

    this.filterDropdownOpen.set(false);
    this.filterLocationOpen.set(false);
    this.filterContainerOpen.set(false);
    this.filterCycleOpen.set(false);

    const loc = this.draftLocation();
    const cont = this.draftContainerNo();
    const term = this.draftSearchQuery().trim().toLowerCase();

    if (loc) {
      const found = this.findSlot(
        (s) => s.name === loc || s.name.replace(/\s+/g, ' ') === loc.replace(/\s+/g, ' ')
      );
      if (found) {
        this.selectAndHighlightSlot(found);
        const contTier = cont ? found.tiers?.find((t) => t.containerNo === cont)?.tier : undefined;
        if (contTier != null) this.selectedTier.set(contTier);
        this.map?.flyTo([found.lat, found.lng], 20.5, { duration: 1.0 });
        this.view3dDesigner()?.focusSlot(found.id, found.name);
        this.triggerToast(`Locked onto ${found.name}`);
        return;
      }
    } else if (cont) {
      if (this.locateContainer(cont)) return;
    } else if (term) {
      const match = this.findSlot(
        (s) =>
          s.name.toLowerCase().includes(term) ||
          this.containersOn(s).some((c) => c.toLowerCase().includes(term))
      );
      if (match) {
        this.selectAndHighlightSlot(match);
        this.map?.flyTo([match.lat, match.lng], 20.5, { duration: 1.0 });
        this.view3dDesigner()?.focusSlot(match.id, match.name);
        return;
      }
    }

    this.renderGpsPolygons();
    const filtered = this.displayedSlots();
    if (filtered.length > 0 && this.map) {
      const bounds = L.latLngBounds(filtered.map((s) => [s.lat, s.lng]));
      this.map.flyToBounds(bounds, { padding: [40, 40], maxZoom: 19.5, duration: 1.2 });
    }
    this.triggerToast(`Applied filters (${filtered.length} locations)`);
    this.scrollToMapSection();
  }

  // Clear all filters and return to whole map view
  public resetFilters(): void {
    this.draftSearchQuery.set('');
    this.draftLocation.set('');
    this.draftContainerNo.set('');
    this.draftCycle.set('all');

    this.filterLocationOpen.set(false);
    this.filterContainerOpen.set(false);
    this.filterCycleOpen.set(false);
    this.locationSearch.set('');
    this.containerSearch.set('');

    this.searchQuery.set('');
    this.quickSearch.set('');
    this.searchOpen.set(false);
    this.searchedBlock.set('');
    this.searchedDrop.set(null);
    this.selectedBlockCluster.set(null);
    this.filterLocation.set('');
    this.filterContainerNo.set('');
    this.filterCycle.set('all');
    this.selectedTier.set(0);

    this.yardService.selectSlot(null);
    this.renderGpsPolygons();
    this.initBlockBadges();

    const all = this.placed();
    if (all.length > 0 && this.map) {
      const allBounds = L.latLngBounds(all.map((s) => [s.lat, s.lng]));
      this.map.flyToBounds(allBounds, { padding: [30, 30], duration: 1.2 });
    }
    this.triggerToast(this.i18n.translate('YARD.ALL_FILTERS_CLEARED'));
  }

  // Automatically scrolls the viewport up to align tabs and map directly below sticky topbar
  public scrollToMapSection(): void {
    setTimeout(() => {
      const el = document.getElementById('yard-subnav-section');
      if (el) {
        el.scrollIntoView({ behavior: 'smooth', block: 'start' });
      }
    }, 60);
  }

  /**
   * Selects and flies to the slot holding container `no` (its tier opened); false when it is not on the map (yet:
   * slots still loading). Also used by pages that embed the map, e.g. the Stacker Operator's Container Search.
   */
  public locateContainer(no: string, toast = true): boolean {
    const found = this.findSlot((s) => this.holdsContainer(s, no));
    if (!found) return false;
    this.selectAndHighlightSlot(found);
    const tier = found.tiers?.find((t) => t.containerNo === no)?.tier;
    if (tier != null) this.selectedTier.set(tier);
    this.map?.flyTo([found.lat, found.lng], 20.5, { duration: 1.0 });
    this.view3dDesigner()?.focusSlot(found.id, found.name);
    if (toast) this.triggerToast(this.i18n.translate('YARD.CONTAINER_LOCATED', { container: no, slot: found.name, tier: tier != null ? `, tier ${tierName(tier)}` : '' }));
    return true;
  }

  /** Create Task: clicks on the map pick slots (1 to 5 of 20 ft) instead of opening their details. */
  public readonly taskMode = signal(false);
  public readonly taskDialog = signal(false);
  public readonly maxTaskSlots = MAX_TASK_SLOTS;
  /** Names of the picked slots, in click order; read again from the live map, so the stacks are never old. */
  public readonly taskSlotNames = signal<string[]>([]);
  public readonly taskSlots = computed(() => this.taskSlotNames().map((n) => this.mappedSlots().find((s) => s.name === n)).filter((s): s is ParkingSlot => !!s));
  public readonly taskSlotCount = computed(() => this.taskSlots().reduce((n, s) => n + slotCount(s), 0));
  public readonly taskBoxCount = computed(() => boxesOf(this.taskSlots()).length);

  public startTask(): void {
    this.closeDetailBox();
    this.selectedDrop.set(null);
    this.filterDropdownOpen.set(false);
    this.layerSlots.set(true); // hidden slots take no click
    this.taskSlotNames.set([]);
    this.taskMode.set(true);
    this.renderGpsPolygons();
  }
  public endTask(): void {
    this.taskMode.set(false);
    this.taskDialog.set(false);
    this.clearTaskSlots();
  }
  public clearTaskSlots(): void {
    this.taskSlotNames.set([]);
    this.renderGpsPolygons();
  }
  /** A slot or its label clicked on the map. */
  private clickSlot(slot: ParkingSlot): void {
    if (this.taskMode()) this.toggleTaskSlot(slot);
    else this.selectAndHighlightSlot(slot);
  }
  private toggleTaskSlot(slot: ParkingSlot): void {
    if (this.taskSlotNames().includes(slot.name)) this.taskSlotNames.update((l) => l.filter((n) => n !== slot.name));
    else if (!boxesOf([slot]).length) return this.triggerToast(this.i18n.translate('YARD.MAP_TASK_SLOT_EMPTY', { slot: slot.name }));
    else if (this.taskSlotCount() + slotCount(slot) > MAX_TASK_SLOTS) return this.triggerToast(this.i18n.translate('YARD.MAP_TASK_MAX', { max: MAX_TASK_SLOTS }));
    else this.taskSlotNames.set([...this.taskSlots().map((s) => s.name), slot.name]);
    this.renderGpsPolygons();
  }

  public selectAndHighlightSlot(slot: ParkingSlot): void {
    this.selectedDrop?.set(null); // a slot's details replace a drop's
    this.searchedDrop.set(null); // and its search highlight
    this.filterDropdownOpen.set(false);
    this.selectedTier.set(slot.tierLevel ?? 0);
    this.yardService.selectSlot(slot);
    this.renderGpsPolygons();
    this.map?.panTo([slot.lat, slot.lng], { animate: true, duration: 0.5 });
    this.scrollToMapSection();
  }

  public selectTier(tier: number): void {
    this.selectedTier.set(tier);
    this.triggerToast(this.i18n.translate('YARD.VIEWING_TIER', { tier }));
  }
  /** Tier popup "View details": the container's inventory record. */
  public openInventory(no: string): void {
    void this.router.navigate(['/inventory/container', no]);
  }

  public closeDetailBox(): void {
    this.yardService.selectSlot(null);
    this.renderGpsPolygons();
  }

  /** Drop dot clicked: its details in the top-right card (where a slot's details open); a selected slot is closed. */
  public readonly selectedDrop = signal<YardEvent | null>(null);
  public openDrop(e: YardEvent): void {
    if (this.selectedSlot()) this.closeDetailBox();
    this.selectedDrop.set(e);
  }
  /** Time of a yard event as the card shows it. */
  public eventTime(at: string): string {
    const d = new Date(at);
    return isNaN(d.getTime()) ? '—' : d.toLocaleString('en-GB', { day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', second: '2-digit', hour12: false });
  }

  public zoomIn(): void {
    if (this.yardViewMode() === 'view3d') return this.view3dDesigner()?.zoomIn();
    if (this.view3d()) return this.scene3d()?.zoomStep(0.75);
    this.map?.zoomIn();
  }

  public zoomOut(): void {
    if (this.yardViewMode() === 'view3d') return this.view3dDesigner()?.zoomOut();
    if (this.view3d()) return this.scene3d()?.zoomStep(-0.75);
    this.map?.zoomOut();
  }

  /** Turns the map by `step` degrees; with no step, back to the default view (rotation, centre and zoom). */
  public rotateMap(step?: number): void {
    if (this.yardViewMode() === 'view3d') return this.view3dDesigner()?.setPreset('iso');
    const map = this.map as RotatableMap | undefined;
    if (!map) return;
    if (this.view3d()) {
      this.scene3d()?.turn(step);
      if (step === undefined) map.setView(this.home(), 19);
      return;
    }
    if (step !== undefined) return map.setBearing((map.getBearing() + step + 360) % 360);
    map.setBearing(this.defaultBearing);
    map.setView(this.home(), 19);
  }

  public resetZoom(): void {
    if (this.yardViewMode() === 'view3d') return this.view3dDesigner()?.fitToYard();
    const all = this.placed();
    if (all.length > 0 && this.map) {
      const allBounds = L.latLngBounds(all.map((s) => [s.lat, s.lng]));
      this.map.flyToBounds(allBounds, { padding: [30, 30], duration: 1 });
    }
  }

  public getSlotStatusBadgeClass(status: ParkingSlotStatus): string {
    switch (status) {
      case 'available':
        return 'bg-emerald-500/20 text-emerald-400 border border-emerald-400/50 shadow-[0_0_12px_rgba(52,211,153,0.3)]';
      case 'occupied':
        return 'bg-cyan-500/20 text-cyan-400 border border-cyan-400/50 shadow-[0_0_12px_rgba(6,182,212,0.3)]';
      case 'reserved':
        return 'bg-amber-500/20 text-amber-300 border border-amber-400/50';
      case 'incoming':
        return 'bg-indigo-500/20 text-indigo-300 border border-indigo-400/50 animate-pulse';
      case 'maintenance':
        return 'bg-rose-500/20 text-rose-300 border border-rose-400/50';
      default:
        return 'bg-slate-700 text-white';
    }
  }

  public getShippingLineColor(line?: string): string {
    if (!line) return 'bg-slate-800 text-white border-slate-700';
    const lower = line.toLowerCase();
    if (lower.includes('maersk')) return 'bg-sky-500/20 text-sky-400 border border-sky-400/50';
    if (lower.includes('msc')) return 'bg-amber-500/20 text-amber-400 border border-amber-400/50';
    if (lower.includes('cma')) return 'bg-rose-500/20 text-rose-400 border border-rose-400/50';
    if (lower.includes('hapag')) return 'bg-orange-500/20 text-orange-400 border border-orange-400/50';
    if (lower.includes('one')) return 'bg-pink-500/20 text-pink-400 border border-pink-400/50';
    if (lower.includes('evergreen')) return 'bg-emerald-500/20 text-emerald-400 border border-emerald-400/50';
    return 'bg-slate-800 text-white border-slate-700';
  }

  public openLocationOnMap(record: LocationMasterRecord): void {
    this.selectTab('Yard Map Overview');
    const match = this.findSlot(
      (s) =>
        s.name.toLowerCase() === record.location.toLowerCase() ||
        s.id === record.id ||
        s.name.toLowerCase().includes(record.block.toLowerCase()),
    );
    if (match) {
      this.selectAndHighlightSlot(match);
      if (this.map) {
        this.map.flyTo([match.lat, match.lng], 20.5, { duration: 1 });
      }
    }
  }

  public openZoneOnMap(zone: YardZoneRecord): void {
    this.selectTab('Yard Map Overview');
    // Show the whole yard with the Zones layer on, then fly to the zone's slots.
    this.yardService.selectedZoneFilter.set('all');
    this.layerZones.set(true);
    this.renderGpsPolygons();

    const matches = this.placed().filter((s) => zoneHasSlot(zone, s) && Number.isFinite(s.lat) && Number.isFinite(s.lng));
    if (matches.length > 0 && this.map) {
      const bounds = L.latLngBounds(matches.map((s) => [s.lat, s.lng]));
      this.map.flyToBounds(bounds, { padding: [40, 40], maxZoom: 19.5, duration: 1.2 });
    }
    this.triggerToast(
      matches.length
        ? this.i18n.translate('YARD.ZONE_SLOTS_TOAST', { id: zone.zoneId, name: zone.zoneName, count: matches.length })
        : this.i18n.translate('YARD.ZONE_NO_SLOTS_TOAST', { id: zone.zoneId, blocks: zone.blocks.join(', ') }),
    );
  }

  /** A yard event at its own GPS point: pin, details card and, when it is in a known slot, that slot outlined. */
  public openEventOnMap(e: YardEvent, keepView = false): void {
    const slot = this.slotOfEvent(e);
    if (!keepView && (e.lat == null || e.lng == null)) return;
    if (keepView && e.lat == null && e.lng == null && !slot) return;
    this.selectTab('Yard Map Overview');
    if (!keepView) this.showStreet();
    this.searchedBlock.set('');
    this.searchedDrop.set(e);
    if (slot) {
      this.yardService.selectSlot(slot);
      this.selectedTier.set(slot.tierLevel ?? 0);
    }
    this.openDrop(e);
    this.renderGpsPolygons();
    if (e.lat != null && e.lng != null) {
      this.map?.setView(this.at(e.lat, e.lng), 20, { animate: false }); // at once: the map is still settling its size after opening
    } else if (slot) {
      this.map?.setView([slot.lat, slot.lng], 20, { animate: false });
    }
    if (slot) this.view3dDesigner()?.focusSlot(slot.id, slot.name);
  }

  public openEquipmentOnMap(equip: EquipmentRecord): void {
    this.selectTab('Yard Map Overview');
    this.layerEquipment.set(true);
    const loc = equip.currentLocation.trim().toLowerCase();
    const match = this.findSlot(
      (s) => s.name.toLowerCase().includes(loc) || (!!s.block && loc.includes(s.block.toLowerCase())),
    );
    if (match) {
      this.yardService.selectSlot(match);
      if (this.map) {
        this.map.flyTo([match.lat, match.lng], 20, { duration: 1 });
      }
    }
    this.triggerToast(this.i18n.translate('YARD.TRACKING_EQUIPMENT', { id: equip.equipmentId, type: equip.type, model: equip.makeModel, loc: equip.currentLocation }));
  }

  private gateLayer: L.LayerGroup | null = null;

  /** Gate In / Gate Out signs follow the Gate checkbox in Map Layers. */
  private syncGateLayer(): void {
    if (!this.map || !this.gateLayer) return;
    if (this.layerGate()) this.gateLayer.addTo(this.map);
    else this.gateLayer.remove();
  }

  public openGateOnMap(gate: GateMasterRecord): void {
    this.selectTab('Yard Map Overview');
    this.layerGate.set(true);
    this.syncGateLayer();
    if (this.map && gate.lat && gate.lng) {
      this.map.flyTo([gate.lat, gate.lng], 19, { duration: 1.2 });
    }
    this.triggerToast(this.i18n.translate('YARD.NAVIGATING_GATE', { name: gate.name, id: gate.gateId }));
  }

  public triggerToast(msg: string): void {
    this.actionToast.set(msg);
    setTimeout(() => {
      if (this.actionToast() === msg) {
        this.actionToast.set('');
      }
    }, 3500);
  }
}
