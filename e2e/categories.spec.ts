import { type Page } from '@playwright/test';
import { addLibrary, expect, imageIds, test } from './fixtures';

function colourOf(page: Page, token: string): Promise<string> {
	return page.evaluate((token) => {
		const probe = document.createElement('span');
		probe.style.color = `var(${token})`;
		document.body.append(probe);
		const colour = getComputedStyle(probe).color;
		probe.remove();
		return colour;
	}, token);
}

test("a library's categories changed to make, model and general, an image tagged make:toyota shown in make's group and colour, a category deleted with its tags moved, and ratings turned off taking the viewer's rating away", async ({ page, kura }) => {
	const folder = await kura.folder('cars');
	await kura.image(folder, 'gr86.png', 'red', '300x200');
	const libraryId = await addLibrary(page, folder, 1);
	const image = (await imageIds(page, libraryId))['gr86.png'];
	expect((await page.request.post(`/api/libraries/${libraryId}/images/${image}/tags`, { data: { name: 'meta:photo' } })).status()).toBe(200);
	await page.goto('/libraries/cars/settings');
	const categories = page.getByRole('region', { name: 'Categories' });

	await categories.getByRole('textbox', { name: 'Name of Artist' }).fill('Make');
	await page.keyboard.press('Enter');
	await categories.getByRole('group', { name: 'Colour of Make' }).getByRole('button', { name: 'Teal' }).click();
	await categories.getByRole('textbox', { name: 'Name of Series' }).fill('model');
	await page.keyboard.press('Enter');
	await categories.getByRole('button', { name: 'Delete Character' }).click();
	const deleting = page.getByRole('alertdialog');
	await expect(deleting).toContainText('It has no tags');
	await deleting.getByRole('button', { name: 'Delete' }).click();
	await categories.getByRole('button', { name: 'Delete Meta' }).click();
	await expect(deleting).toContainText('Its tag moves to the category chosen here');
	await expect(deleting.getByRole('button', { name: 'Move its tags to General' })).toBeVisible();
	await deleting.getByRole('button', { name: 'Delete' }).click();

	const names = categories.getByRole('textbox', { name: /^Name of / });
	await expect(names).toHaveCount(3);
	await expect(names.nth(0)).toHaveValue('Make');
	await expect(names.nth(1)).toHaveValue('Model');
	await expect(names.nth(2)).toHaveValue('General');
	await expect(categories.getByRole('group', { name: 'Colour of Make' }).getByRole('button', { name: 'Teal', pressed: true })).toBeVisible();
	const ratings = page.getByRole('switch', { name: 'Ratings' });
	await expect(ratings).toBeChecked();
	const saved = page.waitForResponse((response) => response.request().method() === 'PATCH' && response.url().endsWith(`/api/libraries/${libraryId}`));
	await ratings.click();
	expect((await saved).ok()).toBe(true);
	await expect(ratings).not.toBeChecked();

	await page.goto(`/libraries/cars/images/${image}`);
	const viewer = page.getByRole('dialog');
	await expect(viewer.getByRole('heading', { name: 'gr86.png' })).toBeVisible();
	await page.keyboard.press('t');
	await page.keyboard.type('make:toyota');
	await page.keyboard.press('Enter');

	const toyota = viewer.getByRole('list', { name: 'Make' }).getByRole('link', { name: 'toyota', exact: true });
	await expect(toyota).toBeVisible();
	await expect(toyota).toHaveCSS('color', await colourOf(page, '--tag-teal'));
	await expect(viewer.getByRole('list', { name: 'General' }).getByRole('link', { name: 'photo', exact: true })).toBeVisible();
	await expect(viewer.getByRole('button', { name: 'Explicit' })).toHaveCount(0);
});
