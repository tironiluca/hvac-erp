import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTableModule } from '@angular/material/table';
import { Router, RouterLink } from '@angular/router';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { from, lastValueFrom, map, mergeMap, toArray } from 'rxjs';
import { UnitMatrixListItem } from '../../../core/models/catalogue.model';
import { Product } from '../../../core/models/lookup.model';
import { injectCompactLayout } from '../../../core/layout/compact-layout';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { UnitMatricesService } from '../../../core/services/unit-matrices.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { saveFile } from '../../../core/utils/save-file';
import { exportFile } from '../../../shared/data-table/table-export';
import { ProductPickerComponent } from '../../../shared/product-picker/product-picker.component';
import { ImportMatricesDialogComponent } from './import-matrices-dialog.component';
import { matrixFile } from './matrix-file';

/** The outdoor units whose indoor units are listed, for the company's Admin, and a search to enter another's. */
@Component({
  selector: 'hvac-unit-matrices',
  imports: [
    DatePipe,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatTableModule,
    ProductPickerComponent,
    RouterLink,
    TranslocoModule,
  ],
  templateUrl: './unit-matrices.component.html',
  styleUrl: './unit-matrix.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UnitMatricesComponent {
  private readonly service = inject(UnitMatricesService);
  private readonly router = inject(Router);
  private readonly dialog = inject(MatDialog);
  private readonly snackbar = inject(SnackbarService);
  private readonly transloco = inject(TranslocoService);

  protected readonly matrices = rxResource({ stream: () => this.service.list() });
  private readonly compact = injectCompactLayout();
  protected readonly columns = computed(() =>
    this.compact()
      ? ['outdoor', 'units', 'combinations']
      : ['outdoor', 'max', 'units', 'combinations', 'source', 'changed'],
  );

  protected readonly downloading = signal(false);

  protected import(): void {
    this.dialog
      .open(ImportMatricesDialogComponent, { width: '640px' })
      .afterClosed()
      .subscribe((saved?: boolean) => {
        if (saved) this.matrices.reload();
      });
  }

  /** Saves every list as a workbook that can be changed and imported again. */
  protected async download(listed: readonly UnitMatrixListItem[]): Promise<void> {
    this.downloading.set(true);
    try {
      const matrices = await lastValueFrom(
        from(listed.map((unit, order) => ({ unit, order }))).pipe(
          mergeMap(
            ({ unit, order }) =>
              this.service.get(unit.productId).pipe(map((matrix) => ({ ...unit, order, matrix }))),
            4,
          ),
          toArray(),
        ),
      );
      saveFile(
        await exportFile(matrixFile(matrices.sort((a, b) => a.order - b.order)), 'xlsx'),
        'compatible-units.xlsx',
      );
    } catch (err: unknown) {
      const message = apiErrorMessage(err, this.transloco.translate('admin.loadError'));
      if (message) this.snackbar.error(message);
    } finally {
      this.downloading.set(false);
    }
  }

  protected open({ id }: Product): void {
    void this.router.navigate(['/settings/company/unit-matrices', id]);
  }
}
