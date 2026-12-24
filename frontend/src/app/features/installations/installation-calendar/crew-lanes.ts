import { Installer } from '../../../core/models/lookup.model';

/**
 * A crew as the week grid shows it: the installers with one number who work for one store
 * (`storeId`), or for every store (null). Two stores may each have a crew 1.
 */
export interface CrewLane {
  id: string;
  crew: number;
  storeId: number | null;
}

type CrewMember = Pick<Installer, 'id' | 'crew' | 'storeId' | 'active'>;

/** Whether an installer may be newly put on a job of `storeId`: still working, there or everywhere. */
function worksFor(installer: CrewMember, storeId: number): boolean {
  return (
    installer.active !== false && (installer.storeId === null || installer.storeId === storeId)
  );
}

/**
 * The crews of the stores in view, by number and then in the stores' order. A store with installers of
 * its own under a number has its own lane, which those of every store join; the lane of every store is
 * for the stores without one, so it is left out when each has its own.
 */
export function crewLanes(
  installers: readonly CrewMember[],
  storeIds: readonly number[],
): CrewLane[] {
  const working = installers.filter((i) => i.active !== false && i.crew !== null);
  const crews = [...new Set(working.map((i) => i.crew!))].sort((a, b) => a - b);
  return crews.flatMap((crew) => {
    const members = working.filter((i) => i.crew === crew);
    const own = storeIds.filter((storeId) => members.some((i) => i.storeId === storeId));
    const lanes = own.map((storeId): CrewLane => ({ id: `${crew}@${storeId}`, crew, storeId }));
    return members.some((i) => i.storeId === null) && own.length < storeIds.length
      ? [...lanes, { id: `${crew}`, crew, storeId: null }]
      : lanes;
  });
}

/** The lane of a crew's jobs in a store: the store's own, else the one of every store, else none. */
export function laneOfCrew(
  lanes: readonly CrewLane[],
  crew: number,
  storeId: number,
): CrewLane | undefined {
  return (
    lanes.find((l) => l.crew === crew && l.storeId === storeId) ??
    lanes.find((l) => l.crew === crew && l.storeId === null)
  );
}

/** Who goes on a job of `storeId` given to a crew. */
export function membersOfCrew(
  installers: readonly CrewMember[],
  crew: number,
  storeId: number,
): number[] {
  return installers.filter((i) => i.crew === crew && worksFor(i, storeId)).map((i) => i.id);
}
