import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
  viewChild,
} from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { toSignal } from '@angular/core/rxjs-interop';
import {
  FormControl,
  FormGroup,
  FormGroupDirective,
  ReactiveFormsModule,
  Validators,
} from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { catchError, map, Observable, of } from 'rxjs';
import { FGasRecordsService } from '../../core/services/fgas-records.service';
import { LookupsService } from '../../core/services/lookups.service';
import { SnackbarService } from '../../core/services/snackbar.service';
import { FGasRecord } from '../../core/models/fgas-record.model';
import { apiErrorMessage } from '../../core/utils/api-error';
import { certificateState } from '../../core/utils/certificate.util';
import { selectableEntries } from '../reference-lists/selectable.pipe';
import { FGasVoidDialogComponent } from './fgas-void-dialog.component';

const INITIAL_CHARGE = 'InitialCharge';
const LEAK_CHECK = 'LeakCheck';

/** The offered entries of a lookup; none when it cannot be read. */
const offered = <T extends { active: boolean }>(entries$: Observable<T[]>): Observable<T[]> =>
  entries$.pipe(
    map((entries) => entries.filter((e) => e.active)),
    catchError(() => of([])),
  );

/**
 * The F-Gas records of a quote or a repair, and the form that adds one: what was done, with which gas and
 * how much of it, what a leak check found and who did the work. A record is never edited; a wrong one is
 * voided.
 */
@Component({
  selector: 'hvac-fgas-records-section',
  imports: [
    ReactiveFormsModule,
    DatePipe,
    DecimalPipe,
    MatFormFieldModule,
    MatInputModule,
    MatCheckboxModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatSelectModule,
    TranslocoModule,
  ],
  templateUrl: './fgas-records-section.component.html',
  styleUrl: './fgas-records-section.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FGasRecordsSectionComponent {
  quoteId = input<number | null>(null);
  repairId = input<number | null>(null);
  /** The store of the quote or repair: technicians who work only for another one are not offered. */
  storeId = input<number | null>(null);

  private fgasService = inject(FGasRecordsService);
  private lookups = inject(LookupsService);
  private dialog = inject(MatDialog);
  private snackbar = inject(SnackbarService);
  private transloco = inject(TranslocoService);

  protected readonly refrigerants = toSignal(offered(this.lookups.getRefrigerants()), {
    initialValue: [],
  });
  protected readonly types = toSignal(offered(this.lookups.getFGasRecordTypes()), {
    initialValue: [],
  });
  private readonly installers = toSignal(offered(this.lookups.getInstallers()), {
    initialValue: [],
  });
  protected readonly technicians = computed(() =>
    selectableEntries(this.installers(), null, this.storeId()),
  );

  protected loading = signal(true);
  protected adding = signal(false);
  protected records = signal<FGasRecord[]>([]);

  protected form = new FormGroup({
    type: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    gasType: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    kilogramsOfGas: new FormControl<number | null>(null),
    leakFound: new FormControl<boolean | null>(null, { validators: [Validators.required] }),
    technicianId: new FormControl<number | null>(null),
    hasExtraCharge: new FormControl(false, { nonNullable: true }),
  });
  private readonly formDirective = viewChild(FormGroupDirective);
  private readonly values = toSignal(
    this.form.valueChanges.pipe(map(() => this.form.getRawValue())),
    { initialValue: this.form.getRawValue() },
  );

  /** What the chosen type does to the gas; null until one is chosen. */
  protected readonly movement = computed(
    () => this.types().find((t) => t.code === this.values().type)?.movement ?? null,
  );
  protected readonly isLeakCheck = computed(() => this.values().type === LEAK_CHECK);
  /** Tonnes of CO₂ equivalent of the kilograms entered, as the record will keep them. */
  protected readonly co2 = computed(() => {
    const { gasType, kilogramsOfGas } = this.values();
    const gwp = this.refrigerants().find((r) => r.code === gasType)?.gwp;
    return kilogramsOfGas && gwp !== undefined ? (kilogramsOfGas * gwp) / 1000 : null;
  });
  protected readonly technician = computed(
    () => this.technicians().find((t) => t.id === this.values().technicianId) ?? null,
  );
  /** The technician's certificate as the record will keep it: null when it has none valid today. */
  protected readonly certificate = computed(() => {
    const t = this.technician();
    const state = certificateState(t?.fGasCertificateNumber, t?.fGasCertificateExpiresOn);
    return state === 'missing' || state === 'expired' ? null : t!.fGasCertificateNumber;
  });

  constructor() {
    effect(() => {
      const quoteId = this.quoteId();
      const repairId = this.repairId();
      const load$ = quoteId
        ? this.fgasService.getForQuote(quoteId)
        : repairId
          ? this.fgasService.getForRepair(repairId)
          : null;

      if (!load$) {
        this.loading.set(false);
        return;
      }

      // A new installation nearly always starts with its first charge; on a repair it has to be said.
      this.form.controls.type.setValue(quoteId ? INITIAL_CHARGE : '');
      load$.subscribe((records) => {
        this.records.set(records);
        this.loading.set(false);
      });
    });

    // Only what applies to the type is asked: no kilograms for a check, a result only for one.
    effect(() => {
      const { kilogramsOfGas, leakFound } = this.form.controls;
      const movement = this.movement();
      if (movement === 'None') {
        kilogramsOfGas.disable();
      } else {
        kilogramsOfGas.setValidators([
          Validators.required,
          Validators.min(movement === 'Recovery' ? 0 : 0.01),
        ]);
        kilogramsOfGas.enable();
      }
      if (this.isLeakCheck()) leakFound.enable();
      else leakFound.disable();
    });
  }

  protected add(): void {
    if (this.form.invalid || this.adding()) {
      this.form.markAllAsTouched();
      return;
    }

    const raw = this.form.getRawValue();
    const movement = this.movement();
    this.adding.set(true);
    this.fgasService
      .create({
        quoteId: this.quoteId() ?? undefined,
        repairId: this.repairId() ?? undefined,
        gasType: raw.gasType,
        type: raw.type,
        kilogramsOfGas: movement === 'None' ? 0 : (raw.kilogramsOfGas as number),
        hasExtraCharge: movement === 'Charge' && raw.hasExtraCharge,
        technicianId: raw.technicianId,
        leakFound: this.isLeakCheck() ? raw.leakFound : null,
      })
      .subscribe({
        next: (record) => {
          this.adding.set(false);
          this.records.update((records) => [record, ...records]);
          // The next record of a job is usually the same person's, on the same gas.
          this.formDirective()?.resetForm({
            type: this.quoteId() ? INITIAL_CHARGE : '',
            gasType: raw.gasType,
            kilogramsOfGas: null,
            leakFound: null,
            technicianId: raw.technicianId,
            hasExtraCharge: false,
          });
        },
        error: (err: unknown) => {
          this.adding.set(false);
          const message = apiErrorMessage(err, this.transloco.translate('fgas.saveError'));
          if (message) this.snackbar.error(message);
        },
      });
  }

  /** Asks why, then voids a record made in error: it stays in the list, marked. */
  protected voidRecord(record: FGasRecord): void {
    this.dialog
      .open<FGasVoidDialogComponent, FGasRecord, string>(FGasVoidDialogComponent, {
        data: record,
        width: '480px',
      })
      .afterClosed()
      .subscribe((reason) => {
        if (!reason) return;
        this.fgasService.void(record.id, reason).subscribe({
          next: (voided) =>
            this.records.update((records) => records.map((r) => (r.id === voided.id ? voided : r))),
          error: (err: unknown) => {
            const message = apiErrorMessage(err, this.transloco.translate('fgas.void.error'));
            if (message) this.snackbar.error(message);
          },
        });
      });
  }
}
