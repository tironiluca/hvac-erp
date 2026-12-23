import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTableModule } from '@angular/material/table';
import { Router, RouterLink } from '@angular/router';
import { TranslocoModule } from '@jsverse/transloco';
import { Product } from '../../../core/models/lookup.model';
import { injectCompactLayout } from '../../../core/layout/compact-layout';
import { UnitMatricesService } from '../../../core/services/unit-matrices.service';
import { ProductPickerComponent } from '../../../shared/product-picker/product-picker.component';

/** The outdoor units whose indoor units are listed, for the company's Admin, and a search to enter another's. */
@Component({
  selector: 'hvac-unit-matrices',
  imports: [DatePipe, MatProgressSpinnerModule, MatTableModule, ProductPickerComponent, RouterLink, TranslocoModule],
  templateUrl: './unit-matrices.component.html',
  styleUrl: './unit-matrix.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UnitMatricesComponent {
  private readonly service = inject(UnitMatricesService);
  private readonly router = inject(Router);

  protected readonly matrices = rxResource({ stream: () => this.service.list() });
  private readonly compact = injectCompactLayout();
  protected readonly columns = computed(() =>
    this.compact() ? ['outdoor', 'units', 'combinations'] : ['outdoor', 'max', 'units', 'combinations', 'source', 'changed'],
  );

  protected open({ id }: Product): void {
    void this.router.navigate(['/settings/company/unit-matrices', id]);
  }
}
