import { MatrixCombination, UnitMatrix } from '../../core/models/catalogue.model';

/**
 * What an outdoor unit takes, checked while a quote is written. The API's `UnitMatrix` decides the same when it is
 * saved and confirmed; the tests of both have the same cases.
 */

/** An indoor unit on a quote. */
export interface IndoorUnit {
  productId: number;
  name: string;
  quantity: number;
}

/** Why a matrix does not allow the units of a quote: a key under `quotes.warnings` and what it names. */
export interface MatrixProblem {
  warning: 'notListed' | 'tooManyUnits' | 'sizesTogether';
  detail: Record<string, string | number>;
}

/** The API looks for a way to share the units among up to so many outdoor ones. */
const MAX_SHARED = 4;
/** The most units the API says one outdoor unit takes. */
const MAX_UNITS = 20;

const rank = (size: string) => (/^\d*\.?\d+$/.test(size) ? Number(size) : Infinity);
const bySize = (a: string, b: string) =>
  rank(a) === rank(b) ? (a < b ? -1 : a > b ? 1 : 0) : rank(a) - rank(b);

/** The sizes joined by `+`, smallest first. */
export const joinSizes = (sizes: readonly string[]) => [...sizes].sort(bySize).join('+');
const splitSizes = (sizes: string) => sizes.split('+').map((s) => s.trim());

/** `sizes` without those of `taken`; null when one of them is not there. */
function without(sizes: readonly string[], taken: readonly string[]): string[] | null {
  const left = [...sizes];
  for (const size of taken) {
    const at = left.indexOf(size);
    if (at < 0) return null;
    left.splice(at, 1);
  }
  return left;
}

/** Whether `sizes`, in order, split into `outdoorUnits` of the combinations. */
function canShare(
  sizes: readonly string[],
  outdoorUnits: number,
  combinations: readonly string[][],
  refused: Set<string>,
): boolean {
  if (!outdoorUnits || !sizes.length) return !outdoorUnits && !sizes.length;
  const state = `${outdoorUnits}:${sizes.join('+')}`;
  if (refused.has(state)) return false;
  refused.add(state);
  // The largest unit is on one of them; which, does not matter.
  const largest = sizes[sizes.length - 1];
  return combinations.some((c) => {
    const left = c.includes(largest) ? without(sizes, c) : null;
    return !!left && canShare(left, outdoorUnits - 1, combinations, refused);
  });
}

const sizesOf = (matrix: UnitMatrix) =>
  new Map(matrix.indoorUnits.map((u) => [u.productId, u.size ?? '?']));
const repeat = (size: string, quantity: number) =>
  Array.from({ length: Math.min(Math.max(quantity, 0), MAX_UNITS * MAX_SHARED + 1) }, () => size);

/** Why the matrix does not allow `indoor` on so many of its outdoor unit; null when it does, or has nothing to say. */
export function matrixProblem(
  matrix: UnitMatrix | null | undefined,
  outdoorQuantity: number,
  indoor: readonly IndoorUnit[],
): MatrixProblem | null {
  const units = indoor.filter((u) => u.quantity > 0);
  if (!matrix?.indoorUnits.length || !units.length) return null;
  const outdoor = Math.max(outdoorQuantity, 1);
  const sizes = sizesOf(matrix);

  const unknown = [...new Set(units.filter((u) => !sizes.has(u.productId)).map((u) => u.name))];
  if (unknown.length) return { warning: 'notListed', detail: { units: unknown.join(', ') } };

  const count = units.reduce((sum, u) => sum + u.quantity, 0);
  if (matrix.maxIndoorUnits != null && count > matrix.maxIndoorUnits * outdoor) {
    return { warning: 'tooManyUnits', detail: { max: matrix.maxIndoorUnits, count } };
  }
  if (!matrix.combinations.length || outdoor > MAX_SHARED) return null;

  const chosen = units.flatMap((u) => repeat(sizes.get(u.productId)!, u.quantity)).sort(bySize);
  const combinations = matrix.combinations.map((c) => splitSizes(c.sizes));
  return canShare(chosen, outdoor, combinations, new Set())
    ? null
    : { warning: 'sizesTogether', detail: { sizes: chosen.join('+') } };
}

/**
 * The indoor units that still fit beside `others`, `quantity` of them; null when any may be chosen, because the outdoor
 * unit has no matrix. Among several outdoor units only the number counts: which goes where is not known yet.
 */
export function unitsThatFit(
  matrix: UnitMatrix | null | undefined,
  outdoorQuantity: number,
  others: readonly { productId: number | null; quantity: number }[],
  quantity: number,
): ReadonlySet<number> | null {
  if (!matrix?.indoorUnits.length) return null;
  const sizes = sizesOf(matrix);
  // One it does not list has a warning of its own.
  const beside = others.filter((u) => u.productId !== null && sizes.has(u.productId));
  const count = beside.reduce((sum, u) => sum + u.quantity, Math.max(quantity, 1));
  if (matrix.maxIndoorUnits != null && count > matrix.maxIndoorUnits * Math.max(outdoorQuantity, 1))
    return new Set();

  const listed = matrix.indoorUnits.filter((u) => u.active);
  if (!matrix.combinations.length || outdoorQuantity > 1)
    return new Set(listed.map((u) => u.productId));

  const taken = beside.flatMap((u) => repeat(sizes.get(u.productId!)!, u.quantity));
  const left = matrix.combinations
    .map((c) => without(splitSizes(c.sizes), taken))
    .filter((c) => c !== null);
  const fits = new Set(
    [...new Set(sizes.values())].filter((size) =>
      left.some((c) => without(c, repeat(size, Math.max(quantity, 1))) !== null),
    ),
  );
  return new Set(listed.filter((u) => fits.has(sizes.get(u.productId)!)).map((u) => u.productId));
}

/** The combination the units of a quote make on one outdoor unit, with its capacity; null when they make none. */
export function combinationMade(
  matrix: UnitMatrix | null | undefined,
  outdoorQuantity: number,
  indoor: readonly { productId: number | null; quantity: number }[],
): MatrixCombination | null {
  if (!matrix || outdoorQuantity !== 1) return null;
  const sizes = sizesOf(matrix);
  const made = joinSizes(
    indoor.flatMap((u) =>
      u.productId === null ? [] : repeat(sizes.get(u.productId) ?? '?', u.quantity),
    ),
  );
  return matrix.combinations.find((c) => joinSizes(splitSizes(c.sizes)) === made) ?? null;
}

const SIZE = '[A-Za-z0-9.]{1,10}';
const KW = '\\d+(?:[.,]\\d{1,2})?|-';
const LINE = new RegExp(`^(${SIZE}(?:\\s*\\+\\s*${SIZE})*)(?:[\\s;]+(${KW}))?(?:[\\s;]+(${KW}))?$`);

/** Combinations as typed or pasted, or the first line that is not one, or repeats one. */
export type ReadCombinations =
  { combinations: MatrixCombination[] } | { line: number; problem: 'unreadable' | 'twice' };

/** Reads one combination a line: `25+25+35`, then its cooling and heating capacity in kW if known (`-` for one that is not). */
export function readCombinations(text: string): ReadCombinations {
  const kw = (given: string | undefined) =>
    given && given !== '-' ? Number(given.replace(',', '.')) : null;
  const combinations = new Map<string, MatrixCombination>();
  for (const [index, line] of text.split(/\r?\n/).entries()) {
    if (!line.trim()) continue;
    const found = LINE.exec(line.trim());
    if (!found || splitSizes(found[1]).length > MAX_UNITS)
      return { line: index + 1, problem: 'unreadable' };
    const sizes = joinSizes(splitSizes(found[1].toUpperCase()));
    if (combinations.has(sizes)) return { line: index + 1, problem: 'twice' };
    combinations.set(sizes, { sizes, coolingKw: kw(found[2]), heatingKw: kw(found[3]) });
  }
  return { combinations: [...combinations.values()] };
}

/** The combinations as {@link readCombinations} reads them back. */
export function writeCombinations(combinations: readonly MatrixCombination[]): string {
  return combinations
    .map(({ sizes, coolingKw, heatingKw }) =>
      [sizes, coolingKw ?? (heatingKw == null ? null : '-'), heatingKw]
        .filter((part) => part != null)
        .join(' '),
    )
    .join('\n');
}
