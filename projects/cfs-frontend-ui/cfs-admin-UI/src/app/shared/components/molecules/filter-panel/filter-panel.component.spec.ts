import { TestBed } from '@angular/core/testing';
import { FilterApplyEvent, FilterPanelComponent } from './filter-panel.component';

describe('FilterPanelComponent', () => {
  it('renders time range picker and emits timeFrom/timeTo on apply', () => {
    TestBed.configureTestingModule({ imports: [FilterPanelComponent] });
    const f = TestBed.createComponent(FilterPanelComponent);
    f.componentRef.setInput('fields', [{ key: 'time', label: 'Time Range', type: 'timerange' }]);
    const emitted: FilterApplyEvent[] = [];
    f.componentInstance.apply.subscribe((e) => emitted.push(e));
    f.detectChanges();

    f.componentInstance.toggle();
    f.detectChanges();

    const picker = document.body.querySelector('app-time-range-picker');
    expect(picker).not.toBeNull();

    f.componentInstance.set('timeFrom', '09:30');
    f.componentInstance.set('timeTo', '18:00');
    f.componentInstance.onApply();

    expect(emitted).toEqual([{ values: { timeFrom: '09:30', timeTo: '18:00' }, sort: '' }]);
  });
});

