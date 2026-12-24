import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatIconModule } from '@angular/material/icon';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { Observable, debounceTime, tap } from 'rxjs';
import { BrandingService } from '../../../core/services/branding.service';
import { CalendarPrefsService, WeekStart } from '../../../core/services/calendar-prefs.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import {
  BrandingAssetKind,
  CompanyAssetKind,
  CompanyBranding,
  PortalBranding,
  UpdatePortalBrandingRequest,
} from '../../../core/models/branding.model';
import { DEFAULT_BRAND_SEEDS } from '../../../core/utils/m3-theme.util';
import { apiErrorMessage } from '../../../core/utils/api-error';

const HEX = /^#[0-9a-fA-F]{6}$/;
const MAX_ASSET_BYTES = 5_000_000;

/** Whose look the page edits: the deployment's (platform administrator) or the company's (its Admin). */
export type BrandingScope = 'deployment' | 'company';

interface AssetSlot {
  kind: BrandingAssetKind;
  labelKey: string;
  hintKey: string;
  accept: string;
}

/** What the page edits, whoever owns it: colours, title and image addresses. */
type Look = Omit<PortalBranding, 'updatedAt' | 'company'>;

const RASTER = 'image/png,image/jpeg,image/webp';
const ICON = 'image/png,image/x-icon,image/vnd.microsoft.icon,.ico';

const DEPLOYMENT_SLOTS: AssetSlot[] = [
  {
    kind: 'logo',
    labelKey: 'settings.logo',
    hintKey: 'settings.logoHint',
    accept: `${RASTER},image/svg+xml`,
  },
  {
    kind: 'logo-dark',
    labelKey: 'settings.logoDark',
    hintKey: 'settings.logoDarkHint',
    accept: `${RASTER},image/svg+xml`,
  },
  { kind: 'favicon', labelKey: 'settings.favicon', hintKey: 'settings.faviconHint', accept: ICON },
  {
    kind: 'login-background',
    labelKey: 'settings.loginBackground',
    hintKey: 'settings.loginBackgroundHint',
    accept: RASTER,
  },
];

const COMPANY_SLOTS: AssetSlot[] = [
  { kind: 'logo', labelKey: 'settings.logo', hintKey: 'settings.companyLogoHint', accept: RASTER },
  {
    kind: 'logo-dark',
    labelKey: 'settings.logoDark',
    hintKey: 'settings.logoDarkHint',
    accept: RASTER,
  },
  {
    kind: 'favicon',
    labelKey: 'settings.favicon',
    hintKey: 'settings.companyFaviconHint',
    accept: `${RASTER},${ICON}`,
  },
];

/**
 * Edits a look: the deployment's (route data `scope: 'deployment'`) — the login page's and that of
 * every company without its own — or the current company's (`scope: 'company'`), which its members
 * see once signed in. Unsaved colours and title preview live across the whole app.
 */
@Component({
  selector: 'hvac-branding-settings',
  imports: [
    ReactiveFormsModule,
    MatCardModule,
    MatFormFieldModule,
    MatInputModule,
    MatButtonModule,
    MatButtonToggleModule,
    MatIconModule,
    MatSlideToggleModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    TranslocoModule,
  ],
  templateUrl: './branding-settings.component.html',
  styleUrl: './branding-settings.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BrandingSettingsComponent {
  protected branding = inject(BrandingService);
  protected calendarPrefs = inject(CalendarPrefsService);
  private snackbar = inject(SnackbarService);
  private transloco = inject(TranslocoService);
  private destroyRef = inject(DestroyRef);

  protected readonly scope: BrandingScope =
    inject(ActivatedRoute).snapshot.data['scope'] === 'company' ? 'company' : 'deployment';
  protected readonly isCompany = this.scope === 'company';
  protected readonly assetSlots = this.isCompany ? COMPANY_SLOTS : DEPLOYMENT_SLOTS;

  protected saving = signal(false);
  protected uploading = signal<BrandingAssetKind | null>(null);
  protected loading = signal(this.isCompany);
  protected loadFailed = signal(false);

  /** The company's record as the server holds it (company scope only). */
  protected readonly company = signal<CompanyBranding | null>(null);

  /** What the server holds for the look being edited; the form goes back to it on Reset. */
  protected readonly stored = computed<Look | null>(() => {
    if (!this.isCompany) {
      return this.branding.deployment();
    }
    const company = this.company();
    return company && { ...company, loginBackgroundUrl: null };
  });

  /** The deployment editor's note: the app shows the company's own look once the page is left. */
  protected readonly companyLookInUse = computed(
    () => !this.isCompany && this.branding.branding()?.company === true,
  );

  protected form = new FormGroup({
    primarySeed: new FormControl(DEFAULT_BRAND_SEEDS.primary, {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(HEX)],
    }),
    tertiarySeed: new FormControl(DEFAULT_BRAND_SEEDS.tertiary, {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(HEX)],
    }),
    neutralSeed: new FormControl(DEFAULT_BRAND_SEEDS.neutral, {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(HEX)],
    }),
    portalTitle: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(200)],
    }),
  });

  private formValue = signal(this.form.getRawValue());

  /** True once the form differs from the stored record (drives Save/Reset enablement). */
  protected readonly dirtyFromStored = computed(() => {
    const stored = this.stored();
    if (!stored) return this.form.dirty;
    const v = this.formValue();
    return (
      v.primarySeed !== stored.primarySeed ||
      v.tertiarySeed !== stored.tertiarySeed ||
      v.neutralSeed !== stored.neutralSeed ||
      v.portalTitle !== stored.portalTitle
    );
  });

  /** A company that has never been saved can be saved as is: that is what gives it its own look. */
  protected readonly canSave = computed(
    () => this.dirtyFromStored() || (this.isCompany && this.company()?.customized === false),
  );

  constructor() {
    if (this.isCompany) {
      this.loadCompany();
    } else {
      const stored = this.branding.deployment();
      if (stored) {
        this.patchFromStored(stored);
      } else {
        this.branding
          .load()
          .pipe(takeUntilDestroyed(this.destroyRef))
          .subscribe((b) => this.patchFromStored(b));
      }
    }

    // The deployment's editor shows the deployment's look even where the app shows a company's.
    if (!this.isCompany) {
      effect(() => {
        this.companyLookInUse();
        this.stored();
        untracked(() => this.pushPreview());
      });
    }

    this.form.valueChanges
      .pipe(debounceTime(120), takeUntilDestroyed(this.destroyRef))
      .subscribe(() => {
        this.formValue.set(this.form.getRawValue());
        this.pushPreview();
      });

    // Drop the live preview if the admin leaves without saving.
    this.destroyRef.onDestroy(() => this.branding.preview(null));
  }

  private loadCompany(): void {
    this.loading.set(true);
    this.branding
      .getCompany()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (company) => {
          this.company.set(company);
          this.patchFromStored(company);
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

  private patchFromStored(b: UpdatePortalBrandingRequest): void {
    this.form.reset(
      {
        primarySeed: b.primarySeed,
        tertiarySeed: b.tertiarySeed,
        neutralSeed: b.neutralSeed,
        portalTitle: b.portalTitle,
      },
      { emitEvent: false },
    );
    this.formValue.set(this.form.getRawValue());
  }

  /**
   * Shows the unsaved colours and title across the app, over the stored images of the look being
   * edited (not over whichever look the app happens to show). Nothing to preview: the app shows the
   * saved look again — except on the deployment's editor while the app shows a company's look, where
   * the deployment's saved look is shown. Invalid colours leave the preview as it is.
   */
  private pushPreview(): void {
    const stored = this.stored();
    const { primarySeed, tertiarySeed, neutralSeed, portalTitle } = this.form.controls;
    if (!primarySeed.valid || !tertiarySeed.valid || !neutralSeed.valid) {
      return;
    }
    if (!stored || (!this.dirtyFromStored() && !this.companyLookInUse())) {
      this.branding.preview(null);
      return;
    }
    this.branding.preview({
      logoUrl: stored.logoUrl ?? null,
      logoDarkUrl: stored.logoDarkUrl ?? null,
      faviconUrl: stored.faviconUrl ?? null,
      loginBackgroundUrl: this.isCompany
        ? (this.branding.deployment()?.loginBackgroundUrl ?? null)
        : (stored.loginBackgroundUrl ?? null),
      primarySeed: primarySeed.value,
      tertiarySeed: tertiarySeed.value,
      neutralSeed: neutralSeed.value,
      portalTitle: portalTitle.value,
    });
  }

  protected syncHex(control: 'primarySeed' | 'tertiarySeed' | 'neutralSeed', value: string): void {
    this.form.controls[control].setValue(value);
    this.form.controls[control].markAsDirty();
  }

  /** Local (per-browser) preference — applies immediately, no Save needed. */
  protected setWeekStart(value: WeekStart): void {
    this.calendarPrefs.setWeekStart(value);
  }

  protected save(): void {
    if (this.form.invalid || this.saving() || !this.canSave()) {
      return;
    }
    this.saving.set(true);
    const request = this.form.getRawValue();
    const saved: Observable<UpdatePortalBrandingRequest> = this.isCompany
      ? this.branding.updateCompany(request).pipe(tap((b) => this.company.set(b)))
      : this.branding.update(request);
    saved.subscribe({
      next: (b) => {
        this.patchFromStored(b);
        this.saving.set(false);
        this.snackbar.success(this.transloco.translate('settings.saved'));
      },
      error: (err: unknown) => {
        this.saving.set(false);
        const message = apiErrorMessage(err, this.transloco.translate('settings.saveError'));
        if (message) this.snackbar.error(message);
      },
    });
  }

  protected revertChanges(): void {
    this.branding.preview(null);
    if (this.isCompany) {
      const company = this.company();
      if (company) this.patchFromStored(company);
      this.snackbar.info(this.transloco.translate('settings.reverted'));
      return;
    }
    this.branding
      .revert()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((b) => {
        this.patchFromStored(b);
        this.snackbar.info(this.transloco.translate('settings.reverted'));
      });
  }

  /** Company scope: drops the company's own look, colours and images, for the deployment's. */
  protected useStandardLook(): void {
    if (
      !this.isCompany ||
      this.saving() ||
      !confirm(this.transloco.translate('settings.standardLookConfirm'))
    ) {
      return;
    }
    this.saving.set(true);
    this.branding.resetCompany().subscribe({
      next: () => {
        this.saving.set(false);
        this.snackbar.success(this.transloco.translate('settings.standardLookRestored'));
        this.loadCompany();
      },
      error: (err: unknown) => {
        this.saving.set(false);
        const message = apiErrorMessage(err, this.transloco.translate('settings.saveError'));
        if (message) this.snackbar.error(message);
      },
    });
  }

  protected onFileSelected(kind: BrandingAssetKind, event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) {
      return;
    }
    if (file.size > MAX_ASSET_BYTES) {
      this.snackbar.error(this.transloco.translate('settings.assetTooLarge'));
      return;
    }

    this.uploading.set(kind);
    const upload: Observable<unknown> = this.isCompany
      ? this.branding.uploadCompanyAsset(kind as CompanyAssetKind, file)
      : this.branding.uploadAsset(kind, file);
    upload.subscribe({
      next: (result) => {
        if (this.isCompany) this.company.set(result as CompanyBranding);
        this.uploading.set(null);
        this.pushPreview();
        this.snackbar.success(this.transloco.translate('settings.assetUploaded'));
      },
      error: (err: unknown) => {
        this.uploading.set(null);
        const message = apiErrorMessage(err, this.transloco.translate('settings.assetError'));
        if (message) this.snackbar.error(message);
      },
    });
  }

  /** Company scope: takes one image off the company's look. */
  protected removeAsset(kind: BrandingAssetKind): void {
    if (!this.isCompany || this.uploading() !== null) {
      return;
    }
    this.uploading.set(kind);
    this.branding.removeCompanyAsset(kind as CompanyAssetKind).subscribe({
      next: (company) => {
        this.company.set(company);
        this.uploading.set(null);
        this.pushPreview();
        this.snackbar.success(this.transloco.translate('settings.assetRemoved'));
      },
      error: (err: unknown) => {
        this.uploading.set(null);
        const message = apiErrorMessage(err, this.transloco.translate('settings.assetError'));
        if (message) this.snackbar.error(message);
      },
    });
  }

  protected assetUrl(kind: BrandingAssetKind): string | null {
    const b = this.stored();
    if (!b) return null;
    return kind === 'logo'
      ? (b.logoUrl ?? null)
      : kind === 'logo-dark'
        ? (b.logoDarkUrl ?? null)
        : kind === 'favicon'
          ? (b.faviconUrl ?? null)
          : (b.loginBackgroundUrl ?? null);
  }
}
