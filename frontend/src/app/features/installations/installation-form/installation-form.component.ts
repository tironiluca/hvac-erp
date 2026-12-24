import { DatePipe, DecimalPipe } from '@angular/common';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
} from '@angular/core';
import { provideNativeDateAdapter } from '@angular/material/core';
import { HttpErrorResponse } from '@angular/common/http';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import {
  MatAutocompleteModule,
  MatAutocompleteSelectedEvent,
} from '@angular/material/autocomplete';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import {
  Observable,
  catchError,
  debounceTime,
  distinctUntilChanged,
  forkJoin,
  map,
  of,
  startWith,
  switchMap,
} from 'rxjs';
import { InstallationsService } from '../../../core/services/installations.service';
import { ClientsService } from '../../../core/services/clients.service';
import { QuotesService } from '../../../core/services/quotes.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { isOver } from '../../../shared/appointment-status/appointment-status';
import { AppointmentStatusMenuComponent } from '../../../shared/appointment-status/appointment-status-menu.component';
import { ScheduleConflictsService } from '../../../shared/schedule-conflicts/schedule-conflicts.service';
import { Appointment } from '../../../core/models/appointment.model';
import { Client } from '../../../core/models/client.model';
import { Installer, LookupItem } from '../../../core/models/lookup.model';
import { QuoteDetail, QuoteListItem } from '../../../core/models/quote.model';
import { MAX_PAGE_SIZE } from '../../../core/models/paging.model';
import { FloorPlanSketch } from '../../../core/models/floor-plan-sketch.model';
import {
  DaySlot,
  InstallationEstimate,
  InstallationListItem,
  ScheduledInstallation,
  UpsertScheduledInstallationRequest,
} from '../../../core/models/installation.model';
import { FloorPlanSketchComponent } from '../../../shared/floor-plan-sketch/floor-plan-sketch.component';
import { lasting, lengthInWords } from '../../../shared/planned-time/planned-time';
import { UntilFieldComponent } from '../../../shared/planned-time/until-field.component';
import { UntilComponent } from '../../../shared/planned-time/until.component';
import { fromLocalDateIso, toLocalDateTimeIso } from '../../../core/utils/date.util';
import { openDocument } from '../../../core/utils/open-document';
import { offered } from '../../../core/utils/offered';
import { SelectablePipe } from '../../../shared/reference-lists/selectable.pipe';

/** Of a quote's other installations and its length, until they are loaded. */
const NOTHING_KNOWN: [InstallationListItem[], InstallationEstimate | null] = [[], null];

@Component({
  selector: 'hvac-installation-form',
  imports: [
    DatePipe,
    DecimalPipe,
    SelectablePipe,
    ReactiveFormsModule,
    RouterLink,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatAutocompleteModule,
    MatDatepickerModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    TranslocoModule,
    FloorPlanSketchComponent,
    AppointmentStatusMenuComponent,
    UntilComponent,
    UntilFieldComponent,
  ],
  providers: [provideNativeDateAdapter()],
  templateUrl: './installation-form.component.html',
  styleUrl: './installation-form.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InstallationFormComponent {
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private installationsService = inject(InstallationsService);
  private clientsService = inject(ClientsService);
  private quotesService = inject(QuotesService);
  private lookupsService = inject(LookupsService);
  private snackbar = inject(SnackbarService);
  private scheduleConflicts = inject(ScheduleConflictsService);
  private transloco = inject(TranslocoService);

  protected loading = signal(true);
  protected saving = signal(false);
  protected generatingPdf = signal(false);

  protected installationId = signal<number | null>(null);
  protected installation = signal<ScheduledInstallation | null>(null);

  protected installers = signal<Installer[]>([]);
  // Option set + order from `GET /api/lookups/day-slots`; labels via Transloco.
  protected daySlots = signal<LookupItem[]>([]);
  /** The slots offered: the active ones, plus the installation's own if it has been retired since. */
  protected readonly slotChoices = computed(() =>
    offered(this.daySlots(), this.installation()?.slot),
  );

  protected clientControl = new FormControl<Client | string | null>(null);
  protected clientOptions = signal<Client[]>([]);
  protected quoteOptions = signal<QuoteListItem[]>([]);
  protected quoteIdControl = new FormControl<number | null>(null, {
    validators: [Validators.required],
  });

  protected form = new FormGroup({
    date: new FormControl<Date | null>(null, { validators: [Validators.required] }),
    slot: new FormControl<DaySlot>('Morning', {
      nonNullable: true,
      validators: [Validators.required],
    }),
    halfDays: new FormControl<number | null>(null),
    notes: new FormControl(''),
    installerIds: new FormControl<number[]>([], { nonNullable: true }),
    floorPlanSketch: new FormControl<FloorPlanSketch | null>(null),
  });

  private readonly chosenQuoteId = toSignal(this.quoteIdControl.valueChanges);
  /** The quote to plan one more installation for (`?quoteId=`): there is none to choose. */
  protected readonly givenQuote = signal<QuoteDetail | null>(null);

  /** The other installations of the same quote: work done over several visits. */
  protected readonly sameQuote = signal<InstallationListItem[]>([]);

  /** How long the chosen quote takes to install, for a new installation. */
  private readonly estimate = signal<InstallationEstimate | null>(null);
  protected readonly estimated = computed(() => {
    const { hours, halfDays } = this.estimate() ?? {};
    return hours && halfDays ? { hours, length: lengthInWords(halfDays) } : null;
  });

  /** The store of the job, its quote's: whose installers are offered. Unknown until a quote is chosen. */
  protected readonly storeId = computed(
    () =>
      this.installation()?.storeId ??
      this.givenQuote()?.storeId ??
      this.quoteOptions().find((q) => q.id === this.chosenQuoteId())?.storeId,
  );

  /** Done or not done: its time and crew stay as they were. */
  protected readonly over = computed(() => isOver(this.installation()));

  constructor() {
    effect(() => {
      const { date, slot, halfDays, installerIds } = this.form.controls;
      for (const control of [date, slot, halfDays, installerIds]) {
        if (this.over()) control.disable({ emitEvent: false });
        else control.enable({ emitEvent: false });
      }
    });
    this.lookupsService.getInstallers().subscribe((installers) => this.installers.set(installers));
    this.lookupsService.getDaySlots().subscribe((slots) => this.daySlots.set(slots));

    this.clientControl.valueChanges
      .pipe(
        debounceTime(300),
        distinctUntilChanged(),
        switchMap((value) => {
          const term = typeof value === 'string' ? value : value?.fullName;
          return term && term.length >= 2 ? this.clientsService.search(term) : of([]);
        }),
      )
      .subscribe((results) => this.clientOptions.set(results));

    this.quoteIdControl.valueChanges
      .pipe(
        // Not the last quote's while this one's are on their way.
        switchMap((id) =>
          id
            ? forkJoin([this.ofQuote(id), this.estimateOf(id)]).pipe(startWith(NOTHING_KNOWN))
            : of(NOTHING_KNOWN),
        ),
        takeUntilDestroyed(),
      )
      .subscribe(([installations, estimate]) => {
        this.sameQuote.set(installations);
        this.estimate.set(estimate);
        this.proposeLength();
      });

    // From one installation of a quote to another the page stays, only the address changes.
    this.route.paramMap.pipe(takeUntilDestroyed()).subscribe((params) => {
      const id = Number(params.get('id')) || null;
      this.installationId.set(id);
      if (id) {
        this.open(id);
      } else {
        this.startNew(Number(this.route.snapshot.queryParamMap.get('quoteId')) || null);
      }
    });
  }

  private open(id: number): void {
    this.loading.set(true);
    this.installationsService.getById(id).subscribe((detail) => {
      if (this.installationId() !== id) return;
      this.populateForm(detail);
      this.installation.set(detail);
      this.quoteIdControl.setValue(detail.quoteId);
      this.loading.set(false);
    });
  }

  private startNew(quoteId: number | null): void {
    if (!quoteId) {
      this.loading.set(false);
      return;
    }
    this.quotesService.getById(quoteId).subscribe((quote) => {
      this.givenQuote.set(quote);
      this.quoteIdControl.setValue(quote.id);
      this.loading.set(false);
    });
  }

  /** How long a new installation takes by its quote; a saved one lasts as long as it was planned for. */
  private estimateOf(quoteId: number): Observable<InstallationEstimate | null> {
    return this.installationId()
      ? of(null)
      : this.quotesService.getInstallationEstimate(quoteId).pipe(catchError(() => of(null)));
  }

  /** Starts a new installation from the length its quote makes it, until the planner has chosen one. */
  private proposeLength(): void {
    const { slot, halfDays } = this.form.controls;
    if (this.installationId() || slot.dirty || halfDays.dirty) return;
    // One more of the same quote is for what is left, which nobody has said.
    const partly = this.sameQuote().some((i) => i.status !== 'NotDone');
    this.form.patchValue(lasting('Morning', partly ? null : this.estimate()?.halfDays));
  }

  /** The other installations of a quote, the first day first. */
  private ofQuote(quoteId: number) {
    return this.installationsService
      .list({ quoteId, sort: 'date:asc', size: MAX_PAGE_SIZE })
      .pipe(map((page) => page.items.filter((i) => i.id !== this.installationId())));
  }

  /** The status, and what goes with it; the form keeps what was typed, except when and who once it is over. */
  protected onStatus(saved: Appointment): void {
    const { status, statusReason, statusAt, rowVersion } = saved;
    if (isOver(saved)) this.showPlan(saved);
    this.installation.update((i) => i && { ...i, status, statusReason, statusAt, rowVersion });
  }

  /** Reads the installation again after someone else changed it. */
  protected refresh(): void {
    this.open(this.installationId()!);
  }

  protected displayClient(value: Client | string | null): string {
    return typeof value === 'string' ? value : (value?.fullName ?? '');
  }

  protected onClientSelected(event: MatAutocompleteSelectedEvent): void {
    const client = event.option.value as Client;
    this.clientControl.setValue(client);
    this.quoteIdControl.setValue(null);
    this.quoteOptions.set([]);
    this.quotesService
      .list({ clientId: client.id, status: 'Confirmed', size: MAX_PAGE_SIZE })
      .subscribe((page) => this.quoteOptions.set(page.items));
  }

  protected quoteLabel(quote: QuoteListItem): string {
    return `${this.quoteNumber(quote)} — ${quote.finalPrice.toFixed(2)} €`;
  }

  protected quoteNumber({
    number,
    version,
    revision,
  }: Pick<QuoteListItem, 'number' | 'version' | 'revision'>): string {
    return revision > 0 ? `${number}/${version}.${revision}` : `${number}/${version}`;
  }

  protected crewLabel(installation: InstallationListItem): string {
    return installation.installers.map((i) => i.name).join(', ');
  }

  protected async submit(): Promise<void> {
    const id = this.installationId();
    const quoteId = this.quoteIdControl.value;

    if (this.form.invalid || !quoteId || this.saving()) {
      this.form.markAllAsTouched();
      this.quoteIdControl.markAsTouched();
      return;
    }

    this.saving.set(true);
    const raw = this.form.getRawValue();

    const request: UpsertScheduledInstallationRequest = {
      quoteId,
      date: toLocalDateTimeIso(raw.date!),
      slot: raw.slot,
      halfDays: raw.halfDays,
      notes: raw.notes || undefined,
      installerIds: raw.installerIds,
      floorPlanSketch: raw.floorPlanSketch ?? null,
    };

    const save$ = this.scheduleConflicts.confirming((acceptConflicts) =>
      id
        ? this.installationsService.update(id, { ...request, acceptConflicts })
        : this.installationsService.create({
            ...request,
            another: this.sameQuote().length > 0,
            acceptConflicts,
          }),
    );
    save$.subscribe({
      next: (detail) => {
        this.saving.set(false);
        if (!detail) return;
        this.snackbar.success(
          this.transloco.translate(id ? 'installations.updated' : 'installations.created'),
        );
        if (id) {
          this.installation.set(detail);
        } else {
          this.router.navigate(['/installations', detail.id], { replaceUrl: true });
        }
      },
      error: (err: HttpErrorResponse) => {
        this.saving.set(false);
        const message =
          err.status === 400 && err.error?.detail
            ? err.error.detail
            : this.transloco.translate('installations.saveError');
        this.snackbar.error(message);
      },
    });
  }

  /** Opens the stored work order through a link issued for this click (it expires after a few minutes). */
  protected viewPdf(): void {
    const id = this.installationId();
    if (!id) return;
    openDocument(this.installationsService.getPdfUrl(id), () =>
      this.snackbar.error(this.transloco.translate('common.documentError')),
    );
  }

  protected generatePdf(): void {
    const id = this.installationId();
    if (!id) return;
    this.generatingPdf.set(true);
    this.installationsService.generatePdf(id).subscribe({
      next: (res) => {
        this.generatingPdf.set(false);
        this.installation.update((i) => (i ? { ...i, hasReportPdf: true } : i));
        window.open(res.url, '_blank');
      },
      error: () => {
        this.generatingPdf.set(false);
        this.snackbar.error(this.transloco.translate('installations.pdfError'));
      },
    });
  }

  protected deleteInstallation(): void {
    const id = this.installationId();
    if (!id || !window.confirm(this.transloco.translate('installations.deletePrompt'))) return;
    this.installationsService.delete(id).subscribe(() => {
      this.snackbar.success(this.transloco.translate('installations.deleted'));
      this.router.navigate(['/installations']);
    });
  }

  /** Puts in the form when it is and who goes. */
  private showPlan({
    date,
    slot,
    halfDays,
    installers,
  }: Appointment | ScheduledInstallation): void {
    this.form.patchValue({
      date: fromLocalDateIso(date.slice(0, 10)),
      slot: slot ?? undefined,
      halfDays,
      installerIds: installers.map((i) => i.id),
    });
  }

  private populateForm(detail: ScheduledInstallation): void {
    this.showPlan(detail);
    this.form.patchValue({
      notes: detail.notes ?? '',
      floorPlanSketch: detail.floorPlanSketch ?? null,
    });
  }
}
