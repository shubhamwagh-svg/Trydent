import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { describe, expect, it } from 'vitest';
import { ReviewCorrectionComponent } from './review-correction.component';

const HC = "40' HC";
const ev = (id: string, conf = 97): any => ({
  id,
  timestamp: Date.UTC(2026, 9, 20, 10, 52),
  containerNo: 'GESU1234567',
  truckNo: 'MH12AB1234',
  size: HC,
  confidence: conf,
  status: 'Verified',
  containers: [{ index: 1, containerNo: 'GESU1234567', confidence: conf, sealNo1: 'MSCU765432', size: HC }],
  photos: [],
  rawVisit: { visitId: id, truckConfidence: 0.96, events: [{ eventType: 'GATE_IN', deviceId: 'CAM-L6-IN-01' }] },
});

describe('ReviewCorrectionComponent', () => {
  it('starts from the OCR values, resets per event, and keeps an unread container in review on save', () => {
    TestBed.configureTestingModule({ imports: [ReviewCorrectionComponent], providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(ReviewCorrectionComponent);
    fixture.componentRef.setInput('event', ev('V-1'));
    fixture.detectChanges();
    const c = fixture.componentInstance;

    expect(c.form()).toMatchObject({ container: 'GESU1234567', truck: 'MH12AB1234', sizeType: HC, seal: 'MSCU765432', needsReview: false });
    expect(c.camera()).toBe('CAM-L6-IN-01');
    expect(c.conf().truck).toBe(96);

    c.set('truck', 'MH12AB9999');
    expect(c.changed()).toBe(true);
    c.reset();
    expect(c.form().truck).toBe('MH12AB1234');

    let saved: any;
    c.save.subscribe((v) => (saved = v));
    c.set('container', '  ');
    c.onSave();
    expect(saved.needsReview).toBe(true); // board pin 2: no silent entry

    fixture.componentRef.setInput('event', ev('V-2', 70));
    fixture.detectChanges();
    expect(c.form()).toMatchObject({ container: 'GESU1234567', needsReview: false }); // new event resets the form
  });

  it('saving a correction finishes the review, also with a low confidence; ticking the box keeps it in Review', () => {
    TestBed.configureTestingModule({ imports: [ReviewCorrectionComponent], providers: [provideRouter([])] });
    const f = TestBed.createComponent(ReviewCorrectionComponent);
    f.componentRef.setInput('event', { ...ev('V-1', 70), status: 'Review' });
    f.detectChanges();
    const c = f.componentInstance;
    const saved: boolean[] = [];
    c.save.subscribe((v) => saved.push(v.needsReview));
    c.set('container', 'GESU7654321');
    c.onSave();
    c.set('needsReview', true);
    c.onSave();
    expect(saved).toEqual([false, true]);
  });
});

describe('ReviewCorrectionComponent: view, Edit, Mark as Active, Logs', () => {
  const open = (e: any) => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({ imports: [ReviewCorrectionComponent], providers: [provideRouter([])] });
    const f = TestBed.createComponent(ReviewCorrectionComponent);
    f.componentRef.setInput('event', e);
    f.detectChanges();
    return { f, c: f.componentInstance, el: f.nativeElement as HTMLElement };
  };

  it('opens read only; the Edit icon turns the form on; Cancel turns it off again', () => {
    const { f, c, el } = open({ ...ev('V-1'), status: 'Review' });
    expect(el.querySelector<HTMLInputElement>('input[type=text]')!.readOnly).toBe(true);
    expect(el.textContent).not.toContain('Save Correction');
    el.querySelector<HTMLButtonElement>('button[aria-label="Edit"]')!.click();
    f.detectChanges();
    expect(el.querySelector<HTMLInputElement>('input[type=text]')!.readOnly).toBe(false);
    expect(el.textContent).toContain('Save Correction');
    c.cancelEdit();
    f.detectChanges();
    expect(el.querySelector<HTMLInputElement>('input[type=text]')!.readOnly).toBe(true);
  });

  it('Reviewed button on a pending entry only', () => {
    const { el, c } = open({ ...ev('V-1'), status: 'Review' });
    let asked = 0;
    c.markActive.subscribe(() => asked++);
    [...el.querySelectorAll('button')].find((b) => b.textContent?.includes('Reviewed'))!.click();
    expect(asked).toBe(1);
    expect(open({ ...ev('V-2'), status: 'Verified' }).el.textContent).not.toContain('Reviewed');
  });

  it('Logs: who changed what and when, newest first, from the audits and the review fields', () => {
    const raw = {
      ...ev('V-1').rawVisit,
      reviewStatus: 'Approved', reviewedAt: '2026-12-18T06:00:00Z', reviewedByUserName: 'Abhay',
      audits: [{ userName: 'Anushka', action: 'MANUAL_CORRECTION', notes: 'Fixed OCR', changes: '{"containerNumber":{"old":"GESU123456","new":"GESU1234567"}}', createdAt: '2026-12-18T05:00:00Z' }],
    };
    const { c, el } = open({ ...ev('V-1'), rawVisit: raw });
    expect(c.logs().map((l) => [l.action, l.who])).toEqual([['Marked as Active', 'Abhay'], ['Edited', 'Anushka']]);
    expect(el.textContent).toContain('Container no.: GESU123456 → GESU1234567');
    expect(el.textContent).toContain('Fixed OCR');
    expect(open({ ...ev('V-3') }).el.textContent).toContain('No changes recorded yet.');
  });
});

describe('Logs read the change list the screen sends', () => {
  it('shows { Field, OldValue, NewValue } and UpdatedBy', async () => {
    const { visitLogs } = await import('../visit-logs/visit-logs.component');
    const logs = visitLogs({ audits: [{ updatedBy: 'Anushka', action: 'MANUAL_CORRECTION', updatedAt: '2026-12-18T05:00:00Z', changes: '[{"Field":"Status","OldValue":"Pending","NewValue":"Active"}]' }] });
    expect(logs[0]).toMatchObject({ who: 'Anushka', action: 'Edited', changes: ['Status: Pending → Active'] });
  });

  it('stays in Edit mode and preserves typed values when the same event refreshes from realtime/polling', () => {
    TestBed.resetTestingModule();
    TestBed.configureTestingModule({ imports: [ReviewCorrectionComponent], providers: [provideRouter([])] });
    const f = TestBed.createComponent(ReviewCorrectionComponent);
    f.componentRef.setInput('event', { ...ev('V-POLL', 70), status: 'Review' });
    f.detectChanges();
    const c = f.componentInstance;

    c.startEdit();
    c.set('container', 'MSCU5555555');
    c.set('truck', 'MH01ZZ9999');
    c.photoIndex.set(2);
    f.detectChanges();

    // Background refresh returns a new object reference for the same visitId
    f.componentRef.setInput('event', { ...ev('V-POLL', 70), status: 'Review' });
    f.detectChanges();
    expect(c.editing()).toBe(true);
    expect(c.photoIndex()).toBe(2);
    expect(c.form()).toMatchObject({ container: 'MSCU5555555', truck: 'MH01ZZ9999' });

    // Switching to a different visitId resets back to read-only and photo 0
    f.componentRef.setInput('event', { ...ev('V-OTHER', 80), containerNo: 'HLHU1111111', status: 'Review' });
    f.detectChanges();
    expect(c.editing()).toBe(false);
    expect(c.photoIndex()).toBe(0);
    expect(c.form().container).toBe('HLHU1111111');
  });
});
