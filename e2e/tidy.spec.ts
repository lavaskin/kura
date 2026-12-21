import { existsSync } from 'node:fs';
import path from 'node:path';
import { addLibrary, expect, test } from './fixtures';

test("tidying a library from its settings shows what it would do, keeping a folder's name as its tag's alias rather than renaming it, then moves each archived image into its character's folder once confirmed and turns Keep sorted on, and an image archived from the inbox in triage is moved into its character's folder by itself, then Undo the last Tidy puts back what it moved and turns Keep sorted off", async ({ page, kura }) => {
	const folder = await kura.folder('anime');
	await kura.image(folder, 'genshin/hutao/hu-tao.png', 'maroon', '300x200');
	await kura.image(folder, 'genshin/hutao/_lewd/lewd.png', 'purple', '200x200');
	await kura.image(folder, 'genshin/raiden/raiden.png', 'navy', '200x300');
	await kura.image(folder, 'horses/agnes.png', 'teal', '300x300');
	await kura.image(folder, '_tosort/new.png', 'olive', '100x100');
	const id = await addLibrary(page, folder, 5);
	const imported = await page.request.post(`/api/libraries/${id}/import`, {
		data: {
			levels: null,
			nested: null,
			names: [{ name: '_lewd', same: true, gives: { tags: [], ratings: ['questionable', 'explicit'], inbox: false } }],
			folders: [
				{ path: '_tosort', gives: { tags: [], ratings: [], inbox: true } },
				{ path: 'horses', gives: { tags: [{ name: 'series:umamusume', categoryId: null }], ratings: [], inbox: false } },
			],
			implications: true,
		},
	});
	expect(imported.status()).toBe(202);
	await expect
		.poll(async () => ((await (await page.request.get(`/api/libraries/${id}`)).json()) as { importedAt: string | null }).importedAt)
		.not.toBeNull();
	await page.goto(`/libraries/${id}/settings`);
	const keepSorted = page.getByRole('switch', { name: 'Keep sorted' });
	await expect(keepSorted).toBeDisabled();

	await page.getByRole('region', { name: 'Sorting into folders' }).getByRole('button', { name: 'Tidy' }).click();
	const dialog = page.getByRole('dialog', { name: 'Tidy the library' });
	await expect(dialog).toContainText("its series' folder, with its character's inside it");
	await expect(dialog).toContainText('2 files move into 2 folders, making 1 new folder and removing 2 empty folders.');
	const renamed = dialog.getByRole('list', { name: 'Renamed folders' });
	await expect(renamed).toContainText('horses → umamusume');
	await renamed.getByRole('button', { name: 'Keep this name' }).click();

	await expect(renamed).toBeHidden();
	await expect(dialog).toContainText('1 file moves into 1 folder, removing 1 empty folder.');
	await expect(dialog.getByRole('list', { name: 'Gaining the most' })).toContainText('genshin/hutao');
	await expect(dialog.getByRole('list', { name: 'Empty folders removed' })).toHaveText('genshin/hutao/_lewd');
	await dialog.getByRole('button', { name: 'Tidy', exact: true }).click();

	await expect(dialog).toBeHidden();
	await expect.poll(() => existsSync(path.join(folder, 'genshin/hutao/lewd.png'))).toBe(true);
	expect(existsSync(path.join(folder, 'genshin/hutao/_lewd'))).toBe(false);
	expect(existsSync(path.join(folder, 'horses/agnes.png'))).toBe(true);

	await expect(keepSorted).toBeChecked();
	await page.goto(`/libraries/${id}?q=inbox`);
	await page.getByRole('link', { name: 'Triage' }).click();
	const triage = page.getByRole('dialog', { name: 'Triage' });
	await expect(triage.getByRole('img', { name: 'new.png' })).toBeVisible();
	await page.keyboard.press('t');
	await page.keyboard.type('character:raiden');
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('link', { name: 'raiden', exact: true })).toBeVisible();
	await page.keyboard.press('Escape');
	await page.keyboard.press('Enter');

	await expect(triage.getByRole('heading', { name: 'All done' })).toBeVisible();
	await expect.poll(() => existsSync(path.join(folder, 'genshin/raiden/new.png')), { timeout: 15_000 }).toBe(true);
	expect(existsSync(path.join(folder, '_tosort'))).toBe(true);

	await page.goto(`/libraries/${id}/settings`);
	await page.getByRole('region', { name: 'Sorting into folders' }).getByRole('button', { name: 'Tidy' }).click();
	await dialog.getByRole('button', { name: 'Undo the last Tidy' }).click();
	const undoing = page.getByRole('alertdialog');
	await expect(undoing).toContainText('1 file');
	await undoing.getByRole('button', { name: 'Undo the last Tidy' }).click();

	await expect(dialog).toBeHidden();
	await expect.poll(() => existsSync(path.join(folder, 'genshin/hutao/_lewd/lewd.png'))).toBe(true);
	expect(existsSync(path.join(folder, 'genshin/raiden/new.png'))).toBe(true);
	await expect(keepSorted).not.toBeChecked();
	await expect(keepSorted).toBeDisabled();
});

test("changing a library's folder levels in its settings while it's kept sorted asks first, then turns Keep sorted off, and Tidy's summary shows the places by the new levels and the fallback category", async ({ page, kura }) => {
	const folder = await kura.folder('anime');
	await kura.image(folder, 'genshin/hutao/hu-tao.png', 'maroon', '300x200');
	await kura.image(folder, 'genshin/raiden/raiden.png', 'navy', '200x300');
	await kura.image(folder, 'minah/minah.png', 'teal', '300x300');
	const id = await addLibrary(page, folder, 3);
	const imported = await page.request.post(`/api/libraries/${id}/import`, {
		data: {
			levels: null,
			nested: null,
			names: null,
			folders: [{ path: 'minah', gives: { tags: [{ name: 'artist:minah', categoryId: null }], ratings: [], inbox: false } }],
			implications: false,
		},
	});
	expect(imported.status()).toBe(202);
	const status = async (): Promise<{ importedAt: string | null; keepSorted: boolean; tidying: unknown }> =>
		(await page.request.get(`/api/libraries/${id}`)).json();
	await expect.poll(async () => (await status()).importedAt).not.toBeNull();
	expect((await page.request.post(`/api/libraries/${id}/tidy`)).status()).toBe(202);
	await expect
		.poll(async () => {
			const library = await status();
			return library.keepSorted && library.tidying === null;
		})
		.toBe(true);
	expect(existsSync(path.join(folder, 'unsorted/minah.png'))).toBe(true);

	await page.goto(`/libraries/${id}/settings`);
	const keepSorted = page.getByRole('switch', { name: 'Keep sorted' });
	await expect(keepSorted).toBeChecked();
	const levels = page.getByRole('region', { name: 'Folder levels' });
	const removeSecond = levels.getByRole('button', { name: 'Remove the level 2' });
	await removeSecond.click();
	const confirming = page.getByRole('alertdialog');
	await expect(confirming).toContainText('Keep sorted turns off');
	await confirming.getByRole('button', { name: 'Cancel' }).click();

	await expect(removeSecond).toBeVisible();
	await expect(keepSorted).toBeChecked();

	await removeSecond.click();
	await confirming.getByRole('button', { name: 'Change the levels' }).click();

	await expect(removeSecond).toBeHidden();
	await expect(keepSorted).not.toBeChecked();

	const fallback = levels.getByRole('button', { name: /^Fallback category/ });
	await fallback.click();
	await page.getByRole('menuitemradio', { name: 'Artist' }).click();

	await expect(fallback).toContainText('Artist');
	await expect(confirming).toBeHidden();

	await page.getByRole('region', { name: 'Sorting into folders' }).getByRole('button', { name: 'Tidy' }).click();
	const dialog = page.getByRole('dialog', { name: 'Tidy the library' });
	await expect(dialog).toContainText("its series' folder, or its artist's when it has no other");
	await expect(dialog.getByRole('list', { name: 'Gaining the most' })).toContainText('genshin');
	await expect(dialog.getByRole('list', { name: 'New folders' })).toHaveText('minah');
	await dialog.getByRole('button', { name: 'Tidy', exact: true }).click();

	await expect(dialog).toBeHidden();
	await expect.poll(() => existsSync(path.join(folder, 'minah/minah.png'))).toBe(true);
	expect(existsSync(path.join(folder, 'genshin/hu-tao.png'))).toBe(true);
	expect(existsSync(path.join(folder, 'genshin/raiden.png'))).toBe(true);
});
