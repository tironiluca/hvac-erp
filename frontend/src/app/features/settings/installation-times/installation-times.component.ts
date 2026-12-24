import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { RouterLink } from '@angular/router';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { InstallationTimes } from '../../../core/models/admin.model';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { TenantAdminService } from '../../../core/services/tenant-admin.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { lengthInWords, MAX_HALF_DAYS } from '../../../shared/planned-time/planned-time';

/** The most hours one piece of work may take, as the API has it. */
const MAX_HOURS = 100;
const TWO_DECIMALS = Validators.pattern(/^\d+(\.\d{1,2})?$/);

const hours = (least: number, most: number, ...more: (typeof Validators.required)[]) =>
  new FormControl<number | null>(null, {
    validators: [Validators.min(least), Validators.max(most), TWO_DECIMALS, ...more],
  });

/**
 * How long the company's work takes, for its Admin: a crew's hours for each piece of what a quote has. An example
 * under them says what they make of a small job.
 */
@Component({
  selector: 'hvac-installation-times',
  imports: [
    DecimalPipe,
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatProgressSpinnerModule,
    RouterLink,
    TranslocoModule,
  ],
  templateUrl: './installation-times.component.html',
  styleUrl: './installation-times.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InstallationTimesComponent {
  private admin = inject(TenantAdminService);
  private snackbar = inject(SnackbarService);
  private transloco = inject(TranslocoService);

  protected readonly loading = signal(true);
  protected readonly loadFailed = signal(false);
  protected readonly saving = signal(false);

  /** What the server holds: the form goes back to it on revert and after a save. */
  private stored: InstallationTimes | null = null;

  protected readonly form = new FormGroup({
    outdoorUnitHours: hours(0, MAX_HOURS, Validators.required),
    indoorUnitHours: hours(0, MAX_HOURS, Validators.required),
    preparedIndoorUnitHours: hours(0, MAX_HOURS),
    airOutletHours: hours(0, MAX_HOURS, Validators.required),
    hoursPerDay: hours(0.01, 24, Validators.required),
  });

  protected readonly fields = [
    { key: 'outdoorUnitHours', max: MAX_HOURS, hint: null },
    { key: 'indoorUnitHours', max: MAX_HOURS, hint: null },
    { key: 'preparedIndoorUnitHours', max: MAX_HOURS, hint: 'preparedHint' },
    { key: 'airOutletHours', max: MAX_HOURS, hint: null },
    { key: 'hoursPerDay', max: 24, hint: 'hoursPerDayHint' },
  ] as const;

  private readonly typed = toSignal(this.form.valueChanges);

  /** One outdoor unit and three indoor ones by the hours typed; null while there is no estimate. */
  protected readonly example = computed(() => {
    const { outdoorUnitHours, indoorUnitHours, hoursPerDay } = this.typed() ?? {};
    const total = (outdoorUnitHours ?? 0) + 3 * (indoorUnitHours ?? 0);
    if (total <= 0 || !hoursPerDay || hoursPerDay <= 0) return null;
    return {
      hours: total,
      length: lengthInWords(Math.min(Math.ceil((total * 2) / hoursPerDay), MAX_HALF_DAYS)),
    };
  });

  constructor() {
    this.admin.getInstallationTimes().subscribe({
      next: (times) => {
        this.show(times);
        this.loading.set(false);
      },
      error: (err: unknown) => {
        this.loading.set(false);
        this.loadFailed.set(true);
        this.fail(err, 'admin.loadError');
      },
    });
  }

  protected save(): void {
    if (this.form.invalid || this.form.pristine || this.saving()) return;
    this.saving.set(true);
    const {
      outdoorUnitHours,
      indoorUnitHours,
      preparedIndoorUnitHours,
      airOutletHours,
      hoursPerDay,
    } = this.form.getRawValue();
    this.admin
      .updateInstallationTimes({
        outdoorUnitHours: outdoorUnitHours!,
        indoorUnitHours: indoorUnitHours!,
        preparedIndoorUnitHours,
        airOutletHours: airOutletHours!,
        hoursPerDay: hoursPerDay!,
      })
      .subscribe({
        next: (times) => {
          this.show(times);
          this.saving.set(false);
          this.snackbar.success(this.transloco.translate('admin.installationTimes.updated'));
        },
        error: (err: unknown) => {
          this.saving.set(false);
          this.fail(err, 'admin.saveError');
        },
      });
  }

  protected revert(): void {
    if (this.stored) this.show(this.stored);
  }

  private show(times: InstallationTimes): void {
    this.stored = times;
    this.form.reset(times);
  }

  private fail(err: unknown, key: string): void {
    const message = apiErrorMessage(err, this.transloco.translate(key));
    if (message) this.snackbar.error(message);
  }
}
