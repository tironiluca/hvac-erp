import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { UnitMatrixImport, UnitMatrixImportItem } from '../../../core/models/catalogue.model';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { UnitMatricesService } from '../../../core/services/unit-matrices.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { saveFile } from '../../../core/utils/save-file';
import { exportFile } from '../../../shared/data-table/table-export';
import { EXAMPLE, matrixFile } from './matrix-file';

/** The API's limit, with room for the form around the file. */
const MAX_BYTES = 2_000_000;

/** One part of what a file changes, such as `{ of: 'units', change: 'added', count: 3 }`. */
interface Change {
  of: 'units' | 'combinations';
  change: 'added' | 'changed' | 'removed';
  count: number;
}

const changesOf = ({ indoorUnits, combinations }: UnitMatrixImportItem): Change[] =>
  (
    [
      ['units', indoorUnits],
      ['combinations', combinations],
    ] as const
  ).flatMap(([of, counts]) =>
    (['added', 'changed', 'removed'] as const)
      .map((change) => ({ of, change, count: counts[change] }))
      .filter((c) => c.count > 0),
  );

/** Reads what outdoor units take from a file: it is tried first, and saved once the changes it would make are seen. */
@Component({
  selector: 'hvac-import-matrices-dialog',
  imports: [MatButtonModule, MatDialogModule, MatProgressBarModule, TranslocoModule],
  templateUrl: './import-matrices-dialog.component.html',
  styleUrl: './import-matrices-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ImportMatricesDialogComponent {
  private readonly service = inject(UnitMatricesService);
  private readonly snackbar = inject(SnackbarService);
  private readonly transloco = inject(TranslocoService);
  private readonly dialog =
    inject<MatDialogRef<ImportMatricesDialogComponent, boolean>>(MatDialogRef);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly file = signal<File | null>(null);
  protected readonly busy = signal(false);
  protected readonly report = signal<UnitMatrixImport | null>(null);
  protected readonly units = computed(() =>
    (this.report()?.outdoorUnits ?? []).map((unit) => ({ ...unit, changes: changesOf(unit) })),
  );
  /** How many outdoor units it changes; null while it cannot be saved. */
  protected readonly toSave = computed(() => {
    const changed = this.units().filter(
      (u) => u.isNew || u.detailsChanged || u.changes.length,
    ).length;
    return this.report()?.problemCount === 0 && changed ? changed : null;
  });

  protected choose(event: Event): void {
    const picker = event.target as HTMLInputElement;
    const file = picker.files?.[0];
    picker.value = ''; // choosing the same file again, corrected, must count as a change
    if (!file || this.busy()) return;
    if (file.size > MAX_BYTES) {
      this.snackbar.error(this.transloco.translate('admin.unitMatrices.import.tooLarge'));
      return;
    }
    this.file.set(file);
    this.send(file, false);
  }

  protected save(): void {
    const file = this.file();
    if (file && this.toSave() && !this.busy()) this.send(file, true);
  }

  protected async example(): Promise<void> {
    saveFile(await exportFile(matrixFile(EXAMPLE), 'xlsx'), 'compatible-units-example.xlsx');
  }

  private send(file: File, apply: boolean): void {
    this.busy.set(true);
    if (!apply) this.report.set(null);
    this.service
      .import(file, apply)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (report) => {
          this.busy.set(false);
          this.report.set(report);
          if (report.applied) {
            this.snackbar.success(this.transloco.translate('admin.unitMatrices.saved'));
            this.dialog.close(true);
          }
        },
        error: (err: unknown) => {
          this.busy.set(false);
          const message = apiErrorMessage(
            err,
            this.transloco.translate('admin.unitMatrices.import.failed'),
          );
          if (message) this.snackbar.error(message);
        },
      });
  }
}
