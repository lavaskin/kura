import { addLibrary, expect, failOn, holdNext, test } from './fixtures';

test("adding a library imports its folders as tags after a review with a name decided once and a correction, a file saved later into a folder whose images share tags gets them, and importing again from the review opened in settings starts from the import's choices and tags a folder added since, whose series is implied by its character", async ({ page, kura }) => {
	const folder = await kura.folder('anime');
	await kura.image(folder, 'genshin/hutao/hu-tao.png', 'maroon', '300x200');
	await kura.image(folder, 'genshin/hutao/hu-tao-2.png', 'brown', '310x200');
	await kura.image(folder, 'genshin/hutao/hu-tao-3.png', 'red', '320x200');
	await kura.image(folder, 'genshin/hutao/_lewd/lewd.png', 'purple', '200x200');
	await kura.image(folder, 'genshin/raiden/_lewd/raiden-lewd.png', 'navy', '200x300');
	await kura.image(folder, '_tosort/unsorted.png', 'olive', '100x100');
	await page.goto('/');
	await page.getByRole('button', { name: 'Add a library' }).click();
	await page.getByLabel('Folder').fill(folder);
	await page.getByRole('button', { name: 'Add library' }).click();

	await expect(page).toHaveURL('/libraries/anime/import');
	await expect(page).toHaveTitle("Import anime's folders | kura");
	const names = page.getByRole('region', { name: 'Names in more than one folder' }).getByRole('listitem');
	await expect(names.filter({ hasText: '_lewd' })).toContainText('2 folders');
	await page.getByRole('button', { name: 'Correct every folder named _lewd' }).click();
	const dialog = page.getByRole('dialog');
	await dialog.getByRole('button', { name: 'Remove lewd' }).click();
	await dialog.getByRole('button', { name: 'Questionable' }).click();
	await dialog.getByRole('button', { name: 'Explicit' }).click();
	await dialog.getByRole('button', { name: 'Save' }).click();
	await expect(names.filter({ hasText: '_lewd' })).toContainText('Questionable or explicit');
	const folders = page.getByRole('list', { name: 'Folders' }).getByRole('listitem');
	await page.getByRole('button', { name: 'Correct _tosort' }).click();
	await dialog.getByRole('button', { name: 'Remove tosort' }).click();
	await dialog.getByRole('switch', { name: 'Inbox folder' }).click();
	await dialog.getByRole('button', { name: 'Save' }).click();
	await expect(folders.filter({ hasText: '_tosort' })).toContainText('Corrected');
	await page.getByRole('button', { name: 'Correct genshin', exact: true }).click();
	await dialog.getByRole('button', { name: 'Remove genshin' }).focus();
	await page.keyboard.press('Enter');
	await expect(dialog.getByRole('combobox', { name: 'Tags' })).toBeFocused();
	await page.keyboard.type('series:genshin_impact');
	await page.keyboard.press('Enter');
	await expect(dialog.getByRole('list', { name: 'Its tags' })).toContainText('genshin_impact');
	await dialog.getByRole('button', { name: 'Save' }).click();
	await page.getByRole('button', { name: 'Folders inside genshin' }).click();
	await expect(folders.filter({ hasText: 'As every folder named _lewd' })).toHaveCount(2);
	await page.getByRole('button', { name: 'Import', exact: true }).click();

	await expect(page).toHaveURL('/libraries/anime');
	await page.getByRole('button', { name: 'Inbox' }).click();
	await expect(page.getByRole('main').getByRole('img')).toHaveCount(1);
	await expect(page.getByRole('img', { name: 'unsorted.png' })).toBeVisible();
	await page.getByRole('button', { name: 'Archived' }).click();
	await expect(page.getByRole('main').getByRole('img')).toHaveCount(5);
	await page.getByRole('switch', { name: 'Safe mode' }).click();
	await expect(page.getByRole('main').getByRole('img')).toHaveCount(0);
	await expect(page.getByText('or turn off safe mode, which shows only general and sensitive images.')).toBeVisible();
	await page.getByRole('switch', { name: 'Safe mode' }).click();
	await expect(page.getByRole('main').getByRole('img')).toHaveCount(5);
	await page.getByRole('link', { name: 'hu-tao.png' }).click();
	const viewer = page.getByRole('dialog');
	await expect(viewer.getByRole('link', { name: 'genshin_impact', exact: true })).toBeVisible();
	await expect(viewer.getByRole('link', { name: 'hutao', exact: true })).toBeVisible();
	await page.keyboard.press('Escape');

	await kura.image(folder, 'genshin/hutao/saved-later.png', 'teal', '120x80');

	await page.getByRole('link', { name: 'saved-later.png' }).click({ timeout: 15_000 });
	await expect(viewer.getByRole('link', { name: 'hutao', exact: true })).toBeVisible();
	await expect(viewer.getByRole('link', { name: 'genshin_impact', exact: true })).toBeVisible();
	await page.keyboard.press('Escape');
	await kura.image(folder, 'genshin/zhongli/zhongli.png', 'gold', '130x90');
	await page.getByRole('link', { name: 'Settings' }).click();
	await page.getByRole('link', { name: 'Open Import from folders' }).click();

	await expect(page).toHaveURL('/libraries/anime/import');
	await expect(folders.filter({ hasText: '_tosort' })).toContainText('Inbox');
	await expect(folders.filter({ hasText: '_tosort' })).toContainText('Corrected');
	await expect(folders.filter({ hasText: 'genshin' }).first()).toContainText('genshin_impact');
	await expect(names.filter({ hasText: '_lewd' })).toContainText('Questionable or explicit');
	await page.getByRole('button', { name: 'Import', exact: true }).click();

	await expect(page).toHaveURL('/libraries/anime');
	await page.getByRole('link', { name: 'zhongli.png Archived' }).click({ timeout: 15_000 });
	await expect(viewer.getByRole('link', { name: 'zhongli', exact: true })).toBeVisible();
	const genshinImpact = viewer.getByRole('listitem').filter({ has: page.getByRole('link', { name: 'genshin_impact', exact: true }) });
	await genshinImpact.getByRole('img', { name: /^Implied by/ }).hover();
	await expect(page.getByRole('tooltip')).toHaveText('Implied by zhongli');
});

test("an import that fails partway says so in the top bar, and Import from folders there opens the review starting from that import's choices, whose import then tags the images and clears it", async ({ page, kura }) => {
	const folder = await kura.folder('anime');
	await kura.image(folder, 'genshin/hutao/hu-tao.png', 'maroon', '300x200');
	await kura.image(folder, '_tosort/unsorted.png', 'olive', '100x100');
	const id = await addLibrary(page, folder, 2);
	const letImportWork = failOn(folder, 'INSERT ON image_tag');
	await page.goto(`/libraries/${id}/import`);
	const dialog = page.getByRole('dialog');
	const folders = page.getByRole('list', { name: 'Folders' }).getByRole('listitem');
	await page.getByRole('button', { name: 'Correct _tosort' }).click();
	await dialog.getByRole('button', { name: 'Remove tosort' }).click();
	await dialog.getByRole('switch', { name: 'Inbox folder' }).click();
	await dialog.getByRole('button', { name: 'Save' }).click();
	await expect(folders.filter({ hasText: '_tosort' })).toContainText('Corrected');
	await page.getByRole('button', { name: 'Import', exact: true }).click();

	await expect(page).toHaveURL(`/libraries/${id}`);
	const topBar = page.getByRole('banner');
	await expect(topBar).toContainText("Couldn't finish importing from folders: something went wrong in kura.");
	await expect(page.getByRole('link', { name: 'hu-tao.png Archived' })).toBeHidden();

	letImportWork();
	await topBar.getByRole('button', { name: 'Import from folders' }).click();

	await expect(page).toHaveURL(`/libraries/${id}/import`);
	await expect(folders.filter({ hasText: '_tosort' })).toContainText('Corrected');
	await page.getByRole('button', { name: 'Import', exact: true }).click();

	await expect(page).toHaveURL(`/libraries/${id}`);
	await expect(page.getByRole('link', { name: 'hu-tao.png Archived' })).toBeVisible();
	await expect(topBar).not.toContainText("Couldn't finish importing");
});

test("a review of the folders that fails after a change offers Try again, which keeps the change and lets it be imported, and a refused import's error goes when another library's review opens (regression: there was no way to try again, and the error stayed on the other library)", async ({ page, kura }) => {
	const failing = await kura.folder('cars');
	await kura.image(failing, 'toyota/gr86.png', 'red');
	const failingId = await addLibrary(page, failing, 1);
	failOn(failing, 'INSERT ON image_tag');
	const choices = { levels: null, nested: null, names: null, folders: null, implications: false };
	expect((await page.request.post(`/api/libraries/${failingId}/import`, { data: choices })).status()).toBe(202);
	const folder = await kura.folder('anime');
	await kura.image(folder, 'genshin/hutao/hu-tao.png', 'maroon');
	const id = await addLibrary(page, folder, 1);
	await page.goto(`/libraries/${id}/import`);
	const importing = page.getByRole('button', { name: 'Import', exact: true });
	const tryAgain = page.getByRole('main').getByRole('button', { name: 'Try again' });
	const nested = page.getByRole('switch', { name: /belong/i });
	await expect(importing).toBeEnabled();
	await page.route('**/import/review', (route) => route.fulfill({ status: 500, json: { error: 'The disk is asleep.' } }), { times: 2 });

	await nested.click();

	await expect(page.getByText("Couldn't review the folders. The disk is asleep.")).toBeVisible();
	await expect(importing).toBeDisabled();
	await tryAgain.focus();
	await page.keyboard.press('Enter');
	await expect(tryAgain).toBeFocused();
	await page.keyboard.press('Enter');
	await expect(importing).toBeFocused();
	await expect(tryAgain).toHaveCount(0);
	await expect(nested).not.toBeChecked();

	await page.route(`**/api/libraries/${id}/import`, (route) => route.fulfill({ status: 409, json: { error: "Couldn't import: it's busy." } }), { times: 1 });
	await importing.click();
	await expect(page.getByText("Couldn't import: it's busy.")).toBeVisible();
	await page.getByRole('banner').getByRole('button', { name: 'Import from folders' }).click();

	await expect(page).toHaveURL(`/libraries/${failingId}/import`);
	await expect(page.getByRole('list', { name: 'Folders' })).toContainText('toyota');
	await expect(page.getByText("Couldn't import: it's busy.")).toHaveCount(0);
	await expect(importing).toBeEnabled();
});

test("an import answered after its page is left doesn't open the library's images (regression: it took the person off the page they'd gone to)", async ({ page, kura }) => {
	const folder = await kura.folder('anime');
	await kura.image(folder, 'genshin/hutao/hu-tao.png', 'maroon');
	const id = await addLibrary(page, folder, 1);
	await page.goto(`/libraries/${id}/import`);
	const asking = await holdNext(page, 'POST', (url) => url.pathname.endsWith('/import'));
	await page.getByRole('button', { name: 'Import', exact: true }).click();
	const sent = await asking.sent;

	await page.getByRole('link', { name: 'kura', exact: true }).click();
	await expect(page.getByRole('button', { name: 'Import', exact: true })).toHaveCount(0);
	const left = page.url();
	asking.release();
	await (await sent.response())!.finished();
	await expect.poll(async () => ((await (await page.request.get(`/api/libraries/${id}`)).json()) as { importedAt: string | null }).importedAt).not.toBeNull();

	expect(page.url()).toBe(left);
});
