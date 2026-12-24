import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormControl,
  FormGroup,
  ReactiveFormsModule,
  Validators,
} from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { AttentionLimits } from '../../../core/models/admin.model';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { TenantAdminService } from '../../../core/services/tenant-admin.service';
import { apiErrorMessage } from '../../../core/utils/api-error';

/** The most a limit may be, as the API has it. */
const MAX_DAYS = 730;
const MAX_HOURS = 720;

const whole = (most: number, ...more: (typeof Validators.required)[]) =>
  new FormControl(1, {
    nonNullable: true,
    validators: [
      Validators.required,
      Validators.min(1),
      Validators.max(most),
      Validators.pattern(/^\d+$/),
      ...more,
    ],
  });

/** Otherwise a quote would stop counting before it is without news. */
const moreThanIdle = (control: AbstractControl) =>
  control.parent && control.value <= control.parent.get('idleQuoteDays')!.value
    ? { tooFew: true }
    : null;

/** From when on something counts under *Needs attention*, for the company's Admin. */
@Component({
  selector: 'hvac-attention-limits',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatProgressSpinnerModule,
    TranslocoModule,
  ],
  templateUrl: './attention-limits.component.html',
  styleUrl: './attention-limits.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AttentionLimitsComponent {
  private admin = inject(TenantAdminService);
  private currentUser = inject(CurrentUserService);
  private snackbar = inject(SnackbarService);
  private transloco = inject(TranslocoService);

  protected readonly loading = signal(true);
  protected readonly loadFailed = signal(false);
  protected readonly saving = signal(false);

  /** What the server holds: the form goes back to it on revert and after a save. */
  private stored: AttentionLimits | null = null;

  protected readonly form = new FormGroup({
    idleQuoteDays: whole(MAX_DAYS),
    quoteDays: whole(MAX_DAYS, moreThanIdle),
    appointmentDays: whole(MAX_DAYS),
    stalledExportHours: whole(MAX_HOURS),
  });

  /** Orders wait for an ERP only where there is one. */
  protected readonly fields = computed(() => [
    { key: 'idleQuoteDays', max: MAX_DAYS, unit: 'days' } as const,
    { key: 'quoteDays', max: MAX_DAYS, unit: 'days' } as const,
    { key: 'appointmentDays', max: MAX_DAYS, unit: 'days' } as const,
    ...(this.currentUser.modules().has('Erp')
      ? [{ key: 'stalledExportHours', max: MAX_HOURS, unit: 'hours' } as const]
      : []),
  ]);

  constructor() {
    const { idleQuoteDays, quoteDays } = this.form.controls;
    idleQuoteDays.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => {
      quoteDays.updateValueAndValidity();
      // Its error is the other field's doing: say so at once.
      if (idleQuoteDays.dirty) quoteDays.markAsTouched();
    });
    this.admin.getAttentionLimits().subscribe({
      next: (limits) => {
        this.show(limits);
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
    this.admin.updateAttentionLimits(this.form.getRawValue()).subscribe({
      next: (limits) => {
        this.show(limits);
        this.saving.set(false);
        this.snackbar.success(this.transloco.translate('admin.attentionLimits.updated'));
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

  private show(limits: AttentionLimits): void {
    this.stored = limits;
    this.form.reset(limits);
  }

  private fail(err: unknown, key: string): void {
    const message = apiErrorMessage(err, this.transloco.translate(key));
    if (message) this.snackbar.error(message);
  }
}
