import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormArray,
  FormControl,
  FormGroup,
  ReactiveFormsModule,
  Validators,
} from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { catchError, forkJoin, of } from 'rxjs';
import { UnitMatrix, UnitMatrixListItem } from '../../../core/models/catalogue.model';
import { Product } from '../../../core/models/lookup.model';
import { LookupsService } from '../../../core/services/lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { UnitMatricesService } from '../../../core/services/unit-matrices.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { ProductPickerComponent } from '../../../shared/product-picker/product-picker.component';
import { readCombinations, writeCombinations } from '../../../shared/unit-matrix/unit-matrix';
import { SettingsTrailService } from '../layout/settings-trail';

/** The most indoor units at once, as the API has it. */
const MAX_AT_ONCE = 20;

interface UnitRow {
  productId: FormControl<number>;
  name: FormControl<string>;
  active: FormControl<boolean>;
  size: FormControl<string>;
}

const readable = ({ value }: AbstractControl<string>) => {
  const read = readCombinations(value);
  return 'line' in read ? { [read.problem]: { line: read.line } } : null;
};

/**
 * What one outdoor unit takes: its indoor units with their sizes, how many at once, and the combinations of sizes,
 * typed or pasted from the manufacturer's table. It can start from another outdoor unit's, which is often the same range.
 */
@Component({
  selector: 'hvac-unit-matrix',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatProgressSpinnerModule,
    MatSelectModule,
    ProductPickerComponent,
    RouterLink,
    TranslocoModule,
  ],
  templateUrl: './unit-matrix.component.html',
  styleUrl: './unit-matrix.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UnitMatrixComponent {
  private readonly service = inject(UnitMatricesService);
  private readonly lookups = inject(LookupsService);
  private readonly snackbar = inject(SnackbarService);
  private readonly transloco = inject(TranslocoService);
  private readonly router = inject(Router);
  private readonly trail = inject(SettingsTrailService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly outdoorId = Number(inject(ActivatedRoute).snapshot.paramMap.get('productId'));

  protected readonly loading = signal(true);
  protected readonly saving = signal(false);
  protected readonly outdoor = signal<Product | null>(null);
  /** What the server holds: the form goes back to it on revert and after a save. */
  protected readonly stored = signal<UnitMatrix | null>(null);
  /** The other outdoor units it can start from. */
  protected readonly others = signal<UnitMatrixListItem[]>([]);

  protected readonly form = new FormGroup({
    maxIndoorUnits: new FormControl<number | null>(null, [
      Validators.min(1),
      Validators.max(MAX_AT_ONCE),
      Validators.pattern(/^\d+$/),
    ]),
    source: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(300)] }),
    units: new FormArray<FormGroup<UnitRow>>([]),
    combinations: new FormControl('', { nonNullable: true, validators: [readable] }),
  });
  /** The search that adds a unit; empty again after each. */
  protected readonly toAdd = new FormControl<number | null>(null);
  private readonly typed = toSignal(this.form.valueChanges);

  /** Why the form as typed cannot be saved, or is likely wrong, as a key under `admin.unitMatrices`. */
  protected readonly note = computed<{ key: string; params?: object; blocks: boolean } | null>(
    () => {
      this.typed();
      const { units, combinations: text, maxIndoorUnits } = this.form.getRawValue();
      const read = readCombinations(text);
      if ('line' in read) return null; // said under the field
      if (!units.length) return { key: 'noUnits', blocks: true };
      const { combinations } = read;
      const tooLong = combinations.find(
        (c) => maxIndoorUnits && c.sizes.split('+').length > maxIndoorUnits,
      );
      if (tooLong) return { key: 'tooLong', params: { sizes: tooLong.sizes }, blocks: true };
      const sizes = new Set(units.map((u) => u.size.trim().toUpperCase()));
      if (combinations.length && sizes.has('')) return { key: 'sizeMissing', blocks: true };
      const unused = [...new Set(combinations.flatMap((c) => c.sizes.split('+')))].filter(
        (size) => !sizes.has(size),
      );
      return unused.length
        ? { key: 'unusedSizes', params: { sizes: unused.join(', ') }, blocks: false }
        : null;
    },
  );
  protected readonly count = computed(() => {
    this.typed();
    const read = readCombinations(this.form.controls.combinations.value);
    return 'line' in read ? 0 : read.combinations.length;
  });

  // Not a field: the tests' build copies a constant into a field before it has its value.
  protected get maxAtOnce(): number {
    return MAX_AT_ONCE;
  }

  constructor() {
    this.destroyRef.onDestroy(() => this.trail.detail.set(null));
    forkJoin({
      found: this.lookups.getProducts({ ids: [this.outdoorId] }),
      matrix: this.service.get(this.outdoorId),
      others: this.service.list().pipe(catchError(() => of([]))),
    })
      .pipe(takeUntilDestroyed())
      .subscribe({
        next: ({ found, matrix, others }) => {
          this.outdoor.set(found[0] ?? null);
          this.trail.detail.set(this.name());
          this.others.set(others.filter((o) => o.productId !== this.outdoorId));
          this.show(matrix);
          this.loading.set(false);
        },
        error: (err: unknown) => {
          this.loading.set(false);
          this.fail(err, 'admin.loadError');
        },
      });
  }

  protected readonly name = computed(() => {
    const outdoor = this.outdoor();
    return outdoor && `${outdoor.brand} ${outdoor.model}`;
  });

  protected add(product: Product): void {
    this.toAdd.reset();
    const { units } = this.form.controls;
    if (!units.controls.some((u) => u.value.productId === product.id)) {
      units.push(this.row(product.id, `${product.brand} ${product.model}`, true, ''));
      this.form.markAsDirty();
    }
  }

  protected remove(index: number): void {
    this.form.controls.units.removeAt(index);
    this.form.markAsDirty();
  }

  /** Puts another outdoor unit's units and combinations in the form, to be changed and saved. */
  protected startFrom(productId: number): void {
    this.service
      .get(productId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (matrix) => {
          this.show(matrix, this.stored());
          this.form.markAsDirty();
        },
        error: (err: unknown) => this.fail(err, 'admin.loadError'),
      });
  }

  protected save(): void {
    const { maxIndoorUnits, source, units, combinations: text } = this.form.getRawValue();
    const read = readCombinations(text);
    if (
      this.form.invalid ||
      this.form.pristine ||
      this.saving() ||
      this.note()?.blocks ||
      'line' in read
    )
      return;
    this.saving.set(true);
    this.service
      .update(this.outdoorId, {
        maxIndoorUnits,
        source: source.trim() || null,
        indoorUnits: units.map((u) => ({ productId: u.productId, size: u.size.trim() || null })),
        combinations: read.combinations,
      })
      .subscribe({
        next: (matrix) => {
          this.show(matrix);
          this.saving.set(false);
          this.snackbar.success(this.transloco.translate('admin.unitMatrices.saved'));
        },
        error: (err: unknown) => {
          this.saving.set(false);
          this.fail(err, 'admin.saveError');
        },
      });
  }

  protected revert(): void {
    const stored = this.stored();
    if (stored) this.show(stored);
  }

  protected delete(): void {
    if (
      !window.confirm(
        this.transloco.translate('admin.unitMatrices.deletePrompt', { name: this.name() }),
      )
    )
      return;
    this.saving.set(true);
    this.service.delete(this.outdoorId).subscribe({
      next: () => {
        this.snackbar.success(this.transloco.translate('admin.unitMatrices.deleted'));
        void this.router.navigate(['/settings/company/unit-matrices']);
      },
      error: (err: unknown) => {
        this.saving.set(false);
        this.fail(err, 'admin.saveError');
      },
    });
  }

  private show(matrix: UnitMatrix, stored: UnitMatrix | null = matrix): void {
    this.stored.set(stored);
    const { units } = this.form.controls;
    units.clear({ emitEvent: false });
    for (const u of matrix.indoorUnits) {
      units.push(this.row(u.productId, `${u.brand} ${u.model}`, u.active, u.size ?? ''), {
        emitEvent: false,
      });
    }
    this.form.patchValue({
      maxIndoorUnits: matrix.maxIndoorUnits ?? null,
      source: matrix.source ?? '',
      combinations: writeCombinations(matrix.combinations),
    });
    this.form.markAsPristine();
  }

  private row(productId: number, name: string, active: boolean, size: string): FormGroup<UnitRow> {
    return new FormGroup<UnitRow>({
      productId: new FormControl(productId, { nonNullable: true }),
      name: new FormControl(name, { nonNullable: true }),
      active: new FormControl(active, { nonNullable: true }),
      size: new FormControl(size, {
        nonNullable: true,
        validators: [Validators.pattern(/^\s*[A-Za-z0-9.]{0,10}\s*$/)],
      }),
    });
  }

  private fail(err: unknown, key: string): void {
    const message = apiErrorMessage(err, this.transloco.translate(key));
    if (message) this.snackbar.error(message);
  }
}
