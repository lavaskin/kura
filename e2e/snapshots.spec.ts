import path from 'node:path';
import { expect, test } from './fixtures';

function localDate(date: Date): string {
	return [date.getFullYear(), date.getMonth() + 1, date.getDate()].map((part) => String(part).padStart(2, '0')).join('-');
}

test("a library's settings list the snapshot kura made of its database when it opened", async ({ page, kura }) => {
	const folder = await kura.folder('sketches');
	await kura.image(folder, 'cat.png', 'gray');
	const today = localDate(new Date());
	expect((await page.request.post('/api/libraries', { data: { path: folder } })).status()).toBe(201);
	await page.goto('/libraries/sketches');

	await page.getByRole('link', { name: 'Settings' }).click();

	await expect(page).toHaveURL('/libraries/sketches/settings');
	await expect(page).toHaveTitle('sketches settings | kura');
	await expect(page.getByText(`library-${today}.db`)).toBeVisible();
	await expect(page.getByText(path.join(folder, '.kura', 'backups'))).toBeVisible();

	await page.getByRole('main').getByRole('link', { name: 'sketches' }).click();

	await expect(page).toHaveURL('/libraries/sketches');
});
