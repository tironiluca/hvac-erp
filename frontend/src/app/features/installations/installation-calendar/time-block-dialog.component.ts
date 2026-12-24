import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { MatButtonModule } from '@angular/material/button';
import { provideNativeDateAdapter } from '@angular/material/core';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { Appointment } from '../../../core/models/appointment.model';
import { DaySlot } from '../../../core/models/installation.model';
import { Installer } from '../../../core/models/lookup.model';
import { AppointmentsService } from '../../../core/services/appointments.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { fromLocalDateIso, toLocalDateIso } from '../../../core/utils/date.util';
import { offered } from '../../../core/utils/offered';
import { UntilFieldComponent } from '../../../shared/planned-time/until-field.component';
import { SelectablePipe } from '../../../shared/reference-lists/selectable.pipe';
import {
  ScheduleConflictsService,
  scheduleConflicts,
} from '../../../shared/schedule-conflicts/schedule-conflicts.service';

export interface TimeBlockData {
  /** What is reserved already, with the day, time and people it is being moved to; null for a new one. */
  block: Appointment | null;
  /** The store it is, or will be, in: its installers are offered. */
  storeId: number | null;
  installers: Installer[];
  /** False shows it without a way to change it. */
  editable: boolean;
}

/** What became of it: saved, given back, or changed by someone else first, so what is on screen is old. */
export type TimeBlockOutcome = { saved: Appointment } | { removed: number } | 'outdated';

/** Reserves time without a job, or changes or gives back what is reserved; stays open until that worked. */
@Component({
  selector: 'hvac-time-block-dialog',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatDatepickerModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    SelectablePipe,
    TranslocoModule,
    UntilFieldComponent,
  ],
  providers: [provideNativeDateAdapter()],
  template: `
    <h2 mat-dialog-title>
      {{
        (data.block
          ? 'installations.calendar.reserved.title'
          : 'installations.calendar.reserved.new'
        ) | transloco
      }}
    </h2>
    <form [formGroup]="form" (ngSubmit)="submit()">
      <mat-dialog-content class="block">
        <mat-form-field appearance="outline">
          <mat-label>{{ 'installations.calendar.reserved.purpose' | transloco }}</mat-label>
          <input matInput formControlName="notes" maxlength="200" />
          <mat-error>{{ 'installations.calendar.reserved.purposeRequired' | transloco }}</mat-error>
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'installations.date' | transloco }}</mat-label>
          <input matInput [matDatepicker]="picker" formControlName="date" />
          <mat-datepicker-toggle matSuffix [for]="picker" />
          <mat-datepicker #picker />
          <mat-error>{{ 'installations.calendar.reserved.dateRequired' | transloco }}</mat-error>
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'installations.slot' | transloco }}</mat-label>
          <mat-select formControlName="slot">
            @for (slot of offered(slots(), data.block?.slot); track slot.code) {
              <mat-option [value]="slot.code">{{
                'installations.slots.' + slot.code | transloco
              }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
        <hvac-until-field
          [date]="form.controls.date"
          [slot]="form.controls.slot"
          [halfDays]="form.controls.halfDays"
        />
        <mat-form-field appearance="outline">
          <mat-label>{{ 'installations.crew' | transloco }}</mat-label>
          <mat-select formControlName="installerIds" multiple>
            @for (person of data.installers | selectable: people : data.storeId; track person.id) {
              <mat-option [value]="person.id">{{ person.name }}</mat-option>
            }
          </mat-select>
          <mat-error>{{ 'installations.calendar.reserved.crewRequired' | transloco }}</mat-error>
        </mat-form-field>
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        @if (data.block && data.editable) {
          <button
            mat-button
            type="button"
            class="block__remove"
            [disabled]="saving()"
            (click)="remove(data.block)"
          >
            {{ 'installations.calendar.reserved.remove' | transloco }}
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
    .block {
      display: flex;
      flex-direction: column;
      gap: 4px;
    }

    .block__remove {
      margin-right: auto;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class TimeBlockDialogComponent {
  protected readonly data = inject<TimeBlockData>(MAT_DIALOG_DATA);
  private dialogRef =
    inject<MatDialogRef<TimeBlockDialogComponent, TimeBlockOutcome>>(MatDialogRef);
  private appointments = inject(AppointmentsService);
  private conflicts = inject(ScheduleConflictsService);
  private snackbar = inject(SnackbarService);
  private transloco = inject(TranslocoService);

  protected readonly offered = offered;
  protected readonly slots = toSignal(inject(LookupsService).getDaySlots(), { initialValue: [] });
  protected readonly saving = signal(false);
  /** Those on it stay in the list although retired since. */
  protected readonly people = this.data.block?.installers.map((i) => i.id) ?? [];

  protected readonly form = new FormGroup({
    notes: new FormControl(this.data.block?.notes ?? '', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/\S/)],
    }),
    date: new FormControl<Date | null>(fromLocalDateIso(this.data.block?.date.slice(0, 10)), [
      Validators.required,
    ]),
    slot: new FormControl<DaySlot>(this.data.block?.slot ?? 'FullDay', { nonNullable: true }),
    halfDays: new FormControl<number | null>(this.data.block?.halfDays ?? null),
    installerIds: new FormControl<number[]>(this.people, {
      nonNullable: true,
      validators: [Validators.required],
    }),
  });

  constructor() {
    if (!this.data.editable) this.form.disable();
  }

  protected submit(): void {
    const { notes, date, slot, halfDays, installerIds } = this.form.getRawValue();
    if (this.form.invalid || !date || this.saving()) {
      this.form.markAllAsTouched();
      return;
    }
    this.saving.set(true);
    this.conflicts
      .confirming((acceptConflicts) =>
        this.appointments.saveBlock(this.data.block?.id ?? null, {
          notes: notes.trim(),
          date: `${toLocalDateIso(date)}T00:00:00`,
          slot,
          halfDays,
          installerIds,
          rowVersion: this.data.block?.rowVersion ?? null,
          acceptConflicts,
        }),
      )
      .subscribe({
        next: (saved) => {
          this.saving.set(false);
          if (saved) this.dialogRef.close({ saved });
        },
        error: (error: unknown) => this.failed(error, 'installations.calendar.reserved.saveError'),
      });
  }

  protected remove(block: Appointment): void {
    if (!window.confirm(this.transloco.translate('installations.calendar.reserved.removePrompt')))
      return;
    this.saving.set(true);
    this.appointments.deleteBlock(block.id).subscribe({
      next: () => this.dialogRef.close({ removed: block.id }),
      error: (error: unknown) => this.failed(error, 'installations.calendar.reserved.removeError'),
    });
  }

  private failed(error: unknown, fallback: string): void {
    this.saving.set(false);
    // Changed or given back by someone else meanwhile: what this shows is no longer there to save.
    const gone =
      error instanceof HttpErrorResponse && (error.status === 404 || error.status === 409);
    if (gone && !scheduleConflicts(error)) {
      this.dialogRef.close('outdated');
      return;
    }
    const message = apiErrorMessage(error, this.transloco.translate(fallback));
    if (message) this.snackbar.error(message);
  }
}
