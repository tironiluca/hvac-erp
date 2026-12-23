import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { provideRouter } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { ClientDuplicate } from '../../../core/models/client.model';
import { ClientsService } from '../../../core/services/clients.service';
import { aClient } from '../../../testing/api-fixtures';
import { ClientDuplicatesComponent } from './client-duplicates.component';

const pair: ClientDuplicate = {
  first: aClient({ id: 3, code: 'C/03', fullName: 'Rossi', city: 'Como' }),
  second: aClient({ id: 9, code: 'C/09', fullName: 'Rossi Mario', city: null }),
  same: ['TaxCode', 'Phone'],
  strong: true,
};

describe('ClientDuplicatesComponent', () => {
  function setup(settled: boolean | undefined) {
    const duplicates = vi.fn(() => of({ items: [pair], total: 1, page: 1, size: 25 }));
    TestBed.configureTestingModule({
      imports: [ClientDuplicatesComponent, TranslocoTestingModule.forRoot({ langs: { en: {} } })],
      providers: [provideRouter([]), { provide: ClientsService, useValue: { duplicates } }],
    });
    const open = vi
      .spyOn(TestBed.inject(MatDialog), 'open')
      .mockReturnValue({ afterClosed: () => of(settled) } as never);
    const fixture = TestBed.createComponent(ClientDuplicatesComponent);
    fixture.detectChanges();
    TestBed.tick();
    fixture.detectChanges();
    const row = fixture.nativeElement.querySelector('tr.mat-mdc-row') as HTMLElement;
    return { duplicates, open, row };
  }

  it('lists the pairs with what they share, and compares the one opened', () => {
    const { duplicates, open, row } = setup(true);
    const cells = [...row.querySelectorAll('td')].map((c) =>
      c.textContent!.replace(/\s+/g, ' ').trim(),
    );
    expect(cells).toEqual([
      'RossiC/03 · Como',
      'Rossi MarioC/09',
      'en.clients.matches.same.TaxCode, en.clients.matches.same.Phone',
    ]);

    row.click();
    expect(open.mock.calls[0][1]).toEqual({ data: { firstId: 3, secondId: 9 } });
    expect(duplicates).toHaveBeenCalledTimes(2); // settled: it is no longer in the list
  });

  it('leaves the list alone when nothing was decided', () => {
    const { duplicates, row } = setup(undefined);
    row.click();
    expect(duplicates).toHaveBeenCalledOnce();
  });
});
