import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormGroup } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { MAT_DIALOG_DATA, MatDialog, MatDialogRef } from '@angular/material/dialog';
import { provideRouter } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { Client, ClientMatch } from '../../../core/models/client.model';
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

  function setup(isAdmin: boolean, data: { client?: Client } = { client }, calls: object = {}) {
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
        provideRouter([]),
        { provide: MatDialogRef, useValue: { close: vi.fn() } },
        { provide: MAT_DIALOG_DATA, useValue: data },
        { provide: ClientsService, useValue: { exportData, search: () => of([]), ...calls } },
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

  it('tells an edit by someone else from a code in use, and can load it in place of what was typed', async () => {
    const changed = { by: 'anna', at: '2026-03-02T09:00:00Z', rowVersion: 'v2' };
    const refused = (error: object) =>
      throwError(() => new HttpErrorResponse({ status: 409, error }));
    const theirs = aClient({ ...client, city: 'Como', rowVersion: 'v2' });
    const update = vi.fn((_: number, _r: { rowVersion?: string }) => refused({ changed }));
    const { fixture } = setup(false, { client }, { update, getById: () => of(theirs) });
    const open = vi
      .spyOn(TestBed.inject(MatDialog), 'open')
      .mockReturnValue({ afterClosed: () => of('reload') } as never);
    const component = fixture.componentInstance as unknown as {
      form: { value: { city: string | null }; patchValue(v: object): void };
      submit(): Promise<void>;
    };

    component.form.patchValue({ city: 'Lecco' });
    await component.submit();
    expect(component.form.value.city).toBe('Como');
    expect(snackbarError).not.toHaveBeenCalled();

    update.mockReturnValue(refused({ detail: 'Taken' }));
    await component.submit();
    expect(open).toHaveBeenCalledOnce();
    expect(snackbarError).toHaveBeenCalledOnce();
    expect(update.mock.calls.map(([, r]) => r.rowVersion)).toEqual(['v1', 'v2']);
  });

  describe('who the client may already be', () => {
    const rossi: ClientMatch = {
      id: 3,
      code: 'C/03',
      fullName: 'Rossi',
      city: 'Como',
      same: ['Phone', 'Email'],
      strong: false,
    };
    const type = (fixture: ReturnType<typeof setup>['fixture'], values: Record<string, string>) => {
      const form = (fixture.componentInstance as unknown as { form: FormGroup }).form;
      form.patchValue({ code: 'N/01', fullName: 'New', ...values });
      Object.keys(values).forEach((name) => form.get(name)!.markAsDirty());
    };
    const submit = (fixture: ReturnType<typeof setup>['fixture']) =>
      (fixture.componentInstance as unknown as { submit(): Promise<void> }).submit();

    afterEach(() => vi.useRealTimers());

    it('shows them once the typing stops, with what they share and a way to look', () => {
      vi.useFakeTimers();
      const findMatches = vi.fn(() => of([rossi]));
      const { fixture } = setup(false, {}, { findMatches });

      type(fixture, { phone: '031 555 010' });
      type(fixture, { email: 'info@example.com' });
      vi.advanceTimersByTime(400);
      fixture.detectChanges();

      expect(findMatches).toHaveBeenCalledOnce();
      expect(findMatches).toHaveBeenCalledWith({
        taxCode: '',
        phone: '031 555 010',
        mobile: '',
        email: 'info@example.com',
        exceptId: undefined,
      });
      const shown = fixture.nativeElement.querySelector('.client-matches') as HTMLElement;
      expect(shown.textContent).toContain('Rossi (C/03), Como');
      expect(shown.textContent).toContain('clients.matches.maybe');
      expect(shown.textContent!.replace(/\s+/g, ' ')).toContain(
        'clients.matches.same.Phone, clients.matches.same.Email',
      );
      expect(shown.querySelector('a')!.getAttribute('href')).toBe('/clients/3');
    });

    it('asks before saving a second client with the same tax code, and only then', async () => {
      const create = vi.fn(() => of(client));
      const findMatches = vi.fn(() => of([{ ...rossi, same: ['TaxCode'], strong: true }]));
      const { fixture } = setup(false, {}, { findMatches, create });
      const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);

      type(fixture, { taxCode: 'RSSMRA80A01F205X' });
      await submit(fixture);
      expect(confirm).toHaveBeenCalledOnce();
      expect(create).not.toHaveBeenCalled();
      fixture.detectChanges();
      expect(fixture.nativeElement.textContent).toContain('clients.matches.known');

      confirm.mockReturnValue(true);
      await submit(fixture);
      expect(create).toHaveBeenCalledOnce();
    });

    it('saves without asking when only a number is shared, or when it cannot be looked up', async () => {
      const confirm = vi.spyOn(window, 'confirm');
      for (const findMatches of [
        () => of([rossi]),
        () => throwError(() => new HttpErrorResponse({ status: 500 })),
      ]) {
        TestBed.resetTestingModule();
        const create = vi.fn(() => of(client));
        const { fixture } = setup(false, {}, { findMatches, create });

        type(fixture, { taxCode: 'RSSMRA80A01F205X' });
        await submit(fixture);
        expect(create).toHaveBeenCalledOnce();
      }
      expect(confirm).not.toHaveBeenCalled();
    });
  });
});
