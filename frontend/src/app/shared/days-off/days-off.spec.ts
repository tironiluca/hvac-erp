import { DayOff } from '../../core/models/day-off.model';
import { offByDay, timeOff } from './days-off';

const entry = (values: Partial<DayOff>): DayOff => ({
  id: 1,
  installerId: null,
  installerName: null,
  name: null,
  firstDay: '2027-03-27T00:00:00Z',
  lastDay: '2027-03-27T00:00:00Z',
  slot: null,
  everyYear: false,
  ...values,
});

describe('timeOff', () => {
  it('takes whole days unless half of a single one is off', () => {
    expect(timeOff(entry({}))).toEqual({
      date: '2027-03-27T00:00:00Z',
      slot: 'FullDay',
      halfDays: null,
    });
    expect(timeOff(entry({ slot: 'Afternoon' }))).toMatchObject({
      slot: 'Afternoon',
      halfDays: null,
    });
    // Over the start of summer time.
    expect(timeOff(entry({ lastDay: '2027-03-29T00:00:00Z' }))).toMatchObject({
      slot: 'FullDay',
      halfDays: 6,
    });
  });
});

describe('offByDay', () => {
  it('puts each entry on all its days, why the company is closed before who is on leave', () => {
    const days = offByDay([
      entry({ installerId: 3, installerName: 'Anna', lastDay: '2027-03-28T00:00:00Z' }),
      entry({ name: 'Stocktaking', slot: 'Morning' }),
    ]);
    const anna = { name: 'Anna', closed: false, slot: null };
    expect([...days]).toEqual([
      ['2027-03-27', [{ name: 'Stocktaking', closed: true, slot: 'Morning' }, anna]],
      ['2027-03-28', [anna]],
    ]);
  });
});
