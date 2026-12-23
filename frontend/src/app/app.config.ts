import {
  ApplicationConfig,
  ErrorHandler,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
  provideZoneChangeDetection,
  isDevMode,
} from '@angular/core';
import { provideRouter, RouteReuseStrategy } from '@angular/router';

import { routes } from './app.routes';
import { provideHttpClient, withInterceptors, withXhr } from '@angular/common/http';
import { TranslocoHttpLoader } from './transloco-loader';
import { provideTransloco } from '@jsverse/transloco';
import { authInterceptor } from './core/interceptors/auth.interceptor';
import { forbiddenInterceptor } from './core/interceptors/forbidden.interceptor';
import { correlationInterceptor } from './core/interceptors/correlation.interceptor';
import { tenantInterceptor } from './core/interceptors/tenant.interceptor';
import { RecordRouteReuseStrategy } from './core/routing/record-route-reuse';
import { ReportingErrorHandler } from './core/services/error-reporting';
import { BrandingService } from './core/services/branding.service';
import { LanguageService } from './core/services/language.service';
import { environment } from '../environments/environment';
import { UI_LANGUAGES } from './core/i18n/languages';
import { DEMO_INTERCEPTORS, DEMO_PROVIDERS } from './demo/demo';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    { provide: ErrorHandler, useClass: ReportingErrorHandler },
    provideZoneChangeDetection({ eventCoalescing: true }),
    provideRouter(routes),
    { provide: RouteReuseStrategy, useClass: RecordRouteReuseStrategy },
    provideHttpClient(
      withXhr(),
      withInterceptors([
        ...DEMO_INTERCEPTORS,
        correlationInterceptor,
        authInterceptor,
        tenantInterceptor,
        forbiddenInterceptor,
      ]),
    ),
    // Theme the app from the stored white-label branding before the first route renders
    // (login page included). Tolerant of a slow/unreachable API — falls back to the SCSS theme.
    provideAppInitializer(() => inject(BrandingService).loadForBootstrap()),
    provideAppInitializer(() => inject(LanguageService).loadForBootstrap()),
    provideTransloco({
      config: {
        availableLangs: [...UI_LANGUAGES],
        // A deployment's language for users who have not picked one (HVAC_DEFAULT_LANGUAGE).
        defaultLang: environment.defaultLanguage,
        // Remove this option if your application doesn't support changing language in runtime.
        reRenderOnLangChange: true,
        prodMode: !isDevMode(),
      },
      loader: TranslocoHttpLoader,
    }),
    // Empty except in the try-it demo build (angular.json, configuration `demo`).
    ...DEMO_PROVIDERS,
  ],
};
