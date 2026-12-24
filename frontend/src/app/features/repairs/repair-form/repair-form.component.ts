import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { provideNativeDateAdapter } from '@angular/material/core';
import { HttpErrorResponse } from '@angular/common/http';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { FormArray, FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatCheckboxModule } from '@angular/material/checkbox';
import {
  MatAutocompleteModule,
  MatAutocompleteSelectedEvent,
} from '@angular/material/autocomplete';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatChipsModule } from '@angular/material/chips';
import { MatTooltipModule } from '@angular/material/tooltip';
import { DatePipe, DecimalPipe } from '@angular/common';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { Observable, debounceTime, distinctUntilChanged, of, switchMap } from 'rxjs';
import { FGasRecordsSectionComponent } from '../../../shared/fgas-records-section/fgas-records-section.component';
import { FloorPlanSketchComponent } from '../../../shared/floor-plan-sketch/floor-plan-sketch.component';
import { RepairsService } from '../../../core/services/repairs.service';
import { ClientsService } from '../../../core/services/clients.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { isOver } from '../../../shared/appointment-status/appointment-status';
import { AppointmentStatusMenuComponent } from '../../../shared/appointment-status/appointment-status-menu.component';
import { ScheduleConflictsService } from '../../../shared/schedule-conflicts/schedule-conflicts.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { Appointment } from '../../../core/models/appointment.model';
import { Client } from '../../../core/models/client.model';
import {
  Installer,
  RepairStatusLookup,
  ServiceItem as ServiceItemLookup,
} from '../../../core/models/lookup.model';
import { offered } from '../../../core/utils/offered';
import { FloorPlanSketch } from '../../../core/models/floor-plan-sketch.model';
import { DaySlot } from '../../../core/models/installation.model';
import {
  RepairDetail,
  RepairScheduleEntry,
  RepairStatus,
  RepairType,
  SaveRepairScheduleEntryRequest,
  UpsertRepairRequest,
} from '../../../core/models/repair.model';
import { StaleRecordService } from '../../../shared/stale-record/stale-record.service';
import { REPAIR_STATUSES, repairStatusColorClass } from '../repair-status';
import { fromLocalDateIso, toLocalDateTimeIso } from '../../../core/utils/date.util';
import { openDocument } from '../../../core/utils/open-document';
import { SelectablePipe } from '../../../shared/reference-lists/selectable.pipe';
import { CurrentUserService } from '../../../core/services/current-user.service';

type ServiceItemGroup = FormGroup<{
  serviceItemId: FormControl<number | null>;
  quantity: FormControl<number>;
}>;

@Component({
  selector: 'hvac-repair-form',
  imports: [
    AppointmentStatusMenuComponent,
    SelectablePipe,
    ReactiveFormsModule,
    RouterLink,
    DatePipe,
    DecimalPipe,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatCheckboxModule,
    MatAutocompleteModule,
    MatDatepickerModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatChipsModule,
    MatTooltipModule,
    TranslocoModule,
    FGasRecordsSectionComponent,
    FloorPlanSketchComponent,
  ],
  providers: [provideNativeDateAdapter()],
  templateUrl: './repair-form.component.html',
  styleUrl: './repair-form.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RepairFormComponent {
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private repairsService = inject(RepairsService);
  private currentUser = inject(CurrentUserService);
  /** The F-Gas records, unless the deployment switches the module off. */
  protected readonly fgasOn = computed(() => this.currentUser.moduleOn('FGas'));
  private clientsService = inject(ClientsService);
  private lookupsService = inject(LookupsService);
  private snackbar = inject(SnackbarService);
  private staleRecord = inject(StaleRecordService);
  private scheduleConflicts = inject(ScheduleConflictsService);
  private transloco = inject(TranslocoService);

  // Option set + order come from `GET /api/lookups/repair-statuses`; labels stay Transloco-driven.
  private statusRows = signal<RepairStatusLookup[] | null>(null);
  /** The statuses offered: the active ones, plus the repair's own if it has been retired since. */
  protected statuses = computed<RepairStatus[]>(() => {
    const rows = this.statusRows();
    return rows
      ? offered(rows, this.repair()?.status).map((r) => r.code as RepairStatus)
      : REPAIR_STATUSES;
  });

  protected loading = signal(true);
  protected saving = signal(false);
  protected generatingPdf = signal(false);
  protected savingVisit = signal(false);
  /** The appointment being changed in the form below the list; null while the form adds one. */
  protected editedVisitId = signal<number | null>(null);

  protected repairId = signal<number | null>(null);
  protected repair = signal<RepairDetail | null>(null);
  /** The version what is in the form comes from. */
  private openedVersion: string | undefined;

  protected serviceItemsList = signal<ServiceItemLookup[]>([]);
  protected installers = signal<Installer[]>([]);

  protected clientControl = new FormControl<Client | string | null>(null, {
    validators: [
      (control) => (control.value && typeof control.value === 'object' ? null : { required: true }),
    ],
  });
  protected clientOptions = signal<Client[]>([]);

  protected scheduleInstallerId = new FormControl<number | null>(null);
  protected scheduleDate = new FormControl<Date | null>(null);
  protected scheduleSlot = new FormControl<DaySlot | null>(null);
  protected scheduleNotes = new FormControl('');
  protected readonly daySlots = toSignal(inject(LookupsService).getDaySlots(), {
    initialValue: [],
  });
  /** The time band of the appointment being changed, offered although retired since. */
  protected readonly editedSlot = computed(
    () => this.repair()?.scheduleEntries.find((v) => v.id === this.editedVisitId())?.slot,
  );
  protected readonly offered = offered;

  protected form = new FormGroup({
    type: new FormControl<RepairType>('Repair', {
      nonNullable: true,
      validators: [Validators.required],
    }),
    quoteId: new FormControl<number | null>(null),
    brand: new FormControl(''),
    description: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
    urgent: new FormControl(false, { nonNullable: true }),
    predisposed: new FormControl(false, { nonNullable: true }),
    allInclusive: new FormControl(false, { nonNullable: true }),
    unitCount: new FormControl(1, { nonNullable: true, validators: [Validators.min(0)] }),
    splitCount: new FormControl(0, { nonNullable: true, validators: [Validators.min(0)] }),
    rounding: new FormControl(0, { nonNullable: true }),
    installationDate: new FormControl<Date | null>(null),
    floorPlanSketch: new FormControl<FloorPlanSketch | null>(null),
    serviceItems: new FormArray<ServiceItemGroup>([]),
  });

  private formTick = toSignal(this.form.valueChanges, { initialValue: null });
  protected formValue = computed(() => {
    this.formTick();
    return this.form.getRawValue();
  });

  protected estimatedTotal = computed(() => {
    const raw = this.formValue();
    const total = raw.serviceItems.reduce((sum, line) => {
      const item = this.serviceItemsList().find((s) => s.id === line.serviceItemId);
      return sum + (item?.price ?? 0) * (line.quantity ?? 0);
    }, 0);
    return total + (raw.rounding ?? 0);
  });

  constructor() {
    this.lookupsService.getServiceItems().subscribe((items) => this.serviceItemsList.set(items));
    this.lookupsService.getInstallers().subscribe((installers) => this.installers.set(installers));
    this.lookupsService.getRepairStatuses().subscribe((rows) => this.statusRows.set(rows));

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

    this.form.controls.type.valueChanges.subscribe((type) => {
      if (type === 'Revision') {
        this.form.controls.urgent.setValue(false);
        this.form.controls.urgent.disable();
        this.form.controls.predisposed.setValue(true);
        this.form.controls.predisposed.disable();
      } else {
        this.form.controls.urgent.enable();
        this.form.controls.predisposed.enable();
      }
    });

    const idParam = this.route.snapshot.paramMap.get('id');
    if (idParam) {
      const id = Number(idParam);
      this.repairId.set(id);
      this.openRepair(id);
    } else {
      this.loading.set(false);
      // "New repair" on a client's page.
      const clientId = Number(this.route.snapshot.queryParamMap.get('clientId'));
      if (clientId) {
        this.clientsService
          .getById(clientId)
          .subscribe((client) => this.clientControl.setValue(client));
      }
    }
  }

  /** Shows the repair as it is saved, without what may have been typed here. */
  private openRepair(id: number): void {
    this.repairsService.getById(id).subscribe((detail) => {
      this.populateForm(detail);
      this.repair.set(detail);
      this.loading.set(false);
    });
  }

  protected displayClient(value: Client | string | null): string {
    return typeof value === 'string' ? value : (value?.fullName ?? '');
  }

  protected onClientSelected(event: MatAutocompleteSelectedEvent): void {
    this.clientControl.setValue(event.option.value as Client);
  }

  protected addServiceItem(): void {
    this.form.controls.serviceItems.push(this.createServiceItemGroup());
  }

  protected removeServiceItem(index: number): void {
    this.form.controls.serviceItems.removeAt(index);
  }

  protected statusClass(status: RepairStatus): string {
    return repairStatusColorClass(status);
  }

  protected async submit(): Promise<void> {
    if (this.form.invalid || this.clientControl.invalid || this.saving()) {
      this.form.markAllAsTouched();
      this.clientControl.markAsTouched();
      return;
    }

    const client = this.clientControl.value;
    if (!client || typeof client !== 'object') {
      return;
    }

    this.saving.set(true);
    const raw = this.form.getRawValue();

    const request: UpsertRepairRequest = {
      clientId: client.id,
      quoteId: raw.quoteId ?? undefined,
      type: raw.type,
      brand: raw.brand || undefined,
      description: raw.description,
      urgent: raw.urgent,
      predisposed: raw.predisposed,
      allInclusive: raw.allInclusive,
      unitCount: raw.unitCount,
      splitCount: raw.splitCount,
      rounding: raw.rounding,
      installationDate: raw.installationDate ? toLocalDateTimeIso(raw.installationDate) : undefined,
      floorPlanSketch: raw.floorPlanSketch ?? null,
      serviceItems: raw.serviceItems
        .filter((s) => s.serviceItemId)
        .map((s) => ({ serviceItemId: s.serviceItemId as number, quantity: s.quantity })),
    };

    const id = this.repairId();
    const save$: Observable<RepairDetail | null> = id
      ? this.staleRecord.saving(
          (rowVersion) => this.repairsService.update(id, { ...request, rowVersion }),
          this.openedVersion,
          {
            link: ['/repairs', id],
            reload: () => this.openRepair(id),
          },
        )
      : this.repairsService.create(request);
    save$.subscribe({
      next: (detail) => {
        this.saving.set(false);
        if (!detail) return; // someone else's edit is there: nothing was saved
        this.snackbar.success(this.transloco.translate(id ? 'repairs.updated' : 'repairs.created'));
        if (id) {
          this.repair.set(detail);
          this.openedVersion = detail.rowVersion;
        } else {
          this.router.navigate(['/repairs', detail.id], { replaceUrl: true });
        }
      },
      error: (err: HttpErrorResponse) => {
        this.saving.set(false);
        const message =
          err.status === 400 && err.error?.detail
            ? err.error.detail
            : this.transloco.translate('repairs.saveError');
        this.snackbar.error(message);
      },
    });
  }

  protected changeStatus(status: RepairStatus): void {
    const id = this.repairId();
    if (!id) return;
    this.repairsService.changeStatus(id, { status }).subscribe(() => {
      this.snackbar.success(this.transloco.translate('repairs.statusChanged'));
      this.repair.update((r) => (r ? { ...r, status } : r));
    });
  }

  /** Puts an appointment in the form below the list, to change it. */
  protected editVisit(visit: RepairScheduleEntry): void {
    this.editedVisitId.set(visit.id);
    this.scheduleInstallerId.setValue(visit.installerId);
    this.scheduleDate.setValue(fromLocalDateIso(visit.date.slice(0, 10)));
    this.scheduleSlot.setValue(visit.slot);
    this.scheduleNotes.setValue(visit.notes ?? '');
  }

  /** Empties the appointment form, ready for a new one. */
  protected resetVisitForm(): void {
    this.editedVisitId.set(null);
    this.scheduleInstallerId.setValue(null);
    this.scheduleDate.setValue(null);
    this.scheduleSlot.setValue(null);
    this.scheduleNotes.setValue('');
  }

  /** Books the appointment in the form, or saves the one being changed; asks first when the installer is taken. */
  protected saveVisit(): void {
    const id = this.repairId();
    const date = this.scheduleDate.value;
    if (!id || !date || this.savingVisit()) return;

    const visitId = this.editedVisitId();
    const request: SaveRepairScheduleEntryRequest = {
      installerId: this.scheduleInstallerId.value,
      date: toLocalDateTimeIso(date),
      slot: this.scheduleSlot.value,
      notes: this.scheduleNotes.value || null,
    };
    this.savingVisit.set(true);
    this.scheduleConflicts
      .confirming((acceptConflicts) =>
        visitId === null
          ? this.repairsService.addScheduleEntry(id, { ...request, acceptConflicts })
          : this.repairsService.updateScheduleEntry(id, visitId, { ...request, acceptConflicts }),
      )
      .subscribe({
        next: (saved) => {
          this.savingVisit.set(false);
          if (!saved) return;
          this.setVisits((visits) => [...visits.filter((v) => v.id !== saved.id), saved]);
          this.resetVisitForm();
        },
        error: (err: unknown) => {
          this.savingVisit.set(false);
          const message = apiErrorMessage(err, this.transloco.translate('repairs.scheduleError'));
          if (message) this.snackbar.error(message);
        },
      });
  }

  protected readonly isOver = isOver;

  protected onVisitStatus({ id, status, statusReason, statusAt, rowVersion }: Appointment): void {
    this.setVisits((visits) =>
      visits.map((v) => (v.id === id ? { ...v, status, statusReason, statusAt, rowVersion } : v)),
    );
    if (this.editedVisitId() === id && isOver({ status })) this.resetVisitForm();
  }

  /** Reads the appointments again after someone else changed one; the rest of the form keeps what was typed. */
  protected refreshVisits(): void {
    this.repairsService
      .getById(this.repairId()!)
      .subscribe((repair) => this.setVisits(() => repair.scheduleEntries));
  }

  protected deleteVisit(visit: RepairScheduleEntry): void {
    const id = this.repairId();
    if (!id || !window.confirm(this.transloco.translate('repairs.deleteSchedulePrompt'))) return;
    this.repairsService.deleteScheduleEntry(id, visit.id).subscribe({
      next: () => {
        this.setVisits((visits) => visits.filter((v) => v.id !== visit.id));
        if (this.editedVisitId() === visit.id) this.resetVisitForm();
      },
      error: (err: unknown) => {
        const message = apiErrorMessage(
          err,
          this.transloco.translate('repairs.deleteScheduleError'),
        );
        if (message) this.snackbar.error(message);
      },
    });
  }

  /** The appointments after a change, by day as the server lists them. */
  private setVisits(change: (visits: RepairScheduleEntry[]) => RepairScheduleEntry[]): void {
    this.repair.update((r) =>
      r
        ? {
            ...r,
            scheduleEntries: change(r.scheduleEntries).sort(
              (a, b) => a.date.localeCompare(b.date) || a.id - b.id,
            ),
          }
        : r,
    );
  }

  protected deleteRepair(): void {
    const id = this.repairId();
    if (!id || !window.confirm(this.transloco.translate('repairs.deletePrompt'))) return;
    this.repairsService.delete(id).subscribe({
      next: () => {
        this.snackbar.success(this.transloco.translate('repairs.deleted'));
        this.router.navigate(['/repairs']);
      },
      error: (err: unknown) => {
        const message = apiErrorMessage(err, this.transloco.translate('repairs.deleteError'));
        if (message) this.snackbar.error(message);
      },
    });
  }

  /** Opens the stored work order through a link issued for this click (it expires after a few minutes). */
  protected viewPdf(): void {
    const id = this.repairId();
    if (!id) return;
    openDocument(this.repairsService.getPdfUrl(id), () =>
      this.snackbar.error(this.transloco.translate('common.documentError')),
    );
  }

  protected generatePdf(): void {
    const id = this.repairId();
    if (!id) return;
    this.generatingPdf.set(true);
    this.repairsService.generatePdf(id).subscribe({
      next: (res) => {
        this.generatingPdf.set(false);
        this.repair.update((r) => (r ? { ...r, hasPdf: true } : r));
        window.open(res.url, '_blank');
      },
      error: () => {
        this.generatingPdf.set(false);
        this.snackbar.error(this.transloco.translate('repairs.pdfError'));
      },
    });
  }

  private populateForm(detail: RepairDetail): void {
    this.openedVersion = detail.rowVersion;
    this.form.controls.serviceItems.clear();
    this.clientsService
      .getById(detail.clientId)
      .subscribe((client) => this.clientControl.setValue(client));

    this.form.patchValue({
      type: detail.type,
      quoteId: detail.quoteId ?? null,
      brand: detail.brand ?? '',
      description: detail.description,
      urgent: detail.urgent,
      predisposed: detail.predisposed,
      allInclusive: detail.allInclusive,
      unitCount: detail.unitCount,
      splitCount: detail.splitCount,
      rounding: detail.rounding,
      installationDate: detail.installationDate ? new Date(detail.installationDate) : null,
      floorPlanSketch: detail.floorPlanSketch ?? null,
    });

    for (const item of detail.serviceItems) {
      this.form.controls.serviceItems.push(
        this.createServiceItemGroup(item.serviceItemId, item.quantity),
      );
    }
  }

  private createServiceItemGroup(
    serviceItemId: number | null = null,
    quantity = 1,
  ): ServiceItemGroup {
    return new FormGroup({
      serviceItemId: new FormControl<number | null>(serviceItemId, {
        validators: [Validators.required],
      }),
      quantity: new FormControl(quantity, {
        nonNullable: true,
        validators: [Validators.required, Validators.min(0.01)],
      }),
    });
  }
}
