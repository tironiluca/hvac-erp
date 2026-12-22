import { defineConfig, devices } from '@playwright/test';
import { ADMIN, API_URL, SPA_URL, SUPABASE_URL } from './e2e/settings';

// End-to-end smoke suite: the real SPA, API and Postgres, with a stand-in for Supabase's sign-in and
// storage. `npm run e2e`; see docs/development.md, "End-to-end suite".
const port = (url: string) => new URL(url).port;
// Servers left running from an earlier start are used as they are; CI always starts its own.
const reuseExistingServer = !process.env['CI'];
const api = 'dotnet bin/Release/net10.0/HvacErp.Api.dll';

export default defineConfig({
  testDir: 'e2e',
  outputDir: 'e2e-results',
  // One story in order, on one database.
  workers: 1,
  forbidOnly: !!process.env['CI'],
  retries: process.env['CI'] ? 1 : 0,
  timeout: 60_000,
  reporter: process.env['CI'] ? [['github'], ['list']] : 'list',
  use: {
    ...devices['Desktop Chrome'],
    baseURL: SPA_URL,
    locale: 'en-GB',
    trace: 'retain-on-failure',
    actionTimeout: 10_000,
  },
  webServer: [
    {
      name: 'supabase',
      command: `node e2e/supabase-stub.mjs ${port(SUPABASE_URL)} ${ADMIN.email} ${ADMIN.password}`,
      url: `${SUPABASE_URL}/auth/v1/.well-known/openid-configuration`,
      reuseExistingServer,
    },
    {
      name: 'api',
      // Creates the database when it is missing; both steps change nothing when run again.
      command: `dotnet build -c Release -v q && ${api} migrate && ${api} seed && ${api}`,
      cwd: '../backend/src/HvacErp.Api',
      url: `${API_URL}/health`,
      reuseExistingServer,
      timeout: 180_000,
      env: {
        ASPNETCORE_ENVIRONMENT: 'Development',
        ASPNETCORE_URLS: API_URL,
        ConnectionStrings__Postgres:
          process.env['E2E_POSTGRES_CONNECTION'] ??
          'Host=localhost;Database=hvac_e2e;Username=postgres;Password=postgres',
        Supabase__Url: SUPABASE_URL,
        Supabase__ServiceRoleKey: 'e2e',
        Bootstrap__AdminEmail: ADMIN.email,
        Cors__AllowedOrigins__0: SPA_URL,
        Logging__LogLevel__Default: 'Warning',
      },
    },
    {
      name: 'spa',
      command: `npx ng serve --configuration e2e --port ${port(SPA_URL)} --live-reload=false`,
      url: SPA_URL,
      reuseExistingServer,
      timeout: 180_000,
    },
  ],
});
