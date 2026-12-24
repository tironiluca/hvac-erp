import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { provideNativeDateAdapter } from '@angular/material/core';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { DayOff, HalfDay } from '../../../core/models/day-off.model';
import { Installer } from '../../../core/models/lookup.model';
import { DaysOffService } from '../../../core/services/days-off.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { fromLocalDateIso, toLocalDateTimeIso } from '../../../core/utils/date.util';
import { SelectablePipe } from '../../../shared/reference-lists/selectable.pipe';
import { ScheduleConflictsService } from '../../../shared/schedule-conflicts/schedule-conflicts.service';

export interface DayOffData {
  /** What is entered already; null for a new entry. */
  entry: DayOff | null;
  installers: Installer[];
  /** False shows it without a way to change it. */
  editable: boolean;
}

type Kind = 'Closure' | 'Leave';

/** Enters a closure of the company or someone's leave, or changes or removes it. Closes with true when the list changed. */
@Component({
  selector: 'hvac-day-off-dialog',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatButtonToggleModule,
    MatCheckboxModule,
    MatDatepickerModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    SelectablePipe,
    TranslocoModule,
  ],
  providers: [provideNativeDateAdapter()],
  template: `
    <h2 mat-dialog-title>{{ (data.entry ? 'daysOff.title' : 'daysOff.new') | transloco }}</h2>
    <form [formGroup]="form" (ngSubmit)="submit()">
      <mat-dialog-content class="off">
        <mat-button-toggle-group
          class="off__kind"
          formControlName="kind"
          hideSingleSelectionIndicator
          [attr.aria-label]="'daysOff.kind' | transloco"
        >
          <mat-button-toggle value="Closure">{{
            'daysOff.kinds.Closure' | transloco
          }}</mat-button-toggle>
          <mat-button-toggle value="Leave">{{
            'daysOff.kinds.Leave' | transloco
          }}</mat-button-toggle>
        </mat-button-toggle-group>

        @if (values().kind === 'Closure') {
          <mat-form-field appearance="outline">
            <mat-label>{{ 'daysOff.name' | transloco }}</mat-label>
            <input matInput formControlName="name" maxlength="100" />
            <mat-error>{{ 'daysOff.nameRequired' | transloco }}</mat-error>
          </mat-form-field>
        } @else {
          <mat-form-field appearance="outline">
            <mat-label>{{ 'installations.calendar.jobs.installer' | transloco }}</mat-label>
            <mat-select formControlName="installerId">
              @for (
                person of data.installers | selectable: data.entry?.installerId;
                track person.id
              ) {
                <mat-option [value]="person.id">{{ person.name }}</mat-option>
              }
            </mat-select>
            <mat-hint>{{ 'daysOff.noReason' | transloco }}</mat-hint>
            <mat-error>{{ 'daysOff.installerRequired' | transloco }}</mat-error>
          </mat-form-field>
        }

        <mat-form-field appearance="outline">
          <mat-label>{{ 'daysOff.firstDay' | transloco }}</mat-label>
          <input matInput [matDatepicker]="firstPicker" formControlName="firstDay" />
          <mat-datepicker-toggle matSuffix [for]="firstPicker" />
          <mat-datepicker #firstPicker />
          <mat-error>{{ 'installations.calendar.reserved.dateRequired' | transloco }}</mat-error>
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'daysOff.lastDay' | transloco }}</mat-label>
          <input
            matInput
            [matDatepicker]="lastPicker"
            [min]="values().firstDay"
            formControlName="lastDay"
          />
          <mat-datepicker-toggle matSuffix [for]="lastPicker" />
          <mat-datepicker #lastPicker />
          <mat-hint>{{ 'daysOff.lastDayHint' | transloco }}</mat-hint>
          <mat-error>{{ 'daysOff.lastDayInvalid' | transloco }}</mat-error>
        </mat-form-field>

        @if (singleDay()) {
          <mat-form-field appearance="outline">
            <mat-label>{{ 'installations.slot' | transloco }}</mat-label>
            <mat-select formControlName="slot">
              @for (slot of slots; track slot) {
                <mat-option [value]="slot">{{
                  'installations.slots.' + slot | transloco
                }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
        }
        @if (values().kind === 'Closure') {
          <mat-checkbox formControlName="everyYear">{{
            'daysOff.everyYear' | transloco
          }}</mat-checkbox>
        }
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        @if (data.entry && data.editable) {
          <button
            mat-button
            type="button"
            class="off__remove"
            [disabled]="saving()"
            (click)="remove(data.entry)"
          >
            {{ 'daysOff.remove' | transloco }}
          </button>
        }
        <button mat-button type="button" mat-dialog-close>
          {{ (data.editable ? 'common.cancel' : 'common.close') | transloco }}
        </button>
        @if (data.editable) {
          <button mat-flat-button type="submit" [disabled]="saving()">
            {{ 'common.save' | transloco }}
          </button>
        }
      </mat-dialog-actions>
    </form>
  `,
  styles: `
    .off {
      display: flex;
      flex-direction: column;
      gap: 8px;
    }

    .off__kind {
      flex: none;
      align-self: flex-start;
      margin-bottom: 8px;
    }

    .off__remove {
      margin-right: auto;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DayOffDialogComponent {
  protected readonly data = inject<DayOffData>(MAT_DIALOG_DATA);
  private dialogRef = inject<MatDialogRef<DayOffDialogComponent, boolean>>(MatDialogRef);
  private daysOff = inject(DaysOffService);
  private conflicts = inject(ScheduleConflictsService);
  private snackbar = inject(SnackbarService);
  private transloco = inject(TranslocoService);

  protected readonly slots = ['FullDay', 'Morning', 'Afternoon'] as const;
  protected readonly saving = signal(false);

  private readonly firstDay = fromLocalDateIso(this.data.entry?.firstDay.slice(0, 10));
  private readonly lastDay = fromLocalDateIso(this.data.entry?.lastDay.slice(0, 10));

  protected readonly form = new FormGroup({
    kind: new FormControl<Kind>(
      this.data.entry && this.data.entry.installerId !== null ? 'Leave' : 'Closure',
      { nonNullable: true },
    ),
    name: new FormControl(this.data.entry?.name ?? '', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/\S/)],
    }),
    installerId: new FormControl<number | null>(this.data.entry?.installerId ?? null, [
      Validators.required,
    ]),
    firstDay: new FormControl<Date | null>(this.firstDay, [Validators.required]),
    lastDay: new FormControl<Date | null>(
      this.lastDay?.getTime() === this.firstDay?.getTime() ? null : this.lastDay,
    ),
    slot: new FormControl<HalfDay | 'FullDay'>(this.data.entry?.slot ?? 'FullDay', {
      nonNullable: true,
    }),
    everyYear: new FormControl(this.data.entry?.everyYear ?? false, { nonNullable: true }),
  });
  protected readonly values = toSignal(this.form.valueChanges, { initialValue: this.form.value });
  /** Only a single day can be off for half of it. */
  protected readonly singleDay = computed(() => {
    const { firstDay, lastDay } = this.values();
    return !lastDay || lastDay.getTime() === firstDay?.getTime();
  });

  constructor() {
    if (!this.data.editable) this.form.disable();
  }

  protected submit(): void {
    const { kind, name, installerId, firstDay, lastDay, slot, everyYear } = this.form.getRawValue();
    const closure = kind === 'Closure';
    // The field of the other kind is not on screen: what it holds is neither checked nor sent.
    const {
      name: nameField,
      installerId: installerField,
      firstDay: firstField,
      lastDay: lastField,
    } = this.form.controls;
    const fields = [closure ? nameField : installerField, firstField, lastField];
    if (fields.some((field) => field.invalid) || !firstDay || this.saving()) {
      fields.forEach((field) => field.markAsTouched());
      return;
    }
    this.saving.set(true);
    this.conflicts
      .confirming((acceptConflicts) =>
        this.daysOff.save(this.data.entry?.id ?? null, {
          installerId: closure ? null : installerId,
          name: closure ? name.trim() : null,
          firstDay: toLocalDateTimeIso(firstDay),
          lastDay: lastDay && toLocalDateTimeIso(lastDay),
          slot: slot === 'FullDay' || !this.singleDay() ? null : slot,
          everyYear: closure && everyYear,
          acceptConflicts,
        }),
      )
      .subscribe({
        next: (saved) => {
          this.saving.set(false);
          if (saved) this.dialogRef.close(true);
        },
        error: (error: unknown) => this.failed(error, 'daysOff.saveError'),
      });
  }

  protected remove(entry: DayOff): void {
    if (!window.confirm(this.transloco.translate('daysOff.removePrompt'))) return;
    this.saving.set(true);
    this.daysOff.delete(entry.id).subscribe({
      next: () => this.dialogRef.close(true),
      error: (error: unknown) => this.failed(error, 'daysOff.removeError'),
    });
  }

  private failed(error: unknown, fallback: string): void {
    this.saving.set(false);
    const message = apiErrorMessage(error, this.transloco.translate(fallback));
    if (message) this.snackbar.error(message);
    // Removed by someone else meanwhile: the list that still has it is old.
    if (error instanceof HttpErrorResponse && error.status === 404) this.dialogRef.close(true);
  }
}
