import { Injectable, signal, computed, inject } from '@angular/core';
import { Router } from '@angular/router';
import { TranslocoService } from '@jsverse/transloco';
import { createClient, SupabaseClient, User, Session, AuthError } from '@supabase/supabase-js';
import { environment } from '../../../environments/environment';
import { SnackbarService } from './snackbar.service';
import { EmailLink, readEmailLink } from '../utils/email-link';

/** Remembers, for this tab, that an e-mailed link signed someone in to choose a password. */
const PASSWORD_LINK_KEY = 'hvac.passwordLink';

/** Where a password-only session goes to enter (or first set up) its authenticator code. */
export const MFA_PATH = '/auth/mfa';

/** An authenticator app (TOTP) the signed-in person has set up. */
export interface TotpFactor {
  id: string;
  name: string;
  createdAt: string;
}

/** A TOTP factor being set up: scan `qrCode` (an image data URL) or type `secret`, then verify a code. */
export interface TotpEnrolment {
  factorId: string;
  qrCode: string;
  secret: string;
}

/** Where invitation and recovery e-mails land (must be in Supabase Auth's allowed redirect URLs). */
export const SET_PASSWORD_PATH = '/auth/set-password';

@Injectable({ providedIn: 'root' })
export class AuthService {
  private router = inject(Router);
  private snackbar = inject(SnackbarService);
  private transloco = inject(TranslocoService);

  /**
   * The outcome of the e-mailed link the app was opened with, if any. Read before the Supabase
   * client is created: the client consumes the URL fragment on start-up, and on a refused link it
   * keeps whatever session the browser already had — so "signed in" alone does not mean the link worked.
   */
  readonly emailLink: EmailLink | null = readEmailLink(window.location.href);

  private supabase: SupabaseClient;
  private initialized = false;
  private readonly ready: Promise<void>;

  private currentUserSignal = signal<User | null>(null);
  private currentSessionSignal = signal<Session | null>(null);
  private loadingSignal = signal<boolean>(true);

  currentUser = this.currentUserSignal.asReadonly();
  currentSession = this.currentSessionSignal.asReadonly();
  loading = this.loadingSignal.asReadonly();
  isAuthenticated = computed(() => this.currentUserSignal() !== null);

  constructor() {
    if (this.emailLink?.signedIn) {
      // Survives a reload of the set-password page, whose URL no longer carries the tokens.
      sessionStorage.setItem(PASSWORD_LINK_KEY, this.emailLink.type ?? 'link');
    } else if (this.emailLink) {
      sessionStorage.removeItem(PASSWORD_LINK_KEY);
    }

    this.supabase = createClient(environment.supabase.url, environment.supabase.publishableKey, {
      auth: {
        persistSession: true,
        storage: localStorage,
        autoRefreshToken: true,
        detectSessionInUrl: true,
      },
    });

    this.ready = this.initializeAuthState();
  }

  /** Resolves once the stored session (if any) has been read, so `currentUser()` is settled. */
  whenReady(): Promise<void> {
    return this.ready;
  }

  /** The API upserts the AppUser profile (role, installer link) on first authenticated request. */
  private async initializeAuthState(): Promise<void> {
    try {
      const {
        data: { session },
      } = await this.supabase.auth.getSession();

      if (session) {
        this.currentSessionSignal.set(session);
        this.currentUserSignal.set(session.user);
      }

      this.supabase.auth.onAuthStateChange((event, session) => {
        this.currentSessionSignal.set(session);
        this.currentUserSignal.set(session?.user ?? null);

        if (!this.initialized) {
          return;
        }

        if (event === 'SIGNED_OUT') {
          this.router.navigate(['/auth/login']);
        }
      });
    } finally {
      this.loadingSignal.set(false);
      this.initialized = true;
    }
  }

  async signIn(email: string, password: string): Promise<{ success: boolean; error?: string }> {
    const { data, error } = await this.supabase.auth.signInWithPassword({ email, password });

    if (error) {
      const message = this.getAuthErrorMessage(error);
      this.snackbar.error(message);
      return { success: false, error: message };
    }

    return { success: !!data.session };
  }

  /** Ends the Supabase session; surfaces a snackbar on failure. */
  async signOut(): Promise<void> {
    const { error } = await this.supabase.auth.signOut();
    if (error) {
      this.snackbar.error(this.getAuthErrorMessage(error));
      return;
    }

    sessionStorage.removeItem(PASSWORD_LINK_KEY);
    this.currentUserSignal.set(null);
    this.currentSessionSignal.set(null);
  }

  /**
   * The kind of e-mailed link (`invite`, `recovery`…) that signed the current session in for this
   * tab and has not been used to set a password yet; null otherwise.
   */
  pendingPasswordLink(): string | null {
    return sessionStorage.getItem(PASSWORD_LINK_KEY);
  }

  /** Sets the signed-in user's password (after an invitation or recovery link). */
  async setPassword(password: string): Promise<{ error: AuthError | null }> {
    const { error } = await this.supabase.auth.updateUser({ password });
    if (!error) {
      sessionStorage.removeItem(PASSWORD_LINK_KEY);
    }
    return { error };
  }

  /**
   * E-mails a link to choose a new password, landing on the set-password page. Supabase answers
   * the same whether or not the address has an account, so the caller learns nothing about it.
   */
  async sendPasswordReset(email: string): Promise<{ error: AuthError | null }> {
    const { error } = await this.supabase.auth.resetPasswordForEmail(email, {
      redirectTo: `${window.location.origin}${SET_PASSWORD_PATH}`,
    });
    return { error };
  }

  /**
   * True while this session signed in with the password only although the person has an
   * authenticator: they must enter its code before the API serves them. Read from the session
   * token, without a round trip.
   */
  async needsSecondFactor(): Promise<boolean> {
    const { data, error } = await this.supabase.auth.mfa.getAuthenticatorAssuranceLevel();
    return !error && data.currentLevel === 'aal1' && data.nextLevel === 'aal2';
  }

  /** The authenticator apps this person has set up and verified. */
  async listTotpFactors(): Promise<TotpFactor[]> {
    const { data, error } = await this.supabase.auth.mfa.listFactors();
    if (error) {
      throw error;
    }
    return data.totp
      .filter((f) => f.status === 'verified')
      .map((f) => ({ id: f.id, name: f.friendly_name ?? '', createdAt: f.created_at }));
  }

  /**
   * Starts setting up an authenticator app. A set-up abandoned earlier is cleared first, so a
   * second attempt does not collide with it.
   */
  async enrolTotp(name: string): Promise<{ enrolment?: TotpEnrolment; error?: AuthError }> {
    const { data: factors } = await this.supabase.auth.mfa.listFactors();
    for (const stale of factors?.all.filter(
      (f) => f.factor_type === 'totp' && f.status === 'unverified',
    ) ?? []) {
      await this.supabase.auth.mfa.unenroll({ factorId: stale.id });
    }

    const { data, error } = await this.supabase.auth.mfa.enroll({
      factorType: 'totp',
      friendlyName: `${name} ${new Date().toISOString().slice(0, 16).replace('T', ' ')}`,
    });
    if (error) {
      return { error };
    }
    return {
      enrolment: { factorId: data.id, qrCode: data.totp.qr_code, secret: data.totp.secret },
    };
  }

  /** Checks a 6-digit code; on success the session is raised to the second-factor level. */
  async verifyTotp(factorId: string, code: string): Promise<{ error: AuthError | null }> {
    const { error } = await this.supabase.auth.mfa.challengeAndVerify({ factorId, code });
    return { error };
  }

  /** Removes an authenticator app (the session must already have used a code). */
  async removeTotp(factorId: string): Promise<{ error: AuthError | null }> {
    const { error } = await this.supabase.auth.mfa.unenroll({ factorId });
    return { error };
  }

  /** For other services that need to talk to Supabase directly (Storage uploads, etc.). */
  getSupabaseClient(): SupabaseClient {
    return this.supabase;
  }

  private getAuthErrorMessage(error: AuthError): string {
    switch (error.code) {
      case 'invalid_credentials':
        return this.transloco.translate('auth.errors.credentials');
      case 'email_not_confirmed':
        return this.transloco.translate('auth.errors.notConfirmed');
      default:
        return this.transloco.translate('auth.errors.failed');
    }
  }
}
