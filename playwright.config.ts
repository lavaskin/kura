import { defineConfig, devices } from '@playwright/test';

const isCi = !!process.env['CI'];

export default defineConfig({
	testDir: 'e2e',
	fullyParallel: true,
	forbidOnly: isCi,
	workers: isCi ? '100%' : undefined,
	retries: isCi ? 1 : 0,
	failOnFlakyTests: isCi,
	reporter: isCi ? [['github'], ['html', { open: 'never' }]] : [['list'], ['html', { open: 'never' }]],
	use: {
		locale: 'en-US',
		timezoneId: 'America/New_York',
		trace: 'retain-on-failure',
		screenshot: 'only-on-failure',
	},
	projects: [
		{
			name: 'desktop',
			testIgnore: 'phone.spec.ts',
			use: { ...devices['Desktop Chrome'], viewport: { width: 1440, height: 900 } },
		},
		{
			name: 'phone',
			testMatch: 'phone.spec.ts',
			use: { ...devices['Pixel 7'] },
		},
	],
});
