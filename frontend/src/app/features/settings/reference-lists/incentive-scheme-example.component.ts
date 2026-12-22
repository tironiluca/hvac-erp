import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { TranslocoModule } from '@jsverse/transloco';
import { IncentiveScheme } from '../../../core/models/lookup.model';
import {
  defaultQuoteAmount,
  invoiceDiscountRate,
  invoiceDiscountShare,
  invoiceDiscountTotal,
  quoteAmount,
} from '../../quotes/quote-price-estimate';

/** What an example starts from until the Admin types their own figure. */
const EXAMPLE_BASE: Record<IncentiveScheme['kind'], number> = {
  QuoteAmount: 3000,
  InvoiceDiscount: 1500,
};

/**
 * What an incentive scheme does to one quote, worked out by the functions the quote wizard's live
 * preview uses, so the example and the wizard cannot disagree. The figure it starts from — the
 * equipment list total, or the quote's price — can be changed.
 */
@Component({
  selector: 'hvac-incentive-scheme-example',
  imports: [DecimalPipe, MatFormFieldModule, MatInputModule, TranslocoModule],
  templateUrl: './incentive-scheme-example.component.html',
  styleUrl: './incentive-scheme-example.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class IncentiveSchemeExampleComponent {
  /** The scheme as the form describes it, which may be unfinished. */
  readonly draft = input.required<object>();

  protected readonly scheme = computed(() => this.draft() as IncentiveScheme);
  private readonly typed = signal<number | null>(null);
  protected readonly base = computed(() => this.typed() ?? EXAMPLE_BASE[this.scheme().kind]);

  /** A quote amount: how it is proposed on a quote, and what it comes to. */
  protected readonly quoteAmount = computed(() => {
    const scheme = this.scheme();
    if (scheme.kind !== 'QuoteAmount') return null;
    const { mode, value } = defaultQuoteAmount(scheme);
    return { mode, value, amount: quoteAmount(mode, value, this.base()) };
  });

  /** An invoice discount: the total it is raised to and the customer's share; null while a figure is missing. */
  protected readonly invoiceDiscount = computed(() => {
    const scheme = this.scheme();
    const needed = [
      scheme.rateBelowThreshold,
      scheme.rateAboveThreshold,
      scheme.roundingStep,
      scheme.percent,
    ];
    if (
      scheme.kind !== 'InvoiceDiscount' ||
      scheme.threshold == null ||
      needed.some((figure) => !figure || figure <= 0)
    ) {
      return null;
    }
    const base = this.base();
    const rate = invoiceDiscountRate(scheme, base);
    const total = invoiceDiscountTotal(scheme, base);
    return { rate, grossed: base * rate, total, share: invoiceDiscountShare(scheme, total) };
  });

  protected setBase(text: string): void {
    const value = Number(text);
    this.typed.set(text.trim() === '' || !Number.isFinite(value) || value < 0 ? null : value);
  }
}
