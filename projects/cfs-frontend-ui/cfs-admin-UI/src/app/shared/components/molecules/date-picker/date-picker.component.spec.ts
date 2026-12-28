import { TestBed } from '@angular/core/testing';
import { DatePickerComponent } from './date-picker.component';

describe('DatePickerComponent', () => {
  it('parses DD-MM-YYYY before native Date so month and day never swap', () => {
    TestBed.configureTestingModule({ imports: [DatePickerComponent] });
    const f = TestBed.createComponent(DatePickerComponent);
    f.componentRef.setInput('value', '01-05-2025');
    f.detectChanges();

    const selected = f.componentInstance.selectedDate();
    expect(selected).not.toBeNull();
    expect(selected!.getFullYear()).toBe(2025);
    expect(selected!.getMonth()).toBe(4); // May (0-indexed)
    expect(selected!.getDate()).toBe(1);
  });

  it('parses DD-MM-YYYY HH:mm, DD MMM YYYY, and YYYY-MM-DD in local time', () => {
    TestBed.configureTestingModule({ imports: [DatePickerComponent] });
    const f = TestBed.createComponent(DatePickerComponent);

    f.componentRef.setInput('value', '17-05-2025 14:30');
    f.detectChanges();
    let d = f.componentInstance.selectedDate()!;
    expect([d.getFullYear(), d.getMonth(), d.getDate(), d.getHours(), d.getMinutes()]).toEqual([2025, 4, 17, 14, 30]);

    f.componentRef.setInput('value', '17 May 2025');
    f.detectChanges();
    d = f.componentInstance.selectedDate()!;
    expect([d.getFullYear(), d.getMonth(), d.getDate()]).toEqual([2025, 4, 17]);

    f.componentRef.setInput('value', '2025-05-17');
    f.detectChanges();
    d = f.componentInstance.selectedDate()!;
    expect([d.getFullYear(), d.getMonth(), d.getDate()]).toEqual([2025, 4, 17]);
  });
});

