import { TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { Observable, of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { FollowUpOwner, QuoteFollowUp } from '../../../core/models/quote.model';
import { AuthService } from '../../../core/services/auth.service';
import { QuotesService } from '../../../core/services/quotes.service';
import { FollowUpDialogComponent, FollowUpDialogData } from './follow-up-dialog.component';

const followUp: QuoteFollowUp = {
  id: 3,
  dueDate: '2026-12-10T00:00:00Z',
  note: 'Call back',
  ownerId: 'left',
  ownerName: 'Someone who left',
  doneAt: null,
  doneBy: null,
  createdAt: '2026-12-01T10:00:00Z',
  createdBy: 'Me',
};

describe('FollowUpDialogComponent', () => {
  const close = vi.fn();
  const followUpOwners = vi.fn<(id: number) => Observable<FollowUpOwner[]>>();

  function create(data: FollowUpDialogData) {
    close.mockReset();
    TestBed.configureTestingModule({
      imports: [
        FollowUpDialogComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: MAT_DIALOG_DATA, useValue: data },
        { provide: MatDialogRef, useValue: { close } },
        { provide: AuthService, useValue: { currentUser: () => ({ id: 'me' }) } },
        { provide: QuotesService, useValue: { followUpOwners } },
      ],
    });
    const fixture = TestBed.createComponent(FollowUpDialogComponent);
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => {
    followUpOwners.mockReset();
    followUpOwners.mockReturnValue(
      of([
        { id: 'me', name: 'Me' },
        { id: 'other', name: 'Other' },
      ]),
    );
  });

  it("needs a day, and is the user's own unless given to somebody else", () => {
    const fixture = create({ kind: 'follow-up', quoteId: 5 });
    const submit = fixture.nativeElement.querySelector('button[type=submit]') as HTMLButtonElement;
    submit.click();
    expect(close).not.toHaveBeenCalled();

    const day = new Date(new Date().getFullYear() + 1, 0, 7);
    fixture.componentInstance['form'].patchValue({ dueDate: day, note: '  Call  ' });
    submit.click();
    expect(close).toHaveBeenCalledWith({
      dueDate: `${day.getFullYear()}-01-07`,
      note: 'Call',
      ownerId: 'me',
    });
    expect(followUpOwners).toHaveBeenCalledWith(5);
  });

  it('still saves when the people could not be loaded', () => {
    followUpOwners.mockReturnValue(throwError(() => new Error('offline')));
    const fixture = create({ kind: 'follow-up', quoteId: 5 });
    expect(fixture.componentInstance['unlistedMe']()).toBe('me');
  });

  it('keeps the day and the owner of a late one, even an owner who has left', () => {
    const fixture = create({ kind: 'follow-up', quoteId: 5, followUp });
    expect(fixture.componentInstance['owners']().map((o) => o.id)).toEqual(['left', 'me', 'other']);

    fixture.componentInstance['submit']();
    expect(close).toHaveBeenCalledWith({
      dueDate: '2026-12-10',
      note: 'Call back',
      ownerId: 'left',
    });
  });

  it('takes a recall without a day, and asks nobody who it is for', () => {
    const fixture = create({ kind: 'recall' });
    expect(fixture.nativeElement.querySelector('mat-select')).toBeNull();
    expect(followUpOwners).not.toHaveBeenCalled();

    fixture.componentInstance['form'].patchValue({ note: 'No answer' });
    fixture.componentInstance['submit']();
    expect(close).toHaveBeenCalledWith(
      expect.objectContaining({ dueDate: undefined, note: 'No answer' }),
    );
  });
});
