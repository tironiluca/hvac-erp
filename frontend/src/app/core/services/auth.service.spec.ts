import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { AuthError } from '@supabase/supabase-js';
import { vi } from 'vitest';
import { AuthService } from './auth.service';
import { SnackbarService } from './snackbar.service';

describe('AuthService', () => {
  let service: AuthService;
  let snackbar: { error: ReturnType<typeof vi.fn> };

  beforeEach(() => {
    localStorage.clear();
    snackbar = { error: vi.fn() };
    TestBed.configureTestingModule({
      imports: [
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [provideRouter([]), { provide: SnackbarService, useValue: snackbar }],
    });
    service = TestBed.inject(AuthService);
  });

  const refuse = (message: string, code?: string) =>
    vi.spyOn(service.getSupabaseClient().auth, 'signInWithPassword').mockResolvedValue({
      data: { user: null, session: null },
      error: new AuthError(message, 400, code),
    });

  it.each([
    ['Invalid login credentials', 'invalid_credentials', 'auth.errors.credentials'],
    ['Email not confirmed', 'email_not_confirmed', 'auth.errors.notConfirmed'],
    ['Failed to fetch', undefined, 'auth.errors.failed'],
  ])('says "%s" in the language of the interface', async (message, code, key) => {
    refuse(message, code);

    const result = await service.signIn('anna@example.com', 'wrong');

    expect(result).toEqual({ success: false, error: key });
    expect(snackbar.error).toHaveBeenCalledWith(key);
  });
});
