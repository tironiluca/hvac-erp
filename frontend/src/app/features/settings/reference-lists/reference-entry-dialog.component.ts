import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormArray,
  FormControl,
  FormGroup,
  ReactiveFormsModule,
  ValidatorFn,
  Validators,
} from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { provideNativeDateAdapter } from '@angular/material/core';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { RouterLink } from '@angular/router';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { combineLatest, map, Observable } from 'rxjs';
import { Installer } from '../../../core/models/lookup.model';
import { ListEntry, ReferenceListsService } from '../../../core/services/reference-lists.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { fromLocalDateIso } from '../../../core/utils/date.util';
import { CalendarLinkComponent } from './calendar-link.component';
import { IncentiveSchemeExampleComponent } from './incentive-scheme-example.component';
import { ProductPhotoComponent } from './product-photo.component';
import { ProductPricesComponent } from './product-prices.component';
import {
  MAX_DISCOUNT_TIERS,
  ReferenceField,
  ReferenceListConfig,
  ReferenceOption,
  ReferenceOptions,
  ReferenceOptionsLoader,
  ReferenceValues,
  referenceBody,
  severalStores,
  visibleFields,
} from './reference-lists';

export interface ReferenceEntryDialogData {
  config: ReferenceListConfig;
  /** The entry to edit; absent to add one. */
  entry?: ListEntry;
  /** Told when something is saved while the dialog stays open (a photo, a calendar's address). */
  changed?: () => void;
}

export type ReferenceEntryDialogResult = 'saved' | 'deleted';

/**
 * Adds or edits one entry of a list, retires it (Active off, where the list retires entries) or
 * deletes it. The API refuses to delete an entry a record names (409, with the reason, shown as is).
 * An entry the config marks `locked` (a service item the pricing reads) keeps its Active flag and
 * offers no Delete. A field that does not apply to the values entered so far (the parameters of an
 * incentive scheme's other calculation) is hidden, and disabled so it cannot hold the form back.
 */
@Component({
  selector: 'hvac-reference-entry-dialog',
  imports: [
    CalendarLinkComponent,
    ReactiveFormsModule,
    MatDialogModule,
    MatButtonModule,
    MatDatepickerModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatProgressSpinnerModule,
    MatSelectModule,
    MatSlideToggleModule,
    RouterLink,
    TranslocoModule,
    IncentiveSchemeExampleComponent,
    ProductPhotoComponent,
    ProductPricesComponent,
  ],
  providers: [provideNativeDateAdapter()],
  templateUrl: './reference-entry-dialog.component.html',
  styleUrl: './reference-entry-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReferenceEntryDialogComponent {
  private readonly dialogRef = inject(
    MatDialogRef<ReferenceEntryDialogComponent, ReferenceEntryDialogResult>,
  );
  private readonly lists = inject(ReferenceListsService);
  private readonly loader = inject(ReferenceOptionsLoader);
  private readonly snackbar = inject(SnackbarService);
  private readonly transloco = inject(TranslocoService);
  protected readonly data = inject<ReferenceEntryDialogData>(MAT_DIALOG_DATA);

  protected readonly config = this.data.config;
  protected readonly texts = `referenceLists.${this.config.kind}`;
  protected readonly isEdit = !!this.data.entry;
  /** Why the entry can be neither retired nor deleted (a key under `referenceLists`), if so. */
  protected readonly locked = this.data.entry
    ? (this.config.locked?.(this.data.entry) ?? null)
    : null;
  protected readonly busy = signal(false);
  /** The lists the select fields pick from, by source; only those this form needs are loaded. */
  private readonly optionLists = toSignal(
    combineLatest(
      [...new Set(this.config.fields.flatMap((f) => f.options ?? []))].map((source) =>
        this.loader.load(source).pipe(map((options) => [source, options] as const)),
      ),
    ).pipe(map((lists) => new Map<ReferenceOptions, ReferenceOption[]>(lists))),
  );
  protected readonly form = new FormGroup<Record<string, AbstractControl>>(
    Object.fromEntries([
      ...this.config.fields.map((field) => [field.key, this.control(field)] as const),
      ...(this.config.retire
        ? [
            [
              'active',
              new FormControl<boolean>(
                { value: this.data.entry?.active ?? true, disabled: !!this.locked },
                { nonNullable: true },
              ),
            ] as const,
          ]
        : []),
    ]),
  );

  private readonly values = toSignal<ReferenceValues, ReferenceValues>(
    this.form.valueChanges.pipe(map(() => this.form.getRawValue())),
    { initialValue: this.form.getRawValue() },
  );
  /** The fields that apply to the values entered so far. */
  protected readonly fields = computed(() =>
    visibleFields(this.config, this.values()).filter(
      (f) => f.options !== 'stores' || severalStores(this.optionLists()?.get('stores')),
    ),
  );
  /** The entry the form describes, for its worked example. */
  protected readonly draft = computed(() => referenceBody(this.config, this.values()));

  constructor() {
    this.applyVisibility();
    this.form.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => this.applyVisibility());
  }

  /** Whether the entry being edited keeps this field as it is. */
  protected isFixed(field: ReferenceField): boolean {
    const { fixedOnEdit } = field;
    return (
      !!this.data.entry &&
      (typeof fixedOnEdit === 'function' ? fixedOnEdit(this.data.entry) : !!fixedOnEdit)
    );
  }

  // Not a field: the tests' build copies an imported constant into a field before it has its value.
  protected get maxTiers(): number {
    return MAX_DISCOUNT_TIERS;
  }

  protected options(field: ReferenceField): ReferenceOption[] {
    const options = (field.options && this.optionLists()?.get(field.options)) ?? [];
    const saved = (this.data.entry as unknown as ReferenceValues | undefined)?.[field.key];
    return options.filter((o) => o.active !== false || o.id === saved);
  }

  /** The outdoor unit being edited, whose indoor units are entered on a screen of their own; null for anything else. */
  protected get outdoorId(): number | null {
    const entry = this.data.entry as { id: number; category?: string | null } | undefined;
    return this.config.kind === 'products' && entry?.category === 'Outdoor' ? entry.id : null;
  }

  /** The installer being edited, who can be given an address for their calendar; null for anything else, and once retired. */
  protected get installer(): Installer | null {
    const entry = this.data.entry as Installer | undefined;
    return this.config.kind === 'installers' && entry?.active ? entry : null;
  }

  /** Whether the entry being edited has a photo; one is added once the entry exists. */
  protected get hasPhoto(): boolean {
    return (this.data.entry as { hasPhoto?: boolean } | undefined)?.hasPhoto === true;
  }

  protected tiers(key: string): FormArray<FormControl<number | null>> {
    return this.form.controls[key] as FormArray<FormControl<number | null>>;
  }

  protected addStep(key: string): void {
    const steps = this.tiers(key);
    if (steps.length < this.maxTiers) {
      steps.push(
        this.step(
          this.config.fields.find((f) => f.key === key)!,
          null,
        ),
      );
    }
  }

  protected removeStep(key: string, index: number): void {
    this.tiers(key).removeAt(index);
  }

  protected submit(): void {
    if (this.form.invalid || this.busy()) {
      this.form.markAllAsTouched();
      return;
    }
    const body = referenceBody(this.config, this.form.getRawValue());
    const { kind } = this.config;
    const save$: Observable<ListEntry> = this.isEdit
      ? this.lists.update(kind, this.data.entry!.id, body)
      : this.lists.create(kind, body);
    this.run(save$, this.isEdit ? 'updated' : 'created', 'saved');
  }

  protected remove(): void {
    const entry = this.data.entry;
    if (!entry || this.busy()) return;
    const name = this.config.name(entry);
    if (!window.confirm(this.transloco.translate('referenceLists.deletePrompt', { name }))) return;
    this.run(this.lists.delete(this.config.kind, entry.id), 'deleted', 'deleted');
  }

  protected cancel(): void {
    this.dialogRef.close();
  }

  private run(
    request$: Observable<unknown>,
    message: 'created' | 'updated' | 'deleted',
    result: ReferenceEntryDialogResult,
  ): void {
    this.busy.set(true);
    request$.subscribe({
      next: () => {
        this.snackbar.success(this.transloco.translate(`referenceLists.${message}`));
        this.dialogRef.close(result);
      },
      error: (err: unknown) => {
        this.busy.set(false);
        const fallback = this.transloco.translate('admin.saveError');
        const text = apiErrorMessage(err, fallback);
        if (text) this.snackbar.error(text);
      },
    });
  }

  private control(field: ReferenceField): AbstractControl {
    const saved = (this.data.entry as unknown as ReferenceValues | undefined)?.[
      field.property ?? field.key
    ];
    if (field.type === 'tiers') {
      const steps = (saved as number[] | undefined) ?? [];
      return new FormArray(steps.map((value) => this.step(field, value)));
    }
    if (field.type === 'date') {
      return new FormControl<Date | null>(
        fromLocalDateIso((saved as string | null | undefined)?.slice(0, 10)),
      );
    }
    const value = this.isEdit ? saved : field.initial;
    if (field.type === 'bool') {
      return new FormControl<boolean>(value === true, { nonNullable: true });
    }
    const validators: ValidatorFn[] = [];
    if (field.required) validators.push(Validators.required);
    if (field.maxLength) validators.push(Validators.maxLength(field.maxLength));
    if (field.pattern) validators.push(Validators.pattern(field.pattern));
    if (field.type === 'email') validators.push(Validators.email);
    if (field.type === 'int') validators.push(Validators.pattern(/^\d+$/));
    if (field.min !== undefined) validators.push(Validators.min(field.min));
    if (field.max !== undefined) validators.push(Validators.max(field.max));
    if (field.decimals !== undefined) {
      validators.push(Validators.pattern(new RegExp(`^-?\\d+(\\.\\d{1,${field.decimals}})?$`)));
    }
    const numeric = field.type === 'int' || field.type === 'decimal' || field.type === 'select';
    return new FormControl(
      { value: value ?? (numeric ? null : ''), disabled: this.isFixed(field) },
      validators,
    );
  }

  /** Disables the controls of the fields that do not apply, so they are neither checked nor required. */
  private applyVisibility(): void {
    const visible = new Set(visibleFields(this.config, this.form.getRawValue()));
    for (const field of this.config.fields.filter((f) => f.visible)) {
      const control = this.form.controls[field.key];
      const enable = visible.has(field) && !this.isFixed(field);
      if (enable !== control.enabled) {
        if (enable) control.enable({ emitEvent: false });
        else control.disable({ emitEvent: false });
      }
    }
  }

  /** One rung of a discount ladder. */
  private step(field: ReferenceField, value: number | null): FormControl<number | null> {
    const validators: ValidatorFn[] = [Validators.required];
    if (field.min !== undefined) validators.push(Validators.min(field.min));
    if (field.max !== undefined) validators.push(Validators.max(field.max));
    return new FormControl<number | null>(value, validators);
  }
}
