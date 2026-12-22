import { selectableEntries } from './selectable.pipe';

describe('selectableEntries', () => {
  const entries = [
    { id: 1, active: true, name: 'Anna' },
    { id: 2, active: false, name: 'Bruno' },
    { id: 3, active: false, name: 'Carla' },
  ];

  it('offers the active entries only when nothing is selected', () => {
    expect(selectableEntries(entries).map((e) => e.id)).toEqual([1]);
    expect(selectableEntries(entries, null).map((e) => e.id)).toEqual([1]);
    expect(selectableEntries(undefined)).toEqual([]);
  });

  it('keeps a retired entry the record already names, one or several', () => {
    expect(selectableEntries(entries, 2).map((e) => e.id)).toEqual([1, 2]);
    expect(selectableEntries(entries, [3, 1]).map((e) => e.id)).toEqual([1, 3]);
  });

  it('leaves out who works only for another store, unless the record already names them', () => {
    const installers = [
      { id: 1, active: true, storeId: null },
      { id: 2, active: true, storeId: 7 },
      { id: 3, active: true, storeId: 8 },
    ];
    expect(selectableEntries(installers, null, 7).map((e) => e.id)).toEqual([1, 2]);
    expect(selectableEntries(installers, [3], 7).map((e) => e.id)).toEqual([1, 2, 3]);
    // The store is not known yet: everyone is offered.
    expect(selectableEntries(installers, null, undefined).map((e) => e.id)).toEqual([1, 2, 3]);
  });
});
