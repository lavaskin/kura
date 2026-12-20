import { type Locator, type Page } from '@playwright/test';
import { addLibrary, expect, test } from './fixtures';

function imageTiles(page: Page): Locator {
	return page.getByRole('main').getByRole('link').filter({ has: page.getByRole('img') });
}

async function centre(tile: Locator): Promise<{ x: number; y: number }> {
	const box = await tile.boundingBox();
	if (!box) throw new Error('The tile is not on the page.');
	return { x: box.x + box.width / 2, y: box.y + box.height / 2 };
}

test('tagging many images from the grid: a box and a range selected, a tag added to some, completed and removed from all, then everything the search matches archived after asking, and undone, and everything a search matches given a tag that takes them out of it, and undone (regression: the panel opening on the first image selected moved the grid, so the next click landed on another image; regression: a change that took the images Select all chose out of its search left every tile marked selected while the panel said none were)', async ({ page, kura }) => {
	const folder = await kura.folder('many');
	await kura.images(folder, 'frame-%03d.png', 130);
	await addLibrary(page, folder, 130);
	await page.goto('/libraries/many?show=inbox');
	const tiles = imageTiles(page);
	await expect(tiles.first()).toBeVisible();
	const panel = page.getByRole('complementary', { name: 'Selected images' });
	const tag = (name: string) => panel.getByRole('listitem').filter({ has: page.getByRole('link', { name, exact: true }) });
	const nothingSelected = panel.getByRole('heading', { name: 'No images selected' });
	await expect(nothingSelected).toBeVisible();

	const from = await centre(tiles.nth(0));
	const to = await centre(tiles.nth(1));
	await page.mouse.move(from.x, from.y);
	await page.mouse.down();
	await page.mouse.move(to.x, to.y, { steps: 5 });
	await page.mouse.up();

	await expect(panel.getByRole('heading', { name: '2 images selected' })).toBeVisible();
	await expect(page).toHaveURL('/libraries/many?show=inbox');
	await panel.getByLabel('Add a tag to them all').fill('long hair');
	await page.keyboard.press('Enter');
	await expect(tag('long_hair')).toContainText('2/2');

	await panel.getByRole('button', { name: 'Clear the selection' }).click();
	await expect(nothingSelected).toBeVisible();
	const third = await tiles.nth(3).boundingBox();
	await tiles.nth(2).click({ modifiers: ['ControlOrMeta'] });
	await expect(panel.getByRole('heading', { name: '1 image selected' })).toBeVisible();
	expect(await tiles.nth(3).boundingBox()).toEqual(third);
	await tiles.nth(0).click({ modifiers: ['ControlOrMeta'] });
	await tiles.nth(1).click({ modifiers: ['ControlOrMeta'] });
	await tiles.nth(3).click({ modifiers: ['Shift'] });
	await expect(panel.getByRole('heading', { name: '4 images selected' })).toBeVisible();
	await expect(tag('long_hair')).toContainText('2/4');
	await tag('long_hair').getByRole('button', { name: 'Add long_hair to the rest' }).click();
	await expect(tag('long_hair')).toContainText('4/4');
	await expect.poll(async () => (await (await page.request.get('/api/libraries/many/images?q=long_hair')).json()).images.length).toBe(4);

	await tag('long_hair').getByRole('button', { name: 'Remove long_hair' }).click();
	await expect(tag('long_hair')).toHaveCount(0);
	await expect(panel.getByLabel('Add a tag to them all')).toBeFocused();
	await page.keyboard.press('ControlOrMeta+z');
	await expect(tag('long_hair')).toContainText('4/4');

	await page.keyboard.press('Escape');
	await expect(panel.getByLabel('Add a tag to them all')).not.toBeFocused();
	await page.keyboard.press('Escape');
	await expect(nothingSelected).toBeVisible();
	await page.keyboard.press('ControlOrMeta+a');
	await expect(panel.getByRole('heading', { name: '100 images selected' })).toBeVisible();
	await panel.getByRole('button', { name: 'Select all 130' }).click();
	await expect(panel.getByRole('heading', { name: '130 images selected' })).toBeVisible();
	await expect(tag('long_hair')).toContainText('4/130');
	await panel.getByRole('button', { name: 'Archive' }).click();
	const asking = page.getByRole('alertdialog');
	await expect(asking).toContainText('Archive 130 images?');
	await asking.getByRole('button', { name: 'Archive' }).click();

	await expect(page.getByRole('heading', { name: 'No images match' })).toBeVisible();
	await expect(nothingSelected).toBeVisible();
	await expect.poll(async () => (await (await page.request.get('/api/libraries/many/images?archived=true&limit=500')).json()).images.length).toBe(130);

	await page.keyboard.press('ControlOrMeta+z');

	await expect(tiles.first()).toBeVisible();
	await expect.poll(async () => (await (await page.request.get('/api/libraries/many/images?archived=false&limit=500')).json()).images.length).toBe(130);

	await page.goto('/libraries/many?q=-long_hair');
	await expect(tiles.first()).toBeVisible();
	await panel.getByRole('button', { name: 'Select all 126' }).click();
	await expect(panel.getByRole('heading', { name: '126 images selected' })).toBeVisible();
	await panel.getByLabel('Add a tag to them all').fill('long hair');
	await page.keyboard.press('Enter');
	await expect(asking).toContainText('Add long_hair to 126 images?');
	await asking.getByRole('button', { name: 'Add' }).click();

	await expect(page.getByRole('heading', { name: 'No images match' })).toBeVisible();
	await expect(nothingSelected).toBeVisible();

	await page.keyboard.press('ControlOrMeta+z');

	await expect(panel.getByRole('heading', { name: '126 images selected' })).toBeVisible();
	await expect(tiles.first()).toBeVisible();
});

test('Shift+click with every image selected and nothing to extend from keeps the image clicked, after Ctrl+A and after Select all (regression: Shift+click with no Ctrl+clicked image to start from took the image clicked off when every image was selected)', async ({ page, kura }) => {
	const folder = await kura.folder('many');
	await kura.images(folder, 'frame-%03d.png', 130);
	await addLibrary(page, folder, 130);
	await page.goto('/libraries/many');
	const tiles = imageTiles(page);
	await expect(tiles.first()).toBeVisible();
	const panel = page.getByRole('complementary', { name: 'Selected images' });
	const heading = (name: string) => panel.getByRole('heading', { name, exact: true });

	await page.keyboard.press('ControlOrMeta+a');
	await expect(heading('100 images selected')).toBeVisible();
	await tiles.nth(5).click({ modifiers: ['Shift'] });
	await page.evaluate(() => new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done))));
	await expect(heading('100 images selected')).toBeVisible();
	await expect(tiles.nth(5).getByText('Selected')).toBeAttached();

	await page.keyboard.press('Escape');
	await panel.getByRole('button', { name: 'Select all 130' }).click();
	await expect(heading('130 images selected')).toBeVisible();
	await tiles.nth(4).click({ modifiers: ['Shift'] });
	await expect(heading('100 images selected')).toBeVisible();
	await expect(tiles.nth(4).getByText('Selected')).toBeAttached();
	await tiles.nth(8).click({ modifiers: ['Shift'] });
	await expect(tiles.nth(8).getByText('Selected')).toBeAttached();
	await expect(heading('100 images selected')).toBeVisible();
});
