import { existsSync } from 'node:fs';
import path from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import { addLibrary, expect, test } from './fixtures';

test("a pass of indexing and a Tidy that fail say so in the top bar, where Try again reads the files the pass didn't and leaves the focus on Tidy, which opens Tidy's dialog, whose Tidy moves the files and leaves the focus on Safe mode", async ({ page, kura }) => {
	const folder = await kura.folder('anime');
	await kura.image(folder, 'genshin/hutao/hu-tao.png', 'maroon', '300x200');
	await kura.image(folder, 'genshin/hutao/_lewd/lewd.png', 'purple', '200x200');
	const id = await addLibrary(page, folder, 2);
	const imported = await page.request.post(`/api/libraries/${id}/import`, {
		data: { levels: null, nested: null, names: null, folders: null, implications: false },
	});
	expect(imported.status()).toBe(202);
	await expect
		.poll(async () => ((await (await page.request.get(`/api/libraries/${id}`)).json()) as { importedAt: string | null }).importedAt)
		.not.toBeNull();
	const database = new DatabaseSync(path.join(folder, '.kura', 'library.db'));
	database.exec("CREATE TRIGGER failing_indexing BEFORE INSERT ON image BEGIN SELECT RAISE(ABORT, 'failing on purpose'); END;");
	database.exec("CREATE TRIGGER failing_tidy BEFORE UPDATE OF Path ON file BEGIN SELECT RAISE(ABORT, 'failing on purpose'); END;");
	await page.goto(`/libraries/${id}`);
	const topBar = page.getByRole('banner');

	await kura.image(folder, 'genshin/hutao/new.png', 'red', '100x100');
	await expect(topBar).toContainText("Couldn't finish indexing: ");
	expect((await page.request.post(`/api/libraries/${id}/tidy`)).status()).toBe(202);
	await expect(topBar).toContainText("Couldn't finish tidying: ");

	database.exec('DROP TRIGGER failing_indexing;');
	await topBar.getByRole('button', { name: 'Try again' }).focus();
	await page.keyboard.press('Enter');

	await expect(topBar).not.toContainText("Couldn't finish indexing");
	await expect.poll(async () => ((await (await page.request.get(`/api/libraries/${id}`)).json()) as { imageCount: number }).imageCount).toBe(3);
	const tidy = topBar.getByRole('button', { name: 'Tidy' });
	await expect(tidy).toBeFocused();

	database.exec('DROP TRIGGER failing_tidy;');
	database.close();
	await page.keyboard.press('Enter');
	const dialog = page.getByRole('dialog', { name: 'Tidy the library' });
	await expect(dialog).toContainText('1 file moves into 1 folder');
	await dialog.getByRole('button', { name: 'Tidy', exact: true }).click();

	await expect(dialog).toBeHidden();
	await expect.poll(() => existsSync(path.join(folder, 'genshin/hutao/lewd.png'))).toBe(true);
	await expect(topBar).not.toContainText("Couldn't finish tidying");
	await expect(topBar.getByRole('switch', { name: 'Safe mode' })).toBeFocused();
});
