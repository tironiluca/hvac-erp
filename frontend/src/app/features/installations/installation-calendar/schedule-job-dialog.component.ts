import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { provideNativeDateAdapter } from '@angular/material/core';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoModule } from '@jsverse/transloco';
import { UnscheduledJob } from '../../../core/models/appointment.model';
import { DaySlot } from '../../../core/models/installation.model';
import { Installer } from '../../../core/models/lookup.model';
import { LookupsService } from '../../../core/services/lookups.service';
import { toLocalDateIso } from '../../../core/utils/date.util';
import { offered } from '../../../core/utils/offered';
import { lasting, lengthInWords } from '../../../shared/planned-time/planned-time';
import { UntilFieldComponent } from '../../../shared/planned-time/until-field.component';
import { SelectablePipe } from '../../../shared/reference-lists/selectable.pipe';

export interface ScheduleJobData {
  job: UnscheduledJob;
  /** The day it was dropped on; null to choose one. */
  day: Date | null;
  installers: Installer[];
}

/** When a job is done and who goes; `day` is `yyyy-MM-dd`, `halfDays` the length of a longer one. */
export interface JobPlan {
  day: string;
  slot: DaySlot | null;
  halfDays?: number | null;
  installerIds: number[];
}

/** Asks when and who, for a job planned without dragging it onto a crew's day; closes with a {@link JobPlan}. */
@Component({
  selector: 'hvac-schedule-job-dialog',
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
    <h2 mat-dialog-title>{{ 'installations.calendar.jobs.dialogTitle' | transloco }}</h2>
    <form [formGroup]="form" (ngSubmit)="submit()">
      <mat-dialog-content class="plan">
        <p>
          {{ data.job.clientName }} · {{ data.job.reference }}
          @if (estimate; as length) {
            <br />{{
              'installations.calendar.jobs.dialogEstimate'
                | transloco: { length: (length.key | transloco: length.params) }
            }}
          }
        </p>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'installations.date' | transloco }}</mat-label>
          <input matInput [matDatepicker]="picker" [min]="earliest" formControlName="date" />
          <mat-datepicker-toggle matSuffix [for]="picker" />
          <mat-datepicker #picker />
          <mat-error>{{ 'installations.calendar.jobs.dateRequired' | transloco }}</mat-error>
        </mat-form-field>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'installations.slot' | transloco }}</mat-label>
          <mat-select
            [formControl]="visit ? form.controls.visitSlot : form.controls.slot"
            [canSelectNullableOptions]="visit"
          >
            @if (visit) {
              <mat-option [value]="null">{{ 'installations.anyTime' | transloco }}</mat-option>
            }
            @for (slot of offered(slots()); track slot.code) {
              <mat-option [value]="slot.code">{{
                'installations.slots.' + slot.code | transloco
              }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
        @if (visit) {
          <mat-form-field appearance="outline">
            <mat-label>{{ 'installations.calendar.jobs.installer' | transloco }}</mat-label>
            <mat-select formControlName="installerId">
              <mat-option [value]="null">{{
                'installations.calendar.noCrew' | transloco
              }}</mat-option>
              @for (
                person of data.installers | selectable: null : data.job.storeId;
                track person.id
              ) {
                <mat-option [value]="person.id">{{ person.name }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
        } @else {
          <hvac-until-field
            [date]="form.controls.date"
            [slot]="form.controls.slot"
            [halfDays]="form.controls.halfDays"
          />
          <mat-form-field appearance="outline">
            <mat-label>{{ 'installations.crew' | transloco }}</mat-label>
            <mat-select formControlName="installerIds" multiple>
              @for (
                person of data.installers | selectable: null : data.job.storeId;
                track person.id
              ) {
                <mat-option [value]="person.id">{{ person.name }}</mat-option>
              }
            </mat-select>
          </mat-form-field>
        }
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        <button mat-button type="button" mat-dialog-close>{{ 'common.cancel' | transloco }}</button>
        <button mat-flat-button type="submit">
          {{ 'installations.calendar.jobs.schedule' | transloco }}
        </button>
      </mat-dialog-actions>
    </form>
  `,
  styles: `
    .plan {
      display: flex;
      flex-direction: column;
      gap: 4px;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ScheduleJobDialogComponent {
  protected readonly data = inject<ScheduleJobData>(MAT_DIALOG_DATA);
  private dialogRef = inject<MatDialogRef<ScheduleJobDialogComponent, JobPlan>>(MatDialogRef);

  protected readonly visit = this.data.job.type === 'Repair';
  /** An installation is planned ahead; a visit already made may be recorded. */
  protected readonly earliest = this.visit ? null : new Date(new Date().setHours(0, 0, 0, 0));
  protected readonly offered = offered;
  protected readonly slots = toSignal(inject(LookupsService).getDaySlots(), { initialValue: [] });

  /** How long its quote makes it, which the plan starts from. */
  protected readonly estimate = this.data.job.estimatedHalfDays
    ? lengthInWords(this.data.job.estimatedHalfDays)
    : null;
  private readonly proposed = lasting('Morning', this.data.job.estimatedHalfDays);

  protected readonly form = new FormGroup({
    date: new FormControl<Date | null>(this.data.day, { validators: [Validators.required] }),
    slot: new FormControl<DaySlot>(this.proposed.slot, { nonNullable: true }),
    halfDays: new FormControl<number | null>(this.proposed.halfDays),
    visitSlot: new FormControl<DaySlot | null>(null),
    installerIds: new FormControl<number[]>([], { nonNullable: true }),
    installerId: new FormControl<number | null>(null),
  });

  protected submit(): void {
    const { date, slot, halfDays, visitSlot, installerIds, installerId } = this.form.getRawValue();
    if (this.form.invalid || !date) {
      this.form.markAllAsTouched();
      return;
    }
    this.dialogRef.close({
      day: toLocalDateIso(date),
      slot: this.visit ? visitSlot : slot,
      halfDays: this.visit ? null : halfDays,
      installerIds: this.visit ? (installerId === null ? [] : [installerId]) : installerIds,
    });
  }
}
