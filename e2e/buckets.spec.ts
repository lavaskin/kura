import { type Page } from '@playwright/test';
import { addLibrary, expect, test } from './fixtures';

async function expectTiles(page: Page, fileNames: string[]): Promise<void> {
	await expect(page.getByRole('main').getByRole('link').filter({ has: page.getByRole('img') })).toHaveCount(fileNames.length);
	for (const fileName of fileNames) await expect(page.getByRole('link', { name: new RegExp(`^${fileName}`) })).toBeVisible();
}

test("sorting an inbox into buckets: choosing them from the grid, one image in two and rated, skipping, undoing, one left in the inbox with archiving off, skipping the last to the end, and the tags in the grid (regression: holding a bucket's key sorted every image after it, and Shift+Tab left the screen for the top bar behind it)", async ({ page, kura }) => {
	const folder = await kura.folder('tosort');
	await kura.image(folder, 'a.png', 'red', '500x400');
	await kura.image(folder, 'b.png', 'blue', '400x300');
	await kura.image(folder, 'c.png', 'green', '300x200');
	await kura.image(folder, 'd.png', 'purple', '200x200');
	await kura.image(folder, 'e.png', 'yellow', '100x100');
	await addLibrary(page, folder, 5);
	await page.goto('/libraries/tosort?q=inbox%20order:resolution');

	await page.getByRole('button', { name: 'Buckets' }).click();
	const choosing = page.getByRole('dialog', { name: 'Choose the buckets' });
	await expect(choosing.getByRole('button', { name: 'Start' })).toBeDisabled();
	await expect(choosing.getByRole('combobox', { name: 'Tag on 1' })).toBeFocused();
	for (const [tag, next] of [['character:hu_tao', 2], ['raiden_shogun', 3], ['yae_miko', 4]] as const) {
		await page.keyboard.type(tag);
		await page.keyboard.press('Enter');
		await expect(choosing.getByRole('combobox', { name: `Tag on ${next}` })).toBeFocused();
	}
	await choosing.getByRole('button', { name: 'Take raiden_shogun off 2' }).click();
	await expect(choosing.getByRole('button', { name: 'Take yae_miko off 2' })).toBeVisible();
	await expect(choosing.getByRole('combobox', { name: 'Tag on 3' })).toBeFocused();
	await page.keyboard.type('raiden_shogun');
	await page.keyboard.press('Enter');
	await expect(choosing.getByRole('button', { name: 'Take raiden_shogun off 3' })).toBeVisible();
	await choosing.getByRole('button', { name: 'Start' }).click();

	const sorting = page.getByRole('dialog', { name: 'Buckets' });
	const bucket = (name: string) => sorting.getByRole('button', { name, exact: true });
	await expect(choosing).toBeHidden();
	await expect(sorting.getByRole('img', { name: 'a.png' })).toBeVisible();
	await expect(sorting.getByText('0 done, 5 left')).toBeVisible();
	await expect(bucket('1 hu_tao 0')).toBeVisible();

	await page.keyboard.down('Digit1');
	await expect(sorting.getByRole('img', { name: 'b.png' })).toBeVisible();
	await page.keyboard.down('Digit1');
	await page.keyboard.up('Digit1');
	await expect(sorting.getByText('1 done, 4 left')).toBeVisible();
	await expect(bucket('1 hu_tao 1')).toBeVisible();

	await page.keyboard.press('Shift+Digit1');
	await expect(sorting.getByRole('link', { name: 'hu_tao', exact: true })).toBeVisible();
	await expect(sorting.getByRole('img', { name: 'b.png' })).toBeVisible();
	await expect(bucket('1 hu_tao 2')).toBeVisible();
	await expect(sorting.getByText('2 done, 4 left')).toBeVisible();
	await page.keyboard.press('s');
	await expect(sorting.getByRole('button', { name: 'Sensitive', pressed: true })).toBeVisible();
	await page.keyboard.press('3');
	await expect(sorting.getByRole('img', { name: 'c.png' })).toBeVisible();
	await expect(sorting.getByText('2 done, 3 left')).toBeVisible();
	await expect(bucket('3 raiden_shogun 1')).toBeVisible();

	await page.keyboard.press(' ');
	await expect(sorting.getByRole('img', { name: 'd.png' })).toBeVisible();
	await expect(sorting.getByText('2 done, 2 left')).toBeVisible();
	await page.keyboard.press('2');
	await expect(sorting.getByRole('img', { name: 'e.png' })).toBeVisible();
	await expect(bucket('2 yae_miko 1')).toBeVisible();
	await page.keyboard.press('ControlOrMeta+z');
	await expect(sorting.getByRole('img', { name: 'd.png' })).toBeVisible();
	await expect(sorting.getByText('2 done, 2 left')).toBeVisible();
	await expect(bucket('2 yae_miko 0')).toBeVisible();
	await expect(sorting.getByRole('link', { name: 'yae_miko', exact: true })).toBeHidden();

	await sorting.getByRole('switch', { name: 'Archive what goes in a bucket' }).click();
	await expect(sorting.getByRole('switch', { name: 'Archive what goes in a bucket' })).not.toBeChecked();
	await page.keyboard.press('2');
	await expect(sorting.getByRole('img', { name: 'e.png' })).toBeVisible();
	await expect(sorting.getByText('3 done, 1 left')).toBeVisible();
	await page.keyboard.press('ArrowLeft');
	await expect(sorting.getByRole('img', { name: 'd.png' })).toBeVisible();
	await expect(sorting.getByRole('link', { name: 'yae_miko', exact: true })).toBeVisible();
	await page.keyboard.press('ArrowRight');
	await expect(sorting.getByRole('img', { name: 'e.png' })).toBeVisible();
	await page.keyboard.press(' ');
	await expect(sorting.getByText("That's the last image")).toBeVisible();
	await page.keyboard.press('Shift+Tab');
	await expect(sorting.getByRole('button', { name: 'Edit buckets' })).toBeFocused();
	await page.keyboard.press('Escape');

	await expect(page).toHaveURL(/\/libraries\/tosort\?q=inbox/);
	await page.goto('/libraries/tosort?q=hu_tao%20archived');
	await expectTiles(page, ['a.png', 'b.png']);
	await page.goto('/libraries/tosort?q=raiden_shogun%20archived%20rating:s');
	await expectTiles(page, ['b.png']);
	await page.goto('/libraries/tosort?q=yae_miko%20inbox');
	await expectTiles(page, ['d.png']);
	await page.goto('/libraries/tosort?q=inbox%20-*');
	await expectTiles(page, ['c.png', 'e.png']);

	await page.getByRole('button', { name: 'Buckets' }).click();
	await expect(choosing.getByRole('button', { name: 'Take hu_tao off 1' })).toBeVisible();
	await expect(choosing.getByRole('button', { name: 'Take yae_miko off 2' })).toBeVisible();
	await expect(choosing.getByRole('button', { name: 'Take raiden_shogun off 3' })).toBeVisible();
	await page.keyboard.press('Escape');
	await expect(choosing).toBeHidden();
	await expect(page).toHaveURL(/\/libraries\/tosort\?q=inbox%20-/);
});

test('adding the 9th bucket with the keyboard moves focus to its remove button (regression: removing the tag field when full dropped focus to the page)', async ({ page, kura }) => {
	const folder = await kura.folder('full');
	await kura.image(folder, 'a.png', 'red');
	const libraryId = await addLibrary(page, folder, 1);
	for (let i = 1; i <= 8; i++) {
		expect((await page.request.post(`/api/libraries/${libraryId}/buckets`, { data: { name: `tag_${i}` } })).status()).toBe(200);
	}
	await page.goto('/libraries/full');

	await page.getByRole('button', { name: 'Buckets' }).click();
	const choosing = page.getByRole('dialog', { name: 'Choose the buckets' });
	await expect(choosing.getByRole('combobox', { name: 'Tag on 9' })).toBeFocused();
	await page.keyboard.type('tag_9');
	await page.keyboard.press('Enter');

	await expect(choosing.getByRole('button', { name: 'Take tag_9 off 9' })).toBeFocused();
});
