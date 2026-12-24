import { type Locator, type Page } from '@playwright/test';
import { addLibrary, expect, imageIds, test } from './fixtures';

function imageTiles(page: Page): Locator {
	return page.getByRole('main').getByRole('link').filter({ has: page.getByRole('img') });
}

test('searching with suggestions, excluding a tag, stepping through the results, a tag in the viewer searching for it in the same sort, Back, safe mode hiding unrated and explicit images, a term kura refuses and a recent search', async ({ page, kura }) => {
	const folder = await kura.folder('teyvat');
	await kura.image(folder, 'hu-tao.png', 'maroon', '400x200');
	await kura.image(folder, 'hu-tao-swimsuit.png', 'red', '300x200');
	await kura.image(folder, 'raiden.png', 'purple', '200x200');
	await kura.image(folder, 'raiden-lewd.png', 'navy', '100x100');
	const libraryId = await addLibrary(page, folder, 4);
	const images = await imageIds(page, libraryId);
	const tagged: [string, string][] = [
		['hu-tao.png', 'character:hu_tao'],
		['hu-tao-swimsuit.png', 'hu_tao'],
		['hu-tao-swimsuit.png', 'swimsuit'],
		['raiden.png', 'character:raiden_shogun'],
		['raiden-lewd.png', 'raiden_shogun'],
	];
	const tagIds: Record<string, number> = {};
	for (const [file, name] of tagged) {
		const response = await page.request.post(`/api/libraries/${libraryId}/images/${images[file]}/tags`, { data: { name } });
		tagIds[name.replace('character:', '')] = ((await response.json()) as { tagId: number }).tagId;
	}
	for (const character of ['hu_tao', 'raiden_shogun']) {
		const implied = await page.request.post(`/api/libraries/${libraryId}/tags/${tagIds[character]}/parents`, { data: { name: 'series:genshin_impact' } });
		expect(implied.status()).toBe(204);
	}
	const rated = await page.request.patch(`/api/libraries/${libraryId}/images`, { data: { ids: [images['raiden-lewd.png']], rating: 'explicit' } });
	expect(rated.status()).toBe(200);
	const general = await page.request.patch(`/api/libraries/${libraryId}/images`, { data: { ids: [images['hu-tao.png'], images['raiden.png']], rating: 'general' } });
	expect(general.status()).toBe(200);
	await page.goto('/libraries/teyvat?sort=resolution');
	const tiles = imageTiles(page);
	const search = page.getByRole('combobox', { name: 'Search' });
	await expect(tiles).toHaveCount(4);
	await page.getByRole('switch', { name: 'Safe mode' }).click();
	await expect(tiles).toHaveCount(2);
	await expect(page.getByRole('link', { name: /^hu-tao-swimsuit\.png/ })).toBeHidden();
	await expect(page.getByRole('link', { name: /^raiden-lewd\.png/ })).toBeHidden();

	await search.click();
	await page.keyboard.type('genshin');
	await expect(page.getByRole('option', { name: /genshin_impact/ })).toBeVisible();
	await page.keyboard.press('ArrowDown');
	await page.keyboard.press('Enter');
	await expect(search).toHaveValue('genshin_impact ');
	await page.keyboard.type('-swim');
	await expect(page.getByRole('option', { name: /swimsuit/ })).toBeVisible();
	await page.keyboard.press('ArrowDown');
	await page.keyboard.press('Enter');
	await page.keyboard.press('Enter');

	await expect(page).toHaveURL(/\/libraries\/teyvat\?.*q=genshin_impact%20-swimsuit/);
	await expect(tiles).toHaveCount(2);
	await expect(tiles.first()).toHaveAccessibleName(/^hu-tao\.png/);
	await tiles.first().click();
	const viewer = page.getByRole('dialog');
	await expect(viewer.getByRole('heading', { name: 'hu-tao.png' })).toBeVisible();
	await page.keyboard.press('ArrowRight');
	await expect(viewer.getByRole('heading', { name: 'raiden.png' })).toBeVisible();
	await page.keyboard.press('ArrowRight');
	await expect(viewer.getByRole('heading', { name: 'raiden.png' })).toBeVisible();

	await viewer.getByRole('link', { name: 'raiden_shogun', exact: true }).click();

	await expect(viewer).toHaveCount(0);
	await expect(search).toHaveValue('raiden_shogun');
	await expect(page).toHaveURL(/[?&]sort=resolution(&|$)/);
	await expect(tiles).toHaveCount(1);
	await page.getByRole('switch', { name: 'Safe mode' }).click();
	await expect(tiles).toHaveCount(2);
	await page.reload();
	await expect(tiles).toHaveCount(2);

	await page.goBack();
	await expect(viewer.getByRole('heading', { name: 'raiden.png' })).toBeVisible();
	await page.keyboard.press('Escape');
	await expect(search).toHaveValue('genshin_impact -swimsuit');
	await expect(tiles).toHaveCount(3);

	await search.fill('genshin_impact rating:x');
	await page.keyboard.press('Enter');

	await expect(page.getByText("Couldn't search: rating:x isn't a rating.")).toBeVisible();
	await expect(page.getByRole('heading', { name: "Couldn't search" })).toBeVisible();
	await search.fill('');
	await page.getByRole('option', { name: 'raiden_shogun' }).click();
	await expect(page).toHaveURL(/q=raiden_shogun/);
	await expect(search).toHaveValue('raiden_shogun');
	await expect(tiles).toHaveCount(2);
});
