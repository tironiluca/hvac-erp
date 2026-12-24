import { TestBed } from '@angular/core/testing';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, Subject } from 'rxjs';
import { vi } from 'vitest';
import { Installer } from '../../../core/models/lookup.model';
import { LookupsService } from '../../../core/services/lookups.service';
import { ReferenceListsService } from '../../../core/services/reference-lists.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { anInstaller } from '../../../testing/api-fixtures';
import { CrewsComponent } from './crews.component';

describe('CrewsComponent', () => {
  const installer = anInstaller({ id: 7, name: 'Lee' });
  const other: Installer = { ...installer, id: 9, name: 'Sam', crew: 2 };

  function setup(
    installers = [installer, other, { ...installer, id: 10, crew: 3, active: false }],
  ) {
    const response = new Subject<Installer>();
    const setInstallerCrew = vi.fn(() => response);
    const snackbar = { success: vi.fn(), error: vi.fn() };
    TestBed.configureTestingModule({
      imports: [
        CrewsComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: { crews: { moved: 'Moved', error: 'Could not move' } } },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
          preloadLangs: true,
        }),
      ],
      providers: [
        {
          provide: LookupsService,
          useValue: {
            getInstallers: () => of(installers),
          },
        },
        { provide: ReferenceListsService, useValue: { setInstallerCrew } },
        { provide: SnackbarService, useValue: snackbar },
      ],
    });
    const fixture = TestBed.createComponent(CrewsComponent);
    fixture.detectChanges();
    const columns = () =>
      Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('section'), (section) =>
        Array.from(section.querySelectorAll('.card > span'), (el) => el.textContent.trim()),
      );
    return { fixture, columns, response, setInstallerCrew, snackbar };
  }

  it.each([true, false])(
    'restores focus to the installer after a menu move (success: %s)',
    async (success) => {
      const { fixture, response, columns } = setup();
      const button = () =>
        (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>(
          '[data-move-id="7"]',
        )!;
      const original = button();
      original.focus();
      fixture.componentInstance.move(installer, 2, true);
      fixture.detectChanges();
      expect(original.disabled).toBe(true);
      original.blur();
      if (success) {
        response.next({ ...installer, crew: 2 });
        response.complete();
      } else {
        response.error(new Error('offline'));
      }
      fixture.detectChanges();
      await fixture.whenStable();
      expect(columns()).toEqual(success ? [[], ['Lee', 'Sam']] : [['Lee'], ['Sam']]);
      expect(document.activeElement).toBe(button());
      if (!success) expect(button()).toBe(original);
    },
  );

  it('moves a card only after the server saves it and ignores duplicate moves', () => {
    const { fixture, columns, response, setInstallerCrew } = setup();
    expect(columns()).toEqual([['Lee'], ['Sam']]);
    fixture.componentInstance.move(installer, null);
    expect(setInstallerCrew).not.toHaveBeenCalled();
    fixture.componentInstance.move(installer, 2);
    fixture.componentInstance.move(installer, 2);
    expect(setInstallerCrew.mock.calls).toEqual([[7, 2]]);
    expect(columns()).toEqual([['Lee'], ['Sam']]);
    response.next({ ...installer, crew: 2 });
    response.complete();
    fixture.detectChanges();
    expect(columns()).toEqual([[], ['Lee', 'Sam']]);
  });

  it('keeps the original crew on a failed move and allows a retry', () => {
    const { fixture, columns, response, setInstallerCrew, snackbar } = setup();
    fixture.componentInstance.move(other, null);
    response.error(new Error('offline'));
    fixture.detectChanges();
    expect(columns()).toEqual([['Lee'], ['Sam']]);
    expect(snackbar.error).toHaveBeenCalled();
    fixture.componentInstance.move(other, null);
    expect(setInstallerCrew).toHaveBeenCalledTimes(2);
  });

  it("keeps each store's crews apart, with their own free number", () => {
    const at = (
      id: number,
      crew: number | null,
      storeId: number | null,
      storeName: string | null,
    ) => anInstaller({ id, name: `I${id}`, crew, storeId, storeName });
    const { fixture, columns } = setup([
      at(1, 1, 5, 'Centre'),
      at(2, 1, 4, 'Airport'),
      at(3, 2, 4, 'Airport'),
      at(4, null, null, null),
    ]);
    const el = fixture.nativeElement as HTMLElement;
    const names = [...el.querySelectorAll('.store')].map((h) => h.textContent!.trim());

    expect(names).toEqual(['referenceLists.everyStore', 'Airport', 'Centre']);
    expect(columns()).toEqual([['I4'], [], ['I2'], ['I3'], [], ['I1']]);
    const boards = (
      fixture.componentInstance as unknown as { boards(): { nextCrew: number }[] }
    ).boards();
    expect(boards.map((b) => b.nextCrew)).toEqual([1, 3, 2]);
  });

  it('names no store while everybody works for every store', () => {
    const el = setup().fixture.nativeElement as HTMLElement;
    expect(el.querySelector('.store')).toBeNull();
    expect(el.querySelectorAll('.board')).toHaveLength(1);
  });
});
