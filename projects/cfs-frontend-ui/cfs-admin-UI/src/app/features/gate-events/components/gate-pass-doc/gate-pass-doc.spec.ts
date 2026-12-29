import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { mapGatePass } from '../../gate-passes/gate-passes.component';
import { GatePassViewComponent } from '../gate-pass-view/gate-pass-view.component';
import { buildPassDoc } from './gate-pass-doc';
import { draftPass, fillPass, knownOfEvent, knownOfInventory } from './pass-known';

const IN = { id: '1', gatePassNumber: '38178', containerNumber: 'ECNU2281736', containerSize: '20', containerType: 'DV', cargoStatus: 'LOADED', cycleType: 'IMPORT', gateType: 'GATE_IN', createdAt: '2026-12-17T10:11:00' };
const doc = (raw: object, all: object[] = [], client = 'Sarveshwar Logistics') => buildPassDoc(mapGatePass(raw), all.map(mapGatePass), client);
const value = (d: ReturnType<typeof doc>, label: string) => [...d.left, ...d.right].find((f) => f.label === `GATE_PASS.${label}`)?.value;

describe('Gate pass, laid out as the paper pass', () => {
  it('Import Gate In / Loaded Container In: both containers of the pass, in the paper order; not sent = empty', () => {
    const d = doc(IN, [IN, { ...IN, id: '2', containerNumber: 'NYKU3690640' }, { ...IN, id: '3', gatePassNumber: '38179', containerNumber: 'MSKU5959483' }]);
    expect([d.kind, d.title, d.subtitle, d.company.cin]).toEqual(['in-loaded', 'Import Gate In', 'Loaded Container In', 'U63000MH2010PTC201671']);
    expect(d.rows.map((r) => [r['sr'], r['container']])).toEqual([['1', 'ECNU2281736'], ['2', 'NYKU3690640']]);
    expect([value(d, 'PASS_NO'), value(d, 'PASS_DATE'), value(d, 'VEHICLE_NO'), d.columns.length]).toEqual(['38178', '17-Dec-2026 10:11', '', 13]);
  });

  it('Gate In / Export Empty Container, and Export Loaded Out / DOCK STUFF', () => {
    const e = doc({ ...IN, cycleType: 'EXPORT', cargoStatus: 'EMPTY', bookingNo: 'MUMGD6134800', tareWeight: 3700 });
    expect([e.kind, e.title, e.subtitle, value(e, 'BOOKING_NO'), e.rows[0]['load'], e.rows[0]['tareWeight']]).toEqual(['in-empty', 'Gate In', 'Export Empty Container', 'MUMGD6134800', 'Empty', '3700']);
    const o = doc({ ...IN, cycleType: 'EXPORT', gateType: 'GATE_OUT', movementCategory: 'DOCK_STUFF', containers: [{ containerNumber: 'SKHU6345934', containerSize: '40', packages: 212 }] });
    expect([o.kind, o.title, o.subtitle, o.rows[0]['container'], o.rows[0]['packages']]).toEqual(['out', 'Export Loaded Out - Gate Pass', 'DOCK STUFF', 'SKHU6345934', '212']);
  });

  it("another client never gets Sarveshwar's letterhead; only image QR codes are shown", () => {
    expect(doc(IN, [], 'Other CFS').company).toEqual({ name: 'Other CFS', cin: '', address: '' });
    expect([doc({ ...IN, qrCode: 'javascript:alert(1)' }).qr, doc({ ...IN, qrCode: 'data:image/png;base64,AA' }).qr]).toEqual(['', 'data:image/png;base64,AA']);
  });

  it('View Gate Pass by container no. (Inventory): asks for it, shows the pass, closes with Esc', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const f = TestBed.createComponent(GatePassViewComponent);
    f.componentRef.setInput('container', 'ECNU 2281736');
    f.detectChanges();
    f.nativeElement.querySelector('[data-view-pass]').click();
    const req = TestBed.inject(HttpTestingController).expectOne((r) => r.url.endsWith('/gate-passes'));
    expect(req.request.params.get('search')).toBe('ECNU2281736');
    req.flush({ items: [IN], totalCount: 1 });
    f.detectChanges();
    expect(f.nativeElement.querySelector('.gpd-in-loaded').textContent).toContain('Import Gate In');
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    f.detectChanges();
    expect(f.nativeElement.querySelector('.gpd')).toBeNull();
  });

  it('both (Inventory): Gate In Pass / Gate Out Pass; the one not available is off and the other is shown', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const http = TestBed.inject(HttpTestingController);
    const OUT = { ...IN, id: '9', gatePassNumber: 'EXPL-1', gateType: 'GATE_OUT', cycleType: 'EXPORT' };
    const open = (items: object[], direction: 'in' | 'out') => {
      const f = TestBed.createComponent(GatePassViewComponent);
      for (const [k, v] of Object.entries({ container: 'ECNU2281736', inline: true, both: true, direction })) f.componentRef.setInput(k, v);
      f.detectChanges();
      http.expectOne((r) => r.url.endsWith('/gate-passes')).flush({ items, totalCount: items.length });
      f.detectChanges();
      const el = f.nativeElement as HTMLElement;
      const btn = (s: string) => el.querySelector<HTMLButtonElement>(`[data-pass-side=${s}]`);
      return { f, el, btn, title: () => el.querySelector('.gpd-title')?.textContent };
    };
    const two = open([IN, OUT], 'in');
    expect(two.title()).toBe('Import Gate In');
    two.btn('out')!.click();
    two.f.detectChanges();
    expect(two.title()).toBe('Export Loaded Out - Gate Pass');
    const one = open([OUT], 'in');
    expect([one.btn('in')!.disabled, one.btn('out')!.disabled, one.title()]).toEqual([true, false, 'Export Loaded Out - Gate Pass']);
    const none = open([], 'out');
    expect([none.btn('in'), none.title()]).toEqual([null, 'Gate Out Pass']);
    expect([!!none.el.querySelector('[data-pass-draft]'), none.el.querySelector('[data-pass-print]')]).toEqual([true, null]);
  });

  it('inline (Inventory > container > Gate Pass tab): loads at once and shows the pass in the page', () => {
    TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] });
    const f = TestBed.createComponent(GatePassViewComponent);
    f.componentRef.setInput('container', 'ECNU2281736');
    f.componentRef.setInput('inline', true);
    f.detectChanges();
    const http = TestBed.inject(HttpTestingController);
    http.expectOne((r) => r.url.endsWith('/gate-passes')).flush({ items: [IN], totalCount: 1 });
    f.detectChanges();
    expect(f.nativeElement.querySelector('.rp-card .gpd-in-loaded')).not.toBeNull();
    expect([f.nativeElement.querySelector('[role=dialog]'), f.nativeElement.querySelector('[data-view-pass]')]).toEqual([null, null]);
    f.componentRef.setInput('container', 'MSCU1234567');
    f.detectChanges();
    http.expectOne((r) => r.params.get('search') === 'MSCU1234567').flush({ items: [], totalCount: 0 });
    f.detectChanges();
    expect(f.nativeElement.textContent).toContain('MSCU1234567');
    expect(f.nativeElement.querySelector('.gpd td.c').textContent).toBe('MSCU1234567');
    expect([!!f.nativeElement.querySelector('[data-pass-draft]'), f.nativeElement.querySelector('[data-pass-print]')]).toEqual([true, null]);
  });

  it('known details fill what the pass does not send, never replace it; defaults and stand-ins are left out', () => {
    const row: any = { containerNo: 'ECNU2281736', sizeType: "20'", line: 'EVERGREEN', cargoType: 'Import', fullEmpty: 'Full', customerName: 'ACME', sealNo: 'S1', apiLocation: 'A-01' };
    const known = knownOfInventory(row);
    const draft = buildPassDoc(draftPass('ECNU2281736', 'in', known));
    expect([draft.title, draft.subtitle, draft.number, value(draft, 'PASS_DATE'), value(draft, 'CUSTOMER_NAME'), value(draft, 'LINE_NAME')]).toEqual(['Gate In', 'Container In', '', '', 'ACME', 'EVERGREEN']);
    expect([draft.rows[0]['size'], draft.rows[0]['type'], draft.rows[0]['seal1'], draft.rows[0]['location']]).toEqual(['20', '', 'S1', 'A-01']);
    const full = buildPassDoc(fillPass(mapGatePass({ ...IN, customerName: 'FROM PASS' }), known));
    expect([full.number, value(full, 'CUSTOMER_NAME'), value(full, 'LINE_NAME'), full.rows[0]['type']]).toEqual(['38178', 'FROM PASS', 'EVERGREEN', 'DV']);
    expect(fillPass(mapGatePass({ ...IN, containerNumber: 'NYKU3690640' }), known).raw.lineName).toBeUndefined();

    const ev: any = { truckNo: 'MH 12 AB 0000', driver: 'Driver (Unassigned)', containers: [{ containerNo: 'MSKU 595948 3', location: 'A SHEL', cargoType: 'General Cargo' }], rawVisit: { containers: [{ size: '40 FT', sealNo: '-' }] } };
    const g = buildPassDoc(draftPass('MSKU5959483', 'in', knownOfEvent(ev)));
    expect([value(g, 'VEHICLE_NO'), value(g, 'DRIVER_NAME'), g.rows[0]['container'], g.rows[0]['size'], g.rows[0]['seal1'], g.rows[0]['location'], g.rows[0]['cargoType']]).toEqual(['', '', 'MSKU5959483', '40', '', '', '']);
    expect(value(buildPassDoc(draftPass('MSKU5959483', 'in', knownOfEvent({ ...ev, truckNo: 'MH46DL2711' }))), 'VEHICLE_NO')).toBe('MH46DL2711');
  });
});
