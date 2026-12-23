import { HttpErrorResponse } from '@angular/common/http';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { Client, ClientMergePreview, ClientMergeSide } from '../../../core/models/client.model';
import { ClientsService } from '../../../core/services/clients.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { aClient } from '../../../testing/api-fixtures';
import { ClientMergeDialogComponent } from './client-merge-dialog.component';

function side(
  id: number,
  values: Partial<Client>,
  counts: Partial<ClientMergeSide> = {},
): ClientMergeSide {
  const client = aClient({
    id,
    code: `C${id}`,
    fullName: 'Rossi',
    city: 'Como',
    rowVersion: `v${id}`,
    ...values,
  });
  return { client, referredByName: null, quotes: 0, repairs: 0, referred: 0, ...counts };
}

/** C1 was entered first and has the phone; C2 has the e-mail, another name, and was referred by C1. */
const FIRST = side(1, { phone: '031 1' }, { quotes: 2 });
const SECOND = side(
  2,
  { fullName: 'Rossi Mario', email: 'm@example.com', referredByClientId: 1 },
  { referredByName: 'Rossi', repairs: 1 },
);

describe('ClientMergeDialogComponent', () => {
  let fixture: ComponentFixture<ClientMergeDialogComponent>;
  const close = vi.fn();
  const snackbar = { success: vi.fn(), error: vi.fn() };
  const service = { mergePreview: vi.fn(), merge: vi.fn(), setDistinct: vi.fn() };

  const el = () => fixture.nativeElement as HTMLElement;
  const text = () => el().textContent!.replace(/\s+/g, ' ');
  const button = (label: string) =>
    [...el().querySelectorAll('button')].find((b) => b.textContent!.includes(label))!;
  const radio = (row: string, index: number) =>
    el().querySelectorAll<HTMLInputElement>(`[aria-labelledby="merge-${row}"] input`)[index];
  const press = async (target: HTMLElement) => {
    target.click();
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  };

  async function open(obstacles: (keepId: number) => ClientMergePreview['obstacles'] = () => []) {
    vi.resetAllMocks();
    service.mergePreview.mockImplementation((keepId: number) =>
      of({
        keep: keepId === 1 ? FIRST : SECOND,
        remove: keepId === 1 ? SECOND : FIRST,
        obstacles: obstacles(keepId),
      }),
    );
    TestBed.configureTestingModule({
      imports: [ClientMergeDialogComponent, TranslocoTestingModule.forRoot({ langs: { en: {} } })],
      providers: [
        { provide: MAT_DIALOG_DATA, useValue: { firstId: 1, secondId: 2 } },
        { provide: MatDialogRef, useValue: { close } },
        { provide: ClientsService, useValue: service },
        { provide: SnackbarService, useValue: snackbar },
      ],
    });
    fixture = TestBed.createComponent(ClientMergeDialogComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  it('shows what differs, keeps the first and fills its gaps from the other', async () => {
    await open();

    expect(radio('keep', 0).checked).toBe(true);
    // The city is the same, and a referral by the other of the two is nothing to keep.
    expect([...el().querySelectorAll('.merge__label')].map((l) => l.id)).toEqual([
      'merge-keep',
      'merge-FullName',
      'merge-Phone',
      'merge-Email',
    ]);
    expect(radio('FullName', 0).checked).toBe(true);
    expect(radio('Phone', 0).checked).toBe(true);
    expect(radio('Email', 1).checked).toBe(true);
  });

  it('merges what was chosen, once confirmed', async () => {
    await open();
    service.merge.mockReturnValue(of(FIRST.client));
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);

    await press(radio('FullName', 1));
    await press(button('clients.merge.action'));
    expect(service.merge).not.toHaveBeenCalled();

    confirm.mockReturnValue(true);
    await press(button('clients.merge.action'));
    expect(service.merge).toHaveBeenCalledWith(1, {
      removeId: 2,
      keepVersion: 'v1',
      removeVersion: 'v2',
      take: ['FullName', 'Email'],
    });
    expect(close).toHaveBeenCalledWith(true);
  });

  it('asks again what is in the way when the other one is to stay', async () => {
    await open((keepId) => (keepId === 1 ? ['OrderNotSent'] : []));
    expect(text()).toContain('clients.merge.obstacles.OrderNotSent');
    expect(button('clients.merge.action').disabled).toBe(true);

    await press(radio('keep', 1));

    expect(service.mergePreview).toHaveBeenLastCalledWith(2, 1);
    expect(text()).not.toContain('OrderNotSent');
    expect(button('clients.merge.action').disabled).toBe(false);
    // Whose value each field takes follows, where nobody chose; both stay in their places.
    expect(radio('FullName', 1).checked).toBe(true);
    expect(radio('Phone', 0).checked).toBe(true);
  });

  it('remembers that they are not the same', async () => {
    await open();
    service.setDistinct.mockReturnValue(of(undefined));

    await press(button('clients.merge.distinct'));

    expect(service.setDistinct).toHaveBeenCalledWith(1, 2, true);
    expect(close).toHaveBeenCalledWith(true);
  });

  it('shows them again as they are when one changed in the meantime', async () => {
    await open();
    service.merge.mockReturnValue(
      throwError(
        () =>
          new HttpErrorResponse({
            status: 409,
            error: { detail: 'Someone else changed this record' },
          }),
      ),
    );
    vi.spyOn(window, 'confirm').mockReturnValue(true);

    await press(button('clients.merge.action'));

    expect(snackbar.error).toHaveBeenCalledWith('Someone else changed this record');
    expect(service.mergePreview).toHaveBeenCalledTimes(2);
    expect(close).not.toHaveBeenCalled();
  });

  it('says why they cannot be compared', async () => {
    await open();
    service.mergePreview.mockReturnValue(
      throwError(
        () =>
          new HttpErrorResponse({
            status: 400,
            error: { detail: 'Merging clients covers every store' },
          }),
      ),
    );

    await press(radio('keep', 1));

    expect(el().querySelector('[role=alert]')!.textContent).toContain(
      'Merging clients covers every store',
    );
    expect(button('clients.merge.action').disabled).toBe(true);
  });
});
