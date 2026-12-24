import { HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatRadioModule } from '@angular/material/radio';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { finalize } from 'rxjs';
import {
  Client,
  ClientField,
  ClientMergePreview,
  ClientMergeSide,
} from '../../../core/models/client.model';
import { ClientsService } from '../../../core/services/clients.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { apiErrorMessage } from '../../../core/utils/api-error';

export interface ClientMergeDialogData {
  firstId: number;
  secondId: number;
}

/** The fields of a client in the order of the client form, with their label and their text. */
const FIELDS: readonly {
  field: ClientField;
  label: string;
  text: (side: ClientMergeSide) => string | null;
}[] = [
  { field: 'FullName', label: 'fullName', text: (s) => s.client.fullName },
  { field: 'Address', label: 'address', text: (s) => s.client.address },
  { field: 'City', label: 'city', text: (s) => s.client.city },
  { field: 'TaxCode', label: 'taxCode', text: (s) => s.client.taxCode },
  { field: 'Phone', label: 'phone', text: (s) => s.client.phone },
  { field: 'Mobile', label: 'mobile', text: (s) => s.client.mobile },
  { field: 'Email', label: 'email', text: (s) => s.client.email },
  { field: 'ShippingAddress', label: 'shippingAddress', text: (s) => s.client.shippingAddress },
  { field: 'ShippingCity', label: 'shippingCity', text: (s) => s.client.shippingCity },
  { field: 'Source', label: 'source', text: (s) => s.client.sourceDescription },
  { field: 'ReferredBy', label: 'referredBy', text: (s) => s.referredByName },
];

/** One field the two clients have differently. */
interface Difference {
  field: ClientField;
  label: string;
  values: { id: number; text: string | null }[];
}

/**
 * Two clients side by side, for an Admin to say that they are different people, or to make them one: which of them
 * stays, and field by field whose value. Closes with `true` once either is settled.
 */
@Component({
  selector: 'hvac-client-merge-dialog',
  imports: [
    FormsModule,
    MatButtonModule,
    MatDialogModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatRadioModule,
    TranslocoModule,
  ],
  templateUrl: './client-merge-dialog.component.html',
  styleUrl: './client-merge-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ClientMergeDialogComponent {
  private readonly clientsService = inject(ClientsService);
  private readonly snackbar = inject(SnackbarService);
  private readonly transloco = inject(TranslocoService);
  private readonly dialogRef =
    inject<MatDialogRef<ClientMergeDialogComponent, boolean>>(MatDialogRef);
  private readonly data = inject<ClientMergeDialogData>(MAT_DIALOG_DATA);

  protected readonly preview = signal<ClientMergePreview | null>(null);
  /** Why they cannot be compared. */
  protected readonly error = signal<string | null>(null);
  protected readonly busy = signal(false);
  /** The client that stays: the one entered first, unless the other is chosen. */
  protected readonly keepId = signal(this.data.firstId);
  /** Whose value each field takes, where someone chose. */
  private readonly chosen = signal<Partial<Record<ClientField, number>>>({});

  /** Both, in the order they were entered whichever stays. */
  protected readonly sides = computed(() => {
    const preview = this.preview();
    return preview
      ? [preview.keep, preview.remove].sort((a) => (a.client.id === this.data.firstId ? -1 : 1))
      : [];
  });

  protected readonly differences = computed<Difference[]>(() => {
    const sides = this.sides();
    return FIELDS.map(({ field, label, text }) => ({
      field,
      label: `clients.${label}`,
      values: sides.map((side) => ({
        id: side.client.id,
        text: this.isEachOther(field, side) ? null : text(side)?.trim() || null,
      })),
    })).filter(({ values }) => values.length === 2 && values[0].text !== values[1].text);
  });

  protected readonly obstacles = computed(() => this.preview()?.obstacles ?? []);

  constructor() {
    this.load();
  }

  /** Whose value a field takes: as chosen, else the one that stays, unless it has none. */
  protected valueFrom(difference: Difference): number {
    const kept = difference.values.find((value) => value.id === this.keepId())!;
    const other = difference.values.find((value) => value !== kept)!;
    return this.chosen()[difference.field] ?? (kept.text ? kept.id : other.id);
  }

  protected choose(field: ClientField, id: number): void {
    this.chosen.update((chosen) => ({ ...chosen, [field]: id }));
  }

  /** What is in the way depends on who stays, so it is asked again. */
  protected keep(id: number): void {
    this.keepId.set(id);
    this.load();
  }

  protected notTheSame(): void {
    this.settle(
      this.clientsService.setDistinct(this.data.firstId, this.data.secondId, true),
      'clients.merge.distinctSaved',
    );
  }

  protected merge(): void {
    const preview = this.preview();
    if (!preview || this.obstacles().length) return;
    const names = {
      gone: this.nameOf(preview.remove.client),
      kept: this.nameOf(preview.keep.client),
    };
    if (!window.confirm(this.transloco.translate('clients.merge.confirm', names))) return;
    this.settle(
      this.clientsService.merge(preview.keep.client.id, {
        removeId: preview.remove.client.id,
        keepVersion: preview.keep.client.rowVersion,
        removeVersion: preview.remove.client.rowVersion,
        take: this.differences()
          .filter((difference) => this.valueFrom(difference) !== preview.keep.client.id)
          .map((difference) => difference.field),
      }),
      'clients.merge.done',
    );
  }

  protected nameOf(client: Client): string {
    return `${client.fullName} (${client.code})`;
  }

  /** A referral by the other of the two ends with the merge: nobody refers themselves. */
  private isEachOther(field: ClientField, side: ClientMergeSide): boolean {
    return (
      field === 'ReferredBy' &&
      [this.data.firstId, this.data.secondId].includes(side.client.referredByClientId ?? 0)
    );
  }

  private load(): void {
    const keepId = this.keepId();
    const removeId = keepId === this.data.firstId ? this.data.secondId : this.data.firstId;
    this.busy.set(true);
    this.clientsService
      .mergePreview(keepId, removeId)
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({
        next: (preview) => {
          this.error.set(null);
          this.preview.set(preview);
        },
        error: (err: unknown) => {
          this.preview.set(null);
          this.error.set(
            apiErrorMessage(err, this.transloco.translate('clients.merge.loadError')) ??
              this.transloco.translate('clients.merge.loadError'),
          );
        },
      });
  }

  private settle(
    request: ReturnType<ClientsService['setDistinct']> | ReturnType<ClientsService['merge']>,
    done: string,
  ): void {
    this.busy.set(true);
    (request as ReturnType<ClientsService['setDistinct']>)
      .pipe(finalize(() => this.busy.set(false)))
      .subscribe({
        next: () => {
          this.snackbar.success(this.transloco.translate(done));
          this.dialogRef.close(true);
        },
        error: (err: unknown) => {
          const message = apiErrorMessage(err, this.transloco.translate('clients.merge.error'));
          if (message) this.snackbar.error(message);
          // One of them changed, or something came in the way: show them as they are now.
          if (err instanceof HttpErrorResponse && [400, 409].includes(err.status)) this.load();
        },
      });
  }
}
