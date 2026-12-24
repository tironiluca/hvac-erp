import { EnvironmentProviders, Injectable, provideAppInitializer, Provider } from '@angular/core';
import { HttpInterceptorFn } from '@angular/common/http';
import { HashLocationStrategy, LocationStrategy } from '@angular/common';
import { AuthService } from '../core/services/auth.service';
import { CalendarRealtimeService } from '../core/services/calendar-realtime.service';
import { DemoAuthService } from './demo-auth.service';
import { demoApi, demoInterceptor } from './demo.interceptor';

/** The calendar's live updates need the server's hub: in the demo the calendar stays offline. */
@Injectable()
class DemoRealtimeService extends CalendarRealtimeService {
  override async connect(): Promise<void> {
    // Nothing to connect to.
  }
}

/** A note, on every screen, that this is the demo and what it can and cannot do. */
function showBanner(): void {
  const note = document.createElement('aside');
  note.setAttribute('role', 'note');
  note.setAttribute('aria-label', 'About this demo');
  note.style.cssText = [
    'position:fixed',
    'left:12px',
    'bottom:12px',
    'z-index:10000',
    'max-width:min(420px,calc(100vw - 24px))',
    'padding:8px 12px',
    'border-radius:8px',
    'background:#1d1b20',
    'color:#fff',
    'font:13px/1.4 system-ui,sans-serif',
    'box-shadow:0 2px 8px rgba(0,0,0,.3)',
  ].join(';');
  note.innerHTML =
    '<strong>Demo</strong> — invented data in your browser; changes last until you reload. ' +
    'PDFs, uploads and the ERP need the real API. ' +
    '<a href="https://github.com/tironiluca/hvac-erp" style="color:#ffb4ab">Source</a> · ' +
    '<button type="button" style="all:unset;cursor:pointer;text-decoration:underline">Hide</button>';
  note.querySelector('button')!.addEventListener('click', () => note.remove());
  document.body.appendChild(note);
}

/** The demo build's own providers: see `demo.ts`. */
export const DEMO_PROVIDERS: (Provider | EnvironmentProviders)[] = [
  { provide: LocationStrategy, useClass: HashLocationStrategy },
  { provide: AuthService, useClass: DemoAuthService },
  { provide: CalendarRealtimeService, useClass: DemoRealtimeService },
  provideAppInitializer(() => {
    showBanner();
    return demoApi().then(() => undefined);
  }),
];

export const DEMO_INTERCEPTORS: HttpInterceptorFn[] = [demoInterceptor];
