import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { InventoryApiService } from 'shared/services/inventory-api.service';
import { DateRangePickerComponent } from 'shared/components/molecules/date-picker/date-range-picker.component';
import {
  HIGH_RISK_CATEGORIES,
  HighRiskCategory,
  HighRiskContainer,
  HighRiskContainersService,
  highRiskApiError,
  isValidEmail,
} from '../high-risk-containers.service';

const fmtWhen = (iso: string): string => {
  const t = Date.parse(iso || '');
  if (!t || Number.isNaN(t)) return '—';
  return new Date(t).toLocaleString('en-GB', {
    day: '2-digit', month: 'short', year: 'numeric', hour: '2-digit', minute: '2-digit', hour12: true,
  });
};

/** Simple, compact Add / Edit High Risk container modal (used from Inventory list and High Risk tab). */
@Component({
  selector: 'app-high-risk-modal',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (open()) {
      <div class="fixed inset-0 z-[70] flex items-center justify-center bg-slate-900/45 p-4" (click)="closed.emit()">
        <div class="w-full max-w-md rounded-2xl border border-slate-200 bg-white shadow-2xl dark:border-slate-700 dark:bg-[#111a2e]"
          role="dialog" aria-modal="true" (click)="$event.stopPropagation()">
          <div class="flex items-center justify-between border-b border-slate-100 px-5 py-3 dark:border-slate-800">
            <h3 class="text-sm font-black text-[#0f2851] dark:text-white">
              {{ existing() ? 'Edit High Risk Container' : 'Add High Risk Container' }}
            </h3>
            <button type="button" (click)="closed.emit()" class="cursor-pointer rounded-lg p-1 text-slate-400 hover:bg-slate-100 dark:hover:bg-slate-800" aria-label="Close">
              <span class="material-icons text-lg">close</span>
            </button>
          </div>

          <form class="flex flex-col gap-3 p-4" (submit)="$event.preventDefault(); submit()">
            <input type="text" data-hr-container [ngModel]="containerNo()" (ngModelChange)="containerNo.set($event)"
              name="containerNo" [readOnly]="lockContainer()" placeholder="Container No. * (e.g. MSCU1234567)"
              aria-label="Container No."
              class="h-10 rounded-xl border border-slate-200 bg-white px-3 font-mono text-xs font-bold uppercase outline-none focus:border-rose-500 focus:ring-2 focus:ring-rose-500/20 dark:border-slate-700 dark:bg-slate-800 dark:text-white"
              [class.bg-slate-50]="lockContainer()" />

            <div class="grid grid-cols-2 gap-2.5">
              <select [ngModel]="category()" (ngModelChange)="category.set($event)" name="category" aria-label="Category"
                class="h-10 rounded-xl border border-slate-200 bg-white px-2.5 text-xs font-semibold outline-none focus:border-rose-500 focus:ring-2 focus:ring-rose-500/20 dark:border-slate-700 dark:bg-slate-800 dark:text-white">
                @for (cat of categories; track cat) {
                  <option [value]="cat">{{ cat }}</option>
                }
              </select>
              <input type="text" [ngModel]="subject()" (ngModelChange)="subject.set($event)" name="subject"
                [placeholder]="category() === 'Specific Customer' ? 'Customer name' : 'Material / customer'"
                aria-label="Material or customer"
                class="h-10 rounded-xl border border-slate-200 bg-white px-3 text-xs font-medium outline-none focus:border-rose-500 focus:ring-2 focus:ring-rose-500/20 dark:border-slate-700 dark:bg-slate-800 dark:text-white" />
            </div>

            <div class="flex flex-col gap-1.5">
              @if (emails().length) {
                <div class="flex flex-wrap gap-1.5" data-hr-chips>
                  @for (m of emails(); track m) {
                    <span class="inline-flex items-center gap-1 rounded-full bg-rose-50 px-2.5 py-0.5 text-xs font-bold text-rose-700 dark:bg-rose-950/60 dark:text-rose-300">
                      {{ m }}
                      <button type="button" (click)="removeEmail(m)" class="flex cursor-pointer rounded-full hover:bg-rose-200/60" [attr.aria-label]="'Remove ' + m">
                        <span class="material-icons text-[14px]">close</span>
                      </button>
                    </span>
                  }
                </div>
              }
              <div class="flex items-center gap-2">
                <input #mailEl type="email" data-hr-mail [ngModel]="newEmail()" (ngModelChange)="newEmail.set($event); error.set('')"
                  name="newEmail" (keydown.enter)="$event.preventDefault(); addEmail(mailEl)"
                  [placeholder]="emails().length ? 'Add another alert email…' : 'Alert email * (press Enter or +)'"
                  aria-label="Alert email" autocomplete="off"
                  class="h-10 flex-1 rounded-xl border border-slate-200 bg-white px-3 text-xs font-medium outline-none focus:border-rose-500 focus:ring-2 focus:ring-rose-500/20 dark:border-slate-700 dark:bg-slate-800 dark:text-white" />
                <button type="button" data-hr-add-mail (click)="addEmail(mailEl)" title="Add email" aria-label="Add email"
                  class="flex h-10 w-10 shrink-0 cursor-pointer items-center justify-center rounded-xl border border-rose-500 bg-rose-50 text-rose-600 hover:bg-rose-600 hover:text-white dark:bg-rose-950/50 dark:text-rose-300">
                  <span class="material-icons text-lg">add</span>
                </button>
              </div>
            </div>

            <input type="text" [ngModel]="notes()" (ngModelChange)="notes.set($event)" name="notes"
              placeholder="Notes (optional)" aria-label="Notes"
              class="h-10 rounded-xl border border-slate-200 bg-white px-3 text-xs font-medium outline-none focus:border-rose-500 focus:ring-2 focus:ring-rose-500/20 dark:border-slate-700 dark:bg-slate-800 dark:text-white" />

            @if (error()) {
              <p role="alert" class="text-xs font-bold text-rose-600">{{ error() }}</p>
            }

            <div class="flex items-center justify-end gap-2 pt-1">
              <button type="button" (click)="closed.emit()" [disabled]="saving()" class="h-9 cursor-pointer rounded-xl border border-slate-200 px-4 text-xs font-bold text-slate-600 hover:bg-slate-50 disabled:opacity-50 dark:border-slate-700 dark:text-slate-300">
                Cancel
              </button>
              <button type="submit" data-hr-save [disabled]="saving()" class="h-9 cursor-pointer rounded-xl bg-rose-600 px-5 text-xs font-bold text-white hover:bg-rose-700 disabled:opacity-60">
                {{ saving() ? 'Saving…' : existing() ? 'Save' : 'Add' }}
              </button>
            </div>
          </form>
        </div>
      </div>
    }
  `,
})
export class HighRiskModalComponent {
  private readonly hr = inject(HighRiskContainersService);
  readonly categories = HIGH_RISK_CATEGORIES;

  public readonly open = input(false);
  public readonly initialContainerNo = input('');
  public readonly lockContainer = input(false);
  public readonly closed = output<void>();
  public readonly saved = output<HighRiskContainer>();

  public readonly containerNo = signal('');
  public readonly category = signal<HighRiskCategory>('Expensive Material');
  public readonly subject = signal('');
  public readonly emails = signal<string[]>([]);
  public readonly newEmail = signal('');
  public readonly notes = signal('');
  public readonly error = signal('');
  public readonly saving = signal(false);

  public readonly existing = computed(() => {
    const no = this.containerNo().trim().toUpperCase();
    return no ? this.hr.get(no) : undefined;
  });

  constructor() {
    effect(() => {
      const isOpen = this.open();
      const no = this.initialContainerNo().trim().toUpperCase();
      if (!isOpen) return;
      untracked(() => {
        const found = no ? this.hr.get(no) : undefined;
        this.containerNo.set(found?.containerNo ?? no);
        this.category.set(found?.category ?? 'Expensive Material');
        this.subject.set(found?.subject ?? '');
        this.emails.set(found ? [...found.emails] : []);
        this.newEmail.set('');
        this.notes.set(found?.notes ?? '');
        this.error.set('');
        this.saving.set(false);
      });
    });
  }

  public addEmail(input?: HTMLInputElement): void {
    const raw = this.newEmail().trim();
    if (!raw) {
      input?.focus();
      return;
    }
    const parts = raw.split(/[,;]/).map((x) => x.trim()).filter(Boolean);
    const bad = parts.find((x) => !isValidEmail(x));
    if (bad) {
      this.error.set(`"${bad}" is not a valid email address.`);
      return;
    }
    const next = [...this.emails()];
    for (const p of parts) {
      if (!next.some((x) => x.toLowerCase() === p.toLowerCase())) next.push(p);
    }
    this.emails.set(next);
    this.newEmail.set('');
    this.error.set('');
    input?.focus();
  }

  public removeEmail(email: string): void {
    this.emails.update((l) => l.filter((x) => x !== email));
  }

  public submit(): void {
    const no = this.containerNo().trim().toUpperCase();
    if (!no) return this.error.set('Enter a container number.');
    if (this.newEmail().trim()) {
      this.addEmail();
      if (this.error()) return;
    }
    if (!this.emails().length) {
      return this.error.set('Add at least one alert recipient email.');
    }
    if (this.saving()) return;
    this.saving.set(true);
    this.error.set('');
    this.hr
      .save({
        containerNo: no,
        category: this.category(),
        subject: this.subject(),
        emails: this.emails(),
        notes: this.notes(),
      })
      .subscribe({
        next: (record) => {
          this.saving.set(false);
          this.saved.emit(record);
          this.closed.emit();
        },
        error: (err) => {
          this.saving.set(false);
          this.error.set(highRiskApiError(err));
        },
      });
  }
}

interface AuditTrailLine {
  at: string;
  action: string;
  text: string;
  by: string;
}

/** Inventory > High Risk Containers tab: clean table, simple add modal, and movement/flag logs drawer. */
@Component({
  selector: 'app-high-risk-containers',
  standalone: true,
  imports: [FormsModule, RouterLink, DateRangePickerComponent, HighRiskModalComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="flex flex-col gap-4">
      @if (toast()) {
        <div role="status" class="fixed bottom-5 right-5 z-50 flex items-center gap-2 rounded-xl bg-slate-900/95 px-4 py-2.5 text-xs font-semibold text-white shadow-2xl">
          <span class="material-icons text-base text-emerald-400">check_circle</span>
          <span>{{ toast() }}</span>
        </div>
      }

      <!-- Title row -->
      <div class="flex flex-wrap items-center justify-between gap-2">
        <h1 class="text-[28px] md:text-3xl font-black leading-tight tracking-tight text-[#0f2851] dark:text-white">
          High Risk Containers
        </h1>
        <button type="button" data-hr-open-add (click)="openAdd()"
          class="flex h-9 cursor-pointer items-center gap-1.5 rounded-xl bg-rose-600 px-4 text-xs font-bold text-white shadow-sm hover:bg-rose-700 active:scale-95">
          <span class="material-icons text-base">add</span>
          <span>Add High Risk</span>
        </button>
      </div>

      <!-- Table Card (no overflow-hidden so the date-range calendar popup is never clipped) -->
      <section class="rp-card !p-0">
        <div class="flex flex-wrap items-center justify-between gap-2 border-b border-slate-100 px-4 py-3 dark:border-slate-800">
          <input type="search" data-hr-search [ngModel]="q()" (ngModelChange)="q.set($event)"
            placeholder="Search container, material, customer or email…"
            class="rp-input w-72 max-w-full" aria-label="Search high risk containers" />
          <div class="flex items-center gap-2">
            <button type="button" data-hr-filter-toggle (click)="toggleFilters()"
              class="rp-btn" [class.primary]="filtersOpen() || activeFilterCount() > 0">
              <span class="material-icons-outlined !text-base">filter_list</span>
              <span>Filters</span>
              @if (activeFilterCount() > 0) {
                <span class="rounded-full bg-white/25 px-1.5 py-0 text-[10px] font-extrabold">{{ activeFilterCount() }}</span>
              }
            </button>
          </div>
        </div>

        @if (filtersOpen()) {
          <div class="border-b border-slate-100 bg-slate-50/70 px-4 py-3.5 dark:border-slate-800 dark:bg-slate-900/40" data-hr-filters>
            <div class="grid grid-cols-1 gap-3 md:grid-cols-3">
              <label class="flex flex-col gap-1 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                Category
                <select class="rp-select w-full bg-white dark:bg-slate-800" data-hr-filter-category [ngModel]="draftCategory()" (ngModelChange)="draftCategory.set($event)">
                  <option value="">All Categories</option>
                  @for (cat of categories; track cat) {
                    <option [value]="cat">{{ cat }}</option>
                  }
                </select>
              </label>
              <label class="flex flex-col gap-1 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                Container No.
                <input type="text" data-hr-filter-container class="rp-input w-full bg-white font-mono uppercase dark:bg-slate-800"
                  [ngModel]="draftContainer()" (ngModelChange)="draftContainer.set($event)" (keydown.enter)="applyFilters()" placeholder="e.g. MSCU1234567" />
              </label>
              <div class="flex flex-col gap-1 text-[11px] font-bold uppercase tracking-wider text-slate-500">
                <span>Date Range</span>
                <app-date-range-picker [from]="draftFrom()" [to]="draftTo()" (fromChange)="draftFrom.set($event)" (toChange)="draftTo.set($event)" />
              </div>
            </div>
            <div class="mt-3 flex items-center justify-end gap-2">
              <button type="button" data-hr-filter-reset class="h-9 cursor-pointer rounded-xl border border-slate-200 bg-white px-4 text-xs font-semibold text-slate-600 hover:bg-slate-50 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200" (click)="resetFilters()">Reset</button>
              <button type="button" data-hr-filter-apply class="h-9 cursor-pointer rounded-xl bg-brand px-4 text-xs font-bold text-white hover:bg-brand-dark" (click)="applyFilters()">Apply</button>
            </div>
          </div>
        }

        @if (activeFilterCount() > 0) {
          <div class="flex flex-wrap items-center gap-1.5 border-b border-slate-100 px-4 py-2 text-xs dark:border-slate-800" data-hr-active-filters>
            @if (categoryFilter()) {
              <span class="inline-flex items-center gap-1 rounded-full bg-blue-50 px-2.5 py-0.5 font-bold text-blue-700 dark:bg-blue-950/60 dark:text-blue-300">
                Category: {{ categoryFilter() }}
                <button type="button" class="cursor-pointer" (click)="clearOne('category')" aria-label="Clear category">✕</button>
              </span>
            }
            @if (containerFilter().trim()) {
              <span class="inline-flex items-center gap-1 rounded-full bg-blue-50 px-2.5 py-0.5 font-bold text-blue-700 dark:bg-blue-950/60 dark:text-blue-300">
                Container: {{ containerFilter().trim().toUpperCase() }}
                <button type="button" class="cursor-pointer" (click)="clearOne('container')" aria-label="Clear container">✕</button>
              </span>
            }
            @if (dateFrom() || dateTo()) {
              <span class="inline-flex items-center gap-1 rounded-full bg-blue-50 px-2.5 py-0.5 font-bold text-blue-700 dark:bg-blue-950/60 dark:text-blue-300">
                Date: {{ dateFrom() || '…' }} – {{ dateTo() || '…' }}
                <button type="button" class="cursor-pointer" (click)="clearOne('date')" aria-label="Clear date range">✕</button>
              </span>
            }
            <button type="button" class="ml-auto cursor-pointer text-[11px] font-bold text-slate-500 hover:text-rose-600" (click)="resetFilters()">Clear all</button>
          </div>
        }

        <div class="rp-table-wrap">
          <table class="rp-table">
            <thead>
              <tr>
                <th>Container No.</th>
                <th>Category</th>
                <th>Material / Customer</th>
                <th>Alert Emails</th>
                <th>Added By</th>
                <th>Updated</th>
                <th class="ctr">Actions</th>
              </tr>
            </thead>
            <tbody>
              @for (item of filtered(); track item.id) {
                <tr data-hr-row (click)="openHistory(item)" class="cursor-pointer transition-colors hover:bg-slate-50/80 dark:hover:bg-slate-800/40">
                  <td>
                    <span class="inline-flex items-center gap-1.5">
                      <span class="inline-flex h-5 w-5 shrink-0 items-center justify-center rounded-full bg-rose-600 text-[11px] font-black text-white" title="High Risk Container">!</span>
                      <span class="font-mono text-xs font-bold text-[#0f2851] dark:text-white">{{ item.containerNo }}</span>
                    </span>
                    @if (item.notes) {
                      <div class="mt-0.5 max-w-[220px] truncate pl-6 text-[11px] text-slate-500" [title]="item.notes">{{ item.notes }}</div>
                    }
                  </td>
                  <td>
                    <span class="inline-flex items-center rounded-full px-2 py-0.5 text-[11px] font-bold"
                      [class]="item.category === 'Expensive Material' ? 'bg-amber-50 text-amber-700 dark:bg-amber-950/60 dark:text-amber-300' : item.category === 'Specific Customer' ? 'bg-blue-50 text-blue-700 dark:bg-blue-950/60 dark:text-blue-300' : 'bg-rose-50 text-rose-700 dark:bg-rose-950/60 dark:text-rose-300'">
                      {{ item.category }}
                    </span>
                  </td>
                  <td class="font-semibold text-slate-700 dark:text-slate-200">{{ item.subject || '—' }}</td>
                  <td>
                    <div class="flex flex-wrap gap-1">
                      @for (m of item.emails; track m) {
                        <span class="rounded-md bg-slate-100 px-2 py-0.5 text-[11px] font-semibold text-slate-700 dark:bg-slate-800 dark:text-slate-300">{{ m }}</span>
                      }
                    </div>
                  </td>
                  <td class="text-xs text-slate-600 dark:text-slate-300">{{ item.createdBy }}</td>
                  <td class="whitespace-nowrap text-xs text-slate-500">{{ fmt(item.updatedAt) }}</td>
                  <td class="ctr whitespace-nowrap" (click)="$event.stopPropagation()">
                    <button type="button" class="rp-icon-btn" data-hr-history (click)="openHistory(item)" title="View history & logs" aria-label="View history">
                      <span class="material-icons-outlined">history</span>
                    </button>
                    <button type="button" class="rp-icon-btn" (click)="openEdit(item)" title="Edit" aria-label="Edit">
                      <span class="material-icons-outlined">edit</span>
                    </button>
                    <button type="button" class="rp-icon-btn danger" (click)="remove(item)" title="Remove from High Risk" aria-label="Remove">
                      <span class="material-icons-outlined">delete</span>
                    </button>
                  </td>
                </tr>
              } @empty {
                <tr>
                  <td colspan="7" class="ctr py-12 text-xs text-slate-500 dark:text-slate-400">
                    No high risk containers added yet. Click <b>Add High Risk</b> or mark one from the Containers tab.
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </section>

      <!-- History / Movement Logs Drawer (pinned below top header, with full header & footer actions) -->
      @if (historyItem(); as item) {
        <div class="fixed inset-x-0 bottom-0 top-16 z-[60] flex justify-end bg-slate-900/35" (click)="historyItem.set(null)">
          <aside class="flex h-full w-full max-w-md flex-col border-l border-slate-200 bg-white shadow-2xl dark:border-slate-700 dark:bg-[#111a2e]" (click)="$event.stopPropagation()" data-hr-drawer>
            <!-- Pinned Drawer Header -->
            <div class="flex shrink-0 items-start justify-between gap-3 border-b border-slate-100 px-5 py-3.5 dark:border-slate-800">
              <div class="min-w-0">
                <h3 class="flex items-center gap-2 font-mono text-base font-black text-[#0f2851] dark:text-white">
                  <span class="inline-flex h-5 w-5 shrink-0 items-center justify-center rounded-full bg-rose-600 text-[11px] font-black text-white">!</span>
                  <span>{{ item.containerNo }}</span>
                </h3>
                <p class="mt-0.5 text-xs text-slate-500">{{ item.category }}{{ item.subject ? ' · ' + item.subject : '' }}</p>
              </div>
              <button type="button" (click)="historyItem.set(null)" class="cursor-pointer rounded-lg p-1 text-slate-400 hover:bg-slate-100 dark:hover:bg-slate-800" aria-label="Close history">
                <span class="material-icons">close</span>
              </button>
            </div>

            <!-- Scrollable Drawer Body -->
            <div class="flex-1 min-h-0 overflow-y-auto p-5 flex flex-col gap-5">
              <div>
                <h4 class="mb-2 text-[11px] font-extrabold uppercase tracking-wider text-slate-400">Alert Email Recipients</h4>
                <div class="flex flex-wrap gap-1.5">
                  @for (m of item.emails; track m) {
                    <span class="rounded-full bg-rose-50 px-2.5 py-1 text-xs font-bold text-rose-700 dark:bg-rose-950/60 dark:text-rose-300">{{ m }}</span>
                  }
                </div>
              </div>

              @if (item.notes) {
                <div>
                  <h4 class="mb-1 text-[11px] font-extrabold uppercase tracking-wider text-slate-400">Notes</h4>
                  <p class="text-xs text-slate-600 dark:text-slate-300">{{ item.notes }}</p>
                </div>
              }

              <div>
                <h4 class="mb-2 text-[11px] font-extrabold uppercase tracking-wider text-slate-400">High Risk Change Logs</h4>
                <ul class="flex flex-col gap-2">
                  @for (l of item.logs; track l.id) {
                    <li class="rounded-xl border border-slate-100 bg-slate-50/70 p-3 text-xs dark:border-slate-800 dark:bg-slate-800/50">
                      <div class="flex items-center justify-between gap-2">
                        <b class="text-slate-800 dark:text-white">{{ l.action }}</b>
                        <span class="text-[10.5px] text-slate-400">{{ fmt(l.at) }}</span>
                      </div>
                      <p class="mt-0.5 text-slate-600 dark:text-slate-300">{{ l.details }}</p>
                      <p class="mt-0.5 text-[10.5px] text-slate-400">By {{ l.by }}</p>
                    </li>
                  }
                </ul>
              </div>

              <div>
                <h4 class="mb-2 text-[11px] font-extrabold uppercase tracking-wider text-slate-400">Container Movement & Event Logs</h4>
                @if (auditLoading()) {
                  <p class="text-xs text-slate-400">Loading movement logs…</p>
                } @else {
                  <ul class="flex flex-col gap-2">
                    @for (a of auditTrail(); track $index) {
                      <li class="rounded-xl border border-slate-100 p-3 text-xs dark:border-slate-800">
                        <div class="flex items-center justify-between gap-2">
                          <b class="text-slate-800 dark:text-white">{{ a.action }}</b>
                          <span class="text-[10.5px] text-slate-400">{{ a.at }}</span>
                        </div>
                        <p class="mt-0.5 text-slate-600 dark:text-slate-300">{{ a.text }}</p>
                        <p class="mt-0.5 text-[10.5px] text-slate-400">{{ a.by }}</p>
                      </li>
                    } @empty {
                      <p class="text-xs text-slate-400">No movement or event logs returned for this container yet.</p>
                    }
                  </ul>
                }
              </div>
            </div>

            <!-- Pinned Drawer Footer with all options -->
            <div class="flex shrink-0 flex-wrap items-center gap-2 border-t border-slate-100 bg-slate-50/60 px-5 py-3 dark:border-slate-800 dark:bg-slate-900/40" data-hr-drawer-footer>
              <a [routerLink]="['/inventory/container', item.containerNo]" data-hr-inventory-link (click)="historyItem.set(null)"
                class="inline-flex h-8 items-center gap-1 rounded-lg border border-blue-200 bg-blue-50 px-3 text-xs font-bold text-blue-700 hover:bg-blue-100 dark:border-blue-900 dark:bg-blue-950/50 dark:text-blue-300">
                <span class="material-icons-outlined !text-sm">open_in_new</span>
                <span>Inventory</span>
              </a>
              <button type="button" (click)="openEdit(item)"
                class="inline-flex h-8 cursor-pointer items-center gap-1 rounded-lg border border-slate-200 bg-white px-3 text-xs font-bold text-slate-700 hover:bg-slate-50 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-200">
                <span class="material-icons-outlined !text-sm">edit</span>
                <span>Edit</span>
              </button>
              <button type="button" (click)="remove(item)"
                class="inline-flex h-8 cursor-pointer items-center gap-1 rounded-lg border border-rose-200 bg-white px-3 text-xs font-bold text-rose-600 hover:bg-rose-50 dark:border-rose-900 dark:bg-slate-800 dark:text-rose-400">
                <span class="material-icons-outlined !text-sm">delete</span>
                <span>Remove</span>
              </button>
              <button type="button" (click)="historyItem.set(null)"
                class="ml-auto inline-flex h-8 cursor-pointer items-center rounded-lg border border-slate-200 bg-white px-3 text-xs font-bold text-slate-600 hover:bg-slate-50 dark:border-slate-700 dark:bg-slate-800 dark:text-slate-300">
                Close
              </button>
            </div>
          </aside>
        </div>
      }

      <app-high-risk-modal
        [open]="modalOpen()"
        [initialContainerNo]="modalContainer()"
        [lockContainer]="modalLock()"
        (closed)="modalOpen.set(false)"
        (saved)="onSaved($event)" />
    </div>
  `,
})
export class HighRiskContainersComponent {
  public readonly hr = inject(HighRiskContainersService);
  private readonly inventoryApi = inject(InventoryApiService);
  readonly categories = HIGH_RISK_CATEGORIES;
  readonly fmt = fmtWhen;

  public readonly q = signal('');
  public readonly filtersOpen = signal(false);
  public readonly categoryFilter = signal('');
  public readonly containerFilter = signal('');
  public readonly dateFrom = signal('');
  public readonly dateTo = signal('');
  // Draft values (Gate Events style: applied only when clicking Apply or pressing Enter)
  public readonly draftCategory = signal('');
  public readonly draftContainer = signal('');
  public readonly draftFrom = signal('');
  public readonly draftTo = signal('');
  public readonly activeFilterCount = computed(() =>
    [this.categoryFilter(), this.containerFilter().trim(), this.dateFrom() || this.dateTo()].filter(Boolean).length,
  );
  public readonly modalOpen = signal(false);
  public readonly modalContainer = signal('');
  public readonly modalLock = signal(false);
  public readonly historyItem = signal<HighRiskContainer | null>(null);
  public readonly auditLoading = signal(false);
  public readonly auditTrail = signal<AuditTrailLine[]>([]);
  public readonly toast = signal('');

  constructor() {
    this.hr.load().subscribe({ error: () => undefined });
  }

  public readonly filtered = computed(() => {
    const q = this.q().trim().toLowerCase();
    const cat = this.categoryFilter();
    const containerQ = this.containerFilter().trim().toUpperCase().replace(/\s+/g, '');
    const fromMs = this.dateFrom() ? new Date(`${this.dateFrom()}T00:00:00`).getTime() : null;
    const toMs = this.dateTo() ? new Date(`${this.dateTo()}T23:59:59.999`).getTime() : null;
    return this.hr.items().filter((item) => {
      if (cat && item.category !== cat) return false;
      if (containerQ && !item.containerNo.toUpperCase().replace(/\s+/g, '').includes(containerQ)) return false;
      const itemMs = Date.parse(item.createdAt || item.updatedAt || '');
      if (fromMs !== null && !Number.isNaN(fromMs) && (Number.isNaN(itemMs) || itemMs < fromMs)) return false;
      if (toMs !== null && !Number.isNaN(toMs) && (Number.isNaN(itemMs) || itemMs > toMs)) return false;
      if (!q) return true;
      return [item.containerNo, item.category, item.subject, item.notes, ...item.emails]
        .join(' ')
        .toLowerCase()
        .includes(q);
    });
  });

  public toggleFilters(): void {
    const next = !this.filtersOpen();
    if (next) {
      this.draftCategory.set(this.categoryFilter());
      this.draftContainer.set(this.containerFilter());
      this.draftFrom.set(this.dateFrom());
      this.draftTo.set(this.dateTo());
    }
    this.filtersOpen.set(next);
  }

  public applyFilters(): void {
    this.categoryFilter.set(this.draftCategory());
    this.containerFilter.set(this.draftContainer());
    this.dateFrom.set(this.draftFrom());
    this.dateTo.set(this.draftTo());
    this.filtersOpen.set(false);
  }

  public clearOne(kind: 'category' | 'container' | 'date'): void {
    if (kind === 'category') { this.categoryFilter.set(''); this.draftCategory.set(''); }
    if (kind === 'container') { this.containerFilter.set(''); this.draftContainer.set(''); }
    if (kind === 'date') { this.dateFrom.set(''); this.dateTo.set(''); this.draftFrom.set(''); this.draftTo.set(''); }
  }

  public resetFilters(): void {
    this.categoryFilter.set('');
    this.containerFilter.set('');
    this.dateFrom.set('');
    this.dateTo.set('');
    this.draftCategory.set('');
    this.draftContainer.set('');
    this.draftFrom.set('');
    this.draftTo.set('');
    this.q.set('');
    this.filtersOpen.set(false);
  }

  public openAdd(): void {
    this.modalContainer.set('');
    this.modalLock.set(false);
    this.modalOpen.set(true);
  }

  public openEdit(item: HighRiskContainer): void {
    this.modalContainer.set(item.containerNo);
    this.modalLock.set(true);
    this.modalOpen.set(true);
  }

  public remove(item: HighRiskContainer): void {
    if (!confirm(`Remove ${item.containerNo} from High Risk Containers?`)) return;
    this.hr.remove(item.containerNo).subscribe({
      next: () => {
        if (this.historyItem()?.id === item.id || this.historyItem()?.containerNo === item.containerNo) {
          this.historyItem.set(null);
        }
        this.say(`${item.containerNo} removed from High Risk Containers.`);
      },
      error: (err) => this.say(highRiskApiError(err)),
    });
  }

  public openHistory(item: HighRiskContainer): void {
    this.historyItem.set(item);
    this.auditTrail.set([]);
    this.auditLoading.set(true);
    this.hr.fetchOne(item.containerNo).subscribe({
      next: (full) => {
        if (this.historyItem()?.containerNo === item.containerNo) {
          this.historyItem.set(full);
        }
      },
      error: () => undefined,
    });
    this.inventoryApi.audit(item.containerNo).subscribe({
      next: (r: any) => {
        const items: any[] = Array.isArray(r) ? r : (r?.items ?? r?.Items ?? []);
        this.auditTrail.set(
          items.map((a) => ({
            at: fmtWhen(String(a?.at ?? a?.timestamp ?? '')),
            action: String(a?.action ?? '').replace(/_/g, ' ').replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase().replace(/\b\w/g, (c) => c.toUpperCase()) || 'Event',
            text: String(a?.text ?? a?.detail ?? a?.details ?? '—'),
            by: String(a?.actor ?? a?.performedBy ?? 'System'),
          })),
        );
        this.auditLoading.set(false);
      },
      error: () => {
        this.auditTrail.set([]);
        this.auditLoading.set(false);
      },
    });
  }

  public onSaved(record: HighRiskContainer): void {
    if (this.historyItem()?.containerNo === record.containerNo) {
      this.historyItem.set(record);
    }
    this.say(`${record.containerNo} saved to High Risk Containers.`);
  }

  public say(msg: string): void {
    this.toast.set(msg);
    setTimeout(() => this.toast.set(''), 2800);
  }
}
