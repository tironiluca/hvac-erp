import { TestBed } from '@angular/core/testing';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { Observable, of, throwError } from 'rxjs';
import { ProductPrice } from '../../../core/models/catalogue.model';
import { ReferenceListsService } from '../../../core/services/reference-lists.service';
import { ProductPricesComponent } from './product-prices.component';

describe('ProductPricesComponent', () => {
  const price = (over: Partial<ProductPrice> = {}): ProductPrice => ({
    validFrom: '2026-10-01T08:30:00Z',
    price: 900,
    pricePrepared: null,
    priceNotPrepared: null,
    hydronicPrice: null,
    extraPrice: 0,
    changedBy: null,
    ...over,
  });

  async function render(answer: Observable<ProductPrice[]>) {
    TestBed.configureTestingModule({
      imports: [
        ProductPricesComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: { 'referenceLists.prices.by': 'by {{name}}' } },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [{ provide: ReferenceListsService, useValue: { productPrices: () => answer } }],
    });
    const fixture = TestBed.createComponent(ProductPricesComponent);
    fixture.componentRef.setInput('productId', 7);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return {
      rows: [...element.querySelectorAll('li')].map((li) => li.textContent.replace(/\s+/g, ' ')),
      text: element.textContent,
    };
  }

  it('lists the prices as answered, naming who set them and only the other prices that are set', async () => {
    const { rows } = await render(
      of([price({ price: 950, pricePrepared: 920, changedBy: 'Ada' }), price()]),
    );

    expect(rows).toHaveLength(2);
    expect(rows[0]).toContain('950.00 €');
    expect(rows[0]).toContain('by Ada');
    expect(rows[0]).toContain('referenceLists.fields.pricePrepared: 920.00 €');
    expect(rows[0]).not.toContain('extraPrice');
    expect(rows[1]).toContain('900.00 €');
    expect(rows[1]).not.toContain('by');
  });

  it('says so when there is nothing to show, or it cannot be loaded', async () => {
    expect((await render(of([]))).text).toContain('referenceLists.prices.none');
    TestBed.resetTestingModule();
    expect((await render(throwError(() => new Error('down')))).text).toContain(
      'referenceLists.prices.error',
    );
  });
});
