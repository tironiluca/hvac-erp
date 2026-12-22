import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { MatDialog } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { StructuralLookup } from '../../../core/models/lookup.model';
import { PlatformLookupsService } from '../../../core/services/platform-lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { StructuralLookupsComponent } from './structural-lookups.component';
import { STRUCTURAL_LOOKUPS } from './structural-lookups';

const row = (code: string, extra: Partial<StructuralLookup> = {}): StructuralLookup => ({
  code,
  label: code,
  description: null,
  color: null,
  sortOrder: 0,
  active: true,
  required: false,
  gwp: null,
  ...extra,
});

describe('StructuralLookupsComponent', () => {
  let list: ReturnType<typeof vi.fn>;
  let navigate: ReturnType<typeof vi.fn>;
  let open: ReturnType<typeof vi.fn>;

  function setup(kind: string | null, saved: StructuralLookup | undefined = undefined) {
    list = vi.fn((k: string) =>
      of(
        k === 'day-slots'
          ? [row('Morning', { required: true }), row('Evening', { active: false })]
          : [row('New', { required: true, color: '#1E88E5' }), row('Urgent')],
      ),
    );
    navigate = vi.fn(() => Promise.resolve(true));
    open = vi.fn(() => ({ afterClosed: () => of(saved) }));
    TestBed.configureTestingModule({
      imports: [
        StructuralLookupsComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: { repairs: { statuses: { New: 'New (on screen)' } } } },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: PlatformLookupsService, useValue: { list } },
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { queryParamMap: convertToParamMap(kind ? { kind } : {}) } },
        },
        { provide: Router, useValue: { navigate } },
        { provide: MatDialog, useValue: { open } },
        { provide: SnackbarService, useValue: { success: vi.fn(), error: vi.fn(), info: vi.fn() } },
      ],
    });
    const fixture = TestBed.createComponent(StructuralLookupsComponent);
    fixture.detectChanges();
    return {
      fixture,
      screen: fixture.componentInstance as unknown as {
        select(kind: (typeof STRUCTURAL_LOOKUPS)[number]): void;
        openEdit(row: StructuralLookup): void;
        openAdd(): void;
        shownAs(row: StructuralLookup): string | null;
      },
    };
  }

  it('opens the first lookup by default, with the screen name and the retire lock', () => {
    const { fixture, screen } = setup(null);

    expect(list).toHaveBeenCalledWith('repair-statuses');
    const rows = fixture.nativeElement.querySelectorAll('tr.lookup-row');
    expect(rows.length).toBe(2);
    expect(rows[0].querySelector('.lookup-required')).not.toBeNull();
    expect(rows[1].querySelector('.lookup-required')).toBeNull();
    expect(screen.shownAs(row('New'))).toBe('New (on screen)');
    expect(screen.shownAs(row('Urgent'))).toBeNull();
  });

  it('opens the lookup the address names and switches to another, keeping the address in step', () => {
    const { fixture, screen } = setup('day-slots');
    expect(list).toHaveBeenLastCalledWith('day-slots');
    expect(fixture.nativeElement.textContent).toContain('referenceLists.retired');

    screen.select(STRUCTURAL_LOOKUPS.find((k) => k.kind === 'vat-options')!);
    expect(list).toHaveBeenLastCalledWith('vat-options');
    expect(navigate).toHaveBeenCalledWith(
      [],
      expect.objectContaining({
        queryParams: { kind: 'vat-options' },
        replaceUrl: true,
      }),
    );
  });

  it('reloads the lookup once a row is saved, not when the dialog is cancelled', () => {
    const cancelled = setup(null);
    cancelled.screen.openEdit(row('Urgent'));
    expect(list).toHaveBeenCalledTimes(1);

    TestBed.resetTestingModule();
    const saved = setup(null, row('Urgent'));
    saved.screen.openEdit(row('Urgent'));
    expect(open).toHaveBeenCalled();
    expect(list).toHaveBeenCalledTimes(2);
  });

  it('adds a refrigerant, the one list that grows, and shows its warming potential', () => {
    const { fixture, screen } = setup('refrigerants', row('R999'));
    const text = () => fixture.nativeElement.textContent as string;
    expect(text()).toContain('structuralLookups.addRefrigerant');
    expect(text()).toContain('structuralLookups.gwp');
    expect(screen.shownAs(row('R32'))).toBe('R32');

    screen.openAdd();
    expect(open).toHaveBeenCalledTimes(1);
    expect(list).toHaveBeenCalledTimes(2);

    screen.select(STRUCTURAL_LOOKUPS[0]);
    fixture.detectChanges();
    expect(text()).not.toContain('structuralLookups.addRefrigerant');
  });
});
