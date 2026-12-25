import { existsSync } from 'node:fs';
import { readdir, readFile } from 'node:fs/promises';
import path from 'node:path';
import { type Page } from '@playwright/test';
import { addLibrary, expect, test } from './fixtures';

test("files dropped on a library's page are tagged and archived as they're added, the summary lists the one already in the library, and Keep sorted moves the rest into their character's folder", async ({ page, kura }) => {
	const folder = await kura.folder('anime');
	const kept = await kura.image(folder, 'genshin/hutao/hu-tao.png', 'maroon', '300x200');
	await kura.image(folder, 'genshin/hutao/smile.png', 'purple', '200x200');
	await kura.image(folder, '_tosort/waiting.png', 'olive', '100x100');
	const id = await addLibrary(page, folder, 3);
	await importWithInbox(page, id);
	expect((await page.request.post(`/api/libraries/${id}/tidy`)).status()).toBe(202);
	await expect
		.poll(async () => ((await (await page.request.get(`/api/libraries/${id}`)).json()) as { keepSorted: boolean }).keepSorted)
		.toBe(true);
	const picked = await kura.folder('picked');
	const dropping = [
		{ name: 'copy.png', path: kept },
		{ name: 'new-a.png', path: await kura.image(picked, 'new-a.png', 'navy', '200x300') },
		{ name: 'new-b.png', path: await kura.image(picked, 'new-b.png', 'teal', '300x300') },
	];
	const files = await Promise.all(dropping.map(async (file) => ({ name: file.name, data: (await readFile(file.path)).toString('base64') })));

	await page.goto(`/libraries/${id}`);
	const transfer = await dataTransfer(page, files);
	const title = page.getByRole('heading', { name: 'anime', level: 1 });
	await title.dispatchEvent('dragenter', { dataTransfer: transfer });
	await expect(page.getByText('Drop them to add them to the inbox')).toBeVisible();
	await title.dispatchEvent('drop', { dataTransfer: transfer });

	const dialog = page.getByRole('dialog', { name: 'Add files' });
	await expect(dialog).toContainText('3 files');
	await expect(page.getByText('Drop them to add them to the inbox')).toBeHidden();
	const tags = dialog.getByLabel('Tags', { exact: true });
	await tags.fill('series:genshin');
	await tags.press('Enter');
	await tags.fill('character:hutao');
	await tags.press('Enter');
	await expect(dialog.getByRole('list', { name: 'Their tags' })).toHaveText(/genshin\s*hutao/);
	await dialog.getByRole('switch', { name: 'Archive them' }).click();
	await dialog.getByRole('button', { name: 'Add 3 files' }).click();

	await expect(dialog).toContainText('Added 2 files, archived.');
	const already = dialog.getByRole('list', { name: 'Already in the library' });
	await expect(already).toBeHidden();
	await dialog.getByRole('button', { name: 'Skipped 1 file already in the library' }).click();
	await expect(already).toHaveText('copy.png');
	await expect
		.poll(() => ['new-a.png', 'new-b.png'].every((name) => existsSync(path.join(folder, 'genshin/hutao', name))), { timeout: 15_000 })
		.toBe(true);
	await expect.poll(() => readdir(path.join(folder, '_tosort'))).toEqual(['waiting.png']);
});

test("Triage them waits until kura has read the files added, saying so while indexing is paused, then opens triage on the batch (regression: it could be clicked before kura had started reading them, and then went off)", async ({ page, kura }) => {
	const folder = await kura.folder('anime');
	await kura.image(folder, '_tosort/waiting.png', 'olive', '100x100');
	const id = await addLibrary(page, folder, 1);
	await importWithInbox(page, id);
	const picked = await kura.folder('picked');
	const file = { name: 'new.png', data: (await readFile(await kura.image(picked, 'new.png', 'navy', '200x300'))).toString('base64') };
	await kura.pause();

	await page.goto(`/libraries/${id}`);
	const title = page.getByRole('heading', { name: 'anime', level: 1 });
	await title.dispatchEvent('drop', { dataTransfer: await dataTransfer(page, [file]) });
	const dialog = page.getByRole('dialog', { name: 'Add files' });
	await expect(dialog.getByRole('switch', { name: 'Make a set' })).toBeHidden();
	await dialog.getByRole('button', { name: 'Add 1 file' }).click();
	await expect(dialog).toContainText('Added 1 file to the inbox.');
	const triage = dialog.getByRole('button', { name: 'Triage them' });
	expect(await triage.isDisabled()).toBe(true);
	await expect(dialog).toContainText('Indexing is paused');
	await expect(triage).toBeDisabled();

	await kura.resume();

	await expect(triage).toBeEnabled({ timeout: 15_000 });
	await triage.click();
	await expect(page).toHaveURL(/\/triage\?.*q=folder/);
	await expect(page.getByRole('img', { name: 'new.png' })).toBeVisible();
});

test('dropping three files with Make a set on folds them into one set ordered by file name', async ({ page, kura }) => {
	const folder = await kura.folder('anime');
	const id = await addLibrary(page, folder, 0);
	const picked = await kura.folder('picked');
	const dropping = [
		{ name: '10.png', path: await kura.image(picked, '10.png', 'maroon', '200x200') },
		{ name: '2.png', path: await kura.image(picked, '2.png', 'navy', '200x200') },
		{ name: '1.png', path: await kura.image(picked, '1.png', 'teal', '200x200') },
	];
	const files = await Promise.all(dropping.map(async (file) => ({ name: file.name, data: (await readFile(file.path)).toString('base64') })));

	await page.goto(`/libraries/${id}`);
	const title = page.getByRole('heading', { name: 'anime', level: 1 });
	await title.dispatchEvent('drop', { dataTransfer: await dataTransfer(page, files) });

	const dialog = page.getByRole('dialog', { name: 'Add files' });
	await dialog.getByRole('switch', { name: 'Make a set' }).click();
	await dialog.getByRole('button', { name: 'Add 3 files' }).click();
	await expect(dialog).toContainText('Added 3 files to the inbox as a set.');
	await expect(dialog.getByRole('button', { name: 'Triage them' })).toBeEnabled({ timeout: 15_000 });
	await dialog.getByRole('button', { name: 'Close' }).first().click();

	const tiles = page.getByRole('main').getByRole('link').filter({ has: page.getByRole('img') });
	await expect(tiles).toHaveCount(1);
	await expect(tiles.first().getByLabel('Set of 3 images')).toHaveText('3');
	await expect(tiles.first().getByRole('img')).toHaveAttribute('alt', '1.png');

	await tiles.first().click();
	const viewer = page.getByRole('dialog');
	await expect(viewer.getByRole('heading', { name: '1.png' })).toBeVisible();
	await page.keyboard.press('ArrowDown');
	await expect(viewer.getByRole('heading', { name: '2.png' })).toBeVisible();
	await page.keyboard.press('ArrowDown');
	await expect(viewer.getByRole('heading', { name: '10.png' })).toBeVisible();
});

test("the drop overlay goes when files are dragged away after the image under them is replaced by one that's just arrived (regression: it stayed over the grid)", async ({ page, kura }) => {
	const folder = await kura.folder('anime');
	await kura.images(folder, 'frame-%03d.png', 30);
	const id = await addLibrary(page, folder, 30);
	const dropped = await kura.image(await kura.folder('picked'), 'new.png', 'navy');
	await page.goto(`/libraries/${id}`);
	const tiles = page.getByRole('main').getByRole('link').filter({ has: page.getByRole('img') });
	await expect(tiles.first()).toBeVisible();
	const places = await tiles.evaluateAll((all) =>
		all.map((tile, index) => {
			const { x, y, width, height } = tile.getBoundingClientRect();
			return { index, x: x + width / 2, y: y + height / 2 };
		}),
	);
	const lastInRow = places.filter((place) => place.y === places[0].y).at(-1);
	if (!lastInRow) throw new Error('The grid has no tiles.');
	const overlay = page.getByText('Drop them to add them to the inbox');
	const browser = await page.context().newCDPSession(page);
	const drag = (type: 'dragEnter' | 'dragOver', { x, y }: { x: number; y: number }) =>
		browser.send('Input.dispatchDragEvent', { type, x, y, data: { items: [], files: [dropped], dragOperationsMask: 1 } });
	const under = await tiles.nth(lastInRow.index).elementHandle();
	const replaced = async (name: string): Promise<void> => {
		await kura.image(folder, name, name.replace('.png', ''), '200x200');
		await expect(page.getByRole('img', { name })).toBeVisible({ timeout: 15_000 });
	};

	await drag('dragEnter', lastInRow);
	await drag('dragOver', lastInRow);
	await expect(overlay).toBeVisible();
	await replaced('teal.png');
	expect(await under?.evaluate((tile) => tile.isConnected)).toBe(false);
	await expect(overlay).toBeVisible();
	await drag('dragOver', { x: lastInRow.x, y: 10 });
	await expect(overlay).toBeHidden();

	await drag('dragOver', lastInRow);
	await expect(overlay).toBeVisible();
	await replaced('maroon.png');
	await drag('dragOver', { x: lastInRow.x, y: -10 });
	await expect(overlay).toBeHidden();
});

test("the choices can't be changed while a batch starts, and Triage them opens one in an inbox folder with a quote and a backslash in its name (regression: a tag added meanwhile was never sent, and Archive them was reported as it was changed to; regression: the search wasn't closed)", async ({ page, kura }) => {
	const folder = await kura.folder('anime');
	const inbox = '_to "sort\\';
	await kura.image(folder, `${inbox}/waiting.png`, 'olive', '100x100');
	const id = await addLibrary(page, folder, 1);
	await importWithInbox(page, id, inbox);
	const picked = await kura.folder('picked');
	const files = await Promise.all(
		['navy', 'teal'].map(async (colour) => ({
			name: `${colour}.png`,
			data: (await readFile(await kura.image(picked, `${colour}.png`, colour, '200x300'))).toString('base64'),
		})),
	);
	let start = (): void => {};
	const held = new Promise<void>((resolve) => (start = resolve));
	await page.route('**/additions', async (route) => {
		await held;
		await route.continue();
	});

	await page.goto(`/libraries/${id}`);
	await page.getByRole('heading', { name: 'anime', level: 1 }).dispatchEvent('drop', { dataTransfer: await dataTransfer(page, files) });
	const dialog = page.getByRole('dialog', { name: 'Add files' });
	const tags = dialog.getByLabel('Tags', { exact: true });
	await tags.fill('character:hutao');
	await tags.press('Enter');
	const remove = dialog.getByRole('button', { name: 'Remove hutao' });
	await expect(remove).toBeEnabled();
	const sent = page.waitForRequest('**/additions');
	await dialog.getByRole('button', { name: 'Add 2 files' }).click();
	expect((await sent).postDataJSON()).toEqual({ tags: ['character:hutao'], archive: false, makeSet: false });
	await expect(tags).toBeDisabled();
	await expect(remove).toBeDisabled();
	await expect(dialog.getByRole('switch', { name: 'Archive them' })).toBeDisabled();
	await expect(dialog.getByRole('switch', { name: 'Make a set' })).toBeDisabled();

	start();

	await expect(dialog).toContainText('Added 2 files to the inbox.');
	const triage = dialog.getByRole('button', { name: 'Triage them' });
	await expect(triage).toBeEnabled({ timeout: 15_000 });
	await triage.click();
	await expect(page).toHaveURL(/\/triage\?.*q=folder/);
	await expect(page.getByRole('img', { name: /^(navy|teal)\.png$/ })).toBeVisible();
	await expect(page.getByText("Couldn't search")).toHaveCount(0);
});

test('a batch that fails to start says why and gives the focus back to Add, so Enter tries again (regression: the focus was lost)', async ({ page, kura }) => {
	const folder = await kura.folder('anime');
	await kura.image(folder, 'first.png', 'olive', '100x100');
	const id = await addLibrary(page, folder, 1);
	const picked = await kura.image(await kura.folder('picked'), 'navy.png', 'navy', '200x300');
	const files = [{ name: 'navy.png', data: (await readFile(picked)).toString('base64') }];
	let fail = (): void => {};
	const held = new Promise<void>((resolve) => (fail = resolve));
	await page.route(
		'**/additions',
		async (route) => {
			await held;
			await route.fulfill({ status: 503, json: { error: 'The library is busy.' } });
		},
		{ times: 1 },
	);

	await page.goto(`/libraries/${id}`);
	await page.getByRole('heading', { name: 'anime', level: 1 }).dispatchEvent('drop', { dataTransfer: await dataTransfer(page, files) });
	const dialog = page.getByRole('dialog', { name: 'Add files' });
	const add = dialog.getByRole('button', { name: 'Add 1 file' });
	await add.press('Enter');
	await expect(add).toBeDisabled();
	await expect(add).not.toBeFocused();
	fail();

	await expect(dialog).toContainText('The library is busy.');
	await expect(add).toBeFocused();
	await page.keyboard.press('Enter');
	await expect(dialog).toContainText('Added 1 file to the inbox.');
});

async function importWithInbox(page: Page, id: string, inbox = '_tosort'): Promise<void> {
	const imported = await page.request.post(`/api/libraries/${id}/import`, {
		data: { levels: null, nested: null, names: [], folders: [{ path: inbox, gives: { tags: [], ratings: [], inbox: true } }], implications: true },
	});
	expect(imported.status()).toBe(202);
	await expect
		.poll(async () => ((await (await page.request.get(`/api/libraries/${id}`)).json()) as { importedAt: string | null }).importedAt)
		.not.toBeNull();
}

function dataTransfer(page: Page, files: { name: string; data: string }[]) {
	return page.evaluateHandle((files) => {
		const transfer = new DataTransfer();
		for (const file of files) {
			transfer.items.add(new File([Uint8Array.from(atob(file.data), (c) => c.charCodeAt(0))], file.name, { type: 'image/png' }));
		}
		return transfer;
	}, files);
}
