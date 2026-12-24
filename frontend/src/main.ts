import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app.component';
import { initErrorReporting } from './app/core/services/error-reporting';
import { environment } from './environments/environment';
import { DEMO_INTERCEPTORS } from './app/demo/demo';
import { migrateLegacyPrefs } from './app/core/utils/legacy-prefs';

migrateLegacyPrefs();
void initErrorReporting();

bootstrapApplication(App, appConfig)
  .then(() => {
    // Serve online in development and the Pages demo; register on real HTTPS deployments only.
    if (
      environment.production &&
      !DEMO_INTERCEPTORS.length &&
      location.protocol === 'https:' &&
      'serviceWorker' in navigator
    ) {
      void navigator.serviceWorker
        .register(new URL('sw.js', document.baseURI))
        .catch((error) => console.warn('PWA registration failed', error));
    }
  })
  .catch((err) => console.error(err));
