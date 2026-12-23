import { defineConfig, devices } from '@playwright/test';

// Pictures of the key screens, compared with those in visual/baseline. The app is the try-it demo's build: its API is in
// the browser, so no backend is needed. `npm run visual`; see docs/development.md, "Screenshot tests".
const PORT = 4320;

export default defineConfig({
  testDir: 'visual',
  outputDir: 'visual-results',
  snapshotPathTemplate: '{testDir}/baseline/{arg}{ext}',
  // The same browser draws letters differently on macOS and Windows: there, the screens are only opened.
  ignoreSnapshots: process.platform !== 'linux',
  updateSnapshots: process.env['CI'] ? 'none' : 'missing',
  fullyParallel: true,
  forbidOnly: !!process.env['CI'],
  timeout: 60_000,
  reporter: [
    [process.env['CI'] ? 'github' : 'list'],
    ['html', { outputFolder: 'visual-report', open: 'never' }],
  ],
  expect: { toHaveScreenshot: { stylePath: 'visual/still.css' } },
  use: {
    ...devices['Desktop Chrome'],
    baseURL: `http://localhost:${PORT}`,
    timezoneId: 'Europe/Rome',
    // Coloured smoothing of letters follows the system's font settings: without it, every Linux draws the same.
    launchOptions: { args: ['--disable-lcd-text'] },
    contextOptions: { reducedMotion: 'reduce' },
  },
  webServer: {
    command: `npx ng serve --configuration demo --port ${PORT} --live-reload=false`,
    url: `http://localhost:${PORT}`,
    reuseExistingServer: !process.env['CI'],
    timeout: 180_000,
  },
});
