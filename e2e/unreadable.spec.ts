import { existsSync } from 'node:fs';
import { chmod, readFile, writeFile } from 'node:fs/promises';
import path from 'node:path';
import { addLibrary, expect, test } from './fixtures';

test('unreadable files are listed with why, ignored until shown again, and deleted to the trash, going back to the grid or the settings, whichever they were opened from', async ({ page, kura }) => {
	const folder = await kura.folder('downloads');
	await kura.image(folder, 'fine.png', 'teal');
	const cutOff = await kura.image(folder, 'cut-off.png', 'red', '256x256');
	const whole = await readFile(cutOff);
	await writeFile(cutOff, whole.subarray(0, whole.length / 2));
	await writeFile(path.join(folder, 'empty.png'), '');
	await addLibrary(page, folder, 1);
	await page.goto('/libraries/downloads');
	const main = page.getByRole('main');
	const unreadable = main.getByRole('link', { name: /^Unreadable files/ });
	const back = main.getByRole('link', { name: 'downloads', exact: true });
	const rows = main.getByRole('listitem');

	await expect(unreadable).toHaveAccessibleName('Unreadable files 2');
	await unreadable.click();

	await expect(page).toHaveURL('/libraries/downloads/unreadable');
	await expect(page).toHaveTitle('downloads unreadable files | kura');
	await expect(rows).toHaveCount(2);
	await expect(rows.nth(0)).toContainText('cut-off.png');
	await expect(rows.nth(0)).toContainText('The file is cut off or corrupt.');
	await expect(rows.nth(1)).toContainText('empty.png');
	await expect(rows.nth(1)).toContainText('The file is empty.');

	await main.getByRole('checkbox', { name: 'Select cut-off.png' }).click();
	await expect(main.getByText('1 file selected')).toBeVisible();
	await expect(main.getByRole('button', { name: 'Try again' })).toBeDisabled();
	await expect(main.getByRole('button', { name: 'Stop ignoring' })).toBeDisabled();
	await main.getByRole('button', { name: 'Ignore', exact: true }).click();

	await expect(rows.nth(1)).toContainText('cut-off.png');
	await expect(rows.nth(1)).toContainText('Ignored');
	await back.click();
	await expect(unreadable).toHaveAccessibleName('Unreadable files 1');
	await main.getByRole('link', { name: 'Settings' }).click();
	const files = main.getByRole('region', { name: 'Files' });
	await expect(files).toContainText("kura couldn't read 2 files in this library, and 1 of them is ignored.");
	await files.getByRole('link', { name: 'Open Unreadable files' }).click();
	await main.getByRole('checkbox', { name: 'Select cut-off.png' }).click();
	await main.getByRole('button', { name: 'Stop ignoring' }).click();
	await expect(rows.nth(0)).toContainText('cut-off.png');
	await expect(rows.nth(0)).not.toContainText('Ignored');
	await main.getByRole('link', { name: 'Settings', exact: true }).click();
	await expect(files).toContainText("kura couldn't read 2 files in this library.");
	await back.click();
	await expect(unreadable).toHaveAccessibleName('Unreadable files 2');
	await unreadable.click();

	await main.getByRole('checkbox', { name: 'Select every file' }).click();
	await expect(main.getByText('2 files selected')).toBeVisible();
	await main.getByRole('button', { name: 'Delete' }).click();

	await expect(main.getByRole('heading', { name: 'No unreadable files' })).toBeVisible();
	expect(existsSync(cutOff)).toBe(false);
	expect(existsSync(path.join(kura.trash, 'files', 'cut-off.png'))).toBe(true);
	expect(existsSync(path.join(kura.trash, 'files', 'empty.png'))).toBe(true);
	await back.click();
	await expect(main.getByRole('link', { name: 'fine.png' })).toBeVisible();
	await expect(unreadable).toHaveCount(0);
});

test('acting on unreadable files with the keyboard keeps focus off the page on retry, failure and delete (regression: disabling or removing the toolbar dropped focus to the page)', async ({ page, kura }) => {
	const folder = await kura.folder('downloads');
	await kura.image(folder, 'fine.png', 'teal');
	const locked = await kura.image(folder, 'locked.png', 'blue');
	await writeFile(path.join(folder, 'empty.png'), '');
	await chmod(locked, 0o000);
	try {
		await addLibrary(page, folder, 1);
		await page.goto('/libraries/downloads/unreadable');
		const main = page.getByRole('main');
		const selectAll = main.getByRole('checkbox', { name: 'Select every file' });
		const back = main.getByRole('link', { name: 'downloads', exact: true });
		await expect(main.getByRole('listitem')).toHaveCount(2);

		await main.getByRole('checkbox', { name: 'Select locked.png' }).click();
		const retry = main.getByRole('button', { name: 'Try again' });
		await expect(retry).toBeEnabled();
		await retry.focus();
		await page.keyboard.press('Enter');
		await expect(selectAll).toBeFocused();

		await main.getByRole('checkbox', { name: 'Select empty.png' }).click();
		await page.route('**/api/libraries/downloads/unreadable/delete', (route) => route.fulfill({ status: 500, json: { error: 'Something went wrong.' } }), { times: 1 });
		const remove = main.getByRole('button', { name: 'Delete' });
		await remove.focus();
		await page.keyboard.press('Enter');
		await expect(main).toContainText('Something went wrong.');
		await expect(remove).toBeFocused();

		await page.keyboard.press('Enter');
		await expect(main.getByRole('listitem')).toHaveCount(1);
		await expect(selectAll).toBeFocused();

		await chmod(locked, 0o644);
		await main.getByRole('checkbox', { name: 'Select locked.png' }).click();
		await remove.focus();
		await page.keyboard.press('Enter');
		await expect(main.getByRole('heading', { name: 'No unreadable files' })).toBeVisible();
		await expect(back).toBeFocused();
	} finally {
		await chmod(locked, 0o644).catch(() => {});
	}
});

test('an action on unreadable files leaves the focus where it was moved while the action ran (regression: it jumped to Select every file)', async ({ page, kura }) => {
	const folder = await kura.folder('downloads');
	await kura.image(folder, 'fine.png', 'teal');
	await writeFile(path.join(folder, 'empty.png'), '');
	await addLibrary(page, folder, 1);
	await page.goto('/libraries/downloads/unreadable');
	const main = page.getByRole('main');
	const back = main.getByRole('link', { name: 'downloads', exact: true });
	let release = (): void => undefined;
	const held = new Promise<void>((resolve) => (release = resolve));
	await page.route('**/api/libraries/downloads/unreadable', async (route) => {
		if (route.request().method() !== 'GET') await held;
		await route.continue();
	});

	await main.getByRole('checkbox', { name: 'Select empty.png' }).click();
	await main.getByRole('button', { name: 'Ignore', exact: true }).click();
	await expect(main.getByRole('button', { name: 'Delete' })).toBeDisabled();
	await back.focus();
	release();

	await expect(main.getByRole('listitem')).toContainText('Ignored');
	await expect(main.getByText('1 file selected')).toHaveCount(0);
	await expect(back).toBeFocused();
});
