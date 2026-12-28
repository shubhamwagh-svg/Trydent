import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { AuthService } from 'core/services/auth/auth.service';
import { OperatorPrefs } from './operator-prefs';

describe('Operator display switches are per user', () => {
  it('one login switching a card off does not switch it off for the next login on the same tablet', () => {
    localStorage.clear();
    const user = signal('u1');
    TestBed.configureTestingModule({ providers: [{ provide: AuthService, useValue: { getUserId: () => user(), userName: () => '' } }] });
    const prefs = TestBed.inject(OperatorPrefs);
    prefs.set('kpis', 'alerts', false);
    expect(prefs.shows('kpis', 'alerts')).toBe(false);
    user.set('u2'); // another operator signs in
    expect(prefs.shows('kpis', 'alerts')).toBe(true); // their own default view
    user.set('u1');
    expect(prefs.shows('kpis', 'alerts')).toBe(false); // u1's choice is kept
  });

  it('the task map always shows, also for a login that had switched it off before', () => {
    localStorage.clear();
    localStorage.setItem('operator-display-prefs:u1', JSON.stringify({ kpis: [], tiles: [], columns: [], task: ['map', 'cancel'] }));
    TestBed.configureTestingModule({ providers: [{ provide: AuthService, useValue: { getUserId: () => 'u1', userName: () => '' } }] });
    const prefs = TestBed.inject(OperatorPrefs);
    expect(prefs.shows('task', 'cancel')).toBe(false); // the saved choices were read
    expect(prefs.shows('task', 'map')).toBe(true);
    prefs.set('task', 'map', false);
    expect(prefs.shows('task', 'map')).toBe(true);
  });
});
