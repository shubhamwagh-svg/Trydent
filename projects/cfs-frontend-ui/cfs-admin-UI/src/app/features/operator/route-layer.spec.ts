import { TestBed } from '@angular/core/testing';
import { signal } from '@angular/core';
import { of } from 'rxjs';
import * as L from 'leaflet';
import { describe, expect, it } from 'vitest';
import { YardMapService } from 'app/features/yard-map/yard-map.service';
import { CFS_GPS_SLOTS } from 'app/features/yard-map/yard-map-data';
import { RouteLayerComponent } from './route-layer.component';

const slots = CFS_GPS_SLOTS.map((g) => ({ id: g.id, code: g.code, block: g.block, bay: g.bay, row: g.row, zone: g.block === 'F' ? 'truck-parking' : '', lat: g.center.lat, lng: g.center.lng, polygonPoints: g.polygon }));

function setup(source: string, dest: string, stage = 0, yard = slots) {
  TestBed.configureTestingModule({ providers: [{ provide: YardMapService, useValue: { slots: signal(yard), gates: signal([]), loadGates: () => of([]) } }] });
  const div = document.createElement('div');
  Object.defineProperty(div, 'clientWidth', { value: 900 });
  Object.defineProperty(div, 'clientHeight', { value: 600 });
  document.body.appendChild(div);
  const map = L.map(div, { center: [18.9031, 73.0466], zoom: 19, zoomControl: false });
  const fixture = TestBed.createComponent(RouteLayerComponent);
  fixture.componentRef.setInput('yard', { map });
  fixture.componentRef.setInput('source', source);
  fixture.componentRef.setInput('dest', dest);
  fixture.componentRef.setInput('stage', stage);
  const layers = () => { const l: L.Layer[] = []; map.eachLayer((x) => l.push(x)); return l; };
  return { fixture, map, layers };
}
const flush = async (f: ReturnType<typeof setup>['fixture']) => { for (let i = 0; i < 6; i++) { f.detectChanges(); await new Promise((r) => setTimeout(r, 20)); } };

describe('route layer on a real Leaflet map', () => {
  it('draws Pickup and Destination pins and a route for a real slot pair', async () => {
    const { fixture, map, layers } = setup('B-25-F', 'C-3-H', 2);
    await flush(fixture);
    const html = layers().map((l) => ((l as L.Marker).options?.icon as L.DivIcon | undefined)?.options?.html ?? '').join('');
    expect(html).toContain('Pickup');
    expect(html).toContain('B-25-F');
    expect(html).toContain('Destination');
    expect(html).toContain('C-3-H');
    expect(layers().filter((l) => l instanceof L.Polyline).length).toBeGreaterThanOrEqual(3);
    expect(fixture.nativeElement.textContent).toBe('');
    map.remove();
  });

  it('labels the slot squares once zoomed in, and highlights the two task slots', async () => {
    const { fixture, map, layers } = setup('B-25-F', 'C-3-H');
    await flush(fixture);
    map.setView([18.90276, 73.04706], 21, { animate: false });
    await flush(fixture);
    const html = layers().map((l) => ((l as L.Marker).options?.icon as L.DivIcon | undefined)?.options?.html ?? '').join('');
    expect(html).toContain('class="op-slot hot"');
    expect((html.match(/class="op-slot/g) ?? []).length).toBeGreaterThan(10);
    map.remove();
  });

  it('says so, and still pins what it found, when a location is not on the yard map', async () => {
    const { fixture, map } = setup('B-25-F', 'ZZZ-99');
    await flush(fixture);
    expect(fixture.nativeElement.textContent).toContain('Destination "ZZZ-99" could not be found');
    map.remove();
  });

  it('keeps the whole route below the card floating over the map, without a slow flight', async () => {
    const { fixture, map } = setup('B-25-F', 'C-3-H', 2);
    const box = (top: number, height: number) => () => ({ top, bottom: top + height, left: 0, right: 900, width: 900, height }) as DOMRect;
    map.getContainer().getBoundingClientRect = box(0, 600);
    const card = document.createElement('div');
    card.getBoundingClientRect = box(10, 190); // ends 200 px down the map
    fixture.componentRef.setInput('cover', card);
    let flights = 0;
    map.flyTo = () => (flights++, map);
    map.flyToBounds = () => (flights++, map);
    await flush(fixture);
    const pins: L.Marker[] = [];
    map.eachLayer((l) => { if (l instanceof L.Marker && /Pickup|Destination/.test(String((l.options.icon as L.DivIcon).options.html))) pins.push(l); });
    expect(pins).toHaveLength(2);
    for (const p of pins) {
      const at = map.latLngToContainerPoint(p.getLatLng());
      expect(at.y).toBeGreaterThan(200);
      expect(at.y).toBeLessThan(600);
    }
    expect(map.getZoom()).toBeGreaterThanOrEqual(18);
    expect(flights).toBe(0);
    map.remove();
  });

  it('pins only the source and draws no path or warning when destination is not defined (even if gates are loaded)', async () => {
    const gates = [{ id: 'g-out', type: 'GATE_OUT' as const, center: { lat: 18.9035, lng: 73.0472 } }];
    TestBed.configureTestingModule({ providers: [{ provide: YardMapService, useValue: { slots: signal(slots), gates: signal(gates), loadGates: () => of(gates) } }] });
    const div = document.createElement('div');
    Object.defineProperty(div, 'clientWidth', { value: 900 });
    Object.defineProperty(div, 'clientHeight', { value: 600 });
    document.body.appendChild(div);
    const map = L.map(div, { center: [18.9031, 73.0466], zoom: 19, zoomControl: false });
    const fixture = TestBed.createComponent(RouteLayerComponent);
    fixture.componentRef.setInput('yard', { map });
    fixture.componentRef.setInput('source', 'B-25-F');
    fixture.componentRef.setInput('dest', '—');
    fixture.componentRef.setInput('stage', 0);
    await flush(fixture);
    const l: L.Layer[] = [];
    map.eachLayer((x) => l.push(x));
    const html = l.map((x) => ((x as L.Marker).options?.icon as L.DivIcon | undefined)?.options?.html ?? '').join('');
    expect(html).toContain('Pickup');
    expect(html).toContain('B-25-F');
    expect(html).not.toContain('Destination');
    expect(l.filter((x) => x instanceof L.Polyline)).toHaveLength(0);
    expect(fixture.nativeElement.textContent).toBe('');
    map.remove();
  });

  it('does not say a location is missing while the slots are still loading', async () => {
    const { fixture, map } = setup('B-25-F', 'C-3-H', 2, []);
    await flush(fixture);
    expect(fixture.nativeElement.textContent).toBe('');
    map.remove();
  });
});
