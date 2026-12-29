import { ChangeDetectionStrategy, Component, DestroyRef, computed, effect, inject, input, output, signal, untracked, viewChild } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { Subscription } from 'rxjs';
import type { GateEventItem } from '../../gate-events.component';
import { LocalizationService } from 'core/services/localization.service';
import { GateEventService } from 'shared/services/gate-event.service';
import { TranslatePipe } from 'shared/pipes';
import { GatePass, mapGatePass, pickGatePass } from '../../gate-passes/gate-passes.component';
import { GatePassDialogComponent } from '../gate-pass-doc/gate-pass-dialog.component';
import { GatePassPaperComponent } from '../gate-pass-doc/gate-pass-paper.component';
import { KnownPass, draftPass, fillPass, knownOfEvent } from '../gate-pass-doc/pass-known';

/**
 * View Gate Pass (Arrival Details, Departure Details, Inventory): a button that shows the gate pass in a pop-up, from
 * GET /gate-passes. Give it a gate event, or a container no. Gate In prefers the Gate In pass, Gate Out the Gate Out
 * pass. With `auto` there is no button: it opens at once, and `closed` tells when it is done (row menus).
 * With `inline` the pass is shown in the page itself instead of a pop-up (Inventory > container > Gate Pass tab).
 */
@Component({
  selector: 'app-gate-pass-view',
  standalone: true,
  imports: [NgTemplateOutlet, TranslatePipe, GatePassDialogComponent, GatePassPaperComponent],
  templateUrl: './gate-pass-view.component.html',
  host: { '[class]': "inline() ? 'block' : 'inline-flex'" },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GatePassViewComponent {
  private readonly i18n = inject(LocalizationService);
  private readonly gate = inject(GateEventService);
  private sub?: Subscription;
  public readonly event = input<GateEventItem | null>(null);
  public readonly container = input('');
  public readonly direction = input<'in' | 'out'>('in');
  public readonly auto = input(false);
  public readonly inline = input(false);
  /** Inventory: offer the container's Gate In Pass and Gate Out Pass; `direction` is the one shown first when it has both. */
  public readonly both = input(false);
  /** True when the container's Movement History has both Gate In and Gate Out (shows both buttons even if a pass is draft). */
  public readonly allowBoth = input(false);
  /** What the screen knows about the container (Inventory row); a gate event gives its own. */
  public readonly known = input<KnownPass | null>(null);
  public readonly closed = output<void>();

  /** View Gate Pass: open, loading, and the pass found (null = none found). */
  public readonly passOpen = signal(false);
  public readonly passLoading = signal(false);
  public readonly pass = signal<GatePass | null>(null);
  public readonly passes = signal<GatePass[]>([]);
  public readonly passError = signal('');
  public readonly paper = viewChild(GatePassPaperComponent);
  private readonly newest = (gate: 'GATE_IN' | 'GATE_OUT') => pickGatePass(this.passes().filter((p) => p.gateType === gate), this.passContainer(), undefined, gate) ?? null;
  public readonly inPass = computed(() => this.newest('GATE_IN'));
  public readonly outPass = computed(() => this.newest('GATE_OUT'));
  /** The option clicked (null = none yet). */
  public readonly picked = signal<'in' | 'out' | null>(null);
  public readonly hasIn = computed(() => !!this.inPass() || this.allowBoth());
  public readonly hasOut = computed(() => !!this.outPass() || this.allowBoth());
  public readonly side = computed<'in' | 'out'>(() => {
    const want = this.picked() ?? this.direction();
    if (want === 'out') return this.hasOut() || !this.hasIn() ? 'out' : 'in';
    return this.hasIn() || !this.hasOut() ? 'in' : 'out';
  });
  private readonly found = computed(() => (!this.both() ? this.pass() : this.side() === 'out' ? this.outPass() : this.inPass()));
  private readonly facts = computed(() => this.known() ?? (this.event() ? knownOfEvent(this.event()!) : null));
  /** No gate pass from the API yet: the layout is shown with the known details, marked so, and cannot be printed. */
  public readonly draft = computed(() => !this.found());
  public readonly shown = computed(() => {
    const p = this.found();
    return p ? fillPass(p, this.facts()) : draftPass(this.passContainer(), this.both() ? this.side() : this.direction(), this.facts());
  });
  public readonly shownRows = computed(() => this.passes().map((p) => (p.id === this.shown().id ? this.shown() : p)));
  /** The container no. as the gate pass has it: the first one (a departure row can list it twice), no spaces. */
  public readonly passContainer = computed(() => (this.event()?.containerNo || this.container()).split(/[,/]/)[0].replace(/\s+/g, ''));

  constructor() {
    // No button to press: load at once, and again when the page moves to another container.
    effect(() => {
      const now = this.auto() || this.inline();
      this.passContainer();
      this.direction();
      if (now) untracked(() => this.viewGatePass());
    });
    inject(DestroyRef).onDestroy(() => this.sub?.unsubscribe());
  }

  public close(): void {
    this.passOpen.set(false);
    this.closed.emit();
  }

  /** View Gate Pass: GET /gate-passes?search= the visit's gate pass no., else the container no.; shown in a pop-up. */
  public viewGatePass(): void {
    this.passOpen.set(true);
    this.passError.set('');
    this.pass.set(null);
    this.passes.set([]);
    this.picked.set(null);
    const raw = this.event()?.rawVisit as any;
    const number = String(raw?.gatePassNo ?? raw?.GatePassNo ?? '').trim();
    this.passLoading.set(true);
    this.sub?.unsubscribe();
    this.sub = this.gate.getGatePasses(1, 50, { search: number || this.passContainer() }).subscribe({
      next: (r) => {
        const list = r.items.map(mapGatePass);
        this.passLoading.set(false);
        this.passes.set(list);
        this.pass.set(pickGatePass(list, this.passContainer(), number, this.direction() === 'out' ? 'GATE_OUT' : 'GATE_IN') ?? null);
      },
      error: () => {
        this.passLoading.set(false);
        this.passError.set(this.i18n.translate('GATE_EVENTS.GATE_PASS_LOAD_FAILED'));
      },
    });
  }
}
