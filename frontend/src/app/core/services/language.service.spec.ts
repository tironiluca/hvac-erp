import { TestBed } from '@angular/core/testing';
import { TranslocoService, TranslocoTestingModule } from '@jsverse/transloco';
import { Subject, throwError } from 'rxjs';
import { vi } from 'vitest';
import { LanguageService } from './language.service';

describe('LanguageService', () => {
  function setup(defaultLang: string): LanguageService {
    TestBed.configureTestingModule({
      imports: [
        TranslocoTestingModule.forRoot({
          langs: { en: {}, it: {} },
          translocoConfig: { availableLangs: ['en', 'it'], defaultLang },
        }),
      ],
    });
    return TestBed.inject(LanguageService);
  }

  beforeEach(() => localStorage.clear());

  it("starts in the deployment's default language when the user has not picked one", () => {
    const service = setup('it');

    expect(service.lang()).toBe('it');
    expect(document.documentElement.lang).toBe('it');
  });

  it('prefers the stored choice and persists a switch', () => {
    localStorage.setItem('hvac-lang', 'it');
    const service = setup('en');
    expect(service.lang()).toBe('it');

    service.set('en');

    expect(TestBed.inject(TranslocoService).getActiveLang()).toBe('en');
    expect(document.documentElement.lang).toBe('en');
    expect(localStorage.getItem('hvac-lang')).toBe('en');
  });

  it('holds the first screen until the translations are there, or cannot be loaded', async () => {
    const service = setup('it');
    const translations = new Subject<object>();
    const load = vi.spyOn(TestBed.inject(TranslocoService), 'load').mockReturnValue(translations);
    const ready = vi.fn();
    const waiting = service.loadForBootstrap().then(ready);
    await Promise.resolve();
    expect(load).toHaveBeenCalledWith('it');
    expect(ready).not.toHaveBeenCalled();
    translations.next({});
    await waiting;
    expect(ready).toHaveBeenCalled();

    load.mockReturnValue(throwError(() => new Error('offline')));
    await expect(service.loadForBootstrap()).resolves.toBeUndefined();
  });

  it('ignores an unknown language', () => {
    const service = setup('en');

    service.set('fr');

    expect(service.lang()).toBe('en');
  });
});
