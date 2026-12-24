import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { MatDialogRef } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { Observable, of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { UnitMatrixImport, UnitMatrixImportItem } from '../../../core/models/catalogue.model';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { UnitMatricesService } from '../../../core/services/unit-matrices.service';
import { ImportMatricesDialogComponent } from './import-matrices-dialog.component';
import { EXAMPLE, matrixFile } from './matrix-file';

const NONE = { added: 0, changed: 0, removed: 0 };
const item = (extra: Partial<UnitMatrixImportItem> = {}): UnitMatrixImportItem => ({
  productId: 1,
  brand: 'Acme',
  model: 'OUT-3',
  isNew: false,
  indoorUnits: NONE,
  combinations: NONE,
  detailsChanged: false,
  ...extra,
});
const report = (extra: Partial<UnitMatrixImport> = {}): UnitMatrixImport => ({
  applied: false,
  outdoorUnits: [item()],
  problems: [],
  problemCount: 0,
  ignoredColumns: [],
  ...extra,
});

/** The text of a node, its parts apart as they are on the screen. */
const text = (node: Node): string =>
  node.nodeType === Node.TEXT_NODE ? node.textContent! : [...node.childNodes].map(text).join(' ');

describe('ImportMatricesDialogComponent', () => {
  const close = vi.fn();
  const snackbar = { success: vi.fn(), error: vi.fn() };

  function setup(answer: (apply: boolean) => Observable<UnitMatrixImport>) {
    vi.clearAllMocks();
    const send = vi.fn((_: File, apply: boolean) => answer(apply));
    TestBed.configureTestingModule({
      imports: [
        ImportMatricesDialogComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: MatDialogRef, useValue: { close } },
        { provide: SnackbarService, useValue: snackbar },
        { provide: UnitMatricesService, useValue: { import: send } },
      ],
    });
    const fixture = TestBed.createComponent(ImportMatricesDialogComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const choose = (file = new File(['x'], 'units.xlsx')) => {
      fixture.componentInstance['choose']({
        target: { files: [file], value: 'x' },
      } as unknown as Event);
      fixture.detectChanges();
      return file;
    };
    const save = [...el.querySelectorAll('button')].at(-1)!;
    const lines = () =>
      [...el.querySelectorAll('li')].map((li) => text(li).replace(/\s+/g, ' ').trim());
    return { send, choose, save, lines, el };
  }

  it('shows what a file changes, and saves the same file', () => {
    const { send, choose, save, lines } = setup((applied) =>
      of(
        report({
          applied,
          outdoorUnits: [
            item({ isNew: true, indoorUnits: { added: 4, changed: 0, removed: 1 } }),
            item({ productId: 2, detailsChanged: true }),
            item({ productId: 3 }),
          ],
        }),
      ),
    );
    expect(save.disabled).toBe(true);
    const file = choose();
    expect(send).toHaveBeenLastCalledWith(file, false);
    expect(lines()).toEqual([
      'Acme OUT-3 (admin.unitMatrices.import.new) admin.unitMatrices.import.units.added admin.unitMatrices.import.units.removed',
      'Acme OUT-3 admin.unitMatrices.import.details',
      'Acme OUT-3 admin.unitMatrices.import.unchanged',
    ]);
    expect(close).not.toHaveBeenCalled();

    save.click();
    expect(send).toHaveBeenLastCalledWith(file, true);
    expect(snackbar.success).toHaveBeenCalled();
    expect(close).toHaveBeenCalledExactlyOnceWith(true);
  });

  it('cannot save a file with problems, nor one that changes nothing', () => {
    let answer = report({
      problems: [{ line: 7, message: 'FT99 is not in the catalogue.' }],
      problemCount: 130,
      outdoorUnits: [item({ isNew: true })],
    });
    const { choose, save, lines, el } = setup(() => of(answer));
    choose();
    expect(lines()).toEqual(['admin.unitMatrices.import.line FT99 is not in the catalogue.']);
    expect(el.textContent).toContain('admin.unitMatrices.import.more');
    expect(save.disabled).toBe(true);

    answer = report({ ignoredColumns: ['note'] });
    choose();
    expect(el.textContent).toContain('admin.unitMatrices.import.same');
    expect(el.textContent).toContain('admin.unitMatrices.import.ignored');
    expect(save.disabled).toBe(true);
  });

  it('says why a file cannot be read, and does not send one that is too large', () => {
    const { send, choose, save } = setup(() =>
      throwError(
        () => new HttpErrorResponse({ status: 400, error: { detail: 'Not a workbook.' } }),
      ),
    );
    choose();
    expect(snackbar.error).toHaveBeenLastCalledWith('Not a workbook.');
    expect(save.disabled).toBe(true);

    const large = new File([], 'large.csv');
    Object.defineProperty(large, 'size', { value: 2_000_001 });
    choose(large);
    expect(send).toHaveBeenCalledOnce();
    expect(snackbar.error).toHaveBeenCalledTimes(2);
  });
});

describe('matrixFile', () => {
  it('writes the units and the combinations of an outdoor unit side by side', () => {
    const [header, ...rows] = matrixFile(EXAMPLE);
    expect(
      rows.map((row) =>
        Object.fromEntries(
          row.map((cell, i) => [header[i], cell]).filter(([, cell]) => cell !== ''),
        ),
      ),
    ).toEqual([
      {
        brand: 'Acme',
        outdoor: 'MULTI-3',
        max_indoor_units: 3,
        source: 'Data book 2026, p. 12',
        indoor: 'WALL-25',
        size: '25',
        combination: '25+25',
        cooling_kw: 5,
        heating_kw: 5.6,
      },
      {
        brand: 'Acme',
        outdoor: 'MULTI-3',
        indoor: 'WALL-35',
        size: '35',
        combination: '25+35',
        cooling_kw: 6,
        heating_kw: 6.8,
      },
      {
        brand: 'Acme',
        outdoor: 'MULTI-3',
        combination: '25+25+35',
        cooling_kw: 6.8,
        heating_kw: 8.2,
      },
    ]);
  });

  it('writes a unit of several price lists once, and the brand of an indoor unit where it differs', () => {
    const unit = (productId: number, brand: string) => ({
      productId,
      brand,
      model: 'IN',
      active: true,
      size: null,
    });
    const matrix = {
      maxIndoorUnits: null,
      source: null,
      combinations: [],
      indoorUnits: [unit(1, 'Acme'), unit(2, 'Acme'), unit(3, 'Other')],
    };
    const rows = matrixFile([
      { brand: 'Acme', model: 'OUT', matrix },
      { brand: 'ACME', model: 'Out', matrix: { ...matrix, indoorUnits: [unit(1, 'Acme')] } },
    ]);
    expect(rows.slice(1).map((row) => [row[0], row[1], row[4], row[5]])).toEqual([
      ['Acme', 'OUT', '', 'IN'],
      ['Acme', 'OUT', 'Other', 'IN'],
    ]);
  });
});
