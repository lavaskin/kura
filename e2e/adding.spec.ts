import { existsSync } from 'node:fs';
import { readdir, readFile } from 'node:fs/promises';
import path from 'node:path';
import { addLibrary, expect, test } from './fixtures';

test("files dropped on a library's page are tagged and archived as they're added, the summary lists the one already in the library, and Keep sorted moves the rest into their character's folder", async ({ page, kura }) => {
	const folder = await kura.folder('anime');
	const kept = await kura.image(folder, 'genshin/hutao/hu-tao.png', 'maroon', '300x200');
	await kura.image(folder, 'genshin/hutao/smile.png', 'purple', '200x200');
	await kura.image(folder, '_tosort/waiting.png', 'olive', '100x100');
	const id = await addLibrary(page, folder, 3);
	const imported = await page.request.post(`/api/libraries/${id}/import`, {
		data: { levels: null, nested: null, names: [], folders: [{ path: '_tosort', gives: { tags: [], ratings: [], inbox: true } }], implications: true },
	});
	expect(imported.status()).toBe(202);
	await expect
		.poll(async () => ((await (await page.request.get(`/api/libraries/${id}`)).json()) as { importedAt: string | null }).importedAt)
		.not.toBeNull();
	expect((await page.request.post(`/api/libraries/${id}/tidy`)).status()).toBe(202);
	await expect
		.poll(async () => ((await (await page.request.get(`/api/libraries/${id}`)).json()) as { keepSorted: boolean }).keepSorted)
		.toBe(true);
	const picked = await kura.folder('picked');
	const dropping = [
		{ name: 'copy.png', path: kept },
		{ name: 'new-a.png', path: await kura.image(picked, 'new-a.png', 'navy', '200x300') },
		{ name: 'new-b.png', path: await kura.image(picked, 'new-b.png', 'teal', '300x300') },
	];
	const files = await Promise.all(dropping.map(async (file) => ({ name: file.name, data: (await readFile(file.path)).toString('base64') })));

	await page.goto(`/libraries/${id}`);
	const transfer = await page.evaluateHandle((files) => {
		const transfer = new DataTransfer();
		for (const file of files) {
			transfer.items.add(new File([Uint8Array.from(atob(file.data), (c) => c.charCodeAt(0))], file.name, { type: 'image/png' }));
		}
		return transfer;
	}, files);
	const title = page.getByRole('heading', { name: 'anime', level: 1 });
	await title.dispatchEvent('dragenter', { dataTransfer: transfer });
	await expect(page.getByText('Drop them to add them to the inbox')).toBeVisible();
	await title.dispatchEvent('drop', { dataTransfer: transfer });

	const dialog = page.getByRole('dialog', { name: 'Add files' });
	await expect(dialog).toContainText('3 files');
	await expect(page.getByText('Drop them to add them to the inbox')).toBeHidden();
	const tags = dialog.getByLabel('Tags');
	await tags.fill('series:genshin');
	await tags.press('Enter');
	await tags.fill('character:hutao');
	await tags.press('Enter');
	await expect(dialog.getByRole('list', { name: 'Their tags' })).toHaveText(/genshin\s*hutao/);
	await dialog.getByRole('switch', { name: 'Archive them' }).click();
	await dialog.getByRole('button', { name: 'Add 3 files' }).click();

	await expect(dialog).toContainText('Added 2 files, archived.');
	await expect(dialog.getByRole('list', { name: 'Already in the library' })).toHaveText('copy.png');
	await expect
		.poll(() => ['new-a.png', 'new-b.png'].every((name) => existsSync(path.join(folder, 'genshin/hutao', name))), { timeout: 15_000 })
		.toBe(true);
	await expect.poll(() => readdir(path.join(folder, '_tosort'))).toEqual(['waiting.png']);
});
