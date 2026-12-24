import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { BreakpointObserver } from '@angular/cdk/layout';
import { StepperOrientation } from '@angular/cdk/stepper';
import { HttpErrorResponse } from '@angular/common/http';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { FormArray, FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { ProductPickerComponent } from '../../../shared/product-picker/product-picker.component';
import { UnitMatrixNoteComponent } from './unit-matrix-note.component';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDialog } from '@angular/material/dialog';
import { MatMenuModule } from '@angular/material/menu';
import {
  MatAutocompleteModule,
  MatAutocompleteSelectedEvent,
} from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatStepperModule } from '@angular/material/stepper';
import { MatChipsModule } from '@angular/material/chips';
import { MatCardModule } from '@angular/material/card';
import { MatTooltipModule } from '@angular/material/tooltip';
import { DatePipe, DecimalPipe } from '@angular/common';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { Observable, debounceTime, distinctUntilChanged, map, of, switchMap } from 'rxjs';
import { FGasRecordsSectionComponent } from '../../../shared/fgas-records-section/fgas-records-section.component';
import { FloorPlanSketchComponent } from '../../../shared/floor-plan-sketch/floor-plan-sketch.component';
import { QuotesService } from '../../../core/services/quotes.service';
import { ClientsService } from '../../../core/services/clients.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { UnitMatricesService } from '../../../core/services/unit-matrices.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { Client } from '../../../core/models/client.model';
import {
  ExtraType,
  AmountMode,
  IncentiveScheme,
  LookupItem,
  Operator,
  Product,
  ServiceItem as ServiceItemLookup,
  VatOptionLookup,
} from '../../../core/models/lookup.model';
import {
  erpOrderStateChipClass,
  isFinalErpOrderState,
} from '../../../core/models/erp-export.model';
import {
  DuctSystemType,
  DuctedUnit,
  ErpExport,
  QuoteAttachment,
  QuoteDetail,
  QuoteExtraInput,
  QuoteExtraLine,
  QuoteIncentive,
  QuoteIncentiveInput,
  QuoteListItem,
  QuoteProductInput,
  UpsertQuoteRequest,
  VatOption,
} from '../../../core/models/quote.model';
import { StaleRecordService } from '../../../shared/stale-record/stale-record.service';
import { FloorPlanSketch } from '../../../core/models/floor-plan-sketch.model';
import { combinationMade, unitsThatFit } from '../../../shared/unit-matrix/unit-matrix';
import { PriceEstimate, defaultQuoteAmount, estimateQuotePrice } from '../quote-price-estimate';
import { quoteLabel, quoteStatusKey } from '../quote-display';
import {
  DuplicateQuoteDialogComponent,
  DuplicateQuoteDialogData,
  DuplicateQuoteDialogResult,
} from '../duplicate-quote-dialog/duplicate-quote-dialog.component';
import {
  FollowUpDialogComponent,
  FollowUpDialogData,
  FollowUpDialogResult,
} from '../follow-up-dialog/follow-up-dialog.component';
import { QuoteFollowUpsComponent } from '../quote-follow-ups/quote-follow-ups.component';
import { QuoteSeriesComponent } from '../quote-series/quote-series.component';
import { openDocument } from '../../../core/utils/open-document';
import { offered } from '../../../core/utils/offered';
import { SelectablePipe } from '../../../shared/reference-lists/selectable.pipe';
import { CurrentUserService } from '../../../core/services/current-user.service';

type UnitGroup = FormGroup<{
  productId: FormControl<number | null>;
  quantity: FormControl<number>;
}>;

/** One quote-level incentive scheme offered by the lookup, with its selection on this quote. */
type IncentiveGroup = FormGroup<{
  incentiveSchemeId: FormControl<number>;
  selected: FormControl<boolean>;
  /** QuoteAmount: fixed € or % of the equipment list total, and its value. */
  mode: FormControl<AmountMode>;
  value: FormControl<number | null>;
}>;

type OutletGroup = FormGroup<{
  systemType: FormControl<DuctSystemType>;
  ventCount: FormControl<number>;
}>;

type DuctedUnitGroup = FormGroup<{
  cloudQuantity: FormControl<number>;
  plenumQuantity: FormControl<number>;
  hasFlexibleHose: FormControl<boolean>;
  flexibleHoseQuantity: FormControl<number>;
  hasRigidHose: FormControl<boolean>;
  rigidHoseQuantity: FormControl<number>;
  remoteQuantity: FormControl<number>;
  outlets: FormArray<OutletGroup>;
}>;

type ServiceItemGroup = FormGroup<{
  serviceItemId: FormControl<number | null>;
  quantity: FormControl<number>;
}>;

type ExtraGroup = FormGroup<{
  extraTypeId: FormControl<number>;
  label: FormControl<string>;
  quantityBased: FormControl<boolean>;
  selected: FormControl<boolean>;
  quantity: FormControl<number>;
}>;

@Component({
  selector: 'hvac-quote-form',
  imports: [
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
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatStepperModule,
    MatChipsModule,
    MatCardModule,
    MatMenuModule,
    MatTooltipModule,
    TranslocoModule,
    FGasRecordsSectionComponent,
    FloorPlanSketchComponent,
    ProductPickerComponent,
    UnitMatrixNoteComponent,
    QuoteFollowUpsComponent,
    QuoteSeriesComponent,
  ],
  templateUrl: './quote-form.component.html',
  styleUrl: './quote-form.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class QuoteFormComponent {
  private route = inject(ActivatedRoute);
  private router = inject(Router);
  private quotesService = inject(QuotesService);
  private clientsService = inject(ClientsService);
  private lookupsService = inject(LookupsService);
  private matrices = inject(UnitMatricesService);
  private currentUser = inject(CurrentUserService);
  /** The ERP panel and the F-Gas records, unless the deployment switches those modules off. */
  protected readonly erpOn = computed(() => this.currentUser.moduleOn('Erp'));
  protected readonly fgasOn = computed(() => this.currentUser.moduleOn('FGas'));
  private snackbar = inject(SnackbarService);
  private staleRecord = inject(StaleRecordService);
  private dialog = inject(MatDialog);
  private transloco = inject(TranslocoService);
  private breakpoints = inject(BreakpointObserver);

  /** Horizontal stepper on tablet/desktop, vertical (stacked) below 800px so the 6 step labels fit. */
  protected stepperOrientation = toSignal(
    this.breakpoints
      .observe('(min-width: 800px)')
      .pipe(map((state): StepperOrientation => (state.matches ? 'horizontal' : 'vertical'))),
    { initialValue: 'horizontal' as StepperOrientation },
  );

  protected loading = signal(true);
  protected saving = signal(false);
  protected uploadingAttachment = signal(false);
  protected generatingPdf = signal(false);
  /** The quote's ERP export, once confirmed (null: none yet). */
  protected erpExport = signal<ErpExport | null>(null);
  protected sendingToErp = signal(false);
  protected checkingErp = signal(false);
  protected readonly erpStateChipClass = erpOrderStateChipClass;
  protected readonly isFinalErpState = isFinalErpOrderState;
  /** Scheme id whose customer acceptance is being toggled. */
  protected togglingIncentive = signal<number | null>(null);

  protected quoteId = signal<number | null>(null);
  protected quote = signal<QuoteDetail | null>(null);
  /** The version what is in the form comes from: `quote` may be newer, read again after an action on it. */
  private openedVersion: string | undefined;
  /** Every version and revision under the quote's number, oldest first: shown once there are several. */
  protected readonly series = signal<QuoteListItem[]>([]);
  protected readonly copying = signal(false);
  protected readonly quoteLabel = quoteLabel;
  protected readonly statusKey = quoteStatusKey;

  protected operators = signal<Operator[]>([]);
  /** The units the form has seen (the saved quote's, those picked), by id: what the estimate prices. */
  protected knownProducts = signal<ReadonlyMap<number, Product>>(new Map());
  protected serviceItemsList = signal<ServiceItemLookup[]>([]);
  protected extraTypes = signal<ExtraType[]>([]);
  protected incentiveSchemes = signal<IncentiveScheme[]>([]);
  /**
   * Schemes offered on the quote, in the order of the `incentives` form array: the active ones, plus
   * any retired one the quote already carries. Set with the array, so the two always line up.
   */
  protected readonly quoteSchemes = signal<readonly IncentiveScheme[]>([]);
  protected readonly amountModes: readonly AmountMode[] = ['Fixed', 'Percent'];

  // Phase 8c lookup tables — option set + order from the server, labels via Transloco.
  protected vatOptions = signal<VatOptionLookup[]>([]);
  protected departments = signal<LookupItem[]>([]);
  // The pickers offer active rows plus the quote's own (retired since); the pricing reads every row.
  protected readonly vatChoices = computed(() => offered(this.vatOptions(), this.quote()?.vat));
  protected readonly departmentChoices = computed(() =>
    offered(this.departments(), this.quote()?.department),
  );
  protected readonly ductSystemTypeChoices = computed(() =>
    offered(
      this.ductSystemTypes(),
      ...(this.quote()?.ductedUnits ?? []).flatMap((d) => d.outlets.map((o) => o.systemType)),
    ),
  );
  protected ductSystemTypes = signal<LookupItem[]>([]);

  /** Quote extras held until the extras form array can be built from the lookup. */
  private pendingExtras: QuoteExtraLine[] = [];
  /** Quote incentives held until the incentives form array can be built from the lookup. */
  private pendingIncentives: QuoteIncentive[] = [];

  protected clientControl = new FormControl<Client | string | null>(null, {
    validators: [
      (control) => (control.value && typeof control.value === 'object' ? null : { required: true }),
    ],
  });
  protected clientOptions = signal<Client[]>([]);

  protected form = new FormGroup({
    operatorId: new FormControl<number | null>(null),
    department: new FormControl<'Store' | 'Field'>('Store', {
      nonNullable: true,
      validators: [Validators.required],
    }),
    predisposed: new FormControl(false, { nonNullable: true }),
    vat: new FormControl<VatOption>('Standard22', {
      nonNullable: true,
      validators: [Validators.required],
    }),
    manualDiscount: new FormControl(0, { nonNullable: true }),
    installationAddress: new FormControl(''),
    installationCity: new FormControl(''),
    installationPositionNotes: new FormControl(''),
    floorPlanSketch: new FormControl<FloorPlanSketch | null>(null),
    externalUnit: this.createUnitGroup(),
    internalUnits: new FormArray<UnitGroup>([]),
    ductedUnits: new FormArray<DuctedUnitGroup>([]),
    serviceItems: new FormArray<ServiceItemGroup>([]),
    extras: new FormArray<ExtraGroup>([]),
    incentives: new FormArray<IncentiveGroup>([]),
  });

  private formTick = toSignal(this.form.valueChanges, { initialValue: null });
  protected formValue = computed(() => {
    this.formTick();
    return this.form.getRawValue();
  });

  protected estimate = computed<PriceEstimate>(() =>
    estimateQuotePrice(this.formValue(), {
      products: [...this.knownProducts().values()],
      serviceItems: this.serviceItemsList(),
      extraTypes: this.extraTypes(),
      vatOptions: this.vatOptions(),
      incentiveSchemes: this.incentiveSchemes(),
      unitMatrix: this.unitMatrix(),
    }),
  );

  /** Which indoor units the outdoor one chosen takes. A confirmed quote is sold: what is entered later is not about it. */
  private readonly matrixResource = rxResource({
    params: () =>
      this.quote()?.currentStatus === 'Confirmed'
        ? undefined
        : (this.formValue().externalUnit.productId ?? undefined),
    stream: ({ params }) => this.matrices.get(params),
  });
  protected readonly unitMatrix = computed(() => {
    const matrix = this.matrixResource.hasValue() ? this.matrixResource.value() : null;
    return matrix?.indoorUnits.length ? matrix : null;
  });
  /** For each indoor unit, those that still fit beside the others; null while any may be chosen. */
  protected readonly fitting = computed(() => {
    const { externalUnit, internalUnits } = this.formValue();
    return internalUnits.map((unit, i) =>
      unitsThatFit(
        this.unitMatrix(),
        externalUnit.quantity,
        internalUnits.filter((_, other) => other !== i),
        unit.quantity,
      ),
    );
  });
  /** The combination the indoor units chosen make, when its capacity is known. */
  protected readonly combination = computed(() => {
    const { externalUnit, internalUnits } = this.formValue();
    const made = combinationMade(this.unitMatrix(), externalUnit.quantity, internalUnits);
    return made && (made.coolingKw != null || made.heatingKw != null) ? made : null;
  });

  /** The invoice-discount scheme selected on the form, if any (for the VAT warning). */
  protected selectedInvoiceDiscount = computed(() => {
    const selected = new Set(
      this.formValue()
        .incentives.filter((i) => i.selected)
        .map((i) => i.incentiveSchemeId),
    );
    return this.quoteSchemes().find((s) => s.kind === 'InvoiceDiscount' && selected.has(s.id));
  });

  /** Quote-amount incentives for the summary: the saved quote's, else the form's. */
  protected summaryAmounts = computed(() => {
    const saved = this.quote();
    if (saved) {
      return saved.incentives
        .filter((i) => i.kind === 'QuoteAmount')
        .map((i) => ({ label: i.label, amount: i.amount ?? 0 }));
    }
    const amounts = this.estimate().incentiveAmounts ?? {};
    return this.quoteSchemes()
      .filter((s) => s.id in amounts)
      .map((s) => ({ label: s.label, amount: amounts[s.id] }));
  });

  /** Invoice discount for the summary: the saved quote's (with its acceptance), else the live estimate. */
  protected summaryInvoiceDiscount = computed(() => {
    const saved = this.quote();
    if (saved) {
      const discount = saved.incentives.find(
        (i) => i.kind === 'InvoiceDiscount' && i.amount != null,
      );
      return discount
        ? {
            label: discount.label,
            grossedTotal: discount.amount!,
            customerAmount: discount.customerAmount ?? discount.amount!,
            confirmed: discount.confirmed as boolean | null,
          }
        : null;
    }
    const estimate = this.estimate().invoiceDiscount;
    const scheme = estimate && this.quoteSchemes().find((s) => s.id === estimate.schemeId);
    return estimate && scheme
      ? { label: scheme.label, ...estimate, confirmed: null as boolean | null }
      : null;
  });

  constructor() {
    this.lookupsService.getOperators().subscribe((o) => this.operators.set(o));
    this.lookupsService.getServiceItems().subscribe((s) => this.serviceItemsList.set(s));
    this.lookupsService.getVatOptions().subscribe((v) => this.vatOptions.set(v));
    this.lookupsService.getQuoteDepartments().subscribe((d) => this.departments.set(d));
    this.lookupsService.getDuctSystemTypes().subscribe((t) => this.ductSystemTypes.set(t));
    this.lookupsService.getExtraTypes().subscribe((types) => {
      this.extraTypes.set([...types].sort((a, b) => a.sortOrder - b.sortOrder));
      this.buildExtrasArray();
    });
    this.lookupsService.getIncentiveSchemes().subscribe((schemes) => {
      this.incentiveSchemes.set([...schemes].sort((a, b) => a.sortOrder - b.sortOrder));
      this.buildIncentivesArray();
    });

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

    const idParam = this.route.snapshot.paramMap.get('id');
    if (idParam) {
      const id = Number(idParam);
      this.quoteId.set(id);
      this.openQuote(id);
      this.quotesService.getSeries(id).subscribe({
        next: (series) => this.series.set(series),
        error: () => this.series.set([]),
      });
    } else {
      this.loading.set(false);
      // "New quote" on a client's page.
      const clientId = Number(this.route.snapshot.queryParamMap.get('clientId'));
      if (clientId) {
        this.clientsService
          .getById(clientId)
          .subscribe((client) => this.clientControl.setValue(client));
      }
    }
  }

  /** Shows the quote as it is saved, without what may have been typed here. */
  private openQuote(id: number): void {
    this.quotesService.getById(id).subscribe((detail) => {
      this.populateForm(detail);
      this.quote.set(detail);
      this.loading.set(false);
      this.loadErpExport(detail);
    });
  }

  protected displayClient(value: Client | string | null): string {
    return typeof value === 'string' ? value : (value?.fullName ?? '');
  }

  protected onClientSelected(event: MatAutocompleteSelectedEvent): void {
    this.clientControl.setValue(event.option.value as Client);
  }

  protected addInternalUnit(): void {
    this.form.controls.internalUnits.push(this.createUnitGroup());
  }

  protected removeInternalUnit(index: number): void {
    this.form.controls.internalUnits.removeAt(index);
  }

  /** Switching a quote amount between fixed € and %, starting from the scheme's default for that mode. */
  protected setAmountMode(group: IncentiveGroup, scheme: IncentiveScheme, mode: AmountMode): void {
    group.patchValue({
      mode,
      value: mode === 'Fixed' ? (scheme.defaultAmount ?? 0) : (scheme.percent ?? 0),
    });
  }
  protected addDuctedUnit(): void {
    this.form.controls.ductedUnits.push(this.createDuctedUnitGroup());
  }

  protected removeDuctedUnit(index: number): void {
    this.form.controls.ductedUnits.removeAt(index);
  }

  protected addOutlet(ductedIndex: number): void {
    this.form.controls.ductedUnits.at(ductedIndex).controls.outlets.push(this.createOutletGroup());
  }

  protected removeOutlet(ductedIndex: number, outletIndex: number): void {
    this.form.controls.ductedUnits.at(ductedIndex).controls.outlets.removeAt(outletIndex);
  }

  protected addServiceItem(): void {
    this.form.controls.serviceItems.push(this.createServiceItemGroup());
  }

  protected removeServiceItem(index: number): void {
    this.form.controls.serviceItems.removeAt(index);
  }

  protected async submit(): Promise<void> {
    this.clientControl.updateValueAndValidity();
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

    const products: QuoteProductInput[] = [];
    if (raw.externalUnit.productId) {
      products.push({
        productId: raw.externalUnit.productId,
        role: 'ExternalUnit',
        quantity: raw.externalUnit.quantity,
      });
    }
    for (const line of raw.internalUnits) {
      if (line.productId) {
        products.push({
          productId: line.productId,
          role: 'InternalUnit',
          quantity: line.quantity,
        });
      }
    }

    const extras: QuoteExtraInput[] = [];
    for (const line of raw.extras) {
      const quantity = line.quantityBased ? line.quantity : line.selected ? 1 : 0;
      if (quantity > 0) {
        extras.push({ extraTypeId: line.extraTypeId, quantity });
      }
    }

    const schemeKind = new Map(this.quoteSchemes().map((s) => [s.id, s.kind]));
    const incentives: QuoteIncentiveInput[] = raw.incentives
      .filter((i) => i.selected)
      .map((i) => ({
        incentiveSchemeId: i.incentiveSchemeId,
        // Only QuoteAmount schemes take a mode and value; an empty value means the scheme default.
        ...(schemeKind.get(i.incentiveSchemeId) === 'QuoteAmount'
          ? { mode: i.mode, value: i.value ?? undefined }
          : {}),
      }));

    const request: UpsertQuoteRequest = {
      clientId: client.id,
      operatorId: raw.operatorId ?? undefined,
      department: raw.department,
      predisposed: raw.predisposed,
      vat: raw.vat,
      manualDiscount: raw.manualDiscount,
      incentives,
      installationAddress: raw.installationAddress?.trim() || undefined,
      installationCity: raw.installationCity?.trim() || undefined,
      installationPositionNotes: raw.installationPositionNotes || undefined,
      floorPlanSketch: raw.floorPlanSketch ?? null,
      products,
      ductedUnits: raw.ductedUnits.map((d) => ({
        cloudQuantity: d.cloudQuantity,
        plenumQuantity: d.plenumQuantity,
        hasFlexibleHose: d.hasFlexibleHose,
        flexibleHoseQuantity: d.flexibleHoseQuantity,
        hasRigidHose: d.hasRigidHose,
        rigidHoseQuantity: d.rigidHoseQuantity,
        remoteQuantity: d.remoteQuantity,
        outlets: d.outlets.map((o, index) => ({
          position: index + 1,
          systemType: o.systemType,
          ventCount: o.ventCount,
        })),
      })),
      serviceItems: raw.serviceItems
        .filter((s) => s.serviceItemId)
        .map((s) => ({ serviceItemId: s.serviceItemId as number, quantity: s.quantity })),
      extras,
    };

    const id = this.quoteId();
    const save$: Observable<QuoteDetail | null> = id
      ? this.staleRecord.saving(
          (rowVersion) => this.quotesService.update(id, { ...request, rowVersion }),
          this.openedVersion,
          {
            link: ['/quotes', id],
            reload: () => this.openQuote(id),
          },
        )
      : this.quotesService.create(request);
    save$.subscribe({
      next: (detail) => {
        this.saving.set(false);
        if (!detail) return; // someone else's edit is there: nothing was saved
        this.snackbar.success(this.transloco.translate(id ? 'quotes.updated' : 'quotes.created'));
        if (id) {
          this.quote.set(detail);
          this.openedVersion = detail.rowVersion;
          this.form.markAsPristine();
          // The list of versions shows the price too.
          this.series.update((all) =>
            all.map((q) => (q.id === id ? { ...q, finalPrice: detail.finalPrice } : q)),
          );
        } else {
          this.router.navigate(['/quotes', detail.id], { replaceUrl: true });
        }
      },
      error: (err: HttpErrorResponse) => {
        this.saving.set(false);
        const message =
          err.status === 400 && err.error?.detail
            ? err.error.detail
            : this.transloco.translate('quotes.saveError');
        this.snackbar.error(message);
      },
    });
  }

  protected markSurveyDone(): void {
    const id = this.quoteId();
    if (!id) return;
    this.quotesService.markSurveyDone(id).subscribe(() => {
      this.snackbar.success(this.transloco.translate('quotes.surveyMarked'));
      this.reloadQuote(id);
    });
  }

  protected recall(): void {
    const id = this.quoteId();
    if (!id) return;
    this.dialog
      .open<FollowUpDialogComponent, FollowUpDialogData, FollowUpDialogResult>(
        FollowUpDialogComponent,
        {
          data: { kind: 'recall' },
          width: '480px',
        },
      )
      .afterClosed()
      .subscribe((result) => {
        if (!result) return; // cancelled: nobody was called
        this.quotesService
          .recall(id, { notes: result.note, followUpDate: result.dueDate })
          .subscribe({
            next: () => {
              this.snackbar.success(this.transloco.translate('quotes.recalled'));
              this.reloadQuote(id);
            },
            error: (err: HttpErrorResponse) => this.showRefusal(err, 'quotes.saveError'),
          });
      });
  }

  protected confirmQuote(): void {
    const id = this.quoteId();
    if (!id || !window.confirm(this.transloco.translate('quotes.confirmPrompt'))) return;
    this.staleRecord
      .saving(
        (rowVersion) => this.quotesService.confirm(id, rowVersion).pipe(map(() => true)),
        this.openedVersion,
        {
          link: ['/quotes', id],
          reload: () => this.openQuote(id),
          canReplace: false,
        },
      )
      .subscribe((confirmed) => {
        if (!confirmed) return;
        this.snackbar.success(this.transloco.translate('quotes.confirmed'));
        this.reloadQuote(id);
      });
  }

  protected toggleIncentiveConfirmation(schemeId: number): void {
    const id = this.quoteId();
    if (!id || this.togglingIncentive() !== null) return;
    this.togglingIncentive.set(schemeId);
    this.quotesService.toggleIncentiveConfirmation(id, schemeId).subscribe({
      next: () => {
        this.togglingIncentive.set(null);
        this.snackbar.success(this.transloco.translate('quotes.incentiveConfirmationToggled'));
        this.reloadQuote(id);
      },
      error: (err: HttpErrorResponse) => {
        this.togglingIncentive.set(null);
        const message =
          err.status === 400 && err.error?.detail
            ? err.error.detail
            : this.transloco.translate('quotes.saveError');
        this.snackbar.error(message);
      },
    });
  }

  protected deleteQuote(): void {
    const id = this.quoteId();
    if (!id || !window.confirm(this.transloco.translate('quotes.deletePrompt'))) return;
    this.quotesService.delete(id).subscribe({
      next: () => {
        this.snackbar.success(this.transloco.translate('quotes.deleted'));
        this.router.navigate(['/quotes']);
      },
      error: (err: HttpErrorResponse) => this.showRefusal(err, 'quotes.deleteError'),
    });
  }

  protected generatePdf(): void {
    const id = this.quoteId();
    if (!id) return;
    this.generatingPdf.set(true);
    this.quotesService.generatePdf(id).subscribe({
      next: (res) => {
        this.generatingPdf.set(false);
        this.reloadQuote(id);
        window.open(res.url, '_blank');
      },
      error: () => {
        this.generatingPdf.set(false);
        this.snackbar.error(this.transloco.translate('quotes.pdfError'));
      },
    });
  }

  /** Opens the stored PDF through a link issued for this click (it expires after a few minutes). */
  protected viewPdf(): void {
    const id = this.quoteId();
    if (!id) return;
    openDocument(this.quotesService.getPdfUrl(id), () =>
      this.snackbar.error(this.transloco.translate('common.documentError')),
    );
  }

  protected viewAttachment(attachment: QuoteAttachment): void {
    const id = this.quoteId();
    if (!id) return;
    openDocument(this.quotesService.getAttachmentUrl(id, attachment.id), () =>
      this.snackbar.error(this.transloco.translate('common.documentError')),
    );
  }

  /** Same number and version, corrected: how a confirmed or outdated quote is reopened. */
  protected newRevision(): void {
    this.copy((id) => this.quotesService.createRevision(id));
  }

  /** An alternative for the same client, under the same number. */
  protected newVersion(): void {
    this.copy((id) => this.quotesService.createVersion(id));
  }

  /** A quote of its own, for the client picked in the dialog. */
  protected duplicate(): void {
    const q = this.quote();
    if (!q || this.copying()) return;
    this.dialog
      .open<DuplicateQuoteDialogComponent, DuplicateQuoteDialogData, DuplicateQuoteDialogResult>(
        DuplicateQuoteDialogComponent,
        {
          data: { number: quoteLabel(q), clientId: q.clientId, clientName: q.clientName },
          width: '480px',
        },
      )
      .afterClosed()
      .subscribe((clientId) => {
        if (clientId !== undefined) {
          this.copy((id) => this.quotesService.duplicate(id, clientId));
        }
      });
  }

  /** Makes a quote from the saved one and opens it; edits not saved yet are not part of it. */
  private copy(create: (id: number) => Observable<QuoteDetail>): void {
    const id = this.quoteId();
    if (!id || this.copying()) return;
    if (this.form.dirty && !window.confirm(this.transloco.translate('quotes.copy.unsaved'))) return;
    this.copying.set(true);
    create(id).subscribe({
      next: (created) => {
        this.copying.set(false);
        this.snackbar.success(
          this.transloco.translate('quotes.copy.created', { number: quoteLabel(created) }),
        );
        this.router.navigate(['/quotes', created.id]);
      },
      error: (err: HttpErrorResponse) => {
        this.copying.set(false);
        this.showRefusal(err, 'quotes.copy.error');
      },
    });
  }

  /** The server's reason for a refusal (400), else the given message. */
  private showRefusal(err: HttpErrorResponse, fallback: string): void {
    this.snackbar.error(
      err.status === 400 && err.error?.detail
        ? err.error.detail
        : this.transloco.translate(fallback),
    );
  }

  protected onFileSelected(event: Event): void {
    const id = this.quoteId();
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!id || !file) return;

    this.uploadingAttachment.set(true);
    this.quotesService.uploadAttachment(id, file).subscribe({
      next: (attachment) => {
        this.uploadingAttachment.set(false);
        this.quote.update((q) => (q ? { ...q, attachments: [...q.attachments, attachment] } : q));
        input.value = '';
      },
      error: (err) => {
        this.uploadingAttachment.set(false);
        // A refused file type comes back as a 400 that says what is accepted.
        const message =
          err.status === 400 && err.error?.detail
            ? err.error.detail
            : this.transloco.translate('quotes.attachmentError');
        this.snackbar.error(message);
        input.value = '';
      },
    });
  }

  protected removeAttachment(attachment: QuoteAttachment): void {
    const id = this.quoteId();
    if (!id) return;
    this.quotesService.deleteAttachment(id, attachment.id).subscribe(() => {
      this.quote.update((q) =>
        q ? { ...q, attachments: q.attachments.filter((a) => a.id !== attachment.id) } : q,
      );
    });
  }

  /** Reads the quote again after an action on it; edits in the form stay. */
  protected reloadQuote(id: number): void {
    this.quotesService.getById(id).subscribe((detail) => {
      this.quote.set(detail);
      this.loadErpExport(detail);
    });
  }

  private loadErpExport(detail: QuoteDetail): void {
    if (!detail.confirmed || !this.erpOn()) {
      this.erpExport.set(null);
      return;
    }
    this.quotesService.getErpExport(detail.id).subscribe({
      next: (exp) => this.erpExport.set(exp),
      error: () => this.erpExport.set(null),
    });
  }

  protected sendToErp(): void {
    const id = this.quoteId();
    if (!id || this.sendingToErp()) return;
    this.sendingToErp.set(true);
    this.quotesService.sendToErp(id).subscribe({
      next: (exp) => {
        this.sendingToErp.set(false);
        this.erpExport.set(exp);
        this.snackbar[exp.status === 'Sent' ? 'success' : 'error'](
          this.transloco.translate(
            exp.status === 'Sent' ? 'quotes.erp.sent' : 'quotes.erp.notSent',
            {
              number: exp.erpOrderNumber ?? '',
              error: exp.lastError ?? '',
            },
          ),
        );
      },
      error: (err: HttpErrorResponse) => {
        this.sendingToErp.set(false);
        this.snackbar.error(err.error?.detail ?? this.transloco.translate('quotes.saveError'));
      },
    });
  }

  /** Asks the ERP where the order stands now; the worker also does it on a schedule. */
  protected checkErpStatus(): void {
    const id = this.quoteId();
    if (!id || this.checkingErp()) return;
    this.checkingErp.set(true);
    this.quotesService.refreshErpStatus(id).subscribe({
      next: (exp) => {
        this.checkingErp.set(false);
        this.erpExport.set(exp);
        this.snackbar.success(
          this.transloco.translate('quotes.erp.checked', {
            state: this.transloco.translate(`quotes.erp.state.${exp.erpState}`),
          }),
        );
      },
      error: (err: HttpErrorResponse) => {
        this.checkingErp.set(false);
        this.snackbar.error(err.error?.detail ?? this.transloco.translate('quotes.saveError'));
      },
    });
  }

  /** Status-chip variant for an ERP export. */
  protected erpChipClass(status: ErpExport['status']): string {
    return `status-chip status-chip--${status === 'Sent' ? 'closed' : status === 'Failed' ? 'urgent' : 'waiting'}`;
  }

  private populateForm(detail: QuoteDetail): void {
    this.openedVersion = detail.rowVersion;
    this.form.controls.internalUnits.clear();
    this.form.controls.ductedUnits.clear();
    this.form.controls.serviceItems.clear();
    this.clientsService
      .getById(detail.clientId)
      .subscribe((client) => this.clientControl.setValue(client));
    // The server keeps a saved quote with its client; a duplicate is how to give it to another.
    this.clientControl.disable({ emitEvent: false });

    this.form.patchValue({
      operatorId: detail.operatorId ?? null,
      department: detail.department,
      predisposed: detail.predisposed,
      vat: detail.vat,
      manualDiscount: detail.manualDiscount,
      installationAddress: detail.installationAddress ?? '',
      installationCity: detail.installationCity ?? '',
      installationPositionNotes: detail.installationPositionNotes ?? '',
      floorPlanSketch: detail.floorPlanSketch ?? null,
    });

    const external = detail.products.find((p) => p.role === 'ExternalUnit');
    this.form.controls.externalUnit.patchValue({
      productId: external?.productId ?? null,
      quantity: external?.quantity ?? 1,
    });

    for (const p of detail.products.filter((p) => p.role === 'InternalUnit')) {
      this.form.controls.internalUnits.push(this.createUnitGroup(p.productId, p.quantity));
    }
    // The pickers search the catalogue; the quote's own units are loaded by id, retired ones included.
    const unitIds = [
      ...new Set(detail.products.map((p) => p.productId).filter((id): id is number => id != null)),
    ];
    if (unitIds.length > 0) {
      this.lookupsService
        .getProducts({ ids: unitIds })
        .subscribe((units) => units.forEach((u) => this.rememberProduct(u)));
    }
    for (const d of detail.ductedUnits) {
      this.form.controls.ductedUnits.push(this.createDuctedUnitGroup(d));
    }
    for (const s of detail.serviceItems) {
      this.form.controls.serviceItems.push(
        this.createServiceItemGroup(s.serviceItemId, s.quantity),
      );
    }

    this.pendingExtras = detail.extras;
    this.buildExtrasArray();
    this.pendingIncentives = detail.incentives;
    this.buildIncentivesArray();

    this.form.markAsPristine();
    if (detail.currentStatus === 'Confirmed') {
      this.form.disable({ emitEvent: false });
    }
  }

  /** (Re)builds the extras form array from the lookup, overlaying any extras on the loaded quote. */
  private buildExtrasArray(): void {
    const types = this.extraTypes();
    if (types.length === 0) {
      return;
    }

    const saved = new Map(this.pendingExtras.map((e) => [e.extraTypeId, e]));
    this.form.controls.extras.clear({ emitEvent: false });

    // A retired extra is offered only on the quotes that already include it.
    for (const type of types.filter((t) => t.active !== false || saved.has(t.id))) {
      const line = saved.get(type.id);
      this.form.controls.extras.push(
        new FormGroup({
          extraTypeId: new FormControl(type.id, { nonNullable: true }),
          label: new FormControl(type.label, { nonNullable: true }),
          quantityBased: new FormControl(type.quantityBased, { nonNullable: true }),
          selected: new FormControl(!type.quantityBased && line != null, { nonNullable: true }),
          quantity: new FormControl(type.quantityBased ? (line?.quantity ?? 0) : 1, {
            nonNullable: true,
            validators: [Validators.min(0)],
          }),
        }),
        { emitEvent: false },
      );
    }

    if (this.quote()?.currentStatus === 'Confirmed') {
      this.form.controls.extras.disable({ emitEvent: false });
    }
  }

  /** (Re)builds the quote-level incentives form array from the lookup, overlaying the loaded quote's selections. */
  private buildIncentivesArray(): void {
    const saved = new Map(this.pendingIncentives.map((i) => [i.incentiveSchemeId, i]));
    const schemes = this.incentiveSchemes().filter((s) => s.active !== false || saved.has(s.id));
    this.quoteSchemes.set(schemes);
    this.form.controls.incentives.clear({ emitEvent: false });
    for (const scheme of schemes) {
      const line = saved.get(scheme.id);
      this.form.controls.incentives.push(
        new FormGroup({
          incentiveSchemeId: new FormControl(scheme.id, { nonNullable: true }),
          selected: new FormControl(line != null, { nonNullable: true }),
          mode: new FormControl<AmountMode>(line?.mode ?? defaultQuoteAmount(scheme).mode, {
            nonNullable: true,
          }),
          value: new FormControl<number | null>(
            scheme.kind === 'QuoteAmount'
              ? (line?.value ?? defaultQuoteAmount(scheme).value)
              : null,
            { validators: [Validators.min(0)] },
          ),
        }),
        { emitEvent: false },
      );
    }

    if (this.quote()?.currentStatus === 'Confirmed') {
      this.form.controls.incentives.disable({ emitEvent: false });
    }
  }

  /** Keeps a unit the form refers to, so the estimate can price it. */
  protected rememberProduct(product: Product): void {
    this.knownProducts.update((known) => new Map(known).set(product.id, product));
  }

  private createUnitGroup(productId: number | null = null, quantity = 1): UnitGroup {
    return new FormGroup({
      productId: new FormControl<number | null>(productId, { validators: [Validators.required] }),
      quantity: new FormControl(quantity, {
        nonNullable: true,
        validators: [Validators.required, Validators.min(1)],
      }),
    });
  }

  private createOutletGroup(systemType: DuctSystemType = 'Standard', ventCount = 2): OutletGroup {
    return new FormGroup({
      systemType: new FormControl<DuctSystemType>(systemType, { nonNullable: true }),
      ventCount: new FormControl(ventCount, {
        nonNullable: true,
        validators: [Validators.required, Validators.min(1)],
      }),
    });
  }

  private createDuctedUnitGroup(d?: DuctedUnit): DuctedUnitGroup {
    const outlets = new FormArray<OutletGroup>([]);
    if (d && d.outlets.length > 0) {
      for (const o of d.outlets) {
        outlets.push(this.createOutletGroup(o.systemType, o.ventCount));
      }
    } else {
      outlets.push(this.createOutletGroup());
    }

    return new FormGroup({
      cloudQuantity: new FormControl(d?.cloudQuantity ?? 0, { nonNullable: true }),
      plenumQuantity: new FormControl(d?.plenumQuantity ?? 0, { nonNullable: true }),
      hasFlexibleHose: new FormControl(d?.hasFlexibleHose ?? false, { nonNullable: true }),
      flexibleHoseQuantity: new FormControl(d?.flexibleHoseQuantity ?? 0, { nonNullable: true }),
      hasRigidHose: new FormControl(d?.hasRigidHose ?? false, { nonNullable: true }),
      rigidHoseQuantity: new FormControl(d?.rigidHoseQuantity ?? 0, { nonNullable: true }),
      remoteQuantity: new FormControl(d?.remoteQuantity ?? 0, { nonNullable: true }),
      outlets,
    });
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
