import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { QuoteFollowUp } from '../../../core/models/quote.model';
import { QuotesService } from '../../../core/services/quotes.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { QuoteFollowUpsComponent } from './quote-follow-ups.component';

const followUp = (values: Partial<QuoteFollowUp> = {}): QuoteFollowUp => ({
  id: 1,
  dueDate: '2020-01-01T00:00:00Z',
  note: 'Call back',
  ownerId: 'me',
  ownerName: 'Me',
  doneAt: null,
  doneBy: null,
  createdAt: '2019-12-01T10:00:00Z',
  createdBy: 'Me',
  ...values,
});

describe('QuoteFollowUpsComponent', () => {
  const service = { saveFollowUp: vi.fn(), setFollowUpDone: vi.fn(), deleteFollowUp: vi.fn() };
  const snackbar = { success: vi.fn(), error: vi.fn() };
  const open = vi.fn();
  const changed = vi.fn();

  function create(followUps: QuoteFollowUp[]) {
    TestBed.configureTestingModule({
      imports: [
        QuoteFollowUpsComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: QuotesService, useValue: service },
        { provide: SnackbarService, useValue: snackbar },
        { provide: MatDialog, useValue: { open } },
      ],
    });
    const fixture = TestBed.createComponent(QuoteFollowUpsComponent);
    fixture.componentRef.setInput('quoteId', 5);
    fixture.componentRef.setInput('followUps', followUps);
    fixture.componentInstance.changed.subscribe(changed);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const button = (label: string) =>
      el.querySelector<HTMLButtonElement>(`button[aria-label="quotes.followUps.${label}"]`)!;
    return { el, button };
  }

  beforeEach(() => vi.resetAllMocks());
  afterEach(() => vi.restoreAllMocks());

  it('marks what is late, but not once it is done', () => {
    const { el } = create([
      followUp(),
      followUp({ id: 2, dueDate: '2099-01-01T00:00:00Z' }),
      followUp({ id: 3, doneAt: '2020-02-01T10:00:00Z', doneBy: 'Me' }),
    ]);
    const late = [...el.querySelectorAll('.follow-ups__when')].map((x) =>
      x.classList.contains('follow-ups__when--late'),
    );
    expect(late).toEqual([true, false, false]);
  });

  it('marks one done or puts it back, and says the quote changed', () => {
    service.setFollowUpDone.mockReturnValue(of(followUp()));
    const { button } = create([followUp(), followUp({ id: 3, doneAt: '2020-02-01T10:00:00Z' })]);
    button('finish').click();
    expect(service.setFollowUpDone).toHaveBeenLastCalledWith(5, 1, true);
    button('reopen').click();
    expect(service.setFollowUpDone).toHaveBeenLastCalledWith(5, 3, false);
    expect(changed).toHaveBeenCalledTimes(2);
  });

  it('saves what the dialog answers, and nothing when it is cancelled', () => {
    const { button } = create([followUp()]);
    open.mockReturnValue({ afterClosed: () => of(undefined) });
    button('edit').click();
    expect(service.saveFollowUp).not.toHaveBeenCalled();

    service.saveFollowUp.mockReturnValue(of(followUp()));
    open.mockReturnValue({ afterClosed: () => of({ dueDate: '2099-01-02', note: 'Later' }) });
    button('edit').click();
    expect(service.saveFollowUp).toHaveBeenCalledWith(
      5,
      { dueDate: '2099-01-02', note: 'Later', ownerId: undefined },
      1,
    );
    expect(changed).toHaveBeenCalledTimes(1);
  });

  it("removes one only when asked twice, and gives the server's reason for a refusal", () => {
    const { button } = create([followUp()]);
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);
    button('remove').click();
    expect(service.deleteFollowUp).not.toHaveBeenCalled();

    confirm.mockReturnValue(true);
    service.deleteFollowUp.mockReturnValue(
      throwError(() => ({ status: 400, error: { detail: 'Because.' } })),
    );
    button('remove').click();
    expect(snackbar.error).toHaveBeenCalledWith('Because.');
    expect(changed).not.toHaveBeenCalled();
    expect(button('remove').disabled).toBe(false);
  });
});
