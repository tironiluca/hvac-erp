import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { ControlValueAccessor, FormControl, NgControl, ReactiveFormsModule } from '@angular/forms';
import {
  MatAutocompleteModule,
  MatAutocompleteSelectedEvent,
} from '@angular/material/autocomplete';
import { ErrorStateMatcher } from '@angular/material/core';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { TranslocoModule } from '@jsverse/transloco';
import {
  catchError,
  combineLatest,
  debounceTime,
  distinctUntilChanged,
  map,
  of,
  startWith,
  switchMap,
} from 'rxjs';
import { Product, ProductCategory } from '../../core/models/lookup.model';
import { LookupsService } from '../../core/services/lookups.service';

/** Options shown at once; one more is asked for to know whether the search should be narrowed. */
export const PICKER_PAGE = 20;

/** How a unit reads in the picker: brand and model, then gas and capacity when known. */
export function productLabel(p: Product): string {
  const details = [p.refrigerantGas, p.maxBtu ? `${p.maxBtu} BTU` : null].filter(Boolean);
  return [`${p.brand} ${p.model}`, ...details].join(' — ');
}

/**
 * A catalogue unit chosen by typing: the server searches brand, model and EAN (`GET /api/lookups/products`),
 * so a catalogue of any size costs one small page per pause in typing. The control's value is the
 * product id; each unit picked is also emitted, so the form can price it without loading the catalogue.
 */
@Component({
  selector: 'hvac-product-picker',
  imports: [
    ReactiveFormsModule,
    MatAutocompleteModule,
    MatFormFieldModule,
    MatInputModule,
    TranslocoModule,
  ],
  templateUrl: './product-picker.component.html',
  styles: ':host { display: block; } mat-form-field { width: 100%; }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductPickerComponent implements ControlValueAccessor {
  private readonly lookups = inject(LookupsService);
  private readonly ngControl = inject(NgControl, { self: true, optional: true });

  readonly category = input.required<ProductCategory>();
  readonly label = input.required<string>();
  /** Units already known to the form (the saved quote's, those picked before), by id, for the label. */
  readonly known = input<ReadonlyMap<number, Product>>(new Map());
  /** Offer only these units, such as those the outdoor unit chosen still takes; null offers any. */
  readonly within = input<ReadonlySet<number> | null>(null);
  /** The same units in the same order, so that an equal set is not searched again; null for any. */
  private readonly ids = computed(
    () => {
      const within = this.within();
      return within && [...within].sort((a, b) => a - b);
    },
    { equal: (a, b) => a?.join() === b?.join() },
  );
  protected readonly nothingFits = computed(() => this.ids()?.length === 0);
  /** A unit was picked from the options; the control already has its id. */
  readonly picked = output<Product>();

  protected readonly text = new FormControl<string | Product>('', { nonNullable: true });
  protected readonly options = signal<Product[]>([]);
  protected readonly hasMore = signal(false);
  protected readonly loading = signal(false);
  protected readonly failed = signal(false);
  private readonly value = signal<number | null>(null);
  protected readonly selectedLabel = computed(() => {
    const id = this.value();
    const product = id === null ? undefined : this.known().get(id);
    return product ? productLabel(product) : '';
  });

  /** The outer control's error shows on the inner input, as a mat-select would show it. */
  protected readonly errorState: ErrorStateMatcher = {
    isErrorState: () =>
      !!this.ngControl?.invalid && !!(this.ngControl.touched || this.ngControl.dirty),
  };
  protected readonly displayWith = (value: string | Product | null): string =>
    typeof value === 'string' ? value : value ? productLabel(value) : '';

  private onChange: (id: number | null) => void = () => {};
  private onTouched: () => void = () => {};

  constructor() {
    if (this.ngControl) {
      this.ngControl.valueAccessor = this;
    }

    // The label of the chosen unit, once the form knows it (a saved quote's units load after the form).
    effect(() => {
      const label = this.selectedLabel();
      if (typeof this.text.value !== 'object' && label && this.text.value === '') {
        this.text.setValue(label, { emitEvent: false });
      }
    });

    const term$ = this.text.valueChanges.pipe(
      map((v) => (typeof v === 'string' ? v.trim() : null)),
      startWith(''),
      debounceTime(250),
      distinctUntilChanged(),
    );
    combineLatest([term$, toObservable(this.ids)])
      .pipe(
        switchMap(([term, within]) => {
          // A picked option puts the product itself in the box: nothing to search.
          if (term === null) {
            return of(null);
          }
          if (within?.length === 0) {
            return of([] as Product[]);
          }
          // The box showing the chosen unit's label is not a search: offer the first page.
          const search = term === this.selectedLabel() ? '' : term;
          this.loading.set(true);
          this.failed.set(false);
          return this.lookups
            .getProducts({
              category: this.category(),
              search,
              limit: PICKER_PAGE + 1,
              ...(within && { within }),
            })
            .pipe(
              catchError(() => {
                this.failed.set(true);
                return of([] as Product[]);
              }),
            );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((found) => {
        this.loading.set(false);
        if (found) {
          this.options.set(found.slice(0, PICKER_PAGE));
          this.hasMore.set(found.length > PICKER_PAGE);
        }
      });
  }

  protected select(event: MatAutocompleteSelectedEvent): void {
    const product = event.option.value as Product;
    this.value.set(product.id);
    this.onChange(product.id);
    this.picked.emit(product);
  }

  /** Leaving the box with half a search in it puts the chosen unit's label back. */
  protected blur(): void {
    this.onTouched();
    if (typeof this.text.value === 'string' && this.text.value !== this.selectedLabel()) {
      this.text.setValue(this.selectedLabel(), { emitEvent: false });
    }
  }

  writeValue(id: number | null): void {
    this.value.set(id ?? null);
    this.text.setValue(this.selectedLabel(), { emitEvent: false });
  }

  registerOnChange(fn: (id: number | null) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }

  setDisabledState(disabled: boolean): void {
    if (disabled) {
      this.text.disable({ emitEvent: false });
    } else {
      this.text.enable({ emitEvent: false });
    }
  }
}
