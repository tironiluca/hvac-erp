import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { provideNativeDateAdapter } from '@angular/material/core';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { TenantAdminService } from '../../../core/services/tenant-admin.service';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { COMPANY_FIELD_LIMITS, CompanyDetail } from '../../../core/models/admin.model';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { certificateState } from '../../../core/utils/certificate.util';
import { fromLocalDateIso, toLocalDateTimeIso } from '../../../core/utils/date.util';

/**
 * The current company's name, legal name, VAT number and F-Gas certificate, for its Admin. Suspending a company is
 * the platform administrator's call (Companies) and is not offered here.
 */
@Component({
  selector: 'hvac-company-settings',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatCardModule,
    MatDatepickerModule,
    MatFormFieldModule,
    MatInputModule,
    MatProgressSpinnerModule,
    TranslocoModule,
  ],
  providers: [provideNativeDateAdapter()],
  templateUrl: './company-settings.component.html',
  styleUrl: './company-settings.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CompanySettingsComponent {
  private admin = inject(TenantAdminService);
  private currentUser = inject(CurrentUserService);
  private snackbar = inject(SnackbarService);
  private transloco = inject(TranslocoService);

  protected readonly limits = COMPANY_FIELD_LIMITS;
  protected loading = signal(true);
  protected loadFailed = signal(false);
  protected saving = signal(false);

  /** What the server holds: the form goes back to it on revert and after a save. */
  private stored: CompanyDetail | null = null;

  protected form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    legalName: new FormControl('', { nonNullable: true }),
    vatNumber: new FormControl('', { nonNullable: true }),
    fGasCertificateNumber: new FormControl('', { nonNullable: true }),
    fGasCertificateExpiresOn: new FormControl<Date | null>(null),
  });

  /** Whether the certificate the server holds still counts: new F-Gas records quote only a valid one. */
  protected readonly certificate = signal<ReturnType<typeof certificateState>>('missing');

  constructor() {
    this.admin.getCompany().subscribe({
      next: (company) => {
        this.show(company);
        this.loading.set(false);
      },
      error: (err: unknown) => {
        this.loading.set(false);
        this.loadFailed.set(true);
        const message = apiErrorMessage(err, this.transloco.translate('admin.loadError'));
        if (message) this.snackbar.error(message);
      },
    });
  }

  save(): void {
    if (this.form.invalid || this.form.pristine || this.saving()) {
      return;
    }

    this.saving.set(true);
    const raw = this.form.getRawValue();
    const certificate = raw.fGasCertificateNumber.trim() || null;
    const expiresOn = certificate ? raw.fGasCertificateExpiresOn : null;
    this.admin
      .updateCompany({
        name: raw.name.trim(),
        legalName: raw.legalName.trim() || null,
        vatNumber: raw.vatNumber.trim() || null,
        fGasCertificateNumber: certificate,
        fGasCertificateExpiresOn: expiresOn && toLocalDateTimeIso(expiresOn),
      })
      .subscribe({
        next: (company) => {
          this.show(company);
          this.saving.set(false);
          this.snackbar.success(this.transloco.translate('admin.company.updated'));
          // The toolbar switcher and the pages that name the company read it from the profile.
          void this.currentUser.refresh();
        },
        error: (err: unknown) => {
          this.saving.set(false);
          const message = apiErrorMessage(err, this.transloco.translate('admin.saveError'));
          if (message) this.snackbar.error(message);
        },
      });
  }

  revert(): void {
    if (this.stored) {
      this.show(this.stored);
    }
  }

  private show(company: CompanyDetail): void {
    this.stored = company;
    this.certificate.set(
      certificateState(company.fGasCertificateNumber, company.fGasCertificateExpiresOn),
    );
    this.form.reset({
      name: company.name,
      legalName: company.legalName ?? '',
      vatNumber: company.vatNumber ?? '',
      fGasCertificateNumber: company.fGasCertificateNumber ?? '',
      fGasCertificateExpiresOn: fromLocalDateIso(company.fGasCertificateExpiresOn?.slice(0, 10)),
    });
  }
}
