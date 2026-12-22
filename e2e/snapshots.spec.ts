import { type Locator, type Page } from '@playwright/test';
import { rm, writeFile } from 'node:fs/promises';
import path from 'node:path';
import { addLibrary, expect, test } from './fixtures';

function imageTiles(page: Page): Locator {
	return page.getByRole('main').getByRole('link').filter({ has: page.getByRole('img') });
}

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

test("restoring a snapshot from a library's settings puts its images back as they were, in a grid open in another tab too, and restoring the snapshot it made first puts them back again", async ({ page, kura }) => {
	const folder = await kura.folder('drawings');
	await kura.image(folder, 'cat.png', 'gray');
	await addLibrary(page, folder, 1);
	const today = `library-${localDate(new Date())}.db`;
	await kura.stop();
	await rm(path.join(folder, '.kura', 'backups', today));
	await kura.start();
	await expect.poll(async () => ((await (await page.request.get('/api/libraries/drawings')).json()) as { state: string }).state).toBe('ready');
	const grid = await page.context().newPage();
	await grid.goto('/libraries/drawings?show=inbox');
	await expect(imageTiles(grid)).toHaveCount(1);
	const { images } = (await (await page.request.get('/api/libraries/drawings/images')).json()) as { images: { id: number }[] };
	expect((await page.request.patch('/api/libraries/drawings/images', { data: { ids: [images[0].id], archived: true } })).ok()).toBe(true);
	await grid.reload();
	await expect(grid.getByRole('heading', { name: 'The inbox is empty' })).toBeVisible();
	await page.goto('/libraries/drawings/settings');
	const snapshots = page.getByRole('region', { name: 'Snapshots' });

	const restoreToday = snapshots.getByRole('listitem').filter({ hasText: today }).getByRole('button', { name: /^Restore/ });
	await restoreToday.click();
	await page.getByRole('alertdialog').getByRole('button', { name: 'Restore' }).click();

	await expect(snapshots.getByRole('status')).toContainText('Restored the snapshot');
	await expect(restoreToday).toBeFocused();
	const beforeRestore = snapshots.getByRole('listitem').filter({ hasText: 'Before a restore' });
	await expect(beforeRestore).toHaveCount(1);
	await expect(imageTiles(grid)).toHaveCount(1);

	await beforeRestore.getByRole('button', { name: /^Restore/ }).click();
	await page.getByRole('alertdialog').getByRole('button', { name: 'Restore' }).click();

	await expect(grid.getByRole('heading', { name: 'The inbox is empty' })).toBeVisible();
	await expect(snapshots.getByRole('listitem').filter({ hasText: 'Before a restore' })).toHaveCount(2);
});

test("a snapshot kura can't restore says why in its confirmation, which stays open, and Cancel leaves the focus on its Restore", async ({ page, kura }) => {
	const folder = await kura.folder('paintings');
	await kura.image(folder, 'cat.png', 'gray');
	const id = await addLibrary(page, folder, 1);
	await writeFile(path.join(folder, '.kura', 'backups', 'library-2020-01-01.db'), 'not a database');
	await page.goto(`/libraries/${id}/settings`);
	const restore = page
		.getByRole('region', { name: 'Snapshots' })
		.getByRole('listitem')
		.filter({ hasText: 'library-2020-01-01.db' })
		.getByRole('button', { name: /^Restore/ });
	await restore.click();
	const dialog = page.getByRole('alertdialog');

	await dialog.getByRole('button', { name: 'Restore' }).click();

	await expect(dialog).toContainText("Couldn't restore the snapshot: it's damaged, so SQLite can't read all of it.");

	await dialog.getByRole('button', { name: 'Cancel' }).click();

	await expect(dialog).toBeHidden();
	await expect(restore).toBeFocused();
});
