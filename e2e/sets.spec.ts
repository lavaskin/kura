import { type Locator, type Page } from '@playwright/test';
import path from 'node:path';
import { addLibrary, expect, test } from './fixtures';

function imageTiles(page: Page): Locator {
	return page.getByRole('main').getByRole('link').filter({ has: page.getByRole('img') });
}

test('making a set from a folder, stepping through it in the viewer, changing its base and removing an image from it', async ({
	page,
	kura,
}) => {
	const folder = await kura.folder('sets');
	await kura.image(folder, 'group/1.png', 'red');
	await kura.image(folder, 'group/2.png', 'green');
	await kura.image(folder, 'group/3.png', 'blue');
	await kura.image(folder, 'group/4.png', 'yellow');
	await kura.image(folder, 'outside.png', 'purple');
	await addLibrary(page, folder, 5);

	await page.goto('/libraries/sets');
	const tiles = imageTiles(page);
	await expect(tiles).toHaveCount(5);

	const searchBox = page.getByRole('combobox', { name: 'Search' });
	await searchBox.fill('folder:group');
	await searchBox.press('Enter');
	await expect(tiles).toHaveCount(4);

	const panel = page.getByRole('complementary', { name: 'Selected images' });
	await panel.getByRole('button', { name: 'Select all 4' }).click();
	await expect(panel.getByRole('heading', { name: '4 images selected' })).toBeVisible();
	await panel.getByRole('button', { name: 'Make a set' }).click();

	await expect(tiles).toHaveCount(1);
	await expect(tiles.first().getByLabel('Set of 4 images')).toHaveText('4');
	await expect(tiles.first().getByRole('img')).toHaveAttribute('alt', '1.png');

	await tiles.first().click();
	const viewer = page.getByRole('dialog');
	await expect(viewer.getByRole('heading', { name: '1.png' })).toBeVisible();
	const strip = viewer.getByRole('region', { name: 'Set images' });
	const stripButtons = strip.getByRole('button');
	await expect(stripButtons).toHaveCount(4);
	await expect(stripButtons.nth(0)).toHaveAttribute('aria-current', 'true');

	await page.keyboard.press('ArrowUp');
	await expect(viewer.getByRole('heading', { name: '4.png' })).toBeVisible();
	await expect(stripButtons.nth(3)).toHaveAttribute('aria-current', 'true');

	await page.keyboard.press('ArrowDown');
	await expect(viewer.getByRole('heading', { name: '1.png' })).toBeVisible();
	await expect(stripButtons.nth(0)).toHaveAttribute('aria-current', 'true');

	await page.keyboard.press('ArrowDown');
	await expect(viewer.getByRole('heading', { name: '2.png' })).toBeVisible();
	await expect(stripButtons.nth(1)).toHaveAttribute('aria-current', 'true');

	await page.keyboard.press('ArrowDown');
	await expect(viewer.getByRole('heading', { name: '3.png' })).toBeVisible();
	await viewer.getByRole('button', { name: 'Make base' }).click();
	await expect(viewer.getByRole('button', { name: 'Make base' })).toBeDisabled();
	await expect(stripButtons.nth(0)).toHaveAttribute('aria-current', 'true');

	await page.keyboard.press('Escape');
	await expect(viewer).toBeHidden();
	await expect(tiles).toHaveCount(1);
	await expect(tiles.first().getByRole('img')).toHaveAttribute('alt', '3.png');

	await searchBox.fill('');
	await searchBox.press('Enter');
	await expect(tiles).toHaveCount(2);

	const setTile = tiles.filter({ has: page.getByLabel('Set of 4 images') });
	await setTile.click();
	await expect(viewer.getByRole('heading', { name: '3.png' })).toBeVisible();
	await stripButtons.nth(3).click();
	await expect(viewer.getByRole('heading', { name: '4.png' })).toBeVisible();
	await viewer.getByRole('button', { name: 'Remove from set' }).click();
	await expect(strip).toBeHidden();
	await expect(viewer.getByRole('heading', { name: '4.png' })).toBeVisible();

	await page.keyboard.press('Escape');
	await expect(viewer).toBeHidden();
	await expect(tiles).toHaveCount(3);
	await expect(tiles.filter({ has: page.getByLabel('Set of 3 images') })).toHaveCount(1);
});

test('safe mode blurs questionable and explicit images in a set behind a warning until revealed', async ({ page, kura }) => {
	const folder = await kura.folder('safe-sets');
	await kura.image(folder, '1.png', 'red');
	await kura.image(folder, '2.png', 'blue');
	await addLibrary(page, folder, 2);

	const listed = await (await page.request.get('/api/libraries/safe-sets/images')).json();
	const byName = new Map<string, number>(listed.images.map((image: { fileName: string; id: number }) => [image.fileName, image.id]));
	await page.request.post('/api/libraries/safe-sets/sets', { data: { ids: [byName.get('1.png'), byName.get('2.png')] } });
	await page.request.patch('/api/libraries/safe-sets/images', { data: { ids: [byName.get('2.png')], rating: 'explicit' } });
	await page.request.patch('/api/libraries/safe-sets/images', { data: { ids: [byName.get('1.png')], rating: 'general' } });

	await page.goto('/libraries/safe-sets');
	await page.getByRole('switch', { name: 'Safe mode' }).click();
	const tiles = imageTiles(page);
	await expect(tiles).toHaveCount(1);
	await expect(tiles.first().getByLabel('Set of 2 images')).toHaveText('2');

	await tiles.first().click();
	const viewer = page.getByRole('dialog');
	const strip = viewer.getByRole('region', { name: 'Set images' });
	await expect(strip.getByRole('button')).toHaveCount(2);
	await expect(strip.getByRole('button', { name: 'Image 2 of 2, hidden by safe mode' })).toBeVisible();

	await page.keyboard.press('ArrowDown');
	await expect(viewer.getByRole('heading', { name: 'Hidden by safe mode' })).toBeVisible();
	await expect(viewer.getByText('This image is rated explicit.')).toBeVisible();

	await viewer.getByRole('button', { name: 'Show anyway' }).click();
	await expect(viewer.getByRole('heading', { name: 'Hidden by safe mode' })).toBeHidden();
	await expect(viewer.getByRole('img', { name: '2.png' })).toBeVisible();
	await expect(strip.getByRole('button', { name: 'Image 2 of 2', exact: true })).toBeVisible();
});

test('an image safe mode hides stays hidden out of a set, after Remove from set (which once showed it unblurred) and opened by its address', async ({
	page,
	kura,
}) => {
	const folder = await kura.folder('safe-removed');
	await kura.image(folder, '1.png', 'red');
	await kura.image(folder, '2.png', 'blue');
	await addLibrary(page, folder, 2);

	const listed = await (await page.request.get('/api/libraries/safe-removed/images')).json();
	const byName = new Map<string, number>(listed.images.map((image: { fileName: string; id: number }) => [image.fileName, image.id]));
	await page.request.post('/api/libraries/safe-removed/sets', { data: { ids: [byName.get('1.png'), byName.get('2.png')] } });
	await page.request.patch('/api/libraries/safe-removed/images', { data: { ids: [byName.get('2.png')], rating: 'explicit' } });
	await page.request.patch('/api/libraries/safe-removed/images', { data: { ids: [byName.get('1.png')], rating: 'general' } });

	await page.goto('/libraries/safe-removed');
	await page.getByRole('switch', { name: 'Safe mode' }).click();
	await expect(imageTiles(page)).toHaveCount(1);
	await imageTiles(page).first().click();
	const viewer = page.getByRole('dialog');
	await expect(viewer.getByRole('region', { name: 'Set images' }).getByRole('button')).toHaveCount(2);
	await page.keyboard.press('ArrowDown');
	await expect(viewer.getByRole('heading', { name: 'Hidden by safe mode' })).toBeVisible();

	await viewer.getByRole('button', { name: 'Remove from set' }).click();
	await expect(viewer.getByRole('region', { name: 'Set images' })).toBeHidden();
	await expect(viewer.getByRole('heading', { name: 'Hidden by safe mode' })).toBeVisible();
	await expect(viewer.getByRole('img', { name: '2.png' })).toBeHidden();

	await page.goto(`/libraries/safe-removed/images/${byName.get('2.png')}`);
	await expect(viewer.getByRole('heading', { name: 'Hidden by safe mode' })).toBeVisible();
	await viewer.getByRole('button', { name: 'Show anyway' }).click();
	await expect(viewer.getByRole('img', { name: '2.png' })).toBeVisible();
});

test('a set badge under safe mode counts the images it hides, which it once left out, and still does after rating one explicit in the viewer', async ({
	page,
	kura,
}) => {
	const folder = await kura.folder('safe-badge');
	await kura.image(folder, '1.png', 'red');
	await kura.image(folder, '2.png', 'green');
	await kura.image(folder, '3.png', 'blue');
	await addLibrary(page, folder, 3);

	const listed = await (await page.request.get('/api/libraries/safe-badge/images')).json();
	const byName = new Map<string, number>(listed.images.map((image: { fileName: string; id: number }) => [image.fileName, image.id]));
	await page.request.post('/api/libraries/safe-badge/sets', { data: { ids: [byName.get('1.png'), byName.get('2.png'), byName.get('3.png')] } });
	await page.request.patch('/api/libraries/safe-badge/images', { data: { ids: [byName.get('3.png')], rating: 'explicit' } });
	await page.request.patch('/api/libraries/safe-badge/images', { data: { ids: [byName.get('1.png'), byName.get('2.png')], rating: 'general' } });

	await page.goto('/libraries/safe-badge');
	await page.getByRole('switch', { name: 'Safe mode' }).click();
	const tiles = imageTiles(page);
	await expect(tiles).toHaveCount(1);
	await expect(tiles.first().getByLabel('Set of 3 images')).toHaveText('3');

	await tiles.first().click();
	const viewer = page.getByRole('dialog');
	await expect(viewer.getByRole('region', { name: 'Set images' }).getByRole('button')).toHaveCount(3);
	await page.keyboard.press('ArrowDown');
	await expect(viewer.getByRole('heading', { name: '2.png' })).toBeVisible();
	await page.keyboard.press('e');
	await expect(viewer.getByRole('heading', { name: 'Hidden by safe mode' })).toBeVisible();

	await page.keyboard.press('Escape');
	await expect(viewer).toBeHidden();
	await expect(tiles).toHaveCount(1);
	await expect(tiles.first().getByLabel('Set of 3 images')).toHaveText('3');
});

test("dragging a selected set out of the grid carries every image in it, as it's made and after a reload (regression: only the set's first image was copied)", async ({ page, kura }) => {
	const folder = await kura.folder('dragged');
	await kura.image(folder, 'group/1.png', 'red');
	await kura.image(folder, 'group/2.png', 'green');
	await kura.image(folder, 'group/3.png', 'blue');
	await kura.image(folder, 'outside.png', 'purple');
	await addLibrary(page, folder, 4);
	await page.goto('/libraries/dragged?q=folder:group');
	const tiles = imageTiles(page);
	await expect(tiles).toHaveCount(3);
	const panel = page.getByRole('complementary', { name: 'Selected images' });
	await panel.getByRole('button', { name: 'Select all 3' }).click();
	await panel.getByRole('button', { name: 'Make a set' }).click();
	const set = tiles.filter({ has: page.getByLabel('Set of 3 images') });
	await expect(set).toHaveCount(1);
	await expect(panel.getByRole('heading', { name: '3 images selected' })).toBeVisible();

	expect(await dragOut(page, set)).toEqual({ files: ['1.png', '2.png', '3.png'], download: '' });

	await page.goto('/libraries/dragged');
	await expect(tiles).toHaveCount(2);
	const outside = tiles.filter({ has: page.getByRole('img', { name: 'outside.png' }) });
	await set.click({ modifiers: ['ControlOrMeta'] });
	expect(await dragOut(page, set)).toEqual({ files: ['1.png', '2.png', '3.png'], download: '' });
	await outside.click({ modifiers: ['ControlOrMeta'] });
	expect(await dragOut(page, outside)).toEqual({ files: ['outside.png', '1.png', '2.png', '3.png'], download: '' });
	await set.click({ modifiers: ['ControlOrMeta'] });
	const alone = await dragOut(page, outside);
	expect(alone.files).toEqual(['outside.png']);
	expect(alone.download).toMatch(/^application\/octet-stream:outside\.png:http/);
});

async function dragOut(page: Page, tile: Locator): Promise<{ files: string[]; download: string }> {
	const box = await tile.boundingBox();
	if (!box) throw new Error('The tile is not on the page.');
	const dragged = page.evaluate(
		() =>
			new Promise<{ urls: string; download: string }>((resolve) =>
				document.addEventListener(
					'dragstart',
					(event) =>
						resolve({ urls: event.dataTransfer?.getData('text/uri-list') ?? '', download: event.dataTransfer?.getData('DownloadURL') ?? '' }),
					{ once: true },
				),
			),
	);
	await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
	await page.mouse.down();
	await page.mouse.move(box.x + box.width / 2 + 40, box.y + box.height / 2 + 40, { steps: 5 });
	await page.mouse.up();
	const { urls, download } = await dragged;
	const addresses = urls.split('\r\n');
	for (const url of addresses) expect((await page.request.get(url)).ok()).toBe(true);
	return { files: addresses.map((url) => path.basename(new URL(url).pathname)), download };
}
