import { type Locator, type Page } from '@playwright/test';
import { existsSync } from 'node:fs';
import { copyFile } from 'node:fs/promises';
import path from 'node:path';
import { expect, test } from './fixtures';

function imageTiles(page: Page): Locator {
	return page.getByRole('main').getByRole('link').filter({ has: page.getByRole('img') });
}

async function addLibrary(page: Page, folder: string, images: number): Promise<void> {
	const added = await page.request.post('/api/libraries', { data: { path: folder } });
	expect(added.status()).toBe(201);
	const { id } = (await added.json()) as { id: string };
	await expect
		.poll(async () => {
			const library = (await (await page.request.get(`/api/libraries/${id}`)).json()) as { imageCount: number; indexing: unknown };
			return library.indexing === null ? library.imageCount : -1;
		})
		.toBe(images);
}

test('sorting and filtering the grid keeps the choice in its address', async ({ page, kura }) => {
	const folder = await kura.folder('mixed');
	await kura.image(folder, 'wide.png', 'red', '400x300');
	await kura.image(folder, 'tiny.png', 'blue', '32x32');
	await kura.animation(folder, 'moving.gif');
	await kura.video(folder, 'clip.webm', 1);
	await addLibrary(page, folder, 4);
	await page.goto('/libraries/mixed');
	const tiles = imageTiles(page);
	await expect(tiles).toHaveCount(4);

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
	await expect(tiles.first()).toHaveAccessibleName(/^clip\.webm/);
	await page.getByRole('button', { name: 'Animations' }).click();
	await expect(tiles).toHaveCount(2);
	await page.reload();
	await expect(tiles).toHaveCount(2);

	await page.getByRole('button', { name: 'Archived' }).click();

	await expect(page).toHaveURL('/libraries/mixed?sort=resolution&media=animation,video&show=archived');
	await expect(page.getByRole('heading', { name: 'No images match' })).toBeVisible();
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
	await expect(page.getByRole('link', { name: 'photo-40.png' })).toContainText('Archived');
	await expect(page.getByRole('link', { name: 'photo-01.png' })).not.toBeInViewport();
	await page.getByRole('button', { name: 'Archived' }).click();
	await expect(imageTiles(page)).toHaveCount(1);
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

test('deleting images moves their files to the trash, and one that comes back is marked deleted before', async ({ page, kura }) => {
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
	await dialog.getByRole('button', { name: 'Delete' }).click();

	await expect(page.getByRole('link', { name: 'first.png' })).toHaveCount(0);
	await expect(page.getByRole('link', { name: 'second.png' })).toHaveCount(0);
	await expect(page.getByRole('link', { name: 'keep.png' })).toBeVisible();
	expect(existsSync(path.join(folder, 'first.png'))).toBe(false);
	expect(existsSync(path.join(kura.trash, 'files', 'first.png'))).toBe(true);
	expect(existsSync(path.join(kura.trash, 'info', 'first.png.trashinfo'))).toBe(true);
	await page.goto('/libraries/drafts');

	await copyFile(path.join(kura.trash, 'files', 'first.png'), path.join(folder, 'first again.png'));

	await expect(page.getByRole('link', { name: 'first again.png' })).toContainText('Deleted before', { timeout: 15_000 });
});
