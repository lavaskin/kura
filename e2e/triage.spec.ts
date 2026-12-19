import { existsSync } from 'node:fs';
import path from 'node:path';
import { type Page } from '@playwright/test';
import { addLibrary, expect, test } from './fixtures';

async function expectTiles(page: Page, fileNames: string[]): Promise<void> {
	await expect(page.getByRole('main').getByRole('link').filter({ has: page.getByRole('img') })).toHaveCount(fileNames.length);
	for (const fileName of fileNames) await expect(page.getByRole('link', { name: new RegExp(`^${fileName}`) })).toBeVisible();
}

test('triaging an inbox from the keyboard: presets, a typed tag, a rating, copying the previous image, deleting and undoing it, and the results in the grid', async ({ page, kura }) => {
	const folder = await kura.folder('inbox');
	await kura.image(folder, 'a.png', 'red', '400x300');
	await kura.image(folder, 'b.png', 'blue', '300x200');
	await kura.image(folder, 'c.png', 'green', '200x200');
	await kura.image(folder, 'd.png', 'purple', '100x100');
	await addLibrary(page, folder, 4);
	await page.goto('/libraries/inbox?q=inbox%20order:resolution');
	await page.getByRole('link', { name: 'Triage' }).click();
	const triage = page.getByRole('dialog', { name: 'Triage' });
	await expect(triage.getByRole('img', { name: 'a.png' })).toBeVisible();
	await expect(triage.getByText('0 done, 4 left')).toBeVisible();

	await triage.getByRole('button', { name: 'Edit presets' }).click();
	const presets = page.getByRole('dialog', { name: 'Presets' });
	await presets.getByRole('combobox', { name: 'Tag on 1' }).click();
	await page.keyboard.type('character:hu_tao');
	await page.keyboard.press('Enter');
	await expect(presets.getByRole('combobox', { name: 'Tag on 2' })).toBeFocused();
	await page.keyboard.type('long_hair');
	await page.keyboard.press('Enter');
	await expect(presets.getByRole('button', { name: 'Take long_hair off 2' })).toBeVisible();
	await presets.getByRole('button', { name: 'Done' }).click();
	await expect(presets).toBeHidden();

	await page.keyboard.press('1');
	await expect(triage.getByRole('link', { name: 'hu_tao', exact: true })).toBeVisible();
	await expect(triage.getByRole('button', { name: /hu_tao/, pressed: true })).toBeVisible();
	await page.keyboard.press('t');
	await page.keyboard.type('red eyes');
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('link', { name: 'red_eyes', exact: true })).toBeVisible();
	await page.keyboard.press('Escape');
	await page.keyboard.press('Shift+Digit2');
	await expect(triage.getByRole('button', { name: 'Sensitive', pressed: true })).toBeVisible();
	await page.keyboard.press('Shift+Digit2');
	await expect(triage.getByRole('button', { name: 'Sensitive', pressed: false })).toBeVisible();
	await page.keyboard.press('Shift+Digit2');
	await expect(triage.getByRole('button', { name: 'Sensitive', pressed: true })).toBeVisible();
	await page.keyboard.press('Enter');

	await expect(triage.getByRole('img', { name: 'b.png' })).toBeVisible();
	await expect(triage.getByText('1 done, 3 left')).toBeVisible();
	await expect(triage.getByRole('button', { name: 'Add red_eyes' })).toBeEnabled();
	await page.keyboard.press('c');
	await expect(triage.getByRole('link', { name: 'hu_tao', exact: true })).toBeVisible();
	await expect(triage.getByRole('link', { name: 'red_eyes', exact: true })).toBeVisible();
	await expect(triage.getByRole('button', { name: 'Sensitive', pressed: true })).toBeVisible();
	await expect(triage.getByRole('button', { name: 'Add red_eyes' })).toBeDisabled();
	await page.keyboard.press('2');
	await expect(triage.getByRole('link', { name: 'long_hair', exact: true })).toBeVisible();
	await page.keyboard.press('Enter');

	await expect(triage.getByRole('img', { name: 'c.png' })).toBeVisible();
	await page.keyboard.press('Delete');
	await expect(triage.getByRole('img', { name: 'd.png' })).toBeVisible();
	await expect(triage.getByText('3 done, 1 left')).toBeVisible();
	expect(existsSync(path.join(folder, 'c.png'))).toBe(false);
	expect(existsSync(path.join(kura.trash, 'files', 'c.png'))).toBe(true);
	await page.keyboard.press('ControlOrMeta+z');

	await expect(triage.getByRole('img', { name: 'c.png' })).toBeVisible();
	await expect(triage.getByText('2 done, 2 left')).toBeVisible();
	expect(existsSync(path.join(folder, 'c.png'))).toBe(true);
	expect(existsSync(path.join(kura.trash, 'files', 'c.png'))).toBe(false);
	await page.keyboard.press('ArrowRight');
	await expect(triage.getByRole('img', { name: 'd.png' })).toBeVisible();
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('heading', { name: "That's the last image" })).toBeVisible();
	await triage.getByRole('button', { name: 'Start from the top' }).click();
	await expect(triage.getByRole('img', { name: 'c.png' })).toBeVisible();
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('heading', { name: 'All done' })).toBeVisible();
	await page.keyboard.press('Escape');

	await expect(page).toHaveURL(/\/libraries\/inbox\?q=inbox/);
	await page.goto('/libraries/inbox?q=hu_tao%20red_eyes%20rating:s%20archived%20order:resolution');
	await expectTiles(page, ['a.png', 'b.png']);
	await page.goto('/libraries/inbox?q=long_hair');
	await expectTiles(page, ['b.png']);
	await page.goto('/libraries/inbox?q=archived%20-*');
	await expectTiles(page, ['c.png', 'd.png']);
});
