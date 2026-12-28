import { TestBed } from '@angular/core/testing';
import { describe, expect, it } from 'vitest';
import { DateRangePresetPickerComponent, customRange, presetRange } from './date-range-preset-picker.component';

const at = (y: number, m: number, d: number, h = 0, min = 0) => new Date(y, m, d, h, min).getTime();

describe('date range presets', () => {
  const now = at(2026, 9, 28, 10, 37); // 28 Oct 2026, 10:37

  it('computes each preset as [start, end)', () => {
    expect(presetRange('Last 24 Hours', now)).toMatchObject({ start: at(2026, 9, 27, 11), end: at(2026, 9, 28, 11) });
    expect(presetRange('Last 7 Days', now)).toMatchObject({ start: at(2026, 9, 22), end: at(2026, 9, 29) });
    expect(presetRange('Last 30 Days', now)).toMatchObject({ start: at(2026, 8, 29), end: at(2026, 9, 29) });
    expect(presetRange('This Month', now)).toMatchObject({ start: at(2026, 9, 1), end: at(2026, 9, 29) });
    expect(presetRange('Last Month', now)).toMatchObject({ start: at(2026, 8, 1), end: at(2026, 9, 1) });
  });

  it('builds a custom range from inclusive days in either order', () => {
    expect(customRange(at(2026, 3, 30), at(2026, 3, 23))).toEqual({
      start: at(2026, 3, 23),
      end: at(2026, 4, 1),
      label: '23 Apr 2026 - 30 Apr 2026',
    });
  });
});

describe('DateRangePresetPicker: Cancel button', () => {
  const setup = (resets: boolean) => {
    const f = TestBed.createComponent(DateRangePresetPickerComponent);
    f.componentRef.setInput('cancelResets', resets);
    f.componentInstance.value.set(presetRange('Last 7 Days'));
    f.componentInstance.timeFrom.set('09:00');
    f.componentInstance.toggle();
    f.detectChanges();
    const click = () => ([...f.nativeElement.querySelectorAll('button')] as HTMLButtonElement[]).find((b) => b.textContent!.trim() === 'Cancel')!.click();
    return { c: f.componentInstance, click };
  };

  it('with cancelResets: the applied filter goes back to Last 24 Hours with no time range', () => {
    const { c, click } = setup(true);
    click();
    expect([c.open(), c.value().label, c.timeFrom(), c.timeTo()]).toEqual([false, 'Last 24 Hours', '', '']);
  });

  it('Esc or a click outside only closes it; without cancelResets Cancel keeps the applied filter', () => {
    const a = setup(true);
    a.c.onEsc();
    expect([a.c.open(), a.c.value().label, a.c.timeFrom()]).toEqual([false, 'Last 7 Days', '09:00']);
    const b = setup(false);
    b.click();
    expect([b.c.open(), b.c.value().label, b.c.timeFrom()]).toEqual([false, 'Last 7 Days', '09:00']);
  });
});
