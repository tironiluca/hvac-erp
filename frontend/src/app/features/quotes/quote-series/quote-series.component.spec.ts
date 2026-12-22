import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { QuoteListItem } from '../../../core/models/quote.model';
import { QuoteSeriesComponent } from './quote-series.component';

const item = (id: number, version: number, revision: number) =>
  ({ id, number: 12, version, revision, currentStatus: 'Draft', finalPrice: 100 }) as QuoteListItem;

describe('QuoteSeriesComponent', () => {
  function render(series: QuoteListItem[], currentId: number): HTMLElement {
    TestBed.configureTestingModule({
      imports: [
        QuoteSeriesComponent,
        TranslocoTestingModule.forRoot({
          langs: { it: {} },
          translocoConfig: { availableLangs: ['it'], defaultLang: 'it' },
        }),
      ],
      providers: [provideRouter([])],
    });
    const fixture = TestBed.createComponent(QuoteSeriesComponent);
    fixture.componentRef.setInput('series', series);
    fixture.componentRef.setInput('currentId', currentId);
    fixture.detectChanges();
    return fixture.nativeElement;
  }
  const series = [item(5, 1, 0), item(6, 1, 1), item(7, 2, 0)];
  const compareLink = (el: HTMLElement) => el.querySelector('nav > a')!.getAttribute('href');

  it('shows nothing for a quote that is the only one', () => {
    expect(render([item(5, 1, 0)], 5).querySelector('nav')).toBeNull();
  });

  it('links every version and revision, marking the open one', () => {
    const links = [...render(series, 6).querySelectorAll('li a')];

    expect(links.map((a) => a.getAttribute('href'))).toEqual([
      '/quotes/5',
      '/quotes/6',
      '/quotes/7',
    ]);
    expect(links.map((a) => a.querySelector('strong')!.textContent)).toEqual([
      '12/1',
      '12/1.1',
      '12/2',
    ]);
    expect(links.map((a) => a.getAttribute('aria-current'))).toEqual([null, 'page', null]);
  });

  it('compares with the next one', () => {
    expect(compareLink(render(series, 5))).toBe('/quotes/5/compare/6');
  });

  it('compares the last with the one before', () => {
    expect(compareLink(render(series, 7))).toBe('/quotes/6/compare/7');
  });
});
