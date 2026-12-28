import { createHash } from 'node:crypto';
import { readFile } from 'node:fs/promises';
import { addLibrary, expect, test } from './fixtures';

test("looking up suggestions from the settings, then adding (existing tags with Y, every one with Shift+Y), aliasing, dismissing and undoing them in triage, leaves only the next image with suggestions, where the alias names its tag, and Suggest only existing tags takes Add existing tags away", async ({ page, kura }) => {
	const folder = await kura.folder('inbox');
	const md5 = async (file: string): Promise<string> => createHash('md5').update(await readFile(file)).digest('hex');
	const first = await kura.image(folder, 'a.png', 'red', '400x300');
	const second = await kura.image(folder, 'b.png', 'blue', '300x200');
	kura.danbooru.set(await md5(first), {
		id: 1,
		rating: 's',
		source: 'https://example.com/1',
		tag_string_copyright: 'genshin_impact',
		tag_string_character: 'raiden_shogun_(genshin_impact)',
		tag_string_general: 'long_hair smile',
	});
	kura.danbooru.set(await md5(second), { id: 2, rating: 'g', tag_string_character: 'raiden_shogun_(genshin_impact)', tag_string_general: 'smile' });
	const id = await addLibrary(page, folder, 2);
	for (const name of ['character:raiden', 'smile']) {
		expect((await page.request.post(`/api/libraries/${id}/tags`, { data: { name } })).ok()).toBe(true);
	}

	await page.goto('/libraries/inbox/settings');
	await page.getByRole('button', { name: 'Look up', exact: true }).click();
	await expect(page.getByText('Looked up 2 images, and found 2 images with something to suggest.')).toBeVisible();
	await page.goto('/libraries/inbox/triage?q=inbox%20order:resolution');
	const triage = page.getByRole('dialog', { name: 'Triage' });
	const suggestions = triage.getByRole('region', { name: 'Suggestions' });
	const heading = suggestions.getByRole('button', { name: /^Suggestions/ });
	await expect(heading).toHaveText(/Suggestions\s*5/);
	await expect(suggestions.getByRole('button', { name: 'Add all', exact: true })).toBeHidden();
	await heading.click();
	await expect(suggestions.getByRole('link', { name: 'Danbooru post 1' })).toBeVisible();

	await suggestions.getByRole('button', { name: 'Use another tag for raiden_shogun_(genshin_impact)' }).click();
	await expect(suggestions.getByRole('combobox', { name: /Which tag is/ })).toBeFocused();
	await page.keyboard.type('raiden');
	await page.keyboard.press('Enter');
	await expect(triage.getByRole('link', { name: 'raiden', exact: true })).toBeVisible();
	await suggestions.getByRole('button', { name: 'Dismiss long_hair' }).click();
	await expect(suggestions.getByRole('button', { name: 'Add long_hair' })).toBeHidden();
	await page.keyboard.press('ControlOrMeta+z');
	await expect(suggestions.getByRole('button', { name: 'Add long_hair' })).toBeVisible();
	await suggestions.getByRole('button', { name: 'Dismiss long_hair' }).click();
	await expect(suggestions.getByRole('button', { name: 'Add long_hair' })).toBeHidden();

	const existing = suggestions.getByRole('button', { name: 'Add existing tags' });
	await existing.click();
	await expect(triage.getByRole('link', { name: 'smile', exact: true })).toBeVisible();
	await expect(suggestions.getByRole('button', { name: 'Add genshin_impact' })).toBeVisible();
	await expect(triage.getByRole('button', { name: 'Sensitive', exact: true, pressed: false })).toBeVisible();
	await expect(existing).toBeDisabled();
	await page.keyboard.press('ControlOrMeta+z');
	await expect(existing).toBeEnabled();

	let accepts = 0;
	page.on('request', (request) => {
		if (request.url().endsWith('/suggestions/accept')) accepts++;
	});
	await page.keyboard.press('y');
	await expect(triage.getByRole('link', { name: 'smile', exact: true })).toBeVisible();
	await expect(triage.getByRole('button', { name: 'Sensitive', exact: true, pressed: true })).toBeVisible();
	await expect(suggestions.getByRole('button', { name: 'Add genshin_impact' })).toBeVisible();
	await page.keyboard.press('y');
	await page.keyboard.press('ControlOrMeta+z');
	await expect(existing).toBeEnabled();
	await expect(triage.getByRole('link', { name: 'smile', exact: true })).toBeHidden();
	await expect(triage.getByRole('button', { name: 'Sensitive', exact: true, pressed: false })).toBeVisible();
	await expect(suggestions.getByRole('button', { name: 'Add genshin_impact' })).toBeVisible();
	expect(accepts).toBe(1);

	await page.keyboard.press('Shift+Y');
	await expect(suggestions).toBeHidden();
	await expect(triage.getByRole('link', { name: 'smile', exact: true })).toBeVisible();
	await expect(triage.getByRole('link', { name: 'genshin_impact', exact: true })).toBeVisible();
	await expect(triage.getByRole('button', { name: 'Sensitive', exact: true, pressed: true })).toBeVisible();
	await page.keyboard.press('ControlOrMeta+z');
	await expect(suggestions.getByRole('button', { name: 'Add genshin_impact' })).toBeVisible();
	await expect(suggestions.getByRole('button', { name: 'Use another tag for genshin_impact' })).toBeVisible();
	await expect(triage.getByRole('button', { name: 'Sensitive', exact: true, pressed: false })).toBeVisible();
	const tagsAfterUndo = ((await (await page.request.get(`/api/libraries/${id}/tags`)).json()) as { tags: { name: string }[] }).tags.map((tag) => tag.name);
	expect(tagsAfterUndo).toContain('smile');
	expect(tagsAfterUndo).not.toContain('genshin_impact');
	await existing.click();
	await expect(triage.getByRole('link', { name: 'smile', exact: true })).toBeVisible();
	await expect(suggestions.getByRole('button', { name: 'Add genshin_impact' })).toBeVisible();
	await expect(existing).toBeDisabled();
	await suggestions.getByRole('button', { name: 'Add all', exact: true }).click();
	await expect(suggestions).toBeHidden();
	await page.keyboard.press('Enter');

	await expect(heading).toHaveText(/Suggestions\s*3/);
	await expect(suggestions.getByRole('button', { name: 'Add raiden', exact: true })).toBeVisible();
	await page.keyboard.press('Escape');
	await page.goto('/libraries/inbox?q=suggestions');
	await expect(page.getByRole('link', { name: /^b\.png/ })).toBeVisible();
	await expect(page.getByRole('link', { name: /^a\.png/ })).toHaveCount(0);

	await page.goto('/libraries/inbox/settings');
	await page.getByRole('switch', { name: 'Suggest only existing tags' }).click();
	await expect.poll(async () => ((await (await page.request.get(`/api/libraries/${id}`)).json()) as { suggestExistingOnly: boolean }).suggestExistingOnly).toBe(true);
	await page.goto('/libraries/inbox/triage?q=suggestions');
	await expect(suggestions.getByRole('button', { name: 'Add all', exact: true })).toBeVisible();
	await expect(existing).toHaveCount(0);
});

test('adding a library with ratings and suggestions off keeps both off in settings, hides safe mode and leaves out the rating and suggestion key hints', async ({ page, kura }) => {
	const folder = await kura.folder('Photos');
	await kura.image(folder, 'sunset.png', 'orange');
	await page.goto('/');

	await page.getByRole('button', { name: 'Add a library' }).click();
	const dialog = page.getByRole('dialog', { name: 'Add a library' });
	await dialog.getByLabel('Folder').fill(folder);
	await dialog.getByRole('switch', { name: 'Ratings' }).click();
	await dialog.getByRole('switch', { name: 'Suggestions' }).click();
	await dialog.getByRole('button', { name: 'Add library' }).click();

	await expect(page).toHaveURL('/libraries/photos');
	await expect(page.getByRole('img', { name: 'sunset.png' })).toBeVisible();
	await expect(page.getByRole('banner').getByRole('switch', { name: 'Safe mode' })).toHaveCount(0);

	await page.getByRole('link', { name: /^sunset\.png/ }).click();
	const viewer = page.getByRole('dialog', { name: 'sunset.png' });
	await expect(viewer.getByText('Back to the grid')).toBeVisible();
	await expect(viewer.getByText('Rate general to explicit')).toHaveCount(0);
	await expect(viewer.getByText('Add existing suggested tags')).toHaveCount(0);
	await expect(viewer.getByText('Add every suggestion')).toHaveCount(0);

	await page.goto('/libraries/photos/settings');
	await expect(page.getByRole('switch', { name: 'Ratings' })).not.toBeChecked();
	await expect(page.getByRole('switch', { name: 'Suggestions' })).not.toBeChecked();
	await expect(page.getByRole('button', { name: 'Look up', exact: true })).toHaveCount(0);
	await expect(page.getByRole('switch', { name: 'Look up automatically' })).toHaveCount(0);
	await expect(page.getByRole('switch', { name: 'Suggest only existing tags' })).toHaveCount(0);
});

test('turning suggestions off and back on in settings hides and shows its controls and preserves existing suggestions', async ({ page, kura }) => {
	const folder = await kura.folder('toggle');
	const md5 = async (file: string): Promise<string> => createHash('md5').update(await readFile(file)).digest('hex');
	const photo = await kura.image(folder, 'a.png', 'red');
	kura.danbooru.set(await md5(photo), { id: 10, rating: 'g', tag_string_general: 'smile' });
	await addLibrary(page, folder, 1);

	await page.goto('/libraries/toggle/settings');
	await page.getByRole('button', { name: 'Look up', exact: true }).click();
	await expect(page.getByText('Looked up 1 image, and found 1 image with something to suggest.')).toBeVisible();

	const toggle = page.getByRole('switch', { name: 'Suggestions' });
	await expect(toggle).toBeChecked();
	const turnedOff = page.waitForResponse((response) => response.url().endsWith('/api/libraries/toggle') && response.request().method() === 'PATCH');
	await toggle.click();
	expect((await turnedOff).ok()).toBe(true);
	await expect(toggle).not.toBeChecked();
	await expect(page.getByRole('button', { name: 'Look up', exact: true })).toHaveCount(0);
	await expect(page.getByRole('switch', { name: 'Look up automatically' })).toHaveCount(0);

	await page.goto('/libraries/toggle');
	await page.getByRole('link', { name: /^a\.png/ }).click();
	const viewer = page.getByRole('dialog', { name: 'a.png' });
	await expect(viewer.getByText('Back to the grid')).toBeVisible();
	await expect(viewer.getByRole('region', { name: 'Suggestions' })).toHaveCount(0);
	await expect(viewer.getByText('Add existing suggested tags')).toHaveCount(0);
	await expect(viewer.getByText('Add every suggestion')).toHaveCount(0);

	await page.goto('/libraries/toggle/settings');
	await expect(toggle).not.toBeChecked();
	const turnedOn = page.waitForResponse((response) => response.url().endsWith('/api/libraries/toggle') && response.request().method() === 'PATCH');
	await toggle.click();
	expect((await turnedOn).ok()).toBe(true);
	await expect(toggle).toBeChecked();
	await expect(page.getByRole('button', { name: 'Look up', exact: true })).toBeVisible();
	await expect(page.getByRole('switch', { name: 'Look up automatically' })).toBeVisible();

	await page.goto('/libraries/toggle');
	await page.getByRole('link', { name: /^a\.png/ }).click();
	await expect(viewer.getByRole('region', { name: 'Suggestions' })).toBeVisible();
	await expect(viewer.getByText('Add existing suggested tags')).toBeVisible();
	await expect(viewer.getByText('Add every suggestion')).toBeVisible();
});
