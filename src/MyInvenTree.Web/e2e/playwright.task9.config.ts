import { defineConfig, devices } from '@playwright/test';

const origin = process.env.TASK9_ORIGIN;
if (!origin || !/^https:\/\/localhost:\d+$/.test(origin))
  throw new Error('Task 9 browser tests require the isolated local HTTPS origin');

export default defineConfig({
  testDir: './task9-e2e',
  testMatch: 'Bootstrap.spec.ts',
  forbidOnly: true,
  fullyParallel: false,
  workers: 1,
  retries: 0,
  timeout: 90000,
  expect: { timeout: 20000 },
  reporter: [['list'], ['json', { outputFile: 'task9-results.json' }]],
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  use: {
    baseURL: origin,
    // Only the isolated runner uses a fresh self-signed localhost certificate.
    ignoreHTTPSErrors: true,
    locale: 'en-US',
    trace: 'off',
    screenshot: 'off',
    video: 'off'
  }
});
