import { TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { ClientsService } from '../../../core/services/clients.service';
import { DuplicateQuoteDialogComponent } from './duplicate-quote-dialog.component';

describe('DuplicateQuoteDialogComponent', () => {
  const close = vi.fn();

  function create() {
    close.mockReset();
    TestBed.configureTestingModule({
      imports: [
        DuplicateQuoteDialogComponent,
        TranslocoTestingModule.forRoot({
          langs: { it: {} },
          translocoConfig: { availableLangs: ['it'], defaultLang: 'it' },
        }),
      ],
      providers: [
        {
          provide: MAT_DIALOG_DATA,
          useValue: { number: '12/1', clientId: 9, clientName: 'Sample' },
        },
        { provide: MatDialogRef, useValue: { close } },
        { provide: ClientsService, useValue: { search: () => of([]) } },
      ],
    });
    const fixture = TestBed.createComponent(DuplicateQuoteDialogComponent);
    fixture.detectChanges();
    return fixture;
  }

  it("offers the quote's own client", async () => {
    const fixture = create();
    await fixture.whenStable(); // the autocomplete writes its value a tick later
    expect((fixture.nativeElement.querySelector('input') as HTMLInputElement).value).toBe('Sample');

    // Through the button: a form Angular does not handle would reload the page.
    (fixture.nativeElement.querySelector('button[type=submit]') as HTMLButtonElement).click();
    expect(close).toHaveBeenCalledWith(9);
  });

  it('takes another client, saying the site is left out, but not a name that was only typed', () => {
    const fixture = create();
    fixture.componentInstance['client'].setValue('Oth');
    fixture.componentInstance['submit']();
    expect(close).not.toHaveBeenCalled();

    fixture.componentInstance['client'].setValue({ id: 4, fullName: 'Other' });
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('mat-hint')).not.toBeNull();
    fixture.componentInstance['submit']();
    expect(close).toHaveBeenCalledWith(4);
  });
});
