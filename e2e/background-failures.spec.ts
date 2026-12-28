import { existsSync } from 'node:fs';
import path from 'node:path';
import { addLibrary, expect, failOn, importFolders, test } from './fixtures';

test("a pass of indexing and a Tidy that fail say so in the top bar, where Try again reads the files the pass didn't and leaves the focus on Tidy, which opens Tidy's dialog, whose Tidy moves the files and leaves the focus on Safe mode", async ({ page, kura }) => {
	const folder = await kura.folder('anime');
	await kura.image(folder, 'genshin/hutao/hu-tao.png', 'maroon', '300x200');
	await kura.image(folder, 'genshin/hutao/_lewd/lewd.png', 'purple', '200x200');
	const id = await addLibrary(page, folder, 2);
	await importFolders(page, id);
	const letIndexingWork = failOn(folder, 'INSERT ON image');
	const letTidyWork = failOn(folder, 'UPDATE OF Path ON file');
	await page.goto(`/libraries/${id}`);
	const topBar = page.getByRole('banner');

	await kura.image(folder, 'genshin/hutao/new.png', 'red', '100x100');
	await expect(topBar).toContainText("Couldn't finish indexing: ");
	expect((await page.request.post(`/api/libraries/${id}/tidy`)).status()).toBe(202);
	await expect(topBar).toContainText("Couldn't finish tidying: ");

	letIndexingWork();
	await topBar.getByRole('button', { name: 'Try again' }).focus();
	await page.keyboard.press('Enter');

	await expect(topBar).not.toContainText("Couldn't finish indexing");
	await expect.poll(async () => ((await (await page.request.get(`/api/libraries/${id}`)).json()) as { imageCount: number }).imageCount).toBe(3);
	const tidy = topBar.getByRole('button', { name: 'Tidy' });
	await expect(tidy).toBeFocused();

	letTidyWork();
	await page.keyboard.press('Enter');
	const dialog = page.getByRole('dialog', { name: 'Tidy the library' });
	await expect(dialog).toContainText('1 file moves into 1 folder');
	await dialog.getByRole('button', { name: 'Tidy', exact: true }).click();

	await expect(dialog).toBeHidden();
	await expect.poll(() => existsSync(path.join(folder, 'genshin/hutao/lewd.png'))).toBe(true);
	await expect(topBar).not.toContainText("Couldn't finish tidying");
	await expect(topBar.getByRole('switch', { name: 'Safe mode' })).toBeFocused();
});

test('clearing a top bar failure in a library with ratings off leaves the focus on the library switcher', async ({ page, kura }) => {
	const folder = await kura.folder('cars');
	await kura.image(folder, 'gr86.png', 'red', '300x200');
	const id = await addLibrary(page, folder, 1);
	expect((await page.request.patch(`/api/libraries/${id}`, { data: { ratings: false } })).ok()).toBe(true);
	const letIndexingWork = failOn(folder, 'INSERT ON image');
	await page.goto(`/libraries/${id}`);
	const topBar = page.getByRole('banner');
	await expect(topBar.getByRole('switch', { name: 'Safe mode' })).toHaveCount(0);

	await kura.image(folder, 'supra.png', 'blue', '300x200');
	await expect(topBar).toContainText("Couldn't finish indexing: ");

	letIndexingWork();
	await topBar.getByRole('button', { name: 'Try again' }).focus();
	await page.keyboard.press('Enter');

	await expect(topBar).not.toContainText("Couldn't finish indexing");
	await expect.poll(async () => ((await (await page.request.get(`/api/libraries/${id}`)).json()) as { imageCount: number }).imageCount).toBe(2);
	await expect(topBar.getByRole('button', { name: 'cars' })).toBeFocused();
});
