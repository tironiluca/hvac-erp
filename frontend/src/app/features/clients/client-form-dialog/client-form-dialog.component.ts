import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { HttpErrorResponse } from '@angular/common/http';
import { ReactiveFormsModule, FormControl, FormGroup, Validators } from '@angular/forms';
import { MatDialogModule, MatDialogRef, MAT_DIALOG_DATA } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import {
  MatAutocompleteModule,
  MatAutocompleteSelectedEvent,
} from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { RouterLink } from '@angular/router';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import {
  Observable,
  catchError,
  debounceTime,
  distinctUntilChanged,
  firstValueFrom,
  merge,
  of,
  switchMap,
} from 'rxjs';
import { ClientsService } from '../../../core/services/clients.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { Client, ClientMatch, UpsertClientRequest } from '../../../core/models/client.model';
import { ClientSource } from '../../../core/models/lookup.model';
import { StaleRecordService } from '../../../shared/stale-record/stale-record.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { safeFileName, saveFile } from '../../../core/utils/save-file';
import { SelectablePipe } from '../../../shared/reference-lists/selectable.pipe';

export interface ClientFormDialogData {
  client?: Client;
}

@Component({
  selector: 'hvac-client-form-dialog',
  imports: [
    SelectablePipe,
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatAutocompleteModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    RouterLink,
    TranslocoModule,
  ],
  templateUrl: './client-form-dialog.component.html',
  styleUrl: './client-form-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ClientFormDialogComponent {
  private dialogRef = inject(MatDialogRef<ClientFormDialogComponent>);
  private clientsService = inject(ClientsService);
  private lookupsService = inject(LookupsService);
  private snackbar = inject(SnackbarService);
  private staleRecord = inject(StaleRecordService);
  protected isAdmin = inject(CurrentUserService).isAdmin;
  private transloco = inject(TranslocoService);
  protected data = inject<ClientFormDialogData>(MAT_DIALOG_DATA);

  protected readonly isEdit = !!this.data.client;
  /** The version what is in the form comes from. */
  private openedVersion = this.data.client?.rowVersion;
  protected submitting = signal(false);
  protected exporting = signal(false);
  protected clientSources = signal<ClientSource[]>([]);
  protected referralOptions = signal<Client[]>([]);
  /** Who this client may already be, by what was typed. */
  protected readonly matches = signal<ClientMatch[]>([]);
  protected readonly surelyKnown = computed(() => this.matches().some((m) => m.strong));

  protected form = new FormGroup({
    code: new FormControl(this.data.client?.code ?? '', {
      nonNullable: true,
      validators: [Validators.required],
    }),
    fullName: new FormControl(this.data.client?.fullName ?? '', {
      nonNullable: true,
      validators: [Validators.required],
    }),
    address: new FormControl(this.data.client?.address ?? ''),
    city: new FormControl(this.data.client?.city ?? ''),
    phone: new FormControl(this.data.client?.phone ?? ''),
    mobile: new FormControl(this.data.client?.mobile ?? ''),
    email: new FormControl(this.data.client?.email ?? '', { validators: [Validators.email] }),
    taxCode: new FormControl(this.data.client?.taxCode ?? ''),
    shippingAddress: new FormControl(this.data.client?.shippingAddress ?? ''),
    shippingCity: new FormControl(this.data.client?.shippingCity ?? ''),
    sourceId: new FormControl<number | null>(this.data.client?.sourceId ?? null),
  });

  /** Holds a `Client` once selected from the autocomplete, or a plain search string while typing. */
  protected referralControl = new FormControl<Client | string | null>(null);

  constructor() {
    this.lookupsService.getClientSources().subscribe((sources) => this.clientSources.set(sources));

    const referredById = this.data.client?.referredByClientId;
    if (referredById) {
      this.clientsService
        .getById(referredById)
        .subscribe((referrer) => this.referralControl.setValue(referrer));
    }

    this.referralControl.valueChanges
      .pipe(
        debounceTime(300),
        distinctUntilChanged(),
        switchMap((value) => {
          const term = typeof value === 'string' ? value : value?.fullName;
          return term && term.length >= 2 ? this.clientsService.search(term) : of([]);
        }),
      )
      .subscribe((results) =>
        this.referralOptions.set(results.filter((c) => c.id !== this.data.client?.id)),
      );

    const { taxCode, phone, mobile, email } = this.form.controls;
    merge(taxCode.valueChanges, phone.valueChanges, mobile.valueChanges, email.valueChanges)
      .pipe(
        debounceTime(400),
        switchMap(() => this.findMatches()),
        takeUntilDestroyed(),
      )
      .subscribe((matches) => this.matches.set(matches));
  }

  /** A help, not a condition: when it cannot be asked, there is nobody to show. */
  private findMatches(): Observable<ClientMatch[]> {
    const { taxCode, phone, mobile, email } = this.form.getRawValue();
    if (![taxCode, phone, mobile, email].some((value) => value?.trim())) {
      return of([]);
    }
    return this.clientsService
      .findMatches({ taxCode, phone, mobile, email, exceptId: this.data.client?.id })
      .pipe(catchError(() => of([])));
  }

  /** Whether to go on although someone else has the tax code that was typed. */
  private async isAnotherClient(): Promise<boolean> {
    const taxCode = this.form.controls.taxCode;
    if (!taxCode.dirty || !taxCode.value) {
      return true;
    }
    this.matches.set(await firstValueFrom(this.findMatches()));
    const known = this.matches().find((m) => m.strong);
    return (
      !known ||
      window.confirm(
        this.transloco.translate('clients.matches.confirm', {
          name: known.fullName,
          code: known.code,
        }),
      )
    );
  }

  displayReferral(value: Client | string | null): string {
    return typeof value === 'string' ? value : (value?.fullName ?? '');
  }

  onReferralSelected(event: MatAutocompleteSelectedEvent): void {
    this.referralControl.setValue(event.option.value as Client);
  }

  clearReferral(): void {
    this.referralControl.setValue(null);
  }

  async submit(): Promise<void> {
    if (this.form.invalid || this.submitting()) {
      return;
    }

    this.submitting.set(true);
    if (!(await this.isAnotherClient())) {
      this.submitting.set(false);
      return;
    }
    const raw = this.form.getRawValue();
    const referral = this.referralControl.value;

    const request: UpsertClientRequest = {
      code: raw.code,
      fullName: raw.fullName,
      address: raw.address || undefined,
      city: raw.city || undefined,
      phone: raw.phone || undefined,
      mobile: raw.mobile || undefined,
      email: raw.email || undefined,
      taxCode: raw.taxCode || undefined,
      shippingAddress: raw.shippingAddress || undefined,
      shippingCity: raw.shippingCity || undefined,
      sourceId: raw.sourceId ?? undefined,
      referredByClientId: typeof referral === 'object' && referral ? referral.id : undefined,
    };

    const id = this.data.client?.id;
    const save$: Observable<Client | null> = id
      ? this.staleRecord.saving(
          (rowVersion) => this.clientsService.update(id, { ...request, rowVersion }),
          this.openedVersion,
          {
            link: ['/clients', id],
            reload: () => this.showAsSaved(id),
          },
        )
      : this.clientsService.create(request);

    save$.subscribe({
      next: (client) => {
        if (!client) {
          this.submitting.set(false); // someone else's edit is there: nothing was saved
          return;
        }
        this.snackbar.success(
          this.transloco.translate(this.isEdit ? 'clients.updated' : 'clients.created'),
        );
        this.dialogRef.close(client);
      },
      error: (err: HttpErrorResponse) => {
        const key = err.status === 409 ? 'clients.duplicateCode' : 'clients.saveError';
        this.snackbar.error(this.transloco.translate(key));
        this.submitting.set(false);
      },
    });
  }

  /** Shows the client as it is saved now, dropping what was typed here. */
  private showAsSaved(id: number): void {
    this.clientsService.getById(id).subscribe((client) => {
      this.openedVersion = client.rowVersion;
      this.form.reset(client);
      const referrer = client.referredByClientId;
      if (referrer)
        this.clientsService.getById(referrer).subscribe((c) => this.referralControl.setValue(c));
      else this.referralControl.setValue(null);
    });
  }

  /** Admin-only hard delete; the API refuses (400) while the client still has quotes or repairs. */
  deleteClient(): void {
    const client = this.data.client;
    if (
      !client ||
      this.submitting() ||
      !window.confirm(this.transloco.translate('clients.deletePrompt'))
    ) {
      return;
    }
    this.submitting.set(true);
    this.clientsService.delete(client.id).subscribe({
      next: () => {
        this.snackbar.success(this.transloco.translate('clients.deleted'));
        this.dialogRef.close(true);
      },
      error: (err: HttpErrorResponse) => {
        this.submitting.set(false);
        if (err.status === 400) {
          this.snackbar.error(this.transloco.translate('clients.deleteBlocked'));
        } else if (err.status !== 403) {
          this.snackbar.error(this.transloco.translate('clients.deleteError'));
        }
      },
    });
  }

  /**
   * Admin-only: everything held about the client, for a data-access request, saved as a JSON file.
   * The export is recorded in the audit trail.
   */
  exportData(): void {
    const client = this.data.client;
    if (!client || this.exporting()) {
      return;
    }
    this.exporting.set(true);
    this.clientsService.exportData(client.id).subscribe({
      next: (data) => {
        this.exporting.set(false);
        saveFile(
          new Blob([JSON.stringify(data, null, 2)], { type: 'application/json' }),
          safeFileName(`client-${client.code}-data.json`),
        );
      },
      error: (err: unknown) => {
        this.exporting.set(false);
        const message = apiErrorMessage(err, this.transloco.translate('clients.exportError'));
        if (message) {
          this.snackbar.error(message);
        }
      },
    });
  }

  cancel(): void {
    this.dialogRef.close();
  }
}
