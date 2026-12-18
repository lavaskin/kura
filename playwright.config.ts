import { defineConfig, devices } from '@playwright/test';

const PORT = Number(process.env['E2E_PORT']) || 4800;
const isCi = !!process.env['CI'];

export default defineConfig({
	testDir: 'e2e',
	fullyParallel: true,
	forbidOnly: isCi,
	retries: isCi ? 1 : 0,
	failOnFlakyTests: isCi,
	reporter: isCi ? [['github'], ['html', { open: 'never' }]] : [['list'], ['html', { open: 'never' }]],
	use: {
		baseURL: `http://127.0.0.1:${PORT}`,
		locale: 'en-US',
		timezoneId: 'America/New_York',
		trace: 'retain-on-failure',
		screenshot: 'only-on-failure',
	},
	projects: [
		{
			name: 'desktop',
			use: { ...devices['Desktop Chrome'], viewport: { width: 1440, height: 900 } },
		},
	],
	webServer: {
		command: `./Kura --urls http://127.0.0.1:${PORT}`,
		cwd: 'artifacts/kura',
		url: `http://127.0.0.1:${PORT}/api/status`,
		reuseExistingServer: !isCi,
	},
});
