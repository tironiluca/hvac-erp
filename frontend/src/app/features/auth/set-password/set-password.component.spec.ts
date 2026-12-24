import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { vi } from 'vitest';
import { AuthService } from '../../../core/services/auth.service';
import { BrandingService } from '../../../core/services/branding.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { EmailLink } from '../../../core/utils/email-link';
import { SetPasswordComponent } from './set-password.component';

interface Scenario {
  emailLink: EmailLink | null;
  pending: string | null;
  signedIn: boolean;
  setPasswordError?: { code: string } | null;
}

describe('SetPasswordComponent', () => {
  let auth: { setPassword: ReturnType<typeof vi.fn> };
  let snackbar: { success: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn> };

  function setup(scenario: Scenario) {
    auth = { setPassword: vi.fn(async () => ({ error: scenario.setPasswordError ?? null })) };
    snackbar = { success: vi.fn(), error: vi.fn() };
    TestBed.configureTestingModule({
      imports: [
        SetPasswordComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        provideRouter([]),
        {
          provide: AuthService,
          useValue: {
            ...auth,
            loading: signal(false),
            emailLink: scenario.emailLink,
            pendingPasswordLink: () => scenario.pending,
            isAuthenticated: () => scenario.signedIn,
            currentUser: () => (scenario.signedIn ? { email: 'new@example.test' } : null),
          },
        },
        {
          provide: BrandingService,
          useValue: { logoUrl: () => null, portalTitle: () => 'HVAC ERP' },
        },
        { provide: SnackbarService, useValue: snackbar },
      ],
    });
    const component = TestBed.createComponent(SetPasswordComponent)
      .componentInstance as unknown as {
      state: () => string;
      isInvite: () => boolean;
      form: SetPasswordComponent['form'];
      submit(): Promise<void>;
    };
    TestBed.tick(); // lets the auth-ready observable emit
    return component;
  }

  const invite: EmailLink = { type: 'invite', signedIn: true, errorCode: null };

  it('offers the form to the person an invitation link just signed in', () => {
    const page = setup({ emailLink: invite, pending: 'invite', signedIn: true });

    expect(page.state()).toBe('form');
    expect(page.isInvite()).toBe(true);
  });

  it('keeps offering it after a reload, when the URL no longer carries the link', () => {
    expect(setup({ emailLink: null, pending: 'recovery', signedIn: true }).state()).toBe('form');
  });

  it('refuses an expired link even though an earlier session is still signed in', () => {
    const expired: EmailLink = { type: null, signedIn: false, errorCode: 'otp_expired' };

    expect(setup({ emailLink: expired, pending: null, signedIn: true }).state()).toBe('invalid');
  });

  it('refuses to change the password of a session that no link opened', () => {
    expect(setup({ emailLink: null, pending: null, signedIn: true }).state()).toBe('invalid');
  });

  it('saves the password and opens the app', async () => {
    const page = setup({ emailLink: invite, pending: 'invite', signedIn: true });
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
    page.form.setValue({ password: 'correct-horse', confirm: 'correct-horse' });

    await page.submit();

    expect(auth.setPassword).toHaveBeenCalledWith('correct-horse');
    expect(navigate).toHaveBeenCalledWith('/');
  });

  it('does not submit two different passwords', async () => {
    const page = setup({ emailLink: invite, pending: 'invite', signedIn: true });
    page.form.setValue({ password: 'correct-horse', confirm: 'correct-horsE' });

    await page.submit();

    expect(page.form.hasError('mismatch')).toBe(true);
    expect(auth.setPassword).not.toHaveBeenCalled();
  });

  it('explains a password Supabase finds too weak', async () => {
    const page = setup({
      emailLink: invite,
      pending: 'invite',
      signedIn: true,
      setPasswordError: { code: 'weak_password' },
    });
    page.form.setValue({ password: 'aaaaaaaa', confirm: 'aaaaaaaa' });

    await page.submit();

    expect(snackbar.error).toHaveBeenCalledWith('auth.setPassword.weak');
    expect(page.state()).toBe('form');
  });

  it('asks for the authenticator code first when the account has one', async () => {
    const page = setup({
      emailLink: invite,
      pending: 'recovery',
      signedIn: true,
      setPasswordError: { code: 'insufficient_aal' },
    });
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    page.form.setValue({ password: 'correct-horse', confirm: 'correct-horse' });

    await page.submit();

    expect(navigate).toHaveBeenCalledWith(['/auth/mfa'], {
      queryParams: { returnUrl: '/auth/set-password' },
    });
    expect(snackbar.error).not.toHaveBeenCalled();
  });
});
