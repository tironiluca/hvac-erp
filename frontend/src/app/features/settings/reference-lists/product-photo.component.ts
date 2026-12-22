import {
  ChangeDetectionStrategy,
  Component,
  inject,
  input,
  linkedSignal,
  output,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { map, Observable } from 'rxjs';
import { ProductAdmin } from '../../../core/models/catalogue.model';
import { ReferenceListsService } from '../../../core/services/reference-lists.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { apiErrorMessage } from '../../../core/utils/api-error';

/** What the API takes as a photo (`UploadedFileInspector.DetectPhotoType`, `ProductAdminService.MaxPhotoBytes`). */
export const PHOTO_TYPES = 'image/jpeg,image/png,image/webp';
export const MAX_PHOTO_BYTES = 5_000_000;

/**
 * A product's photo: shown through a link the API issues for this view (the file is private), set,
 * replaced or removed at once, without the form's Save.
 */
@Component({
  selector: 'hvac-product-photo',
  imports: [MatButtonModule, MatIconModule, MatProgressSpinnerModule, TranslocoModule],
  templateUrl: './product-photo.component.html',
  styleUrl: './product-photo.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductPhotoComponent {
  private readonly lists = inject(ReferenceListsService);
  private readonly snackbar = inject(SnackbarService);
  private readonly transloco = inject(TranslocoService);

  readonly productId = input.required<number>();
  /** Whether the product has a photo when the form opens. */
  readonly hasPhoto = input(false);
  /** The photo was set, replaced or removed. */
  readonly changed = output<void>();

  protected readonly accept = PHOTO_TYPES;
  protected readonly busy = signal(false);
  protected readonly present = linkedSignal(() => this.hasPhoto());
  /** Counts the photos set here, so a replaced one gets a new link. */
  private readonly version = signal(0);

  protected readonly link = rxResource({
    params: () => (this.present() ? { id: this.productId(), version: this.version() } : undefined),
    stream: ({ params }) => this.lists.productPhotoUrl(params.id).pipe(map(({ url }) => url)),
  });

  protected choose(event: Event): void {
    const picker = event.target as HTMLInputElement;
    const file = picker.files?.[0];
    picker.value = ''; // choosing the same file again must count as a change
    if (!file || this.busy()) return;
    if (file.size > MAX_PHOTO_BYTES) {
      this.snackbar.error(this.transloco.translate('referenceLists.photo.tooLarge'));
      return;
    }
    this.run(this.lists.setProductPhoto(this.productId(), file));
  }

  protected remove(): void {
    if (this.busy()) return;
    this.run(this.lists.removeProductPhoto(this.productId()));
  }

  private run(request$: Observable<ProductAdmin>): void {
    this.busy.set(true);
    request$.subscribe({
      next: ({ hasPhoto }) => {
        this.busy.set(false);
        this.version.update((n) => n + 1);
        this.present.set(hasPhoto);
        this.changed.emit();
      },
      error: (err: unknown) => {
        this.busy.set(false);
        const text = apiErrorMessage(err, this.transloco.translate('referenceLists.photo.error'));
        if (text) this.snackbar.error(text);
      },
    });
  }
}
