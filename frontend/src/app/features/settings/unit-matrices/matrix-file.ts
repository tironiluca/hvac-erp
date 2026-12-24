import { UnitMatrix } from '../../../core/models/catalogue.model';

type Cell = string | number;

/** The columns `POST /api/admin/unit-matrices/import` reads, in the order a file is written. */
const COLUMNS = [
  'brand',
  'outdoor',
  'max_indoor_units',
  'source',
  'indoor_brand',
  'indoor',
  'size',
  'combination',
  'cooling_kw',
  'heating_kw',
];

/** An outdoor unit and what it takes. */
export interface OutdoorMatrix {
  brand: string;
  model: string;
  matrix: UnitMatrix;
}

/**
 * The matrices as the rows of a file that can be changed and imported again: the indoor units and the combinations of an
 * outdoor unit side by side. The same unit in several price lists is written once, as the first given.
 */
export function matrixFile(outdoorUnits: readonly OutdoorMatrix[]): Cell[][] {
  const names = new Set<string>();
  const rows: Cell[][] = [COLUMNS];
  for (const { brand, model, matrix } of outdoorUnits) {
    const name = `${brand} ${model}`.toLowerCase();
    if (names.has(name)) continue;
    names.add(name);
    const units = [
      ...new Map(
        matrix.indoorUnits.map((u) => [`${u.brand} ${u.model}`.toLowerCase(), u]),
      ).values(),
    ];
    for (let i = 0; i < Math.max(units.length, matrix.combinations.length); i++) {
      const [unit, combination] = [units[i], matrix.combinations[i]];
      rows.push([
        brand,
        model,
        (i === 0 && matrix.maxIndoorUnits) || '',
        (i === 0 && matrix.source) || '',
        unit && unit.brand !== brand ? unit.brand : '',
        unit?.model ?? '',
        unit?.size ?? '',
        combination?.sizes ?? '',
        combination?.coolingKw ?? '',
        combination?.heatingKw ?? '',
      ]);
    }
  }
  return rows;
}

const unit = (model: string, size: string) => ({
  productId: 0,
  brand: 'Acme',
  model,
  active: true,
  size,
});

/** What a file looks like, with invented units. */
export const EXAMPLE: readonly OutdoorMatrix[] = [
  {
    brand: 'Acme',
    model: 'MULTI-3',
    matrix: {
      maxIndoorUnits: 3,
      source: 'Data book 2026, p. 12',
      indoorUnits: [unit('WALL-25', '25'), unit('WALL-35', '35')],
      combinations: [
        { sizes: '25+25', coolingKw: 5, heatingKw: 5.6 },
        { sizes: '25+35', coolingKw: 6, heatingKw: 6.8 },
        { sizes: '25+25+35', coolingKw: 6.8, heatingKw: 8.2 },
      ],
    },
  },
];
