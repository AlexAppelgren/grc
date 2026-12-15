import { fileURLToPath } from 'node:url';

import { defineConfig, devices } from '@playwright/test';

import { ENTRA_TENANT_ID, STEP_UP_AUTH_CONTEXT } from './tests/e2e/support/entra-tenant';

// One command runs it (CLAUDE.md section 11, docs/seb/SPEC.md section 12 step 4): webServer
// boots the real backend and a PRODUCTION Next build. The backend is the .NET API and its
// worker on a throwaway database, migrated from zero and seeded by `seed-e2e`, with a mock
// OpenID Connect server in Docker standing in for Entra ID (support/start-backend-seb.sh,
// support/entra.ts). Never `next dev`: it hands specs un-hydrated HTML.
//
// Every journey runs on this stack. `--grep @seb` picks the journeys ported to it, which is
// what the coverage gate counts and the workflow runs; `--grep @smoke` the golden paths.
//
// Ports and database: the web app on E2E_FRONTEND_PORT (3000), the API on E2E_BACKEND_PORT
// (8000) with the identity provider one above it and the worker two above it, the database
// E2E_DATABASE_NAME (compliance_watch_e2e). Give a run its own three values and it never
// meets another run on the same machine (tests/e2e/README.md).
//
// E2E_SKIP_BACKEND=1 drops the backend entry. It exists for the specs that make no API call
// (the pill gallery); api-guard prints a loud notice whenever it is set. It is not a way to
// run journeys without the API.

const FRONTEND_PORT = Number(process.env.E2E_FRONTEND_PORT ?? 3000);
const BACKEND_PORT = Number(process.env.E2E_BACKEND_PORT ?? 8000);
const DATABASE_NAME = process.env.E2E_DATABASE_NAME ?? 'compliance_watch_e2e';
const API_URL = `http://localhost:${BACKEND_PORT}`;
const WEB_URL = `http://localhost:${FRONTEND_PORT}`;

// The helpers read these (support/sign-in.ts reads the API on E2E_BACKEND_URL, the scope lock
// is named after E2E_DATABASE_NAME), in the workers too.
process.env.E2E_BACKEND_URL = API_URL;
process.env.E2E_DATABASE_NAME = DATABASE_NAME;

const skipBackend = process.env.E2E_SKIP_BACKEND === '1';
const isCI = process.env.CI !== undefined;

export default defineConfig({
  testDir: './tests/e2e',
  fullyParallel: true,
  forbidOnly: isCI,
  retries: isCI ? 1 : 0,
  workers: isCI ? 2 : undefined,
  reporter: isCI ? [['list'], ['html', { open: 'never' }]] : [['list']],
  timeout: 30_000,
  expect: {
    timeout: 5_000,
    toHaveScreenshot: { maxDiffPixelRatio: 0.01, animations: 'disabled' },
  },
  use: {
    baseURL: WEB_URL,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    locale: 'en-GB',
    timezoneId: 'Europe/Stockholm',
    colorScheme: 'light',
  },
  // Screenshot baselines are generated on Chromium only (playbook 6.7).
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: [
    ...(skipBackend
      ? []
      : [
          {
            command: 'bash tests/e2e/support/start-backend-seb.sh',
            url: `http://127.0.0.1:${BACKEND_PORT}/health/`,
            // Builds the .NET API, migrates from zero, seeds and pulls the identity provider's image.
            timeout: 300_000,
            reuseExistingServer: !isCI,
            stdout: 'pipe' as const,
            stderr: 'pipe' as const,
            // The script stops the identity provider's container and the worker on its way out.
            gracefulShutdown: { signal: 'SIGTERM' as const, timeout: 15_000 },
            env: {
              E2E_BACKEND_PORT: String(BACKEND_PORT),
              E2E_DATABASE_NAME: DATABASE_NAME,
              E2E_ENTRA_TENANT_ID: ENTRA_TENANT_ID,
              E2E_STEP_UP_AUTH_CONTEXT: STEP_UP_AUTH_CONTEXT,
              APP_BASE_URL: WEB_URL,
              E2E_WORKER_LOG: fileURLToPath(new URL('./test-results/e2e-worker.log', import.meta.url)),
            },
          },
        ]),
    {
      // E2E_PREBUILT=1 serves a build made earlier with the same API_INTERNAL_URL.
      command: `${process.env.E2E_PREBUILT === '1' ? '' : 'npm run build && '}npm run start -- --port ${FRONTEND_PORT}`,
      url: `${WEB_URL}/`,
      timeout: 300_000,
      reuseExistingServer: !isCI,
      env: {
        // Same site as the web app (localhost): the session cookie is host-only, and 127.0.0.1
        // would be another site. The API behind the web server's own /api (next.config.ts),
        // fixed by the build.
        API_INTERNAL_URL: API_URL,
        NEXT_TELEMETRY_DISABLED: '1',
        // The /dev pages (pill gallery, Green spike) answer only with this set (src/app/dev/layout.tsx).
        E2E_DEV_PAGES: '1',
      },
    },
  ],
});
