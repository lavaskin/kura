import { type Page } from '@playwright/test';
import { expect, test } from './fixtures';

async function addLibrary(page: Page, folder: string, images: number): Promise<string> {
	const added = await page.request.post('/api/libraries', { data: { path: folder } });
	expect(added.status()).toBe(201);
	const { id } = (await added.json()) as { id: string };
	await expect
		.poll(async () => {
			const library = (await (await page.request.get(`/api/libraries/${id}`)).json()) as { imageCount: number; indexing: unknown };
			return library.indexing === null ? library.imageCount : -1;
		})
		.toBe(images);
	return id;
}

async function imageIds(page: Page, libraryId: string): Promise<Record<string, number>> {
	const listed = (await (await page.request.get(`/api/libraries/${libraryId}/images`)).json()) as { images: { id: number; fileName: string }[] };
	return Object.fromEntries(listed.images.map((image) => [image.fileName, image.id]));
}

test('tagging an image in the viewer: a new tag in a category, one completed as typed, a rating from the keys, and undoing', async ({ page, kura }) => {
	const folder = await kura.folder('genshin');
	await kura.image(folder, 'hu-tao.png', 'maroon', '300x200');
	await kura.image(folder, 'raiden.png', 'purple', '200x200');
	await addLibrary(page, folder, 2);
	await page.goto('/libraries/genshin?sort=resolution');
	await page.getByRole('link', { name: 'hu-tao.png' }).click();
	const viewer = page.getByRole('dialog');
	const field = viewer.getByRole('combobox', { name: 'Add a tag' });
	await expect(viewer.getByRole('heading', { name: 'hu-tao.png' })).toBeVisible();

	await page.keyboard.press('t');
	await expect(field).toBeFocused();
	await page.keyboard.type('character:Hu Tao');
	await page.keyboard.press('Enter');
	await page.keyboard.type('long hair');
	await page.keyboard.press('Enter');

	await expect(viewer.getByRole('link', { name: 'hu_tao' })).toBeVisible();
	await expect(viewer.getByRole('link', { name: 'long_hair' })).toBeVisible();
	await expect(field).toHaveValue('');
	await page.keyboard.press('Escape');
	await expect(field).not.toBeFocused();
	await page.keyboard.press('4');
	await expect(viewer.getByRole('button', { name: 'Explicit', pressed: true })).toBeVisible();
	await page.keyboard.press('ControlOrMeta+z');
	await expect(viewer.getByRole('button', { name: 'Explicit', pressed: false })).toBeVisible();
	await viewer.getByRole('button', { name: 'Remove long_hair' }).click();
	await expect(viewer.getByRole('link', { name: 'long_hair' })).toHaveCount(0);
	await page.keyboard.press('ControlOrMeta+z');
	await expect(viewer.getByRole('link', { name: 'long_hair' })).toBeVisible();
	await page.keyboard.press('2');
	await expect(viewer.getByRole('button', { name: 'Sensitive', pressed: true })).toBeVisible();

	await page.reload();

	await expect(viewer.getByRole('link', { name: 'hu_tao' })).toBeVisible();
	await expect(viewer.getByRole('link', { name: 'long_hair' })).toBeVisible();
	await expect(viewer.getByRole('button', { name: 'Sensitive', pressed: true })).toBeVisible();
	await page.keyboard.press('ArrowRight');
	await expect(viewer.getByRole('heading', { name: 'raiden.png' })).toBeVisible();
	await page.keyboard.press('t');
	await page.keyboard.type('hu');
	await expect(page.getByRole('option', { name: /hu_tao/ })).toBeVisible();
	await page.keyboard.press('ArrowDown');
	await page.keyboard.press('Enter');
	await expect(viewer.getByRole('link', { name: 'hu_tao' })).toBeVisible();
	await expect(viewer.getByRole('listitem').filter({ hasText: 'hu_tao' })).toContainText('2');
	await page.keyboard.press('Backspace');
	await expect(viewer.getByRole('link', { name: 'hu_tao' })).toHaveCount(0);
});

test('on the tags page, an implication gives images the tag it implies, renaming onto another tag merges them, deleting takes a tag off its images, and a new tag goes in the category chosen', async ({ page, kura }) => {
	const folder = await kura.folder('teyvat');
	await kura.image(folder, 'first.png', 'maroon', '300x200');
	await kura.image(folder, 'second.png', 'olive', '200x200');
	const libraryId = await addLibrary(page, folder, 2);
	const images = await imageIds(page, libraryId);
	for (const [file, name] of [['first.png', 'character:hu_tao'], ['second.png', 'hutao']]) {
		expect((await page.request.post(`/api/libraries/${libraryId}/images/${images[file]}/tags`, { data: { name } })).status()).toBe(200);
	}
	await page.goto('/libraries/teyvat');

	await page.getByRole('link', { name: 'Tags' }).click();

	await expect(page).toHaveTitle('teyvat tags | kura');
	const tags = page.getByRole('main').getByRole('listitem');
	await expect(tags).toHaveCount(2);
	await page.getByRole('searchbox', { name: 'Search tags' }).fill('hut');
	await expect(tags).toHaveCount(1);
	await expect(tags.first()).toContainText('hutao');
	await page.getByRole('searchbox', { name: 'Search tags' }).fill('');
	await page.getByRole('link', { name: 'hu_tao' }).click();
	await expect(page).toHaveTitle('hu_tao | kura');
	await page.getByRole('combobox', { name: 'Add a parent' }).click();
	await page.keyboard.type('series:genshin_impact');
	await page.keyboard.press('Enter');
	await expect(page.getByRole('region', { name: 'Parents' }).getByRole('link', { name: 'genshin_impact' })).toBeVisible();
	await page.getByRole('combobox', { name: 'Add a child' }).click();
	await page.keyboard.type('genshin_impact');
	await page.keyboard.press('Enter');
	await expect(page.getByText('genshin_impact → hu_tao → genshin_impact would make a loop')).toBeVisible();

	await page.getByRole('region', { name: 'Images' }).getByRole('link', { name: 'first.png' }).click();

	const viewer = page.getByRole('dialog');
	await expect(viewer.getByRole('link', { name: 'genshin_impact' })).toBeVisible();
	await expect(viewer.getByText('Implied by hu_tao')).toBeVisible();
	await page.keyboard.press('Escape');
	await expect(page).toHaveTitle('hu_tao | kura');
	await page.getByRole('link', { name: 'Tags', exact: true }).click();
	await page.getByRole('link', { name: 'hutao' }).click();
	await page.getByLabel('Name').fill('hu_tao');
	await page.getByRole('button', { name: 'Save' }).click();
	const merging = page.getByRole('alertdialog');
	await expect(merging).toContainText('Merge hutao into hu_tao?');
	await merging.getByRole('button', { name: 'Merge' }).click();

	await expect(page).toHaveTitle('hu_tao | kura');
	await expect(page.getByRole('main')).toContainText('Character · 2 images');
	await expect(page.getByRole('region', { name: 'Aliases' })).toContainText('hutao');
	await page.getByRole('main').getByRole('button', { name: 'Delete' }).click();
	const deleting = page.getByRole('alertdialog');
	await expect(deleting).toContainText('It comes off its 2 images');
	await deleting.getByRole('button', { name: 'Delete' }).click();

	await expect(page).toHaveTitle('teyvat tags | kura');
	await expect(tags).toHaveCount(1);
	await expect(tags.first()).toContainText('genshin_impact');
	await expect(tags.first()).toContainText('0 images');
	await page.getByRole('button', { name: 'New tag' }).click();
	const adding = page.getByRole('dialog');
	await adding.getByLabel('Name').fill('Raiden Shogun');
	await adding.getByRole('button', { name: 'Character' }).click();
	await adding.getByRole('button', { name: 'Add tag' }).click();

	await expect(page).toHaveTitle('raiden_shogun | kura');
	await expect(page.getByRole('main')).toContainText('Character · 0 images');
});

test("a tag's unsaved changes stay while its aliases and implications change (regression: adding a parent before saving put the category back to general)", async ({ page, kura }) => {
	const folder = await kura.folder('archive');
	await kura.image(folder, 'asuna.png', 'navy');
	const libraryId = await addLibrary(page, folder, 1);
	const images = await imageIds(page, libraryId);
	const tagged = await page.request.post(`/api/libraries/${libraryId}/images/${images['asuna.png']}/tags`, { data: { name: 'asuna' } });
	const { tagId } = (await tagged.json()) as { tagId: number };
	await page.goto(`/libraries/archive/tags/${tagId}`);

	await page.getByLabel('Name').fill('ichinose_asuna');
	await page.getByRole('button', { name: 'Category General' }).click();
	await page.getByRole('menuitemradio', { name: 'Character' }).click();
	await page.getByRole('combobox', { name: 'Add a parent' }).click();
	await page.keyboard.type('series:blue_archive');
	await page.keyboard.press('Enter');
	await expect(page.getByRole('region', { name: 'Parents' }).getByRole('link', { name: 'blue_archive' })).toBeVisible();
	await page.getByRole('button', { name: 'Save' }).click();

	await expect(page).toHaveTitle('ichinose_asuna | kura');
	await expect(page.getByRole('main')).toContainText('Character · 1 image');
});
