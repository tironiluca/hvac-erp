import { TestBed } from '@angular/core/testing';
import { CalendarPrefsService } from './calendar-prefs.service';

describe('CalendarPrefsService', () => {
  afterEach(() => localStorage.removeItem('hvac-week-start'));

  it.each([
    [null, 1],
    ['0', 0],
    ['1', 1],
    ['6', 6],
    ['tomorrow', 1],
  ])('starts the week as chosen, else on Monday (stored: %s)', (stored, expected) => {
    if (stored !== null) localStorage.setItem('hvac-week-start', stored);
    expect(TestBed.inject(CalendarPrefsService).weekStart()).toBe(expected);
  });

  it('keeps the choice for the next visit', () => {
    TestBed.inject(CalendarPrefsService).setWeekStart(6);
    TestBed.resetTestingModule();
    expect(TestBed.inject(CalendarPrefsService).weekStart()).toBe(6);
  });
});
