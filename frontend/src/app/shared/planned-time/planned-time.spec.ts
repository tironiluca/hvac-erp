import { TestBed } from '@angular/core/testing';
import { FormControl } from '@angular/forms';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { DaySlot } from '../../core/models/installation.model';
import { daysOf, endOf, lasting, lengthInWords } from './planned-time';
import { UntilFieldComponent } from './until-field.component';

describe('planned time', () => {
  it.each([
    ['Morning', null, 'Morning', null],
    ['Morning', 1, 'Morning', null],
    ['Morning', 2, 'FullDay', null],
    ['Morning', 3, 'FullDay', 3],
    ['Afternoon', 1, 'Afternoon', null],
    ['Afternoon', 2, 'Afternoon', 2],
    ['FullDay', 1, 'FullDay', null],
    ['FullDay', 2, 'FullDay', null],
    ['FullDay', 3, 'FullDay', 3],
  ] as const)('starts in a %s and lasts %s half-days', (from, length, slot, halfDays) => {
    expect(lasting(from, length)).toEqual({ slot, halfDays });
  });

  it('is said in days and halves', () => {
    expect(
      [1, 2, 3, 4, 7]
        .map((n) => lengthInWords(n))
        .map(({ key, params }) => `${key.split('.')[2]} ${params.days}`),
    ).toEqual(['half 0', 'one 1', 'oneAndHalf 1', 'many 2', 'manyAndHalf 3']);
  });

  // As PlannedTimeTests in the API.
  it.each([
    ['Morning', null, ['08 Morning']],
    [null, null, ['08 null']],
    ['Afternoon', 2, ['08 Afternoon', '09 Morning']],
    ['Afternoon', 3, ['08 Afternoon', '09 FullDay']],
    ['FullDay', 3, ['08 FullDay', '09 Morning']],
    ['FullDay', 4, ['08 FullDay', '09 FullDay']],
    ['FullDay', 5, ['08 FullDay', '09 FullDay', '10 Morning']],
  ])('takes the days one after the other (%s, %s)', (slot, halfDays, days) => {
    expect(
      daysOf({ date: '2027-01-08T00:00:00Z', slot, halfDays }).map(
        (d) => `${d.day.slice(8)} ${d.slot}`,
      ),
    ).toEqual(days);
  });

  it('ends on a later day only when it goes on, across months and clock changes', () => {
    expect(endOf({ date: '2027-01-08', slot: 'FullDay' })).toBeNull();
    expect(endOf({ date: '2027-03-27', slot: 'FullDay', halfDays: 12 })).toEqual({
      day: '2027-04-01',
      slot: 'FullDay',
    });
  });
});

describe('UntilFieldComponent', () => {
  function setup(slot: DaySlot, halfDays: number | null, date: Date | null = new Date(2027, 0, 8)) {
    TestBed.configureTestingModule({
      imports: [
        UntilFieldComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
    });
    const controls = {
      date: new FormControl<Date | null>(date),
      slot: new FormControl<DaySlot>(slot, { nonNullable: true }),
      halfDays: new FormControl<number | null>(halfDays),
    };
    const fixture = TestBed.createComponent(UntilFieldComponent);
    Object.entries(controls).forEach(([name, control]) =>
      fixture.componentRef.setInput(name, control),
    );
    fixture.detectChanges();
    const field = fixture.componentInstance as unknown as {
      options(): { halfDays: number; end: { day: string; slot: string } }[];
    };
    const ends = () =>
      field.options().map((o) => `${o.halfDays}: ${o.end.day.slice(5)} ${o.end.slot}`);
    return { ...controls, ends };
  }

  it('offers the ends from the time the work starts, up to 14 days', () => {
    const { date, slot, ends } = setup('FullDay', null, null);
    expect(ends()).toEqual([]);
    date.setValue(new Date(2027, 0, 8));
    expect(ends().slice(0, 2)).toEqual(['3: 01-09 Morning', '4: 01-09 FullDay']);
    expect(ends().at(-1)).toBe('28: 01-21 FullDay');
    slot.setValue('Afternoon');
    expect(ends()[0]).toBe('2: 01-09 Morning');
  });

  it('makes a morning that goes on a full day', () => {
    const { slot, halfDays } = setup('Morning', null);
    halfDays.setValue(3);
    expect([slot.value, halfDays.value]).toEqual(['FullDay', 3]);
  });

  it.each([
    ['FullDay', 5, 'Afternoon', 4],
    ['Afternoon', 4, 'FullDay', 5],
    ['FullDay', 5, 'Morning', null],
    ['Afternoon', 4, 'Morning', null],
  ] as const)(
    'keeps the day it ends when it starts at another time (%s %s, then %s)',
    (from, length, to, kept) => {
      const { slot, halfDays } = setup(from, length);
      slot.setValue(to);
      expect([slot.value, halfDays.value]).toEqual([to, kept]);
    },
  );
});
