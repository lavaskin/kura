import { existsSync } from 'node:fs';
import path from 'node:path';
import { addLibrary, expect, imageIds, imageTiles, test } from './fixtures';

test.use({ network: true });

test('another device on the network signs in with the password set on this PC, views the grid, a search and the viewer without changing anything, and is signed out when this PC signs every device out (regression: "Password set" showed again once a password that didn\'t match was typed over)', async ({ page, kura }) => {
	const folder = await kura.folder('teyvat');
	await kura.image(folder, 'hu-tao.png', 'red', '96x64');
	await kura.image(folder, 'raiden.png', 'purple', '64x96');
	const libraryId = await addLibrary(page, folder, 2);
	const images = await imageIds(page, libraryId);
	expect((await page.request.post(`/api/libraries/${libraryId}/images/${images['hu-tao.png']}/tags`, { data: { name: 'hu_tao' } })).status()).toBe(200);

	await page.goto('/');
	await page.getByRole('button', { name: 'Other devices' }).click();
	const settings = page.getByRole('dialog', { name: 'Other devices' });
	await expect(settings).toContainText(/Open http:\/\/[a-z0-9-]+\.local:\d+ on another device\./);
	await settings.getByLabel('Password', { exact: true }).fill('correct horse');
	await settings.getByLabel('Type it again').fill('correct horse');
	await settings.getByRole('button', { name: 'Set password' }).click();
	await expect(settings.getByRole('status')).toHaveText('Password set. Other devices sign in with it.');
	await settings.getByLabel('New password').fill('battery staple');
	await settings.getByRole('button', { name: 'Change password' }).click();
	await expect(settings.getByRole('alert')).toContainText("the two don't match");
	await settings.getByLabel('Type it again').fill('battery');
	await expect(settings.getByRole('alert')).toHaveCount(0);
	await expect(settings.getByRole('status')).toHaveCount(0);
	await settings.getByRole('button', { name: 'Close' }).first().click();

	await page.goto(`${kura.onTheNetwork}/libraries/${libraryId}`);
	await expect(page).toHaveURL(/\/sign-in\?then=/);
	const password = page.getByLabel('Password');
	await password.fill('wrong horse');
	await page.getByRole('button', { name: 'Sign in' }).click();
	await expect(page.getByText("That isn't kura's password.")).toBeVisible();
	await password.fill('correct horse');
	await page.getByRole('button', { name: 'Sign in' }).click();

	await expect(page).toHaveURL(`${kura.onTheNetwork}/libraries/${libraryId}`);
	const tiles = imageTiles(page);
	await expect(tiles).toHaveCount(2);
	for (const management of ['Add files', 'Tags', 'Settings', 'Triage', 'Buckets']) {
		await expect(page.getByRole('main').getByText(management, { exact: true })).toHaveCount(0);
	}

	await page.getByRole('combobox', { name: 'Search' }).fill('hu_tao');
	await page.keyboard.press('Enter');
	await expect(tiles).toHaveCount(1);
	await tiles.first().click();
	const viewer = page.getByRole('dialog');
	await expect(viewer.getByRole('heading', { name: 'hu-tao.png' })).toBeVisible();
	await expect(viewer.getByRole('link', { name: 'hu_tao' })).toBeVisible();
	await expect(viewer.getByRole('combobox', { name: 'Add a tag' })).toHaveCount(0);
	await expect(viewer.getByRole('button', { name: /^(Delete|Archive|Show in folder|Remove hu_tao)$/ })).toHaveCount(0);
	await page.keyboard.press('Delete');
	await page.keyboard.press('i');
	await expect(viewer.getByRole('complementary', { name: 'Tags and info' })).toHaveCount(0);
	await expect(page.getByRole('heading', { name: 'Delete hu-tao.png?' })).toHaveCount(0);
	expect(existsSync(path.join(folder, 'hu-tao.png'))).toBe(true);
	await page.keyboard.press('Escape');

	await page.goto(`${kura.onTheNetwork}/libraries/${libraryId}/settings`);
	await expect(page.getByRole('heading', { name: 'Open this on the PC kura runs on' })).toBeVisible();

	await page.goto('/');
	await page.getByRole('button', { name: 'Other devices' }).click();
	await settings.getByRole('button', { name: 'Sign out every device' }).click();
	await expect(settings.getByRole('status')).toHaveText('Every other device is signed out.');

	await page.goto(`${kura.onTheNetwork}/libraries/${libraryId}`);
	await expect(page).toHaveURL(/\/sign-in\?then=/);
});
