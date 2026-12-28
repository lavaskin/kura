import { type Locator, type Page } from '@playwright/test';
import { addLibrary, expect, imageTiles, test } from './fixtures';

async function centre(tile: Locator): Promise<{ x: number; y: number }> {
	const box = await tile.boundingBox();
	if (!box) throw new Error('The tile is not on the page.');
	return { x: box.x + box.width / 2, y: box.y + box.height / 2 };
}

async function rendered(page: Page): Promise<void> {
	await page.evaluate(() => new Promise((done) => requestAnimationFrame(() => requestAnimationFrame(done))));
}

test('tagging many images from the grid: a box and a range selected, a tag added to some, completed and removed from all, then everything the search matches archived after asking, and undone, and everything a search matches given a tag that takes them out of it, and undone, and a tag some also have implied taken off, asking about only those that lose it (regression: the panel opening on the first image selected moved the grid, so the next click landed on another image; regression: a change that took the images Select all chose out of its search left every tile marked selected while the panel said none were)', async ({ page, kura }) => {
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
	const field = panel.getByLabel('Add a tag to them all');
	await field.fill('long');
	await expect(page.getByRole('option', { name: /long_hair/ })).toBeVisible();
	await field.fill('');
	await tag('long_hair').getByRole('button', { name: 'Add long_hair to the rest' }).click();
	await expect(tag('long_hair')).toContainText('4/4');
	await field.fill('long');
	await expect(page.getByText('No tags match')).toBeVisible();
	await expect(page.getByRole('option', { name: /long_hair/ })).toHaveCount(0);
	await field.fill('long_hair');
	await expect(page.getByText('long_hair is on them all already.')).toBeVisible();
	await field.fill('');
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

	await expect(page.getByRole('heading', { name: 'The inbox is empty' })).toBeVisible();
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
	await expect(panel.getByText('All 0 selected')).toHaveCount(0);

	await page.keyboard.press('ControlOrMeta+z');

	await expect(panel.getByRole('heading', { name: '126 images selected' })).toBeVisible();
	await expect(tiles.first()).toBeVisible();

	const longHair = (await (await page.request.get('/api/libraries/many/tags/find?name=long_hair')).json()) as { id: number };
	expect((await page.request.post(`/api/libraries/many/tags/${longHair.id}/parents`, { data: { name: 'hair' } })).ok()).toBe(true);
	await page.goto('/libraries/many');
	await expect(tiles.first()).toBeVisible();
	await panel.getByRole('button', { name: 'Select all 130' }).click();
	await expect(tag('hair')).toContainText('4/130');
	await panel.getByLabel('Add a tag to them all').fill('hair');
	await page.keyboard.press('Enter');
	await asking.getByRole('button', { name: 'Add' }).click();
	await expect(tag('hair')).toContainText('130/130');
	await tag('hair').getByRole('button', { name: 'Remove hair' }).click();
	await expect(asking).toContainText('Remove hair from 126 images?');
	await expect(asking).toContainText('4 images');
	await asking.getByRole('button', { name: 'Remove' }).click();
	await expect(tag('hair')).toContainText('4/130');
	await expect(tag('hair').getByRole('img', { name: 'Implied by long_hair' })).toBeVisible();
});

test("choosing images and leaving the grid: a double-click on Select all, Esc in a big change's question, a new sort, dragging selected images out, and Ctrl+Z after going through triage (regression: the second click of a double-click on Select all landed on Archive, which moved up into its place, and archived every image without asking when there were 100 or fewer; regression: the grid's undo was forgotten once triage opened; regression: undoing a tag taken off left the images it put back out of the search on screen)", async ({ page, kura }) => {
	const folder = await kura.folder('many');
	await kura.images(folder, 'frame-%03d.png', 130);
	await addLibrary(page, folder, 130);
	await page.goto('/libraries/many?show=inbox');
	const tiles = imageTiles(page);
	await expect(tiles.first()).toBeVisible();
	const panel = page.getByRole('complementary', { name: 'Selected images' });
	const heading = (name: string) => panel.getByRole('heading', { name, exact: true });
	const inbox = async () => (await (await page.request.get('/api/libraries/many/images/count?archived=false')).json()).count;

	await tiles.nth(0).click({ modifiers: ['ControlOrMeta'] });
	await expect(heading('1 image selected')).toBeVisible();
	const selectAll = panel.getByRole('button', { name: 'Select all 130' });
	await expect(selectAll).toBeVisible();
	const spot = await selectAll.boundingBox();
	if (!spot) throw new Error('Select all is not on the page.');
	const doubleClick = async (): Promise<void> => {
		const summarised = page.waitForResponse((response) => response.url().includes('/images/selection'));
		await page.mouse.click(spot.x + 16, spot.y + spot.height / 2);
		await expect(heading('130 images selected')).toBeVisible();
		await summarised;
		await page.mouse.click(spot.x + 16, spot.y + spot.height / 2, { clickCount: 2 });
		await rendered(page);
	};
	await doubleClick();
	await expect(page.getByRole('alertdialog')).toHaveCount(0);
	await expect(heading('130 images selected')).toBeVisible();
	await panel.getByRole('button', { name: 'Clear the selection' }).click();
	await expect(heading('No images selected')).toBeVisible();
	await doubleClick();
	await expect(page.getByRole('alertdialog')).toHaveCount(0);
	await expect(heading('130 images selected')).toBeVisible();
	await expect(page).toHaveURL('/libraries/many?show=inbox');
	expect(await inbox()).toBe(130);

	const archive = panel.getByRole('button', { name: 'Archive', exact: true });
	await archive.focus();
	await page.keyboard.press('Enter');
	await expect(page.getByRole('alertdialog')).toContainText('Archive 130 images?');
	await page.keyboard.press('Escape');
	await expect(archive).toBeFocused();
	expect(await inbox()).toBe(130);

	await page.keyboard.press('Escape');
	await tiles.nth(0).click({ modifiers: ['ControlOrMeta'] });
	await tiles.nth(1).click({ modifiers: ['ControlOrMeta'] });
	await expect(heading('2 images selected')).toBeVisible();
	await page.evaluate(() => {
		document.addEventListener('dragstart', (event) => {
			document.body.dataset['dragged'] = event.dataTransfer?.getData('text/uri-list') ?? '';
		});
	});
	const from = await centre(tiles.nth(0));
	const to = await centre(tiles.nth(3));
	await page.mouse.move(from.x, from.y);
	await page.mouse.down();
	await page.mouse.move(to.x, to.y, { steps: 5 });
	await page.mouse.up();
	const dragged = ((await page.locator('body').getAttribute('data-dragged')) ?? '').split('\r\n');
	expect(dragged).toHaveLength(2);
	for (const url of dragged) {
		expect(url).toMatch(/\/api\/libraries\/many\/originals\/[0-9a-f]{64}\/frame-\d{3}\.png$/);
		expect((await page.request.get(url)).headers()['content-type']).toBe('image/png');
	}
	await expect(heading('2 images selected')).toBeVisible();
	const unselected = await centre(tiles.nth(5));
	const further = await centre(tiles.nth(6));
	await page.mouse.move(unselected.x, unselected.y);
	await page.mouse.down();
	await page.mouse.move(further.x, further.y, { steps: 5 });
	await page.mouse.up();
	await expect(tiles.nth(0).getByText('Selected')).toHaveCount(0);
	await expect(heading('2 images selected')).toBeVisible();
	await expect(tiles.nth(5).getByText('Selected')).toBeAttached();

	const sorted = page.waitForResponse((response) => response.url().includes('sort=oldest'));
	await page.getByRole('button', { name: 'Newest added' }).click();
	await page.getByRole('menuitemradio', { name: 'Oldest added' }).click();
	await sorted;
	await expect(tiles.first()).toBeVisible();
	await expect(heading('2 images selected')).toBeVisible();

	expect((await page.request.post('/api/libraries/many/tags', { data: { name: 'kept' } })).ok()).toBe(true);
	await panel.getByLabel('Add a tag to them all').fill('kept');
	await page.keyboard.press('Enter');
	await expect(panel.getByRole('listitem').filter({ has: page.getByRole('link', { name: 'kept', exact: true }) })).toContainText('2/2');
	await page.locator('#library-search').fill('kept');
	await page.keyboard.press('Enter');
	await expect(page).toHaveURL(/q=kept/);
	await expect(tiles).toHaveCount(2);
	await page.getByRole('link', { name: 'Triage' }).click();
	await expect(page).toHaveURL(/\/triage/);
	await page.keyboard.press('Escape');
	await expect(page).toHaveURL(/\/libraries\/many\?.*q=kept/);
	await expect(tiles).toHaveCount(2);

	await page.keyboard.press('ControlOrMeta+z');

	await expect(page.getByRole('heading', { name: 'No images match' })).toBeVisible();
	await expect.poll(async () => (await (await page.request.get('/api/libraries/many/images?q=kept')).json()).images.length).toBe(0);
});

test('undoing a tag added to the images selected deletes it when adding it made it, even while the grid is searching for it, and keeps one that was there already', async ({ page, kura }) => {
	const folder = await kura.folder('undoing');
	await kura.images(folder, 'frame-%03d.png', 2);
	const libraryId = await addLibrary(page, folder, 2);
	expect((await page.request.post(`/api/libraries/${libraryId}/tags`, { data: { name: 'long_hair' } })).ok()).toBe(true);
	await page.goto(`/libraries/${libraryId}`);
	const panel = page.getByRole('complementary', { name: 'Selected images' });
	const tag = (name: string) => panel.getByRole('link', { name, exact: true });
	const field = panel.getByLabel('Add a tag to them all');
	await expect(imageTiles(page)).toHaveCount(2);
	await page.keyboard.press('ControlOrMeta+a');
	await expect(panel.getByRole('heading', { name: '2 images selected' })).toBeVisible();

	await field.fill('long_hair');
	await page.keyboard.press('Enter');
	await expect(tag('long_hair')).toBeVisible();
	await field.fill('long_h');
	await page.keyboard.press('Enter');
	await expect(tag('long_h')).toBeVisible();
	await page.keyboard.press('ControlOrMeta+z');
	await expect(tag('long_h')).toHaveCount(0);
	await page.keyboard.press('ControlOrMeta+z');
	await expect(tag('long_hair')).toHaveCount(0);

	await field.fill('smil');
	await page.keyboard.press('Enter');
	await expect(tag('smil')).toBeVisible();
	await page.locator('#library-search').fill('smil');
	await page.keyboard.press('Enter');
	await expect(page).toHaveURL(/q=smil/);
	await expect(imageTiles(page)).toHaveCount(2);
	await page.keyboard.press('Escape');
	await page.keyboard.press('ControlOrMeta+z');
	await expect(page.getByRole('heading', { name: "Couldn't search" })).toBeVisible();
	await page.getByRole('link', { name: 'Clear the search' }).click();
	await expect(imageTiles(page)).toHaveCount(2);

	await page.goto(`/libraries/${libraryId}/tags`);
	await expect(page.getByRole('link', { name: 'long_hair', exact: true })).toBeVisible();
	await expect(page.getByRole('link', { name: 'long_h', exact: true })).toHaveCount(0);
	await expect(page.getByRole('link', { name: 'smil', exact: true })).toHaveCount(0);
});

test('letting go of the mouse just outside the grid before a box has started leaves no box to draw (regression: moving back over the grid drew one with no button held)', async ({ page, kura }) => {
	const folder = await kura.folder('few');
	await kura.images(folder, 'frame-%03d.png', 3);
	await addLibrary(page, folder, 3);
	await page.goto('/libraries/few');
	const tiles = imageTiles(page);
	await expect(tiles).toHaveCount(3);
	const nothingSelected = page.getByRole('heading', { name: 'No images selected' });
	const first = await tiles.nth(0).boundingBox();
	if (!first) throw new Error('The tile is not on the page.');
	const inside = await centre(tiles.nth(1));

	await page.mouse.move(first.x + 1, first.y + 40);
	await page.mouse.down();
	await page.mouse.move(first.x - 3, first.y + 40);
	await page.mouse.up();
	await page.mouse.move(inside.x, inside.y, { steps: 5 });
	await rendered(page);
	await expect(nothingSelected).toBeVisible();

	await page.mouse.move(first.x + 1, first.y + 40);
	await page.mouse.down();
	await page.mouse.move(inside.x, inside.y, { steps: 5 });
	await page.mouse.move(first.x - 10, first.y + 40);
	await page.mouse.move(inside.x, inside.y, { steps: 5 });
	await expect(page.getByRole('heading', { name: '2 images selected' })).toBeVisible();
	await page.mouse.up();
	await expect(page.getByRole('heading', { name: '2 images selected' })).toBeVisible();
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
	await rendered(page);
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

test('archiving some of the inbox counts the rest again for Select all, and undoing an archive under a search for the inbox puts the images back (regression: Select all kept offering the count from before the archive; regression: the undone images stayed out of the grid until it was reloaded)', async ({ page, kura }) => {
	const folder = await kura.folder('many');
	await kura.images(folder, 'frame-%03d.png', 130);
	await addLibrary(page, folder, 130);
	await page.goto('/libraries/many?show=inbox');
	const tiles = imageTiles(page);
	const panel = page.getByRole('complementary', { name: 'Selected images' });
	const selectAll = (count: number) => panel.getByRole('button', { name: `Select all ${count}` });
	const headerCount = (count: number) => page.getByRole('main').getByText(`${count} images`, { exact: true });
	await expect(selectAll(130)).toBeVisible();
	await expect(headerCount(130)).toBeVisible();

	await tiles.nth(0).click({ modifiers: ['ControlOrMeta'] });
	await tiles.nth(1).click({ modifiers: ['ControlOrMeta'] });
	await panel.getByRole('button', { name: 'Archive', exact: true }).click();
	await expect(selectAll(128)).toBeVisible();
	await expect(headerCount(128)).toBeVisible();

	await page.locator('#library-search').fill('inbox');
	await page.keyboard.press('Enter');
	await expect(page).toHaveURL(/q=inbox/);
	await page.getByRole('button', { name: 'All', exact: true }).click();
	await expect(page).toHaveURL('/libraries/many?q=inbox');
	await expect(selectAll(128)).toBeVisible();

	await page.keyboard.press('ControlOrMeta+z');

	await expect(selectAll(130)).toBeVisible();
	await expect(tiles.first()).toHaveAccessibleName(/^frame-/);
	const { images } = (await (await page.request.get('/api/libraries/many/images')).json()) as { images: { fileName: string }[] };
	for (const { fileName } of images.slice(0, 2)) await expect(page.getByRole('link', { name: fileName })).toBeVisible();
});
