import { Injectable, signal } from '@angular/core';
import { EquipmentRecord } from './components/equipment-master/equipment-master.models';
import type { YardEvent } from '../tasks/pages/yard-events/yard-events.component';
import { GateMasterRecord } from './components/gate-master/gate-master.models';

export type YardMapFocusRequest = { kind: 'gate'; gate: GateMasterRecord } | { kind: 'equipment'; equipment: EquipmentRecord } | { kind: 'event'; event: YardEvent };

/**
 * "View on map" from a screen outside the Yard Map (the Equipment module's Gate Master / Equipment Master, Tasks > Yard
 * Events, the Inventory map pin): the
 * request waits here while the Yard Map opens, which then shows it exactly as its own tabs do.
 */
@Injectable({ providedIn: 'root' })
export class YardMapFocus {
  private readonly request = signal<YardMapFocusRequest | null>(null);
  readonly pending = this.request.asReadonly();
  set(r: YardMapFocusRequest): void {
    this.request.set(r);
  }
  /** The waiting request, cleared so it is shown once. */
  take(): YardMapFocusRequest | null {
    const r = this.request();
    this.request.set(null);
    return r;
  }
}
