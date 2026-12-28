import { ChangeDetectionStrategy, Component, ElementRef, ViewEncapsulation, computed, inject, input } from '@angular/core';
import { AuthService } from 'core/services/auth/auth.service';
import { AdminRepository } from 'core/services/admin.repository';
import { TranslatePipe } from 'shared/pipes';
import { printElement } from 'shared/utility/print-element';
import type { GatePass } from '../../gate-passes/gate-passes.component';
import { buildPassDoc } from './gate-pass-doc';

/** The paper pass. One string, used on screen and in the print frame, so what you see is what prints. */
export const PASS_CSS = `
.gpd { box-sizing: border-box; min-width: 860px; padding: 18px 20px; background: #fff; color: #111827; font: 12px/1.4 'Segoe UI', system-ui, sans-serif; }
.gpd * { box-sizing: border-box; }
.gpd-head { display: grid; grid-template-columns: 1fr 1.6fr 130px; border: 1px solid #111827; }
.gpd-head > div { display: flex; flex-direction: column; align-items: center; justify-content: center; padding: 8px 12px; text-align: center; }
.gpd-head > div + div { border-left: 1px solid #111827; }
.gpd-logo { font-size: 17px; font-weight: 800; letter-spacing: 0.04em; }
.gpd-co { font-size: 15px; font-weight: 800; }
.gpd-title { font-size: 15px; font-weight: 800; text-decoration: underline; }
.gpd-out .gpd-title, .gpd-in-empty .gpd-title { font-size: 13px; text-decoration: none; }
.gpd-qr { display: flex; width: 104px; height: 104px; align-items: center; justify-content: center; border: 1px dashed #9ca3af; color: #6b7280; font-size: 11px; }
.gpd-head img { width: 112px; height: 112px; object-fit: contain; }
.gpd-out .gpd-head { border-width: 0 0 3px; border-bottom-style: double; }
.gpd-out .gpd-head > div + div { border-left: 0; }
.gpd-info { display: grid; grid-template-columns: 1.3fr 1fr; gap: 0 32px; margin: 12px 0; }
.gpd-info dl { margin: 0; }
.gpd-info dl > div { display: grid; grid-template-columns: 120px 12px 1fr; padding: 2px 0; }
.gpd-info dt { color: #374151; }
.gpd-info dd { margin: 0; font-weight: 700; overflow-wrap: anywhere; }
.gpd table { width: 100%; border-collapse: collapse; font-size: 11px; }
.gpd th, .gpd td { border: 1px solid #111827; padding: 5px 4px; text-align: center; vertical-align: middle; }
.gpd th { font-weight: 800; }
.gpd td.c { font-weight: 700; white-space: nowrap; }
.gpd td.r { max-width: 190px; overflow-wrap: anywhere; }
.gpd-foot { display: grid; grid-template-columns: 1fr 1fr; gap: 24px; margin-top: 18px; }
.gpd-foot p { margin: 0 0 6px; }
.gpd-foot .rt { text-align: right; font-weight: 700; }
.gpd-foot .sg { margin-top: 44px; font-weight: 400; }
.gpd-sign { display: grid; grid-template-columns: repeat(3, 1fr); gap: 40px; margin-top: 52px; text-align: center; }
.gpd-sign span { border-top: 1px solid #6b7280; padding-top: 4px; }
`;

const PASS_PRINT_CSS = PASS_CSS + '.gpd{min-width:0;padding:0}';

/** A gate pass laid out as the printed pass. */
@Component({
  selector: 'app-gate-pass-paper',
  standalone: true,
  imports: [TranslatePipe],
  encapsulation: ViewEncapsulation.None,
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  styles: [PASS_CSS],
  template: `
    @if (doc(); as d) {
      <article [class]="'gpd gpd-' + d.kind">
        <header class="gpd-head">
          <div><span class="gpd-logo">{{ d.company.name }}</span></div>
          <div>
            <span class="gpd-co">{{ d.company.name }}</span>
            @if (d.company.cin && d.kind === 'in-loaded') {<b>{{ 'GATE_PASS.CIN' | translate }}: {{ d.company.cin }}</b>}
            @if (d.company.address) {<span>{{ d.company.address }}</span>}
            <span class="gpd-title">{{ d.title }}</span>
            @if (d.subtitle) {<span class="gpd-title">{{ d.subtitle }}</span>}
          </div>
          <div>@if (d.qr) {<img [src]="d.qr" [alt]="'GATE_PASS.QR' | translate" />} @else {<span class="gpd-qr">{{ 'GATE_PASS.QR' | translate }}</span>}</div>
        </header>
        <section class="gpd-info">
          @for (side of [d.left, d.right]; track $index) {
            <dl>@for (f of side; track f.label) {<div><dt>{{ f.label | translate }}</dt><span>:</span><dd>{{ f.value || '—' }}</dd></div>}</dl>
          }
        </section>
        <table>
          <thead><tr>@for (c of d.columns; track c.key) {<th>{{ c.label | translate }}</th>}</tr></thead>
          <tbody>
            @for (r of d.rows; track $index) {
              <tr>@for (c of d.columns; track c.key) {<td [class.c]="c.key === 'container'" [class.r]="c.key === 'remarks'">{{ r[c.key] || '—' }}</td>}</tr>
            }
          </tbody>
        </table>
        @if (d.kind === 'out') {
          <div class="gpd-sign"><span>{{ 'GATE_PASS.SURVEYOR_SIGN' | translate }}</span><span>{{ 'GATE_PASS.EXECUTIVE_SIGN' | translate }}</span><span>&nbsp;</span></div>
        }
        <footer class="gpd-foot">
          <div>
            @if (d.kind === 'in-loaded') {<p><b>{{ 'GATE_PASS.BAY_NO' | translate }}:</b> {{ d.bayNo || '—' }}</p>}
            <p><b>{{ 'GATE_PASS.PREPARED_BY' | translate }}:</b> {{ d.preparedBy || '—' }}</p>
          </div>
          @if (d.kind !== 'out') {
            <div class="rt"><p>{{ 'GATE_PASS.FOR' | translate }} {{ d.company.name }}</p>@if (d.kind === 'in-empty') {<p class="sg">{{ 'GATE_PASS.SURVEYOR_NAME_SIGN' | translate }}</p>}</div>
          }
        </footer>
      </article>
    }
  `,
})
export class GatePassPaperComponent {
  private readonly auth = inject(AuthService);
  private readonly repo = inject(AdminRepository);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  public readonly pass = input.required<GatePass>();
  /** The other rows of the answer: those with the same pass no. are this pass's containers. */
  public readonly all = input<GatePass[]>([]);

  private readonly clientName = computed(() => {
    const list = this.repo.availableClients();
    const id = this.auth.selectedClientId();
    return (list.find((c) => c.id === id) ?? list[0])?.name ?? '';
  });
  public readonly doc = computed(() => buildPassDoc(this.pass(), this.all(), this.clientName()));

  public print(): void {
    const paper = this.host.nativeElement.querySelector<HTMLElement>('.gpd');
    if (paper) printElement(paper, `Gate Pass ${this.doc().number}`, PASS_PRINT_CSS, 'A4 landscape');
  }
}
