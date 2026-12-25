import { existsSync } from 'node:fs';
import path from 'node:path';
import { type Page, type Request } from '@playwright/test';
import { addLibrary, expect, test } from './fixtures';

async function expectTiles(page: Page, fileNames: string[]): Promise<void> {
	await expect(page.getByRole('main').getByRole('link').filter({ has: page.getByRole('img') })).toHaveCount(fileNames.length);
	for (const fileName of fileNames) await expect(page.getByRole('link', { name: new RegExp(`^${fileName}`) })).toBeVisible();
}

test('triaging an inbox from the keyboard: presets, a typed tag, a rating, copying the previous image, deleting and undoing it, and the results in the grid', async ({ page, kura }) => {
	const folder = await kura.folder('inbox');
	await kura.image(folder, 'a.png', 'red', '400x300');
	await kura.image(folder, 'b.png', 'blue', '300x200');
	await kura.image(folder, 'c.png', 'green', '200x200');
	await kura.image(folder, 'd.png', 'purple', '100x100');
	await addLibrary(page, folder, 4);
	await page.goto('/libraries/inbox?q=inbox%20order:resolution');
	await page.getByRole('link', { name: 'Triage' }).click();
	const triage = page.getByRole('dialog', { name: 'Triage' });
	await expect(triage.getByRole('img', { name: 'a.png' })).toBeVisible();
	await expect(triage.getByText('0 done, 4 left')).toBeVisible();

	await triage.getByRole('button', { name: 'Edit presets' }).click();
	const presets = page.getByRole('dialog', { name: 'Presets' });
	await presets.getByRole('combobox', { name: 'Tag on 1' }).click();
	await page.keyboard.type('character:hu_tao');
	await page.keyboard.press('Enter');
	await expect(presets.getByRole('combobox', { name: 'Tag on 2' })).toBeFocused();
	await page.keyboard.type('long_hair');
	await page.keyboard.press('Enter');
	await expect(presets.getByRole('button', { name: 'Take long_hair off 2' })).toBeVisible();
	await presets.getByRole('button', { name: 'Done' }).click();
	await expect(presets).toBeHidden();

	await page.keyboard.press('1');
	await expect(triage.getByRole('link', { name: 'hu_tao', exact: true })).toBeVisible();
	await expect(triage.getByRole('button', { name: /hu_tao/, pressed: true })).toBeVisible();
	await page.keyboard.press('t');
	await page.keyboard.type('red eyes');
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('link', { name: 'red_eyes', exact: true })).toBeVisible();
	await page.keyboard.press('Escape');
	await page.keyboard.press('s');
	await expect(triage.getByRole('button', { name: 'Sensitive', pressed: true })).toBeVisible();
	await page.keyboard.press('s');
	await expect(triage.getByRole('button', { name: 'Sensitive', pressed: false })).toBeVisible();
	await page.keyboard.press('s');
	await expect(triage.getByRole('button', { name: 'Sensitive', pressed: true })).toBeVisible();
	await page.keyboard.press('Enter');

	await expect(triage.getByRole('img', { name: 'b.png' })).toBeVisible();
	await expect(triage.getByText('1 done, 3 left')).toBeVisible();
	await expect(triage.getByRole('button', { name: 'Add red_eyes' })).toBeEnabled();
	await page.keyboard.press('c');
	await expect(triage.getByRole('link', { name: 'hu_tao', exact: true })).toBeVisible();
	await expect(triage.getByRole('link', { name: 'red_eyes', exact: true })).toBeVisible();
	await expect(triage.getByRole('button', { name: 'Sensitive', pressed: true })).toBeVisible();
	await expect(triage.getByRole('button', { name: 'Add red_eyes' })).toBeDisabled();
	await page.keyboard.press('2');
	await expect(triage.getByRole('link', { name: 'long_hair', exact: true })).toBeVisible();
	await page.keyboard.press('Enter');

	await expect(triage.getByRole('img', { name: 'c.png' })).toBeVisible();
	await page.keyboard.press('Delete');
	await expect(triage.getByRole('img', { name: 'd.png' })).toBeVisible();
	await expect(triage.getByText('3 done, 1 left')).toBeVisible();
	expect(existsSync(path.join(folder, 'c.png'))).toBe(false);
	expect(existsSync(path.join(kura.trash, 'files', 'c.png'))).toBe(true);
	await page.keyboard.press('ControlOrMeta+z');

	await expect(triage.getByRole('img', { name: 'c.png' })).toBeVisible();
	await expect(triage.getByText('2 done, 2 left')).toBeVisible();
	expect(existsSync(path.join(folder, 'c.png'))).toBe(true);
	expect(existsSync(path.join(kura.trash, 'files', 'c.png'))).toBe(false);
	await page.keyboard.press('ArrowRight');
	await expect(triage.getByRole('img', { name: 'd.png' })).toBeVisible();
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('heading', { name: "That's the last image" })).toBeVisible();
	await triage.getByRole('button', { name: 'Start from the top' }).focus();
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('img', { name: 'c.png' })).toBeVisible();
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('heading', { name: 'All done' })).toBeVisible();
	await page.keyboard.press('Escape');

	await expect(page).toHaveURL(/\/libraries\/inbox\?q=inbox/);
	await page.goto('/libraries/inbox?q=hu_tao%20red_eyes%20rating:s%20archived%20order:resolution');
	await expectTiles(page, ['a.png', 'b.png']);
	await page.goto('/libraries/inbox?q=long_hair');
	await expectTiles(page, ['b.png']);
	await page.goto('/libraries/inbox?q=archived%20-*');
	await expectTiles(page, ['c.png', 'd.png']);
});

test('triage keys pressed faster than it loads: a preset pressed twice comes off again, and Ctrl+Z straight after Enter brings the image back (regression: both acted on the image as it was when the key was pressed)', async ({ page, kura }) => {
	const folder = await kura.folder('quick');
	await kura.image(folder, 'a.png', 'red', '400x300');
	await kura.image(folder, 'b.png', 'blue', '300x200');
	const libraryId = await addLibrary(page, folder, 2);
	expect((await page.request.put(`/api/libraries/${libraryId}/presets/1`, { data: { name: 'long_hair' } })).ok()).toBe(true);
	await page.goto(`/libraries/${libraryId}?q=inbox%20order:resolution`);
	await page.getByRole('link', { name: 'Triage' }).click();
	const triage = page.getByRole('dialog', { name: 'Triage' });
	await expect(triage.getByRole('img', { name: 'a.png' })).toBeVisible();
	await expect(triage.getByRole('button', { name: /long_hair/, pressed: false })).toBeVisible();

	const untagged = page.waitForResponse((response) => response.request().method() === 'DELETE' && /\/images\/\d+\/tags\/\d+$/.test(response.url()));
	await page.keyboard.press('1');
	await page.keyboard.press('1');
	await untagged;
	await expect(triage.getByRole('button', { name: /long_hair/, pressed: false })).toBeVisible();
	await expect(triage.getByRole('link', { name: 'long_hair', exact: true })).toBeHidden();

	let release = (): void => {};
	const held = new Promise<void>((resolve) => (release = resolve));
	let heldRequest = (_: Request): void => {};
	const nextLoading = new Promise<Request>((resolve) => (heldRequest = resolve));
	await page.route(
		(url) => /\/images\/\d+$/.test(url.pathname) && url.searchParams.has('remaining'),
		async (route) => {
			heldRequest(route.request());
			await held;
			await route.continue();
		},
		{ times: 1 },
	);
	const unarchived = page.waitForResponse((response) => response.request().method() === 'PATCH' && response.request().postDataJSON()?.archived === false);
	await page.keyboard.press('Enter');
	await page.keyboard.press('ControlOrMeta+z');
	await unarchived;
	release();
	await (await nextLoading).response();

	await expect(triage.getByRole('img', { name: 'a.png' })).toBeVisible();
	await expect(triage.getByText('0 done, 2 left')).toBeVisible();
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('img', { name: 'b.png' })).toBeVisible();
	await expect(triage.getByText('1 done, 1 left')).toBeVisible();
});

test('triage keys pressed while a change is still being sent: Enter after closing the presets with Esc archives, c after → copies the tag put on just before, and Enter during an undo is dropped (regression: Esc gave Edit presets its focus ring back so Enter opened them again, → left the image before its tag landed so c copied it without, and Enter archived the image the undo was on)', async ({ page, kura }) => {
	const folder = await kura.folder('sending');
	await kura.image(folder, 'a.png', 'red', '400x300');
	await kura.image(folder, 'b.png', 'blue', '300x200');
	await kura.image(folder, 'c.png', 'green', '200x200');
	const libraryId = await addLibrary(page, folder, 3);
	expect((await page.request.put(`/api/libraries/${libraryId}/presets/1`, { data: { name: 'long_hair' } })).ok()).toBe(true);
	await page.goto(`/libraries/${libraryId}?q=inbox%20order:resolution`);
	await page.getByRole('link', { name: 'Triage' }).click();
	const triage = page.getByRole('dialog', { name: 'Triage' });
	const presets = page.getByRole('dialog', { name: 'Presets' });
	const longHair = triage.getByRole('link', { name: 'long_hair', exact: true });
	await expect(triage.getByRole('img', { name: 'a.png' })).toBeVisible();

	await triage.getByRole('button', { name: 'Edit presets' }).click();
	await expect(presets).toBeVisible();
	await page.keyboard.press('Escape');
	await expect(presets).toBeHidden();
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('img', { name: 'b.png' })).toBeVisible();
	await expect(triage.getByText('1 done, 2 left')).toBeVisible();
	await expect(presets).toBeHidden();

	let releaseTag = (): void => {};
	const tagHeld = new Promise<void>((resolve) => (releaseTag = resolve));
	let tagSent = (): void => {};
	const tagSending = new Promise<void>((resolve) => (tagSent = resolve));
	await page.route(
		(url) => /\/images\/\d+\/tags$/.test(url.pathname),
		async (route) => {
			tagSent();
			await tagHeld;
			await route.continue();
		},
		{ times: 1 },
	);
	await page.keyboard.press('1');
	await tagSending;
	await page.keyboard.press('ArrowRight');
	releaseTag();
	await expect(triage.getByRole('img', { name: 'c.png' })).toBeVisible();
	await page.keyboard.press('c');
	await expect(longHair).toBeVisible();

	let releaseUndo = (): void => {};
	const undoHeld = new Promise<void>((resolve) => (releaseUndo = resolve));
	let undoSent = (): void => {};
	const undoSending = new Promise<void>((resolve) => (undoSent = resolve));
	await page.route(
		(url) => /\/images\/\d+\/tags\/\d+$/.test(url.pathname),
		async (route) => {
			undoSent();
			await undoHeld;
			await route.continue();
		},
		{ times: 1 },
	);
	await page.keyboard.press('ControlOrMeta+z');
	await undoSending;
	await page.keyboard.press('Enter');
	releaseUndo();
	await expect(longHair).toBeHidden();
	const tagged = page.waitForResponse((response) => response.request().method() === 'POST' && /\/images\/\d+\/tags$/.test(response.url()));
	await page.keyboard.press('1');
	await tagged;
	await expect(triage.getByRole('img', { name: 'c.png' })).toBeVisible();
	await expect(longHair).toBeVisible();
	await expect(triage.getByText('1 done, 1 left')).toBeVisible();
});

test('triage after a click with the mouse: Enter archives and Space does nothing, whatever was clicked (regression: the button clicked kept the focus, so Enter and Space pressed it again: a click on a preset then Enter took its tag back off, and a click on Delete then Enter deleted the next image too)', async ({ page, kura }) => {
	const folder = await kura.folder('clicked');
	await kura.image(folder, 'a.png', 'red', '400x300');
	await kura.image(folder, 'b.png', 'blue', '300x200');
	await kura.image(folder, 'c.png', 'green', '200x200');
	const libraryId = await addLibrary(page, folder, 3);
	expect((await page.request.put(`/api/libraries/${libraryId}/presets/1`, { data: { name: 'long_hair' } })).ok()).toBe(true);
	await page.goto(`/libraries/${libraryId}?q=inbox%20order:resolution`);
	await page.getByRole('link', { name: 'Triage' }).click();
	const triage = page.getByRole('dialog', { name: 'Triage' });
	await expect(triage.getByRole('img', { name: 'a.png' })).toBeVisible();

	await triage.getByRole('button', { name: /long_hair/ }).click();
	await expect(triage.getByRole('link', { name: 'long_hair', exact: true })).toBeVisible();
	await page.keyboard.press(' ');
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('img', { name: 'b.png' })).toBeVisible();
	await expect(triage.getByText('1 done, 2 left')).toBeVisible();

	await triage.getByRole('button', { name: 'Delete' }).click();
	await expect(triage.getByRole('img', { name: 'c.png' })).toBeVisible();
	await page.keyboard.press(' ');
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('heading', { name: 'All done' })).toBeVisible();
	expect(existsSync(path.join(kura.trash, 'files', 'b.png'))).toBe(true);
	expect(existsSync(path.join(folder, 'c.png'))).toBe(true);

	await page.goto(`/libraries/${libraryId}?q=archived%20long_hair`);
	await expectTiles(page, ['a.png']);
	await page.goto(`/libraries/${libraryId}?q=archived%20-long_hair`);
	await expectTiles(page, ['c.png']);
});

test("going back over images in triage: c leaves out a tag deleted since, an image done twice counts once, and one that no longer matches isn't left (regression: c stopped at the deleted tag, leaving the tags after it and the rating, Enter on an image done already counted it again, and the image shown counted as left whether it still matched or not)", async ({ page, kura }) => {
	const folder = await kura.folder('again');
	await kura.image(folder, 'a.png', 'red', '400x300');
	await kura.image(folder, 'b.png', 'blue', '300x200');
	await kura.image(folder, 'c.png', 'green', '200x200');
	const libraryId = await addLibrary(page, folder, 3);
	const triage = page.getByRole('dialog', { name: 'Triage' });
	await page.goto(`/libraries/${libraryId}/triage?q=order:resolution`);
	await expect(triage.getByRole('img', { name: 'a.png' })).toBeVisible();
	await expect(triage.getByText('0 done, 3 left')).toBeVisible();

	await page.keyboard.press('t');
	for (const tag of ['hu_tao', 'long_hair', 'red_eyes']) {
		await page.keyboard.type(tag);
		await page.keyboard.press('Enter');
		await expect(triage.getByRole('link', { name: tag, exact: true })).toBeVisible();
	}
	await page.keyboard.press('Escape');
	await page.keyboard.press('s');
	await expect(triage.getByRole('button', { name: 'Sensitive', pressed: true })).toBeVisible();
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('img', { name: 'b.png' })).toBeVisible();
	const longHair = (await (await page.request.get(`/api/libraries/${libraryId}/tags/find?name=long_hair`)).json()) as { id: number };
	expect((await page.request.delete(`/api/libraries/${libraryId}/tags/${longHair.id}`)).ok()).toBe(true);
	await page.keyboard.press('c');
	await expect(triage.getByRole('button', { name: 'Sensitive', pressed: true })).toBeVisible();
	await expect(triage.getByRole('link', { name: 'hu_tao', exact: true })).toBeVisible();
	await expect(triage.getByRole('link', { name: 'red_eyes', exact: true })).toBeVisible();

	await page.keyboard.press('ArrowLeft');
	await expect(triage.getByRole('img', { name: 'a.png' })).toBeVisible();
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('img', { name: 'b.png' })).toBeVisible();
	await expect(triage.getByText('1 done, 2 left')).toBeVisible();

	await page.goto(`/libraries/${libraryId}/triage?q=inbox%20order:resolution`);
	await expect(triage.getByRole('img', { name: 'b.png' })).toBeVisible();
	await expect(triage.getByText('0 done, 2 left')).toBeVisible();
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('img', { name: 'c.png' })).toBeVisible();
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('heading', { name: 'All done' })).toBeVisible();
	await page.keyboard.press('ArrowLeft');
	await expect(triage.getByRole('img', { name: 'c.png' })).toBeVisible();
	await expect(triage.getByText('2 done, 0 left')).toBeVisible();
});

test('triage with no search goes through what the grid shows, oldest first: every image from All, the inbox from Inbox and the archived images from Archived', async ({ page, kura }) => {
	const folder = await kura.folder('shown');
	await kura.image(folder, 'a.png', 'red', '400x300');
	await kura.image(folder, 'b.png', 'blue', '300x200');
	await kura.image(folder, 'c.png', 'green', '200x200');
	const libraryId = await addLibrary(page, folder, 3);
	const { images } = (await (await page.request.get(`/api/libraries/${libraryId}/images`)).json()) as { images: { id: number; fileName: string }[] };
	const archived = images.find((image) => image.fileName === 'c.png')!.id;
	expect((await page.request.patch(`/api/libraries/${libraryId}/images`, { data: { ids: [archived], archived: true } })).ok()).toBe(true);
	const triage = page.getByRole('dialog', { name: 'Triage' });

	await page.goto(`/libraries/${libraryId}?show=archived`);
	await page.getByRole('link', { name: 'Triage' }).click();
	await expect(triage.getByRole('img', { name: 'c.png' })).toBeVisible();
	await expect(triage.getByText('0 done, 1 left')).toBeVisible();
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('heading', { name: "That's the last image" })).toBeVisible();
	await page.keyboard.press('Escape');
	await expect(page).toHaveURL(/show=archived/);

	await page.goto(`/libraries/${libraryId}?show=inbox`);
	await page.getByRole('link', { name: 'Triage' }).click();
	await expect(triage.getByText('0 done, 2 left')).toBeVisible();
	await expect(triage.getByRole('img', { name: 'c.png' })).toBeHidden();
	await page.keyboard.press('Escape');

	await page.goto(`/libraries/${libraryId}`);
	await page.getByRole('link', { name: 'Triage' }).click();
	await expect(triage.getByText('0 done, 3 left')).toBeVisible();
});

test('triage under safe mode goes through only the general and sensitive images, and its end says safe mode hides the others rather than that the inbox is empty', async ({ page, kura }) => {
	const folder = await kura.folder('safe-inbox');
	await kura.image(folder, 'a.png', 'red', '400x300');
	await kura.image(folder, 'b.png', 'blue', '300x200');
	await kura.image(folder, 'c.png', 'green', '200x200');
	const libraryId = await addLibrary(page, folder, 3);
	const { images } = (await (await page.request.get(`/api/libraries/${libraryId}/images`)).json()) as { images: { id: number; fileName: string }[] };
	const general = images.find((image) => image.fileName === 'a.png')!.id;
	const explicit = images.find((image) => image.fileName === 'b.png')!.id;
	expect((await page.request.patch(`/api/libraries/${libraryId}/images`, { data: { ids: [general], rating: 'general' } })).ok()).toBe(true);
	expect((await page.request.patch(`/api/libraries/${libraryId}/images`, { data: { ids: [explicit], rating: 'explicit' } })).ok()).toBe(true);
	await page.goto(`/libraries/${libraryId}?show=inbox`);
	await page.getByRole('switch', { name: 'Safe mode' }).click();
	await expectTiles(page, ['a.png']);

	await page.getByRole('link', { name: 'Triage' }).click();
	const triage = page.getByRole('dialog', { name: 'Triage' });
	await expect(triage.getByRole('img', { name: 'a.png' })).toBeVisible();
	await expect(triage.getByText('0 done, 1 left')).toBeVisible();
	await page.keyboard.press('Enter');

	await expect(triage.getByRole('heading', { name: 'All done' })).toBeVisible();
	await expect(triage.getByText('No more general or sensitive images are in the inbox. Safe mode hides the others: turn it off in the top bar to see them.')).toBeVisible();
	await page.keyboard.press('Escape');
	await expect(page.getByRole('heading', { name: 'No images shown' })).toBeVisible();
	await page.getByRole('switch', { name: 'Safe mode' }).click();
	await expectTiles(page, ['b.png', 'c.png']);
});

test('filling the last empty preset key with the keyboard moves focus to its remove button (regression: swapping the input for a chip dropped focus to the page)', async ({ page, kura }) => {
	const folder = await kura.folder('presets');
	await kura.image(folder, 'a.png', 'red');
	const libraryId = await addLibrary(page, folder, 1);
	for (let key = 1; key <= 8; key++) {
		expect((await page.request.put(`/api/libraries/${libraryId}/presets/${key}`, { data: { name: `preset_${key}` } })).status()).toBe(200);
	}
	await page.goto('/libraries/presets/triage');
	const triage = page.getByRole('dialog', { name: 'Triage' });
	await expect(triage.getByRole('img', { name: 'a.png' })).toBeVisible();

	await triage.getByRole('button', { name: 'Edit presets' }).click();
	const presets = page.getByRole('dialog', { name: 'Presets' });
	await presets.getByRole('combobox', { name: 'Tag on 9' }).focus();
	await page.keyboard.type('preset_9');
	await page.keyboard.press('Enter');

	await expect(presets.getByRole('button', { name: 'Take preset_9 off 9' })).toBeFocused();
});
