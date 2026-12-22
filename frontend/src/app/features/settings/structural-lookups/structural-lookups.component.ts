import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { ActivatedRoute, Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatChipsModule } from '@angular/material/chips';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { StructuralLookup } from '../../../core/models/lookup.model';
import { PlatformLookupsService } from '../../../core/services/platform-lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { injectCompactLayout } from '../../../core/layout/compact-layout';
import {
  StructuralLookupDialogComponent,
  StructuralLookupDialogData,
} from './structural-lookup-dialog.component';
import { RefrigerantDialogComponent } from './refrigerant-dialog.component';
import { STRUCTURAL_LOOKUPS, StructuralLookupKind } from './structural-lookups';

/**
 * The lookups every company shares, for platform administrators: pick one (`?kind=`), then edit a
 * row's label, description, colour and order, or retire it — except the codes the application
 * relies on. Codes are fixed: the application and the records name rows by code. Only the refrigerants
 * grow, as new ones reach the market.
 */
@Component({
  selector: 'hvac-structural-lookups',
  imports: [
    DecimalPipe,
    MatButtonModule,
    MatChipsModule,
    MatFormFieldModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatSelectModule,
    MatTableModule,
    MatTooltipModule,
    TranslocoModule,
  ],
  templateUrl: './structural-lookups.component.html',
  styleUrl: './structural-lookups.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StructuralLookupsComponent {
  private readonly lookups = inject(PlatformLookupsService);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly snackbar = inject(SnackbarService);
  private readonly transloco = inject(TranslocoService);

  protected readonly kinds = STRUCTURAL_LOOKUPS;
  protected readonly kind = signal<StructuralLookupKind>(
    STRUCTURAL_LOOKUPS.find((k) => k.kind === this.route.snapshot.queryParamMap.get('kind')) ??
      STRUCTURAL_LOOKUPS[0],
  );
  protected readonly compact = injectCompactLayout();
  protected readonly displayedColumns = computed(() =>
    this.compact()
      ? ['summary', 'status']
      : this.kind().refrigerants
        ? ['sortOrder', 'code', 'label', 'gwp', 'status']
        : ['sortOrder', 'code', 'label', 'shownAs', 'color', 'status'],
  );
  protected readonly loading = signal(true);
  protected readonly rows = signal<StructuralLookup[]>([]);

  constructor() {
    this.reload();
  }

  protected select(kind: StructuralLookupKind): void {
    if (kind === this.kind()) return;
    this.kind.set(kind);
    void this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { kind: kind.kind },
      replaceUrl: true,
    });
    this.reload();
  }

  /** How the app names a row in the user's language; null when it has no translation for the code. */
  protected shownAs(row: StructuralLookup): string | null {
    const key = this.kind().shownAs?.(row.code);
    if (!key) return row.code;
    const text = this.transloco.translate(key);
    return text && text !== key ? text : null;
  }

  protected openEdit(row: StructuralLookup): void {
    this.dialog
      .open<StructuralLookupDialogComponent, StructuralLookupDialogData, StructuralLookup>(
        StructuralLookupDialogComponent,
        { data: { kind: this.kind(), row }, width: '560px' },
      )
      .afterClosed()
      .subscribe((saved) => {
        if (saved) this.reload();
      });
  }

  protected openAdd(): void {
    this.dialog
      .open<RefrigerantDialogComponent, never, StructuralLookup>(RefrigerantDialogComponent, {
        width: '560px',
      })
      .afterClosed()
      .subscribe((added) => {
        if (added) this.reload();
      });
  }

  private reload(): void {
    const kind = this.kind();
    this.loading.set(true);
    this.lookups.list(kind.kind).subscribe({
      next: (rows) => {
        // A reply for a lookup the user has already left is dropped.
        if (kind !== this.kind()) return;
        this.rows.set(rows);
        this.loading.set(false);
      },
      error: (err: unknown) => {
        if (kind !== this.kind()) return;
        this.rows.set([]);
        this.loading.set(false);
        const message = apiErrorMessage(err, this.transloco.translate('admin.loadError'));
        if (message) this.snackbar.error(message);
      },
    });
  }
}
