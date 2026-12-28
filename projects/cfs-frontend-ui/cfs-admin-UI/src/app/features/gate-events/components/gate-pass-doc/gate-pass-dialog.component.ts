import { ChangeDetectionStrategy, Component, HostListener, input, output, viewChild } from '@angular/core';
import { TranslatePipe } from 'shared/pipes';
import type { GatePass } from '../../gate-passes/gate-passes.component';
import { GatePassPaperComponent } from './gate-pass-paper.component';

/** Gate pass pop-up, laid out as the printed pass, with Print. */
@Component({
  selector: 'app-gate-pass-dialog',
  standalone: true,
  imports: [TranslatePipe, GatePassPaperComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="fixed inset-0 z-[2100] flex items-center justify-center whitespace-normal bg-slate-950/50 p-4 text-left font-normal" (click)="$event.stopPropagation(); closed.emit()" role="presentation">
      <div class="flex max-h-full w-full max-w-5xl flex-col rounded-[14px] bg-white p-4 shadow-xl dark:bg-[#111a2e]" role="dialog" aria-modal="true" [attr.aria-label]="'SHELL.TAB_GATE_PASS' | translate" (click)="$event.stopPropagation()">
        <div class="mb-3 flex items-center justify-between gap-3">
          <h3 class="text-base font-black text-[#0f2851] dark:text-white">{{ 'SHELL.TAB_GATE_PASS' | translate }} · <span class="font-mono">{{ container() }}</span></h3>
          <!-- Gate In Pass / Gate Out Pass -->
          <div class="mr-auto"><ng-content /></div>
          <div class="flex items-center gap-2">
            @if (!draft() && paper(); as sheet) {
              <button type="button" data-pass-print (click)="sheet.print()" class="flex h-8 cursor-pointer items-center gap-1.5 rounded-lg bg-brand px-3 text-xs font-bold text-white hover:bg-brand-dark">
                <span class="material-icons-outlined text-base">print</span>{{ 'GATE_PASS.PRINT_PASS' | translate }}</button>
            }
            <button type="button" (click)="closed.emit()" [title]="'COMMON.CLOSE' | translate" [attr.aria-label]="'COMMON.CLOSE' | translate"
              class="flex h-8 w-8 cursor-pointer items-center justify-center rounded-lg border border-slate-200 text-slate-600 hover:border-brand hover:text-brand dark:border-slate-700 dark:text-slate-300">
              <span class="material-icons text-base">close</span></button>
          </div>
        </div>
        <div class="min-h-0 overflow-auto rounded-lg">
          @if (loading()) {
            <p class="py-8 text-center text-sm text-slate-500">{{ 'GATE_EVENTS.LOADING_GATE_PASS' | translate }}</p>
          } @else if (error()) {
            <p class="py-8 text-center text-sm text-rose-600">{{ error() }}</p>
          } @else if (pass(); as p) {
            @if (draft()) {<p class="mb-3 rounded-lg bg-amber-50 px-3 py-2 text-xs font-semibold text-amber-800 dark:bg-amber-900/30 dark:text-amber-200" data-pass-draft>{{ 'GATE_PASS.DRAFT_NOTE' | translate }}</p>}
            <app-gate-pass-paper [pass]="p" [all]="all()" />
          } @else {
            <p class="py-8 text-center text-sm text-slate-500">{{ 'GATE_EVENTS.NO_GATE_PASS_FOUND' | translate: { no: container() } }}</p>
          }
        </div>
      </div>
    </div>
  `,
})
export class GatePassDialogComponent {
  public readonly container = input('');
  public readonly pass = input<GatePass | null>(null);
  /** The other rows of the answer: those with the same pass no. are this pass's containers. */
  public readonly all = input<GatePass[]>([]);
  /** No gate pass yet: only the known details are shown; no Print. */
  public readonly draft = input(false);
  public readonly loading = input(false);
  public readonly error = input('');
  public readonly closed = output<void>();

  public readonly paper = viewChild(GatePassPaperComponent);

  @HostListener('document:keydown.escape')
  public onEsc(): void {
    this.closed.emit();
  }
}
