import { defineConfig, devices } from '@playwright/test';

// E2E: bez E2E_BASE_URL — dev-serwer Angulara (tylko testy z mockami BFF, np. start.spec.ts).
// Z E2E_BASE_URL — pełny stack (docker compose albo scripts/e2e-local.sh; ten sam origin co API), także testy `stack-*.spec.ts`.
// Adres musi być `localhost` (nie 127.0.0.1): ciasteczka `__Host-*` z flagą Secure przeglądarka zapisuje tylko dla localhost po HTTP.
const baseURL = process.env['E2E_BASE_URL'] ?? 'http://localhost:4200';
// Gdy wersja Chromium w systemie różni się od oczekiwanej przez Playwright: E2E_CHROMIUM_PATH=/ścieżka/do/chrome.
const executablePath = process.env['E2E_CHROMIUM_PATH'];

export default defineConfig({
  testDir: './e2e',
  // Testy stacku współdzielą bazę (jedna firma demo) i są uporządkowane plikami; start.spec.ts jest bezstanowy.
  fullyParallel: false,
  workers: 1,
  forbidOnly: !!process.env['CI'],
  retries: process.env['CI'] ? 1 : 0,
  reporter: process.env['CI'] ? [['github'], ['html', { open: 'never' }]] : 'list',
  timeout: 60_000,
  expect: { timeout: 10_000 },
  use: {
    baseURL,
    trace: 'off',
    locale: 'pl-PL',
    timezoneId: 'Europe/Warsaw',
    acceptDownloads: true,
  },
  projects: [
    {
      name: 'chromium',
      use: {
        ...devices['Desktop Chrome'],
        launchOptions: executablePath ? { executablePath } : {},
      },
    },
  ],
  webServer: process.env['E2E_BASE_URL']
    ? undefined
    : { command: 'npm start', url: baseURL, reuseExistingServer: true, timeout: 120_000 },
});
