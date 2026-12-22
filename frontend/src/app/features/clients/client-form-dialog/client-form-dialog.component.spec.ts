import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { Client } from '../../../core/models/client.model';
import { ClientsService } from '../../../core/services/clients.service';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { ClientFormDialogComponent } from './client-form-dialog.component';
import { aClient } from '../../../testing/api-fixtures';

const client = aClient({ id: 7, code: 'C/01', fullName: 'Verdi' });

describe('ClientFormDialogComponent', () => {
  const originalCreate = URL.createObjectURL;
  const originalRevoke = URL.revokeObjectURL;
  let exportData: ReturnType<typeof vi.fn>;
  let snackbarError: ReturnType<typeof vi.fn>;

  afterEach(() => {
    URL.createObjectURL = originalCreate;
    URL.revokeObjectURL = originalRevoke;
    vi.restoreAllMocks();
  });

  function setup(isAdmin: boolean, data: { client?: Client } = { client }) {
    snackbarError = vi.fn();
    TestBed.configureTestingModule({
      imports: [
        ClientFormDialogComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: MatDialogRef, useValue: { close: vi.fn() } },
        { provide: MAT_DIALOG_DATA, useValue: data },
        { provide: ClientsService, useValue: { exportData, search: () => of([]) } },
        { provide: LookupsService, useValue: { getClientSources: () => of([]) } },
        { provide: SnackbarService, useValue: { success: vi.fn(), error: snackbarError } },
        { provide: CurrentUserService, useValue: { isAdmin: signal(isAdmin) } },
      ],
    });
    const fixture = TestBed.createComponent(ClientFormDialogComponent);
    fixture.detectChanges();
    return {
      fixture,
      exportButton: () =>
        fixture.nativeElement.querySelector('.client-dialog__export') as HTMLButtonElement | null,
    };
  }

  it("saves everything held about the client as a JSON file named after the client's code", async () => {
    exportData = vi.fn(() => of({ client, quotes: [] }));
    URL.createObjectURL = vi.fn(() => 'blob:test/7');
    URL.revokeObjectURL = vi.fn();
    const saved: { name: string; href: string }[] = [];
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      saved.push({ name: this.download, href: this.href });
    });

    const { exportButton } = setup(true);
    exportButton()!.click();

    expect(exportData).toHaveBeenCalledWith(7);
    expect(saved).toEqual([{ name: 'client-C-01-data.json', href: 'blob:test/7' }]);
    const blob = (URL.createObjectURL as ReturnType<typeof vi.fn>).mock.calls[0][0] as Blob;
    expect(blob.type).toBe('application/json');
    expect(JSON.parse(await blob.text())).toEqual({ client, quotes: [] });
  });

  it("shows the server's reason when the export is refused", () => {
    const detail = 'A client’s data export covers every store…';
    exportData = vi.fn(() =>
      throwError(() => new HttpErrorResponse({ status: 400, error: { detail } })),
    );

    const { exportButton, fixture } = setup(true);
    exportButton()!.click();
    fixture.detectChanges();

    expect(snackbarError).toHaveBeenCalledWith(detail);
    expect(exportButton()!.disabled).toBe(false);
  });

  it('offers the export to Admins only, on an existing client', () => {
    exportData = vi.fn();
    expect(setup(false).exportButton()).toBeNull();

    TestBed.resetTestingModule();
    expect(setup(true, {}).exportButton()).toBeNull();
  });
});
