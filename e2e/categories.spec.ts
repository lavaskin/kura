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

test("a library's categories changed to make, model and general, an image tagged make:toyota shown in make's group and colour, a category deleted with its tags moved, and ratings turned off taking the viewer's rating and top bar's safe mode switch away", async ({ page, kura }) => {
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
	const safeMode = page.getByRole('banner').getByRole('switch', { name: 'Safe mode' });
	await expect(safeMode).toBeVisible();
	await safeMode.click();
	await expect(safeMode).toBeChecked();
	const ratings = page.getByRole('switch', { name: 'Ratings' });
	await expect(ratings).toBeChecked();
	const saved = page.waitForResponse((response) => response.request().method() === 'PATCH' && response.url().endsWith(`/api/libraries/${libraryId}`));
	await ratings.click();
	expect((await saved).ok()).toBe(true);
	await expect(ratings).not.toBeChecked();
	await expect(safeMode).toHaveCount(0);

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

	await page.goto('/libraries/cars');
	await expect(safeMode).toHaveCount(0);

	await page.goto('/');
	await expect(safeMode).toBeVisible();
	await expect(safeMode).toBeChecked();

	await page.goto('/libraries/cars/settings');
	await expect(safeMode).toHaveCount(0);
	const restored = page.waitForResponse((response) => response.request().method() === 'PATCH' && response.url().endsWith(`/api/libraries/${libraryId}`));
	await ratings.click();
	expect((await restored).ok()).toBe(true);
	await expect(safeMode).toBeVisible();
	await expect(safeMode).toBeChecked();
});

test('removing category prefixes and deleting categories with the keyboard moves focus to the next control or the add input (regression: focus fell to the page)', async ({ page, kura }) => {
	const folder = await kura.folder('cars');
	await kura.image(folder, 'gr86.png', 'red');
	const libraryId = await addLibrary(page, folder, 1);
	const listed = await page.request.get(`/api/libraries/${libraryId}/categories`);
	const artist = ((await listed.json()) as { id: number; name: string }[]).find((category) => category.name === 'artist')!;
	for (const name of ['art', 'draw']) {
		expect((await page.request.post(`/api/libraries/${libraryId}/categories/${artist.id}/prefixes`, { data: { name } })).status()).toBe(200);
	}
	await page.goto('/libraries/cars/settings');
	const categories = page.getByRole('region', { name: 'Categories' });
	const alert = page.getByRole('alertdialog');

	await categories.getByRole('button', { name: 'Remove the prefix art' }).focus();
	await page.keyboard.press('Enter');
	await expect(categories.getByRole('button', { name: 'Remove the prefix draw' })).toBeFocused();
	await page.keyboard.press('Enter');
	await expect(categories.getByRole('textbox', { name: 'Add a prefix to Artist' })).toBeFocused();

	const confirmDelete = async (name: string): Promise<void> => {
		await categories.getByRole('button', { name }).focus();
		await page.keyboard.press('Enter');
		await alert.getByRole('button', { name: 'Delete' }).focus();
		await page.keyboard.press('Enter');
		await expect(alert).toBeHidden();
	};
	await confirmDelete('Delete Artist');
	await expect(categories.getByRole('button', { name: 'Delete Series' })).toBeFocused();

	await confirmDelete('Delete Meta');
	await expect(categories.getByRole('button', { name: 'Delete Character' })).toBeFocused();

	await confirmDelete('Delete Character');
	await expect(categories.getByRole('button', { name: 'Delete Series' })).toBeFocused();

	await confirmDelete('Delete Series');
	await expect(categories.getByRole('textbox', { name: 'New category' })).toBeFocused();
});

test("a category's colour that can't be saved goes back to the one it had, and choosing it again saves it (regression: it stayed pressed, so it couldn't be chosen again)", async ({ page, kura }) => {
	const folder = await kura.folder('cars');
	await kura.image(folder, 'gr86.png', 'red');
	await addLibrary(page, folder, 1);
	await page.goto('/libraries/cars/settings');
	const categories = page.getByRole('region', { name: 'Categories' });
	const colours = categories.getByRole('group', { name: 'Colour of Artist' });
	await page.route(
		(url) => /\/categories\/\d+$/.test(url.pathname),
		(route) => route.fulfill({ status: 500, json: { error: 'Something went wrong.' } }),
		{ times: 1 },
	);

	await colours.getByRole('button', { name: 'Teal' }).click();

	await expect(categories).toContainText('Something went wrong.');
	await expect(colours.getByRole('button', { name: 'Orange', pressed: true })).toBeVisible();
	await expect(colours.getByRole('button', { name: 'Teal', pressed: false })).toBeVisible();

	const saved = page.waitForResponse((response) => response.request().method() === 'PATCH' && response.ok());
	await colours.getByRole('button', { name: 'Teal' }).click();
	await saved;

	await expect(colours.getByRole('button', { name: 'Teal', pressed: true })).toBeVisible();
	await expect(categories).not.toContainText('Something went wrong.');
	await page.reload();
	await expect(colours.getByRole('button', { name: 'Teal', pressed: true })).toBeVisible();
});
