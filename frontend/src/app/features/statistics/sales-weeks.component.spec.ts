import { TestBed } from '@angular/core/testing';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { SalesWeeksComponent } from './sales-weeks.component';

describe('SalesWeeksComponent', () => {
  it('puts each week in the month most of it falls in, with more colour for more', () => {
    TestBed.configureTestingModule({
      imports: [SalesWeeksComponent, TranslocoTestingModule.forRoot({ langs: { en: {} } })],
    });
    const fixture = TestBed.createComponent(SalesWeeksComponent);
    fixture.componentRef.setInput('weeks', [
      { monday: '2026-11-30', issuedCount: 4, purchaseCount: 0 }, // from its Thursday on it is December
      { monday: '2026-12-07', issuedCount: 2, purchaseCount: 1 },
      { monday: '2026-12-28', issuedCount: 1, purchaseCount: 0 }, // Thursday is the 31st
      { monday: '2027-01-04', issuedCount: 0, purchaseCount: 0 },
    ]);
    fixture.detectChanges();
    const rows = [...(fixture.nativeElement as HTMLElement).querySelectorAll('tbody tr')].map(
      (tr) => [...tr.children] as HTMLElement[],
    );
    expect(rows.map((cells) => cells.map((c) => c.textContent!.trim()))).toEqual([
      ['2026-12', '4', '2', '', '', '1', '', '0', '1', '', '', '0'],
      ['2027-01', '0', '', '', '', '', '', '0', '', '', '', ''],
    ]);
    expect(rows[0][1].title).toBe('30/11 – 06/12');
    expect(rows[0].slice(1, 3).map((td) => td.style.getPropertyValue('--share'))).toEqual([
      '100%',
      '50%',
    ]);
  });
});
