import { crewLanes, laneOfCrew, membersOfCrew } from './crew-lanes';

const installer = (id: number, crew: number | null, storeId: number | null, active = true) => ({
  id,
  crew,
  storeId,
  active,
});

describe('crew lanes', () => {
  const CENTRE = 1;
  const AIRPORT = 2;

  it('is one lane per crew number while everybody works for every store', () => {
    const installers = [
      installer(1, 2, null),
      installer(2, 1, null),
      installer(3, 1, null),
      installer(4, null, null),
      installer(5, 9, null, false),
    ];
    expect(crewLanes(installers, [CENTRE, AIRPORT]).map((l) => l.id)).toEqual(['1', '2']);
    expect(membersOfCrew(installers, 1, AIRPORT)).toEqual([2, 3]);
  });

  it('keeps apart the crews two stores give the same number', () => {
    const installers = [
      installer(1, 1, CENTRE),
      installer(2, 1, AIRPORT),
      installer(3, 2, AIRPORT),
    ];
    const lanes = crewLanes(installers, [CENTRE, AIRPORT]);

    expect(lanes.map((l) => l.id)).toEqual(['1@1', '1@2', '2@2']);
    expect(laneOfCrew(lanes, 1, AIRPORT)?.id).toBe('1@2');
    expect(laneOfCrew(lanes, 2, CENTRE)).toBeUndefined();
    expect(membersOfCrew(installers, 1, CENTRE)).toEqual([1]);
    // Working in one store, the other's crews are not there.
    expect(crewLanes(installers, [CENTRE]).map((l) => l.id)).toEqual(['1@1']);
  });

  it('joins those of every store to the crew a store has under that number', () => {
    const installers = [
      installer(1, 1, CENTRE),
      installer(2, 1, null),
      installer(3, 1, CENTRE, false),
    ];
    const lanes = crewLanes(installers, [CENTRE, AIRPORT]);

    expect(lanes.map((l) => l.id)).toEqual(['1@1', '1']);
    expect(laneOfCrew(lanes, 1, AIRPORT)?.id).toBe('1');
    expect(membersOfCrew(installers, 1, CENTRE)).toEqual([1, 2]);
    expect(membersOfCrew(installers, 1, AIRPORT)).toEqual([2]);
    expect(crewLanes(installers, [CENTRE]).map((l) => l.id)).toEqual(['1@1']);
  });
});
