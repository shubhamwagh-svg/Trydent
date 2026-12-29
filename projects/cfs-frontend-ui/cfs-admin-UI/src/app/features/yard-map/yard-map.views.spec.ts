import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { mapYardEvent } from '../tasks/pages/yard-events/yard-events.component';
import { YardMapComponent } from './yard-map.component';
import { Yard3dComponent } from './components/yard-3d/yard-3d.component';

describe('Yard Map views', () => {
  const setup = (component: unknown, q = '') => {
    const params = convertToParamMap(q ? { q } : {});
    TestBed.configureTestingModule({
      imports: [YardMapComponent],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideRouter([]), { provide: ActivatedRoute, useValue: { snapshot: { component, queryParamMap: params }, queryParamMap: of(params) } }],
    });
    return TestBed.createComponent(YardMapComponent).componentInstance as any;
  };
  const ids = (c: any) => c.viewOptions().map((v: { id: string }) => v.id);

  it('opens the Yard Map page in 3D view; Canvas when the device cannot draw it', () => {
    const c = setup(YardMapComponent);
    expect(c.activeBaseLayer()).toBe('3d');
    expect(ids(c)).toEqual(['google-satellite', 'google-hybrid', 'google-street', 'canvas', '3d', '3d-twin']);
    const views: string[] = [];
    c.selectView = (v: string) => views.push(v);
    c.no3d();
    c.pickView('3d'); // picked by hand: stays, with its message
    c.no3d();
    expect(views).toEqual(['canvas', '3d']);
  });

  it('keeps the street map inside other screens, whose routes are drawn at real GPS points', () => {
    const c = setup(class OtherPage {});
    expect(c.activeBaseLayer()).toBe('google-street');
    expect(ids(c)).toEqual(['google-satellite', 'google-hybrid', 'google-street']);
  });

  it('starts the map itself in 3D on the page, and in the view a Stacker Operator screen asks for', () => {
    const opened = (component: unknown) => {
      TestBed.resetTestingModule();
      setup(component);
      const f = TestBed.createComponent(YardMapComponent);
      f.componentRef.setInput('defaultBaseLayer', 'google-satellite');
      f.detectChanges();
      return f.componentInstance.activeBaseLayer();
    };
    expect(opened(YardMapComponent)).toBe('3d');
    expect(opened(class OtherPage {})).toBe('google-satellite');
  });

  it('changes to the street map for "View on map" of an event', () => {
    const c = setup(YardMapComponent);
    const views: string[] = [];
    c.selectView = (v: string) => views.push(v);
    c.openEventOnMap(mapYardEvent({ id: 'e1', containerNumber: 'MSCU1234567', gps: { latitude: 18.9031, longitude: 73.0468 } }));
    expect(views).toEqual(['google-street']);
  });

  it('3D: reads the pointer in the scene\'s own pixels when the page is shown at 88%', () => {
    const el = { clientWidth: 1000, clientHeight: 500, getBoundingClientRect: () => ({ left: 100, top: 50, width: 880, height: 440 }) };
    const at = (Yard3dComponent.prototype as any).spotOf.call({ host: { nativeElement: el } }, { clientX: 540, clientY: 270 });
    expect([at.x, at.y].map(Math.round)).toEqual([500, 250]);
  });

  it('remembers the container asked for by Inventory (?q=) until the map is ready', () => {
    expect(setup(YardMapComponent, 'MSCU1234567').wantedContainer()).toBe('MSCU1234567');
  });
});
