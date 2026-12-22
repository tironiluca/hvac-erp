import { TestBed } from '@angular/core/testing';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { IncentiveSchemeExampleComponent } from './incentive-scheme-example.component';

const en = {
  referenceLists: {
    example: {
      fixed: 'Fixed amount:',
      shown: 'Shown only.',
      beforeVat: 'Before VAT.',
      afterVat: 'After VAT.',
      inBasis: 'In the basis.',
      raised: 'Raised to the next {{step}} €:',
      customerPays: 'The customer pays {{percent}}%:',
      incomplete: 'Fill in the figures.',
    },
  },
};

const discount = {
  kind: 'InvoiceDiscount',
  percent: 50,
  threshold: 2000,
  rateBelowThreshold: 1.3,
  rateAboveThreshold: 1.2,
  roundingStep: 50,
};

describe('IncentiveSchemeExampleComponent', () => {
  function render(draft: object, base?: string) {
    TestBed.configureTestingModule({
      imports: [
        IncentiveSchemeExampleComponent,
        TranslocoTestingModule.forRoot({
          langs: { en },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
          preloadLangs: true,
        }),
      ],
    });
    const fixture = TestBed.createComponent(IncentiveSchemeExampleComponent);
    fixture.componentRef.setInput('draft', draft);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    if (base !== undefined) {
      const input = element.querySelector('input')!;
      input.value = base;
      input.dispatchEvent(new Event('input'));
      fixture.detectChanges();
    }
    return [...element.querySelectorAll('p')].map((p) =>
      p.textContent!.replace(/\s+/g, ' ').trim(),
    );
  }

  it('raises an invoice discount to the next step and splits it, a full step on an exact multiple', () => {
    expect(render(discount)).toEqual([
      '1,500.00 € × 1.3 = 1,950.00 €',
      'Raised to the next 50.00 €: 2,000.00 €',
      'The customer pays 50%: 1,000.00 €',
    ]);
  });

  it('uses the rate from the threshold up for the price typed', () => {
    expect(render(discount, '2000')).toEqual([
      '2,000.00 € × 1.2 = 2,400.00 €',
      'Raised to the next 50.00 €: 2,450.00 €',
      'The customer pays 50%: 1,225.00 €',
    ]);
  });

  it('waits for every figure an invoice discount needs', () => {
    expect(render({ ...discount, roundingStep: null })).toEqual(['Fill in the figures.']);
  });

  it('shows a percentage of the equipment, or the fixed amount, and how it is charged', () => {
    const amount = { kind: 'QuoteAmount', percent: 8, defaultAmount: 100 };
    expect(render({ ...amount, addToPrice: true, chargeBeforeVat: true })).toEqual([
      '8% × 3,000.00 € = 240.00 €',
      'Before VAT.',
    ]);
    TestBed.resetTestingModule();
    expect(render({ ...amount, percent: null, includeInInvoiceDiscountBasis: true })).toEqual([
      'Fixed amount: 100.00 €',
      'Shown only. In the basis.',
    ]);
  });
});
