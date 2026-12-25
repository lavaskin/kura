import { type Locator, type Page, type Response } from '@playwright/test';
import { existsSync } from 'node:fs';
import { copyFile } from 'node:fs/promises';
import path from 'node:path';
import { addLibrary, expect, expectStaysOpen, expectTiles, holdNext, holdNextAnswer, imageIds, imageTiles, test } from './fixtures';

test('sorting and filtering the grid keeps the choice in its address', async ({ page, kura }) => {
	const folder = await kura.folder('mixed');
	await kura.image(folder, 'wide.png', 'red', '400x300');
	await kura.image(folder, 'tiny.png', 'blue', '32x32');
	await kura.animation(folder, 'moving.gif');
	await kura.video(folder, 'clip.webm', 1);
	await addLibrary(page, folder, 4);
	await page.goto('/libraries/mixed');
	const main = page.getByRole('main');
	const tiles = imageTiles(page);
	await expect(tiles).toHaveCount(4);
	await expect(main.getByText('4 images', { exact: true })).toBeVisible();

	await page.getByRole('button', { name: 'Newest added' }).click();
	await page.getByRole('menuitemradio', { name: 'Highest resolution' }).click();

	await expect(page).toHaveURL('/libraries/mixed?sort=resolution');
	await expect(tiles.first()).toHaveAccessibleName(/^wide\.png/);
	await expect(tiles.last()).toHaveAccessibleName(/^tiny\.png/);
	await page.reload();
	await expect(page.getByRole('button', { name: 'Highest resolution' })).toBeVisible();
	await expect(tiles.first()).toHaveAccessibleName(/^wide\.png/);

	await page.getByRole('button', { name: 'Videos' }).click();

	await expect(page).toHaveURL('/libraries/mixed?sort=resolution&media=video');
	await expect(tiles).toHaveCount(1);
	await expect(main.getByText('1 image', { exact: true })).toBeVisible();
	await expect(tiles.first()).toHaveAccessibleName(/^clip\.webm/);
	await page.getByRole('button', { name: 'Animations' }).click();
	await expect(tiles).toHaveCount(2);
	await expect(main.getByText('2 images', { exact: true })).toBeVisible();
	await page.reload();
	await expect(tiles).toHaveCount(2);

	await page.getByRole('button', { name: 'Archived' }).click();

	await expect(page).toHaveURL('/libraries/mixed?sort=resolution&media=animation,video&show=archived');
	await expect(page.getByRole('heading', { name: 'No images match' })).toBeVisible();
	await expect(main.getByText('0 images', { exact: true })).toBeVisible();
	await page.reload();
	await expect(page.getByRole('heading', { name: 'No images match' })).toBeVisible();
});

test('the viewer steps through the grid in its order, plays a video, archives from the keyboard, and goes back to the same place in the grid', async ({ page, kura }) => {
	const folder = await kura.folder('album');
	for (let i = 1; i <= 40; i++) {
		await kura.image(folder, `photo-${String(i).padStart(2, '0')}.png`, i % 2 === 0 ? 'teal' : 'olive', `${400 - i * 5}x100`);
	}
	await kura.video(folder, 'zz-clip.webm', 2);
	await addLibrary(page, folder, 41);
	await page.goto('/libraries/album?sort=resolution');
	await page.getByRole('button', { name: 'Large thumbnails' }).click();
	await expect(page.getByRole('link', { name: 'photo-01.png' })).toBeVisible();
	await page.getByRole('link', { name: 'photo-01.png' }).hover();
	await page.mouse.wheel(0, 10_000);

	await page.getByRole('link', { name: 'photo-40.png' }).click();

	const viewer = page.getByRole('dialog');
	await expect(page).toHaveURL(/\/libraries\/album\/images\/\d+\?sort=resolution$/);
	await expect(viewer.getByRole('heading', { name: 'photo-40.png' })).toBeVisible();
	await page.keyboard.press('ArrowRight');
	await expect(viewer.getByRole('heading', { name: 'zz-clip.webm' })).toBeVisible();
	await expect.poll(() => viewer.getByLabel('zz-clip.webm', { exact: true }).evaluate((video: HTMLVideoElement) => video.currentTime)).toBeGreaterThan(0);
	await page.keyboard.press('ArrowLeft');
	await expect(viewer.getByRole('heading', { name: 'photo-40.png' })).toBeVisible();
	await page.keyboard.press('a');
	await expect(viewer.getByRole('button', { name: 'Move to inbox' })).toBeVisible();
	await page.keyboard.press('Escape');

	await expect(page).toHaveURL('/libraries/album?sort=resolution');
	await expect(page.getByRole('link', { name: 'photo-40.png' })).toBeInViewport();
	await page.getByRole('link', { name: 'photo-40.png' }).getByLabel('Archived').hover();
	await expect(page.getByRole('tooltip')).toHaveText('Archived');
	await expect(page.getByRole('link', { name: 'photo-01.png' })).not.toBeInViewport();
	await page.getByRole('button', { name: 'Archived' }).click();
	await expect(imageTiles(page)).toHaveCount(1);
});

function shownOpacity(locator: Locator): Promise<number> {
	return locator.evaluate((element) => {
		let opacity = 1;
		for (let at: Element | null = element; at; at = at.parentElement) opacity *= Number(getComputedStyle(at).opacity);
		return opacity;
	});
}

async function idleFor(page: Page, ms: number): Promise<void> {
	await page.clock.fastForward(ms);
	await page.clock.runFor(250);
}

test("the viewer's auto-hide hides its controls after 3 seconds idle, until the pointer moves or the keyboard reaches one, and is kept across a reload", async ({
	page,
	kura,
}) => {
	const folder = await kura.folder('quiet');
	await kura.image(folder, 'one.png', 'red', '400x300');
	await kura.image(folder, 'two.png', 'teal', '400x300');
	await kura.image(folder, 'three.png', 'olive', '400x300');
	await addLibrary(page, folder, 3);
	await page.emulateMedia({ reducedMotion: 'reduce' });
	await page.clock.install();
	await page.goto('/libraries/quiet');
	await imageTiles(page).first().click();
	const viewer = page.getByRole('dialog');
	const title = viewer.getByRole('heading', { level: 2 });
	const back = viewer.getByRole('button', { name: 'Back to the grid' });
	const next = viewer.getByRole('button', { name: 'Next image' });
	const panel = viewer.getByRole('complementary', { name: 'Tags and info' });
	const autoHide = viewer.getByRole('button', { name: 'Auto-hide controls' });
	await expect(next).toBeVisible();
	await page.mouse.move(500, 450);

	await idleFor(page, 4000);
	expect(await shownOpacity(back)).toBe(1);

	await autoHide.click();
	await expect(autoHide).toHaveAttribute('aria-pressed', 'true');
	await page.mouse.click(500, 450);
	await idleFor(page, 4000);
	await expect.poll(() => shownOpacity(back)).toBe(0);
	expect(await shownOpacity(next)).toBe(0);
	expect(await shownOpacity(panel)).toBe(0);

	const first = await title.textContent();
	await page.keyboard.press('ArrowRight');
	await expect(title).not.toHaveText(first ?? '');
	await page.clock.runFor(250);
	expect(await shownOpacity(back)).toBe(0);

	await page.keyboard.press('i');
	await expect(panel).toBeVisible();
	await expect.poll(() => shownOpacity(panel)).toBe(1);
	await idleFor(page, 4000);
	await expect.poll(() => shownOpacity(back)).toBe(0);

	await page.mouse.move(520, 460);
	await expect.poll(() => shownOpacity(back)).toBe(1);
	await idleFor(page, 4000);
	await expect.poll(() => shownOpacity(back)).toBe(0);

	await page.keyboard.press('Tab');
	await expect(back).toBeFocused();
	await expect.poll(() => shownOpacity(back)).toBe(1);
	await idleFor(page, 4000);
	expect(await shownOpacity(back)).toBe(1);

	await page.reload();
	await expect(autoHide).toHaveAttribute('aria-pressed', 'true');
	await autoHide.click();
	await expect(autoHide).toHaveAttribute('aria-pressed', 'false');
	await page.mouse.move(500, 450);
	await idleFor(page, 4000);
	expect(await shownOpacity(back)).toBe(1);
});

test("going back from an image opened from its address scrolls the grid to it, loading the pages it hadn't loaded", async ({ page, kura }) => {
	const folder = await kura.folder('many');
	await kura.images(folder, 'frame-%03d.png', 130);
	await addLibrary(page, folder, 130);
	const listed = (await (await page.request.get('/api/libraries/many/images?limit=500')).json()) as { images: { id: number; fileName: string }[] };
	const deep = listed.images[120];
	await page.goto(`/libraries/many/images/${deep.id}`);
	await expect(page.getByRole('dialog').getByRole('heading', { name: deep.fileName })).toBeVisible();

	await page.keyboard.press('Escape');

	await expect(page).toHaveURL('/libraries/many');
	await expect(page.getByRole('link', { name: deep.fileName })).toBeInViewport();
	await expect(page.getByRole('link', { name: deep.fileName })).toBeFocused();
});

test("changing an image in the viewer so the grid's filter leaves it out, and back: closing doesn't load the rest of the library to look for it, and the image is in the grid again once it's changed back (regression: closing the viewer on an image archived out of the inbox loaded every page; regression: an image archived and moved back, or rated out of safe mode and back, stayed out of the grid)", async ({ page, kura }) => {
	const folder = await kura.folder('many');
	await kura.images(folder, 'frame-%03d.png', 130);
	await addLibrary(page, folder, 130);
	const { images } = (await (await page.request.get('/api/libraries/many/images?limit=500')).json()) as { images: { id: number; fileName: string }[] };
	const rated = await page.request.patch('/api/libraries/many/images', { data: { ids: images.map((image) => image.id), rating: 'general' } });
	expect(rated.ok()).toBe(true);
	const viewer = page.getByRole('dialog');
	const tile = (index: number) => page.getByRole('link', { name: images[index].fileName });
	const open = async (index: number): Promise<void> => {
		await tile(index).click();
		await expect(viewer.getByRole('heading', { name: images[index].fileName })).toBeVisible();
	};
	const catchUps: string[] = [];
	page.on('request', (request) => {
		if (request.url().includes('limit=500')) catchUps.push(request.url());
	});
	await page.goto('/libraries/many?show=inbox');
	await expect(page.getByRole('button', { name: 'Select all 130' })).toBeVisible();

	await open(2);
	await page.keyboard.press('a');
	await expect(viewer.getByRole('button', { name: 'Move to inbox' })).toBeVisible();
	await page.keyboard.press('Escape');

	await expect(viewer).toHaveCount(0);
	await expect(page.getByRole('button', { name: 'Select all 129' })).toBeVisible();
	await expect(tile(2)).toHaveCount(0);
	expect(catchUps).toEqual([]);

	await open(3);
	await page.keyboard.press('a');
	await expect(viewer.getByRole('button', { name: 'Move to inbox' })).toBeVisible();
	await page.keyboard.press('a');
	await expect(viewer.getByRole('button', { name: 'Archive' })).toBeVisible();
	await page.keyboard.press('Escape');

	await expect(tile(3)).toBeFocused();

	await page.goto('/libraries/many');
	await page.getByRole('switch', { name: 'Safe mode' }).click();
	await expect(tile(4)).toBeVisible();
	await open(4);
	const explicit = viewer.getByRole('button', { name: 'Explicit', pressed: true });
	await page.keyboard.press('e');
	await expect(explicit).toBeVisible();
	await page.keyboard.press('ControlOrMeta+z');
	await expect(explicit).toHaveCount(0);
	await page.keyboard.press('Escape');

	await expect(tile(4)).toBeFocused();
});

test('deleting images moves their files to the trash, and one that comes back is marked deleted before (regression: Escape while they were being deleted left them in the grid)', async ({ page, kura }) => {
	const folder = await kura.folder('drafts');
	await kura.image(folder, 'first.png', 'red', '300x200');
	await kura.image(folder, 'second.png', 'blue', '200x200');
	await kura.image(folder, 'keep.png', 'green', '100x100');
	await addLibrary(page, folder, 3);
	await page.goto('/libraries/drafts?sort=resolution');

	await page.getByRole('link', { name: 'first.png' }).click({ modifiers: ['ControlOrMeta'] });
	await page.getByRole('link', { name: 'second.png' }).click({ modifiers: ['Shift'] });
	await expect(page.getByText('2 images selected')).toBeVisible();
	await page.getByRole('button', { name: 'Delete' }).click();
	const dialog = page.getByRole('alertdialog');
	await expect(dialog).toContainText('Delete 2 images?');
	await expect(dialog).toContainText('Their 2 files go to the trash.');
	const deleting = await holdNext(page, 'POST', (url) => url.pathname === '/api/libraries/drafts/images/delete');
	await dialog.getByRole('button', { name: 'Delete' }).click();
	await deleting.sent;
	await expect(dialog.getByRole('button', { name: 'Cancel' })).toBeDisabled();
	await page.keyboard.press('Escape');
	await expectStaysOpen(dialog);
	deleting.release();

	await expect(page.getByRole('link', { name: 'first.png' })).toHaveCount(0);
	await expect(page.getByRole('link', { name: 'second.png' })).toHaveCount(0);
	await expect(page.getByRole('link', { name: 'keep.png' })).toBeVisible();
	expect(existsSync(path.join(folder, 'first.png'))).toBe(false);
	expect(existsSync(path.join(kura.trash, 'files', 'first.png'))).toBe(true);
	expect(existsSync(path.join(kura.trash, 'info', 'first.png.trashinfo'))).toBe(true);
	await page.goto('/libraries/drafts');

	await copyFile(path.join(kura.trash, 'files', 'first.png'), path.join(folder, 'first again.png'));

	await page.getByRole('link', { name: 'first again.png' }).getByLabel('Deleted before').hover({ timeout: 15_000 });
	await expect(page.getByRole('tooltip')).toHaveText('Deleted before');
});

test('going back from the viewer while its image is being deleted takes the image out of the grid and stays there (regression: the deleted image stayed in the grid)', async ({ page, kura }) => {
	const folder = await kura.folder('leaving');
	await kura.image(folder, 'a.png', 'red', '400x300');
	await kura.image(folder, 'b.png', 'blue', '300x200');
	await kura.image(folder, 'c.png', 'green', '200x200');
	await addLibrary(page, folder, 3);
	await page.goto('/libraries/leaving?sort=resolution');
	await page.getByRole('link', { name: 'a.png' }).click();
	await expect(page.getByRole('dialog').getByRole('heading', { name: 'a.png' })).toBeVisible();
	const deleting = await holdNext(page, 'POST', (url) => url.pathname === '/api/libraries/leaving/images/delete');
	await page.keyboard.press('Delete');
	await page.getByRole('alertdialog').getByRole('button', { name: 'Delete' }).click();
	await deleting.sent;

	await page.goBack();
	await expect(page.getByRole('alertdialog')).toBeHidden();
	await expectTiles(page, ['a.png', 'b.png', 'c.png']);
	deleting.release();

	await expectTiles(page, ['b.png', 'c.png']);
	await expect(page).toHaveURL('/libraries/leaving?sort=resolution');
});

test("the viewer's delete and undo while it steps: a refused delete says why, Ctrl+Z straight after → goes back to the image it undoes, and an image deleted straight after → is gone from the next one's ← (regression: the refusal was cleared at once, the undo was left out of sight, and ← opened the deleted image)", async ({ page, kura }) => {
	const folder = await kura.folder('stepping');
	await kura.image(folder, 'a.png', 'red', '400x300');
	await kura.image(folder, 'b.png', 'blue', '300x200');
	await kura.image(folder, 'c.png', 'green', '200x200');
	const libraryId = await addLibrary(page, folder, 3);
	const ids = await imageIds(page, libraryId);
	const viewer = page.getByRole('dialog');
	const confirm = page.getByRole('alertdialog');
	const heading = (name: string): Locator => viewer.getByRole('heading', { name });
	const loadsB = (url: URL): boolean => url.pathname.endsWith(`/images/${ids['b.png']}`) && url.pathname.startsWith('/api/');
	await page.goto(`/libraries/${libraryId}/images/${ids['a.png']}?sort=resolution`);
	await expect(heading('a.png')).toBeVisible();

	const refusing = (url: URL): boolean => url.pathname.endsWith('/images/delete');
	await page.route(refusing, (route) => route.fulfill({ status: 409, json: { error: "Couldn't delete a.png: it's in use." } }));
	await page.keyboard.press('Delete');
	const reloaded = page.waitForResponse((response) => response.url().includes(`/api/libraries/${libraryId}/images/${ids['a.png']}?`));
	await confirm.getByRole('button', { name: 'Delete' }).click();
	await reloaded;
	await expect(confirm).toBeHidden();
	await expect(viewer.getByText("Couldn't delete a.png: it's in use.")).toBeVisible();
	await page.unroute(refusing);

	await page.keyboard.press('s');
	await expect(viewer.getByRole('button', { name: 'Sensitive', pressed: true })).toBeVisible();
	const leaving = await holdNext(page, 'GET', loadsB);
	await page.keyboard.press('ArrowRight');
	await leaving.sent;
	await page.keyboard.press('ControlOrMeta+z');
	await expect(page).toHaveURL(new RegExp(`/images/${ids['a.png']}\\?`));
	leaving.release();
	await (await leaving.sent).response();
	await expect(viewer.getByRole('button', { name: 'Sensitive', pressed: false })).toBeVisible();
	await expect(heading('a.png')).toBeVisible();

	const deleting = await holdNext(page, 'GET', loadsB);
	await page.keyboard.press('ArrowRight');
	await deleting.sent;
	await page.keyboard.press('Delete');
	await expect(confirm).toContainText('Delete a.png?');
	deleting.release();
	await (await deleting.sent).response();
	await confirm.getByRole('button', { name: 'Delete' }).click();
	await expect(heading('b.png')).toBeVisible();
	await expect(viewer.getByRole('button', { name: 'Previous image' })).toHaveCount(0);
	await page.keyboard.press('ArrowLeft');
	await page.keyboard.press('ArrowRight');
	await expect(heading('c.png')).toBeVisible();
});

test("changes made in the viewer that are saved after it has moved on: a rating pressed twice before → is cleared, and two undone while their image loads both show (regression: the second press saved the rating again, and the load put back the change undone last)", async ({ page, kura }) => {
	const folder = await kura.folder('leaving');
	await kura.image(folder, 'a.png', 'red', '400x300');
	await kura.image(folder, 'b.png', 'blue', '300x200');
	const libraryId = await addLibrary(page, folder, 2);
	const ids = await imageIds(page, libraryId);
	const viewer = page.getByRole('dialog');
	const heading = (name: string): Locator => viewer.getByRole('heading', { name });
	const rating = (name: string, pressed: boolean): Locator => viewer.getByRole('button', { name, pressed });
	const saved = async (): Promise<string> =>
		((await (await page.request.get(`/api/libraries/${libraryId}/images/${ids['a.png']}`)).json()) as { image: { rating: string } }).image.rating;
	const saves = (url: URL): boolean => url.pathname === `/api/libraries/${libraryId}/images`;
	const isSave = (response: Response): boolean => response.request().method() === 'PATCH' && saves(new URL(response.url()));
	await page.goto(`/libraries/${libraryId}/images/${ids['a.png']}?sort=resolution`);
	await expect(heading('a.png')).toBeVisible();

	const saving = await holdNext(page, 'PATCH', saves);
	await page.keyboard.press('e');
	await saving.sent;
	await page.keyboard.press('e');
	await page.keyboard.press('ArrowRight');
	await expect(heading('b.png')).toBeVisible();
	saving.release();
	await (await saving.sent).response();
	await expect.poll(saved).toBe('unrated');

	await page.keyboard.press('ArrowLeft');
	await expect(heading('a.png')).toBeVisible();
	await page.keyboard.press('s');
	await expect(rating('Sensitive', true)).toBeVisible();
	await page.keyboard.press('q');
	await expect(rating('Questionable', true)).toBeVisible();
	await page.keyboard.press('ArrowRight');
	await expect(heading('b.png')).toBeVisible();

	const loadingA = await holdNextAnswer(page, (url) => url.pathname === `/api/libraries/${libraryId}/images/${ids['a.png']}`);
	await page.keyboard.press('ControlOrMeta+z');
	await loadingA.answered;
	const undone = page.waitForResponse(isSave);
	await page.keyboard.press('ControlOrMeta+z');
	await undone;
	loadingA.release();
	await expect(heading('a.png')).toBeVisible();
	await expect(rating('Sensitive', false)).toBeVisible();
	await expect(rating('Questionable', false)).toBeVisible();
	expect(await saved()).toBe('unrated');
});
