import { existsSync } from 'node:fs';
import path from 'node:path';
import type { Locator } from '@playwright/test';
import { addLibrary, expect, expectTiles, holdNext, imageIds, test } from './fixtures';

test('triaging an inbox from the keyboard: presets, a typed tag, a rating, copying the previous image, deleting and undoing it, the recent tags there from the first one typed and after going back from the end, and the results in the grid', async ({ page, kura }) => {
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
	await expect(triage.getByRole('button', { name: 'Add red_eyes' })).toBeVisible();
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
	await expect(triage.getByRole('button', { name: 'Add red_eyes' })).toHaveCount(0);
	await page.keyboard.press('ArrowLeft');
	await expect(triage.getByRole('heading', { name: 'All done' })).toHaveCount(0);
	await expect(triage.getByRole('button', { name: 'Add red_eyes' })).toBeEnabled();
	await page.keyboard.press('Escape');

	await expect(page).toHaveURL(/\/libraries\/inbox\?q=inbox/);
	await page.goto('/libraries/inbox?q=hu_tao%20red_eyes%20rating:s%20archived%20order:resolution');
	await expectTiles(page, ['a.png', 'b.png']);
	await page.goto('/libraries/inbox?q=long_hair');
	await expectTiles(page, ['b.png']);
	await page.goto('/libraries/inbox?q=archived%20-*');
	await expectTiles(page, ['c.png', 'd.png']);
});

test('undoing a typed tag in triage deletes it and drops it from Recent when typing it made it, and keeps one that was there already', async ({ page, kura }) => {
	const folder = await kura.folder('undoing');
	await kura.image(folder, 'a.png', 'red', '400x300');
	const libraryId = await addLibrary(page, folder, 1);
	expect((await page.request.post(`/api/libraries/${libraryId}/tags`, { data: { name: 'long_hair' } })).ok()).toBe(true);
	await page.goto(`/libraries/${libraryId}/triage`);
	const triage = page.getByRole('dialog', { name: 'Triage' });
	const tag = (name: string) => triage.getByRole('link', { name, exact: true });
	const recent = (name: string) => triage.getByRole('button', { name: `Add ${name}`, exact: true });
	await expect(triage.getByRole('img', { name: 'a.png' })).toBeVisible();

	await page.keyboard.press('t');
	await page.keyboard.type('long_hair');
	await page.keyboard.press('Enter');
	await expect(recent('long_hair')).toBeVisible();
	await page.keyboard.type('long_h');
	await page.keyboard.press('Enter');
	await expect(tag('long_h')).toBeVisible();
	await expect(recent('long_h')).toBeVisible();

	await page.keyboard.press('ControlOrMeta+z');
	await expect(tag('long_h')).toHaveCount(0);
	await expect(recent('long_h')).toHaveCount(0);
	await page.keyboard.press('ControlOrMeta+z');
	await expect(tag('long_hair')).toHaveCount(0);
	await expect(recent('long_hair')).toBeEnabled();

	await page.goto(`/libraries/${libraryId}/tags`);
	await expect(page.getByRole('link', { name: 'long_hair', exact: true })).toBeVisible();
	await expect(page.getByRole('link', { name: 'long_h', exact: true })).toHaveCount(0);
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

	const next = await holdNext(page, 'GET', (url) => /\/images\/\d+$/.test(url.pathname) && url.searchParams.has('remaining'));
	const unarchived = page.waitForResponse((response) => response.request().method() === 'PATCH' && response.request().postDataJSON()?.archived === false);
	await page.keyboard.press('Enter');
	await page.keyboard.press('ControlOrMeta+z');
	await unarchived;
	next.release();
	await (await next.sent).response();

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

	const tagging = await holdNext(page, 'POST', (url) => /\/images\/\d+\/tags$/.test(url.pathname));
	await page.keyboard.press('1');
	await tagging.sent;
	await page.keyboard.press('ArrowRight');
	tagging.release();
	await expect(triage.getByRole('img', { name: 'c.png' })).toBeVisible();
	await page.keyboard.press('c');
	await expect(longHair).toBeVisible();

	const undoing = await holdNext(page, 'DELETE', (url) => /\/images\/\d+\/tags\/\d+$/.test(url.pathname));
	await page.keyboard.press('ControlOrMeta+z');
	await undoing.sent;
	await page.keyboard.press('Enter');
	undoing.release();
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
	const ids = await imageIds(page, libraryId);
	expect((await page.request.patch(`/api/libraries/${libraryId}/images`, { data: { ids: [ids['c.png']], archived: true } })).ok()).toBe(true);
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
	const [oldest] = Object.keys(ids).sort((a, b) => ids[a] - ids[b]);
	await expect(triage.getByRole('img', { name: oldest })).toBeVisible();
});

test('triage under safe mode goes through only the general and sensitive images, and its end says safe mode hides the others rather than that the inbox is empty', async ({ page, kura }) => {
	const folder = await kura.folder('safe-inbox');
	await kura.image(folder, 'a.png', 'red', '400x300');
	await kura.image(folder, 'b.png', 'blue', '300x200');
	await kura.image(folder, 'c.png', 'green', '200x200');
	const libraryId = await addLibrary(page, folder, 3);
	const ids = await imageIds(page, libraryId);
	expect((await page.request.patch(`/api/libraries/${libraryId}/images`, { data: { ids: [ids['a.png']], rating: 'general' } })).ok()).toBe(true);
	expect((await page.request.patch(`/api/libraries/${libraryId}/images`, { data: { ids: [ids['b.png']], rating: 'explicit' } })).ok()).toBe(true);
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

test("a rating clicked in triage that isn't saved doesn't stay pressed: one that fails, and one clicked while the next image loads (regression: it stayed pressed, on the images after it too)", async ({ page, kura }) => {
	const folder = await kura.folder('rated');
	await kura.image(folder, 'a.png', 'red', '400x300');
	await kura.image(folder, 'b.png', 'blue', '300x200');
	const libraryId = await addLibrary(page, folder, 2);
	await page.goto(`/libraries/${libraryId}/triage?q=inbox%20order:resolution`);
	const triage = page.getByRole('dialog', { name: 'Triage' });
	const explicit = (pressed: boolean): Locator => triage.getByRole('button', { name: 'Explicit', pressed });
	await expect(triage.getByRole('img', { name: 'a.png' })).toBeVisible();

	const rating = (url: URL): boolean => url.pathname.endsWith('/images');
	await page.route(rating, (route) => (route.request().method() === 'PATCH' ? route.fulfill({ status: 500, json: { error: 'The disk is full.' } }) : route.fallback()));
	await explicit(false).click();
	await expect(triage.getByText('The disk is full.')).toBeVisible();
	await expect(explicit(false)).toBeVisible();
	await page.unroute(rating);

	const next = await holdNext(page, 'GET', (url) => /\/images\/\d+$/.test(url.pathname) && url.searchParams.has('remaining'));
	await page.keyboard.press('ArrowRight');
	await next.sent;
	await explicit(false).click();
	next.release();
	await expect(triage.getByRole('img', { name: 'b.png' })).toBeVisible();
	await expect(explicit(false)).toBeVisible();

	await explicit(false).click();
	await expect(explicit(true)).toBeVisible();
	await explicit(true).click();
	await expect(explicit(false)).toBeVisible();
});

test("presets that couldn't be loaded say so in their dialog, and Try again shows them, with the focus on the first empty key (regression: every key looked empty, and a tag typed on one replaced the preset it had)", async ({ page, kura }) => {
	const folder = await kura.folder('unloaded');
	await kura.image(folder, 'a.png', 'red');
	const libraryId = await addLibrary(page, folder, 1);
	expect((await page.request.put(`/api/libraries/${libraryId}/presets/1`, { data: { name: 'long_hair' } })).ok()).toBe(true);
	const loading = (url: URL): boolean => url.pathname.endsWith('/presets');
	await page.route(loading, (route) => route.fulfill({ status: 500, json: { error: 'The disk is full.' } }));
	await page.goto(`/libraries/${libraryId}/triage`);
	await page.getByRole('dialog', { name: 'Triage' }).getByRole('button', { name: 'Edit presets' }).click();
	const presets = page.getByRole('dialog', { name: 'Presets' });
	const retry = presets.getByRole('button', { name: 'Try again' });

	await expect(presets.getByText("Couldn't load the presets. The disk is full.")).toBeVisible();
	await expect(presets.getByRole('combobox')).toHaveCount(0);
	await retry.focus();
	const failed = page.waitForResponse((response) => loading(new URL(response.url())));
	await page.keyboard.press('Enter');
	await failed;
	await expect(retry).toBeFocused();

	await page.unroute(loading);
	const held = await holdNext(page, 'GET', loading);
	await page.keyboard.press('Enter');
	await held.sent;
	await expect(retry).toHaveCount(0);
	await expect(presets.getByRole('combobox')).toHaveCount(0);
	held.release();
	await expect(presets.getByRole('button', { name: 'Take long_hair off 1' })).toBeVisible();
	await expect(presets.getByRole('combobox', { name: 'Tag on 2' })).toBeFocused();
});
