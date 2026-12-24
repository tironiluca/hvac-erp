import { Routes } from '@angular/router';
import { guestGuard } from '../../core/guards/auth.guard';

export const AUTH_ROUTES: Routes = [
  {
    path: 'login',
    loadComponent: () => import('./login/login.component').then((m) => m.LoginComponent),
    canActivate: [guestGuard],
  },
  {
    // Where invitation and recovery e-mails land; the link itself signs the person in.
    path: 'set-password',
    loadComponent: () =>
      import('./set-password/set-password.component').then((m) => m.SetPasswordComponent),
  },
  {
    path: 'forgot-password',
    loadComponent: () =>
      import('./forgot-password/forgot-password.component').then((m) => m.ForgotPasswordComponent),
  },
  {
    // The second sign-in step: an authenticator code, or setting one up when the role requires it.
    path: 'mfa',
    loadComponent: () => import('./mfa/mfa.component').then((m) => m.MfaComponent),
  },
  { path: '', redirectTo: 'login', pathMatch: 'full' },
];
