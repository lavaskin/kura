import { readFileSync } from 'node:fs';
import { expect, test } from './fixtures';

const { version } = JSON.parse(readFileSync('package.json', 'utf8')) as { version: string };

test('the app opens on the libraries page, showing the version the server reports', async ({ page }) => {
	await page.goto('/');

	await expect(page).toHaveTitle('Libraries | kura');
	await expect(page.getByRole('heading', { name: 'No libraries yet' })).toBeVisible();
	await expect(page.getByRole('banner').getByText(`v${version}`)).toBeVisible();
});

test('an address with no page, opened directly, says so and leads back to the libraries', async ({ page }) => {
	await page.goto('/no/such/page');

	await expect(page.getByRole('heading', { name: 'Page not found' })).toBeVisible();
	await page.getByRole('link', { name: 'Go to libraries' }).click();

	await expect(page).toHaveURL('/');
	await expect(page.getByRole('heading', { name: 'No libraries yet' })).toBeVisible();
});
