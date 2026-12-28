import { defineConfig, devices } from '@playwright/test';

const port = Number(process.env.AURORA_WEB_PORT ?? 5139);
const baseURL = `http://127.0.0.1:${port}`;

export default defineConfig({
  testDir: './tests/e2e',
  timeout: 30_000,
  expect: {
    timeout: 5_000
  },
  fullyParallel: false,
  workers: 1,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure'
  },
  webServer: {
    // Browser automation does not run dotnet watch. New SDK browser-tool assets
    // otherwise request a hot-reload endpoint older target runtimes do not serve.
    command: `dotnet run --project Aurora.Web/Aurora.Web.csproj --no-restore -p:EnableHotReloadInRuntimeConfigDevFile=false --urls ${baseURL}`,
    url: baseURL,
    reuseExistingServer: !process.env.CI,
    timeout: 120_000,
    env: {
      ASPNETCORE_ENVIRONMENT: 'Development',
      Logging__EventLog__LogLevel__Default: 'None',
      Logging__EventLog__LogLevel__Microsoft: 'None'
    }
  },
  projects: [
    {
      name: 'chromium-desktop',
      use: {
        ...devices['Desktop Chrome'],
        viewport: { width: 1440, height: 900 }
      }
    },
    {
      name: 'chromium-mobile',
      use: {
        ...devices['Desktop Chrome'],
        viewport: { width: 390, height: 844 },
        isMobile: true,
        hasTouch: true
      }
    }
  ]
});
