import { Clipboard } from '@angular/cdk/clipboard';
import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { environment } from '../../../../environments/environment';
import { ReferenceListsService } from '../../../core/services/reference-lists.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { CalendarLinkComponent } from './calendar-link.component';

describe('CalendarLinkComponent', () => {
  const lists = { createCalendarLink: vi.fn(), removeCalendarLink: vi.fn() };
  const snackbar = { success: vi.fn(), error: vi.fn() };
  const copy = vi.fn(() => true);
  const changed = vi.fn();
  let sure: ReturnType<typeof vi.spyOn>;

  function setup(createdAt: string | null = null) {
    vi.clearAllMocks();
    lists.createCalendarLink.mockReturnValue(of({ key: 'k1', createdAt: '2027-01-02T10:00:00Z' }));
    lists.removeCalendarLink.mockReturnValue(of(undefined));
    sure = vi.spyOn(window, 'confirm').mockReturnValue(true);
    TestBed.configureTestingModule({
      imports: [
        CalendarLinkComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: ReferenceListsService, useValue: lists },
        { provide: SnackbarService, useValue: snackbar },
        { provide: Clipboard, useValue: { copy } },
      ],
    });
    const fixture = TestBed.createComponent(CalendarLinkComponent);
    fixture.componentRef.setInput('installerId', 4);
    fixture.componentRef.setInput('createdAt', createdAt);
    fixture.componentInstance.changed.subscribe(changed);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const buttons = () => [
      ...el.querySelectorAll<HTMLButtonElement>('.calendar-link__actions button'),
    ];
    return {
      el,
      labels: () =>
        buttons().map((b) => b.textContent!.trim().replace('referenceLists.calendar.', '')),
      press: (index: number) => {
        buttons()[index].click();
        fixture.detectChanges();
      },
      address: () => el.querySelector('input')?.value,
    };
  }

  afterEach(() => sure.mockRestore());

  it('makes an address and shows it to be copied', () => {
    const { el, labels, press, address } = setup();
    expect(labels()).toEqual(['make']);
    press(0);
    expect(lists.createCalendarLink).toHaveBeenCalledExactlyOnceWith(4);
    expect(sure).not.toHaveBeenCalled();
    expect(address()).toBe(`${environment.apiUrl}/calendar-feeds/k1.ics?lang=en`);
    expect(changed).toHaveBeenCalledOnce();
    expect(labels()).toEqual(['replace', 'remove']);

    el.querySelector<HTMLButtonElement>('button[matSuffix]')!.click();
    expect(copy).toHaveBeenCalledWith(address());
    expect(snackbar.success).toHaveBeenCalled();
  });

  it('asks before the address in use stops working', () => {
    const { el, labels, press, address } = setup('2027-01-01T10:00:00Z');
    expect(el.textContent).toContain('referenceLists.calendar.since');
    expect(address()).toBeUndefined();
    sure.mockReturnValue(false);
    press(0);
    press(1);
    expect(lists.createCalendarLink).not.toHaveBeenCalled();
    expect(lists.removeCalendarLink).not.toHaveBeenCalled();

    sure.mockReturnValue(true);
    press(1);
    expect(lists.removeCalendarLink).toHaveBeenCalledExactlyOnceWith(4);
    expect(labels()).toEqual(['make']);
  });

  it('says why it could not', () => {
    const { press, labels } = setup();
    lists.createCalendarLink.mockReturnValue(
      throwError(() => new HttpErrorResponse({ status: 400, error: { detail: 'Retired.' } })),
    );
    press(0);
    expect(snackbar.error).toHaveBeenCalledWith('Retired.');
    expect(labels()).toEqual(['make']);
    expect(changed).not.toHaveBeenCalled();
  });
});
