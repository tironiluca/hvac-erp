import { QuoteListItem, QuoteStatus } from '../../core/models/quote.model';

/** The key under `quotes.statuses` (and the `status-chip--` modifier) of a status. */
export function quoteStatusKey(status: QuoteStatus): string {
  switch (status) {
    case 'Confirmed':
      return 'confirmed';
    case 'Recalled':
      return 'recalled';
    case 'SurveyDone':
      return 'surveyed';
    default:
      return 'draft';
  }
}

/** The number as the office writes it: `12/1`, or `12/1.2` for a revision. */
export function quoteLabel(quote: Pick<QuoteListItem, 'number' | 'version' | 'revision'>): string {
  const label = `${quote.number}/${quote.version}`;
  return quote.revision > 0 ? `${label}.${quote.revision}` : label;
}
