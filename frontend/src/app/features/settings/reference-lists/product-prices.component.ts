import { ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { TranslocoModule } from '@jsverse/transloco';
import { ProductPrice } from '../../../core/models/catalogue.model';
import { ReferenceListsService } from '../../../core/services/reference-lists.service';

/** What a product cost over time: the prices now, then each earlier set, with since when and by whom. */
@Component({
  selector: 'hvac-product-prices',
  imports: [DatePipe, DecimalPipe, MatProgressSpinnerModule, TranslocoModule],
  templateUrl: './product-prices.component.html',
  styleUrl: './product-prices.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ProductPricesComponent {
  private readonly lists = inject(ReferenceListsService);

  readonly productId = input.required<number>();

  protected readonly prices = rxResource({
    params: () => this.productId(),
    stream: ({ params }) => this.lists.productPrices(params),
  });

  /** The prices beside the main one that are set, by the name of their field on the form. */
  protected others(price: ProductPrice): { field: string; amount: number }[] {
    const { pricePrepared, priceNotPrepared, hydronicPrice, extraPrice } = price;
    return Object.entries({ pricePrepared, priceNotPrepared, hydronicPrice, extraPrice })
      .filter(([, amount]) => !!amount)
      .map(([field, amount]) => ({ field, amount: amount! }));
  }
}
