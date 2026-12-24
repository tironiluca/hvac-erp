import { UnitMatrix } from '../../core/models/catalogue.model';
import {
  combinationMade,
  joinSizes,
  matrixProblem,
  readCombinations,
  unitsThatFit,
  writeCombinations,
} from './unit-matrix';

const SIZES = { 1: '20', 2: '25', 3: '35' };
const UNLISTED = 9;

const matrix = (
  combinations: string[],
  maxIndoorUnits: number | null = null,
  retired: number[] = [],
): UnitMatrix => ({
  maxIndoorUnits,
  source: null,
  indoorUnits: Object.entries(SIZES).map(([id, size]) => ({
    productId: +id,
    brand: 'In',
    model: id,
    active: !retired.includes(+id),
    size,
  })),
  combinations: combinations.map((sizes) => ({ sizes, coolingKw: null, heatingKw: null })),
});
const units = (...lines: [productId: number, quantity: number][]) =>
  lines.map(([productId, quantity]) => ({ productId, quantity, name: `In ${productId}` }));
const ofSizes = (sizes: string) =>
  units(
    ...sizes
      .split('+')
      .map(
        (s) => [+Object.entries(SIZES).find(([, size]) => size === s)![0], 1] as [number, number],
      ),
  );

// The same cases as UnitMatrixTests in the API.
describe('matrixProblem', () => {
  it('allows only the units it lists, and no more than it has room for', () => {
    const two = matrix([], 2);
    expect(matrixProblem(two, 1, [])).toBeNull();
    expect(matrixProblem(two, 1, units([1, 1], [3, 1]))).toBeNull();
    expect(matrixProblem(two, 1, units([1, 1], [UNLISTED, 1], [UNLISTED, 1]))).toEqual({
      warning: 'notListed',
      detail: { units: 'In 9' },
    });
    expect(matrixProblem(two, 1, units([1, 2], [3, 1]))).toEqual({
      warning: 'tooManyUnits',
      detail: { max: 2, count: 3 },
    });
    expect(matrixProblem(two, 2, units([1, 2], [3, 1]))).toBeNull();
    expect(matrixProblem(matrix([]), 1, units([1, 30]))).toBeNull();
    expect(matrixProblem({ ...two, indoorUnits: [] }, 1, units([UNLISTED, 9]))).toBeNull();
    expect(matrixProblem(null, 1, units([UNLISTED, 9]))).toBeNull();
  });

  it.each([
    ['20+35', 1, true],
    ['35+20', 1, true],
    ['25+25', 1, false],
    ['20', 1, false],
    ['20+25+35', 1, false],
    ['20+35+25+35', 2, true],
    ['35+35+20+20', 2, true],
    ['25+25+20+35', 2, false],
    ['20+35', 2, false],
    ['20+20+20+35+35+35', 3, true],
  ])(
    'takes sizes that are a combination for each outdoor unit (%s on %s: %s)',
    (sizes, outdoor, allowed) => {
      expect(matrixProblem(matrix(['20+35', '25+35'], 3), outdoor, ofSizes(sizes)) === null).toBe(
        allowed,
      );
    },
  );

  it('counts a quantity as so many units, however large', () => {
    const pair = matrix(['25+25']);
    expect(matrixProblem(pair, 1, units([2, 2]))).toBeNull();
    expect(matrixProblem(pair, 1, units([3, 1], [2, 1]))).toEqual({
      warning: 'sizesTogether',
      detail: { sizes: '25+35' },
    });
    expect(matrixProblem(pair, 1, units([2, 2_000_000_000]))?.warning).toBe('sizesTogether');
    expect(matrixProblem(pair, 5, units([3, 1]))).toBeNull();
  });
});

describe('unitsThatFit', () => {
  const fits = (m: UnitMatrix | null, others: string, quantity = 1, outdoor = 1) => {
    const found = unitsThatFit(m, outdoor, others ? ofSizes(others) : [], quantity);
    return found && [...found];
  };

  it('offers what still makes a combination beside the others', () => {
    const three = matrix(['20+20', '20+35', '20+25+25'], 3);
    expect(fits(three, '')).toEqual([1, 2, 3]);
    expect(fits(three, '20')).toEqual([1, 2, 3]);
    expect(fits(three, '25')).toEqual([1, 2]);
    expect(fits(three, '35')).toEqual([1]);
    expect(fits(three, '20+35')).toEqual([]);
    expect(fits(three, '', 2)).toEqual([1, 2]); // two of the same
    expect(fits(matrix(['20+35'], 3, [3]), '20')).toEqual([]); // a retired one is not offered
  });

  it('goes by the number alone without combinations, or with several outdoor units', () => {
    expect(fits(matrix([], 2), '35')).toEqual([1, 2, 3]);
    expect(fits(matrix([], 2), '35+35')).toEqual([]);
    expect(fits(matrix(['20+35'], 2), '35+35', 1, 2)).toEqual([1, 2, 3]);
    expect(fits(null, '20')).toBeNull();
    // What it does not list has a warning of its own, and takes no place here.
    expect([...unitsThatFit(matrix(['20+35']), 1, units([UNLISTED, 1]), 1)!]).toEqual([1, 3]);
  });
});

it('finds the combination the units make', () => {
  const m = matrix(['35+25+25']);
  expect(combinationMade(m, 1, units([2, 2], [3, 1]))).toBe(m.combinations[0]);
  expect(combinationMade(m, 1, units([2, 1], [3, 1]))).toBeNull();
  expect(combinationMade(m, 2, units([2, 2], [3, 1]))).toBeNull();
  expect(combinationMade(null, 1, [])).toBeNull();
});

describe('combinations as text', () => {
  it('reads one a line, typed or pasted from a table', () => {
    expect(
      readCombinations(' 35 + 25\n\n25+25+35\t6,8\t8.25\r\n20; 2 ; 2.5\n20+20 - 5\ns+9'),
    ).toEqual({
      combinations: [
        { sizes: '25+35', coolingKw: null, heatingKw: null },
        { sizes: '25+25+35', coolingKw: 6.8, heatingKw: 8.25 },
        { sizes: '20', coolingKw: 2, heatingKw: 2.5 },
        { sizes: '20+20', coolingKw: null, heatingKw: 5 },
        { sizes: '9+S', coolingKw: null, heatingKw: null },
      ],
    });
  });

  it('says which line it cannot use', () => {
    expect(readCombinations('25+35\n25+')).toEqual({ line: 2, problem: 'unreadable' });
    expect(readCombinations('25/35')).toEqual({ line: 1, problem: 'unreadable' });
    expect(readCombinations('25+35 1 2 3')).toEqual({ line: 1, problem: 'unreadable' });
    expect(readCombinations('25+35\n\n35+25')).toEqual({ line: 3, problem: 'twice' });
  });

  it('writes what it reads', () => {
    const text = '20\n25+35 6.8 8.25\n20+20 - 5\n25+25 4';
    const read = readCombinations(text);
    expect('combinations' in read && writeCombinations(read.combinations)).toBe(text);
    expect(joinSizes(['12', '2.5', '9', '7'])).toBe('2.5+7+9+12');
  });
});
