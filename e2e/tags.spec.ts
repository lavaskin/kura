import { addLibrary, expect, holdNext, imageIds, test } from './fixtures';

test("tagging an image in the viewer: a new tag in a category, one completed as typed, a rating from its letter (a number alone rates nothing), and undoing, a tag taken off coming back renamed when it was renamed since, and an undo whose tag was deleted since giving way to the one before (regression: holding Backspace in the empty field took off every tag the image had, one after another; regression: Backspace after undoing one took off the tag before)", async ({ page, kura }) => {
	const folder = await kura.folder('genshin');
	await kura.image(folder, 'hu-tao.png', 'maroon', '300x200');
	await kura.image(folder, 'raiden.png', 'purple', '200x200');
	await addLibrary(page, folder, 2);
	await page.goto('/libraries/genshin?sort=resolution');
	await page.getByRole('link', { name: 'hu-tao.png' }).click();
	const viewer = page.getByRole('dialog');
	const field = viewer.getByRole('combobox', { name: 'Add a tag' });
	await expect(viewer.getByRole('heading', { name: 'hu-tao.png' })).toBeVisible();

	await page.keyboard.press('t');
	await expect(field).toBeFocused();
	await page.keyboard.type('character:Hu Tao');
	await page.keyboard.press('Enter');
	await page.keyboard.type('long hair');
	await page.keyboard.press('Enter');

	await expect(viewer.getByRole('link', { name: 'hu_tao', exact: true })).toBeVisible();
	await expect(viewer.getByRole('link', { name: 'long_hair', exact: true })).toBeVisible();
	await expect(field).toHaveValue('');
	await page.keyboard.down('Backspace');
	await expect(viewer.getByRole('link', { name: 'long_hair', exact: true })).toHaveCount(0);
	await page.keyboard.down('Backspace');
	await page.keyboard.up('Backspace');
	await page.keyboard.press('ControlOrMeta+z');
	await expect(viewer.getByRole('link', { name: 'long_hair', exact: true })).toBeVisible();
	await expect(viewer.getByRole('link', { name: 'hu_tao', exact: true })).toBeVisible();
	await page.keyboard.press('Backspace');
	await expect(viewer.getByRole('link', { name: 'long_hair', exact: true })).toHaveCount(0);
	await expect(viewer.getByRole('link', { name: 'hu_tao', exact: true })).toBeVisible();
	await page.keyboard.press('ControlOrMeta+z');
	await expect(viewer.getByRole('link', { name: 'long_hair', exact: true })).toBeVisible();
	await page.keyboard.press('Escape');
	await expect(field).not.toBeFocused();
	await page.keyboard.press('1');
	await page.keyboard.press('g');
	await page.keyboard.press('e');
	await expect(viewer.getByRole('button', { name: 'Explicit', pressed: true })).toBeVisible();
	await page.keyboard.press('ControlOrMeta+z');
	await expect(viewer.getByRole('button', { name: 'General', pressed: true })).toBeVisible();
	await viewer.getByRole('button', { name: 'Remove long_hair' }).click();
	await expect(viewer.getByRole('link', { name: 'long_hair', exact: true })).toHaveCount(0);
	const longHair = (await (await page.request.get('/api/libraries/genshin/tags/find?name=long_hair')).json()) as { id: number };
	expect((await page.request.patch(`/api/libraries/genshin/tags/${longHair.id}`, { data: { name: 'very_long_hair' } })).ok()).toBe(true);
	await page.keyboard.press('ControlOrMeta+z');
	await expect(viewer.getByRole('link', { name: 'very_long_hair', exact: true })).toBeVisible();
	await expect(viewer.getByRole('link', { name: 'long_hair', exact: true })).toHaveCount(0);

	await page.keyboard.press('q');
	await expect(viewer.getByRole('button', { name: 'Questionable', pressed: true })).toBeVisible();
	await viewer.getByRole('button', { name: 'Remove very_long_hair' }).click();
	await expect(viewer.getByRole('link', { name: 'very_long_hair', exact: true })).toHaveCount(0);
	expect((await page.request.delete(`/api/libraries/genshin/tags/${longHair.id}`)).ok()).toBe(true);
	await page.keyboard.press('ControlOrMeta+z');
	await expect(viewer.getByText("Couldn't find that tag.")).toBeVisible();
	await page.keyboard.press('ControlOrMeta+z');
	await expect(viewer.getByRole('button', { name: 'General', pressed: true })).toBeVisible();
	await page.keyboard.press('s');
	await expect(viewer.getByRole('button', { name: 'Sensitive', pressed: true })).toBeVisible();

	await page.reload();

	await expect(viewer.getByRole('link', { name: 'hu_tao', exact: true })).toBeVisible();
	await expect(viewer.getByRole('button', { name: 'Sensitive', pressed: true })).toBeVisible();
	await page.keyboard.press('t');
	await page.keyboard.type('hu');
	await expect(page.getByText('No tags match')).toBeVisible();
	await expect(page.getByRole('option', { name: /hu_tao/ })).toHaveCount(0);
	await page.keyboard.type('_tao');
	await expect(page.getByText('hu_tao is on this image already.')).toBeVisible();
	await field.fill('');
	await page.keyboard.press('Escape');
	await expect(field).not.toBeFocused();
	await page.keyboard.press('ArrowRight');
	await expect(viewer.getByRole('heading', { name: 'raiden.png' })).toBeVisible();
	await page.keyboard.press('t');
	await page.keyboard.type('hu');
	await expect(page.getByRole('option', { name: /hu_tao/ })).toBeVisible();
	await page.keyboard.press('ArrowDown');
	await page.keyboard.press('Enter');
	await expect(viewer.getByRole('link', { name: 'hu_tao', exact: true })).toBeVisible();
	await expect(viewer.getByRole('listitem').filter({ hasText: 'hu_tao' })).toContainText('2');
	await page.keyboard.press('Backspace');
	await expect(viewer.getByRole('link', { name: 'hu_tao', exact: true })).toHaveCount(0);
});

test("an image's source is added, refused when it isn't a web address, changed, undone and cleared in the viewer, and a pixiv file's opens its artwork's page", async ({ page, kura }) => {
	const folder = await kura.folder('sources');
	await kura.image(folder, 'a.png', 'red', '400x300');
	await addLibrary(page, folder, 1);
	await page.goto('/libraries/sources');
	await page.getByRole('link', { name: /^a\.png/ }).click();
	const viewer = page.getByRole('dialog', { name: 'a.png' });
	const add = viewer.getByRole('button', { name: 'Add source' });
	const edit = viewer.getByRole('button', { name: 'Edit source' });
	const field = viewer.getByRole('textbox', { name: 'Source' });

	await add.click();
	await expect(field).toBeFocused();
	await page.keyboard.type('example.com/1');
	await page.keyboard.press('Enter');
	await expect(viewer.getByText(/Couldn't save the source/)).toBeVisible();
	await field.fill('https://example.com/1');
	await page.keyboard.press('Enter');
	await expect(viewer.getByRole('link', { name: 'example.com/1' })).toHaveAttribute('href', 'https://example.com/1');
	await expect(edit).toBeFocused();

	await page.keyboard.press('Enter');
	await field.fill('https://example.com/2');
	await page.keyboard.press('Escape');
	await expect(viewer.getByRole('link', { name: 'example.com/1' })).toBeVisible();
	await expect(edit).toBeFocused();

	await edit.click();
	await field.fill('https://i.pximg.net/img-original/img/2022/10/08/00/00/12/101752123_p0.png');
	await viewer.getByRole('button', { name: 'Save', exact: true }).click();
	await expect(viewer.getByRole('link', { name: 'pixiv.net/artworks/101752123' })).toHaveAttribute('href', 'https://www.pixiv.net/artworks/101752123');
	await expect(edit).toBeFocused();
	await page.keyboard.press('ControlOrMeta+z');
	await expect(viewer.getByRole('link', { name: 'example.com/1' })).toBeVisible();

	await edit.click();
	await field.fill('');
	await page.keyboard.press('Enter');
	await expect(add).toBeFocused();
	await page.reload();
	await expect(add).toBeVisible();
});

test('Enter adds the tag typed, not a suggestion the mouse is over, even with the text selected by Shift+Home, nor one arrowed to before typing on (regression: Enter added a suggestion highlighted earlier, even once typing on had left no tags matching)', async ({ page, kura }) => {
	const folder = await kura.folder('genshin');
	await kura.image(folder, 'hu-tao.png', 'maroon', '300x200');
	await kura.image(folder, 'raiden.png', 'purple', '200x200');
	const libraryId = await addLibrary(page, folder, 2);
	const images = await imageIds(page, libraryId);
	for (const name of ['hu_tao', 'hu_hat']) {
		expect((await page.request.post(`/api/libraries/${libraryId}/images/${images['raiden.png']}/tags`, { data: { name } })).status()).toBe(200);
	}
	await page.goto(`/libraries/genshin/images/${images['hu-tao.png']}`);
	const viewer = page.getByRole('dialog');
	const field = viewer.getByRole('combobox', { name: 'Add a tag' });
	const suggestion = page.getByRole('option', { name: /hu_tao/ });
	await expect(viewer.getByRole('heading', { name: 'hu-tao.png' })).toBeVisible();
	await page.keyboard.press('t');

	await page.keyboard.type('hu');
	await suggestion.hover();
	await page.keyboard.press('Shift+Home');
	await page.keyboard.press('Enter');

	await expect(viewer.getByRole('link', { name: 'hu', exact: true })).toBeVisible();
	await page.keyboard.type('hu');
	await expect(suggestion).toBeVisible();
	await expect(page.getByRole('option').first()).toContainText('hu_hat');
	await page.getByRole('option').first().hover();
	await page.keyboard.press('ArrowDown');
	await expect(field).toHaveAttribute('aria-activedescendant', (await suggestion.getAttribute('id')) ?? '');
	await page.keyboard.type('x');
	await expect(page.getByText('No tags match')).toBeVisible();
	await page.keyboard.press('Enter');

	await expect(viewer.getByRole('link', { name: 'hux', exact: true })).toBeVisible();
	await expect(viewer.getByRole('link', { name: 'hu_tao', exact: true })).toHaveCount(0);
	await expect(viewer.getByRole('link', { name: 'hu_hat', exact: true })).toHaveCount(0);
});

test("taking tags off with the keyboard in the viewer moves the focus to the next tag's ×, then the one before, then the tag field, even when the tag taken off implied one before it (regression: the focus fell to the page with the tag; regression: it went to the × that came back on the tag no longer implied)", async ({ page, kura }) => {
	const folder = await kura.folder('genshin');
	await kura.image(folder, 'hu-tao.png', 'maroon', '300x200');
	const libraryId = await addLibrary(page, folder, 1);
	const images = await imageIds(page, libraryId);
	for (const name of ['ahoge', 'bow', 'cape']) {
		expect((await page.request.post(`/api/libraries/${libraryId}/images/${images['hu-tao.png']}/tags`, { data: { name } })).status()).toBe(200);
	}
	const bow = (await (await page.request.get(`/api/libraries/${libraryId}/tags/find?name=bow`)).json()) as { id: number };
	expect((await page.request.post(`/api/libraries/${libraryId}/tags/${bow.id}/parents`, { data: { name: 'ahoge' } })).ok()).toBe(true);
	await page.goto(`/libraries/genshin/images/${images['hu-tao.png']}`);
	const viewer = page.getByRole('dialog');
	const remove = (name: string) => viewer.getByRole('button', { name: `Remove ${name}` });
	await expect(remove('cape')).toBeVisible();

	await remove('bow').focus();
	await page.keyboard.press('Enter');
	await expect(remove('ahoge')).toBeVisible();
	await expect(remove('cape')).toBeFocused();
	await page.keyboard.press('Enter');
	await expect(remove('ahoge')).toBeFocused();
	await page.keyboard.press('Enter');

	await expect(viewer.getByRole('combobox', { name: 'Add a tag' })).toBeFocused();
	await expect(viewer.getByRole('link', { name: 'ahoge', exact: true })).toHaveCount(0);
});

test("taking off the only tag with a × in the viewer moves the focus to the tag field when it brings back another tag's × (regression: the focus went to that ×, so a second Enter took off the wrong tag)", async ({ page, kura }) => {
	const folder = await kura.folder('beach');
	await kura.image(folder, 'beach.png', 'teal', '300x200');
	const libraryId = await addLibrary(page, folder, 1);
	const images = await imageIds(page, libraryId);
	for (const name of ['swimsuit', 'bikini']) {
		expect((await page.request.post(`/api/libraries/${libraryId}/images/${images['beach.png']}/tags`, { data: { name } })).status()).toBe(200);
	}
	const bikini = (await (await page.request.get(`/api/libraries/${libraryId}/tags/find?name=bikini`)).json()) as { id: number };
	expect((await page.request.post(`/api/libraries/${libraryId}/tags/${bikini.id}/parents`, { data: { name: 'swimsuit' } })).ok()).toBe(true);
	await page.goto(`/libraries/beach/images/${images['beach.png']}`);
	const viewer = page.getByRole('dialog');
	await expect(viewer.getByRole('button', { name: 'Remove swimsuit' })).toHaveCount(0);

	await viewer.getByRole('button', { name: 'Remove bikini' }).focus();
	await page.keyboard.press('Enter');

	await expect(viewer.getByRole('button', { name: 'Remove swimsuit' })).toBeVisible();
	await expect(viewer.getByRole('combobox', { name: 'Add a tag' })).toBeFocused();
});

test("a tag given to an image that another of its tags implies can't be removed until that one goes, in the viewer, with Backspace and in the grid's selection panel (regression: its × seemed to do nothing; regression: Backspace pressed while the tag implying it was still being added took it off instead)", async ({ page, kura }) => {
	const folder = await kura.folder('beach');
	await kura.image(folder, 'beach.png', 'teal', '300x200');
	const libraryId = await addLibrary(page, folder, 1);
	const made = await page.request.post(`/api/libraries/${libraryId}/tags`, { data: { name: 'bikini' } });
	expect(made.ok()).toBe(true);
	const bikini = (await (await page.request.get(`/api/libraries/${libraryId}/tags/find?name=bikini`)).json()) as { id: number };
	expect((await page.request.post(`/api/libraries/${libraryId}/tags/${bikini.id}/parents`, { data: { name: 'swimsuit' } })).ok()).toBe(true);
	await page.goto(`/libraries/${libraryId}`);
	await page.getByRole('link', { name: 'beach.png' }).click();
	const viewer = page.getByRole('dialog');
	const panel = page.getByRole('complementary', { name: 'Selected images' });
	const add = async (name: string): Promise<void> => {
		const added = page.waitForResponse((response) => response.request().method() === 'POST' && response.url().endsWith('/tags'));
		await page.keyboard.type(name);
		await page.keyboard.press('Enter');
		await added;
	};
	await expect(viewer.getByRole('heading', { name: 'beach.png' })).toBeVisible();

	await page.keyboard.press('t');
	await add('swimsuit');
	await expect(viewer.getByRole('button', { name: 'Remove swimsuit' })).toBeVisible();

	const adding = await holdNext(page, 'POST', (url) => /\/images\/\d+\/tags$/.test(url.pathname));
	const takenOff = page.waitForResponse((response) => response.request().method() === 'DELETE');
	await page.keyboard.type('bikini');
	await page.keyboard.press('Enter');
	await page.keyboard.press('Backspace');
	adding.release();
	await takenOff;
	await expect(viewer.getByRole('link', { name: 'bikini', exact: true })).toHaveCount(0);
	await expect(viewer.getByRole('button', { name: 'Remove swimsuit' })).toBeVisible();

	await add('bikini');
	await expect(viewer.getByRole('img', { name: 'Implied by bikini' })).toBeVisible();
	await expect(viewer.getByRole('button', { name: 'Remove swimsuit' })).toHaveCount(0);
	await viewer.getByRole('button', { name: 'Remove bikini' }).click();
	await expect(viewer.getByRole('img', { name: 'Implied by bikini' })).toHaveCount(0);
	await viewer.getByRole('button', { name: 'Remove swimsuit' }).click();
	await expect(viewer.getByRole('listitem').filter({ hasText: 'swimsuit' })).toHaveCount(0);

	await viewer.getByRole('combobox', { name: 'Add a tag' }).click();
	await add('bikini');
	await add('swimsuit');
	await page.keyboard.press('Backspace');
	await expect(viewer.getByRole('link', { name: 'bikini', exact: true })).toHaveCount(0);
	await expect(viewer.getByRole('button', { name: 'Remove swimsuit' })).toBeVisible();
	await page.keyboard.press('ControlOrMeta+z');
	await expect(viewer.getByRole('img', { name: 'Implied by bikini' })).toBeVisible();

	await page.keyboard.press('Escape');
	await page.keyboard.press('Escape');
	await expect(viewer).toHaveCount(0);
	await page.getByRole('link', { name: 'beach.png' }).click({ modifiers: ['ControlOrMeta'] });
	await expect(panel.getByRole('img', { name: 'Implied by bikini' })).toBeVisible();
	await expect(panel.getByRole('button', { name: 'Remove swimsuit' })).toHaveCount(0);
	await panel.getByRole('button', { name: 'Remove bikini' }).click();
	await expect(panel.getByRole('button', { name: 'Remove swimsuit' })).toBeVisible();
});

test("on the tags page, the parent and child fields leave out what can't be added, an implication gives images the tag it implies, renaming onto another tag merges them, deleting takes a tag off its images, and a new tag goes in the category chosen", async ({ page, kura }) => {
	const folder = await kura.folder('teyvat');
	await kura.image(folder, 'first.png', 'maroon', '300x200');
	await kura.image(folder, 'second.png', 'olive', '200x200');
	const libraryId = await addLibrary(page, folder, 2);
	const images = await imageIds(page, libraryId);
	for (const [file, name] of [['first.png', 'character:hu_tao'], ['second.png', 'hutao']]) {
		expect((await page.request.post(`/api/libraries/${libraryId}/images/${images[file]}/tags`, { data: { name } })).status()).toBe(200);
	}
	await page.goto('/libraries/teyvat');

	await page.getByRole('link', { name: 'Tags', exact: true }).click();

	await expect(page).toHaveTitle('teyvat tags | kura');
	const tags = page.getByRole('main').getByRole('listitem');
	await expect(tags).toHaveCount(2);
	await page.getByRole('searchbox', { name: 'Search tags' }).fill('hut');
	await expect(tags).toHaveCount(1);
	await expect(tags.first()).toContainText('hutao');
	await page.getByRole('searchbox', { name: 'Search tags' }).fill('');
	await tags.getByRole('link', { name: 'hu_tao', exact: true }).click();
	await expect(page).toHaveTitle('hu_tao | kura');
	await page.getByRole('combobox', { name: 'Add a parent' }).click();
	await page.keyboard.type('hu');
	await expect(page.getByRole('option', { name: /hutao/ })).toBeVisible();
	await expect(page.getByRole('option', { name: /hu_tao/ })).toHaveCount(0);
	await page.keyboard.press('Backspace');
	await page.keyboard.press('Backspace');
	await page.keyboard.type('series:genshin_impact');
	await page.keyboard.press('Enter');
	await expect(page.getByRole('region', { name: 'Parents' }).getByRole('link', { name: 'genshin_impact', exact: true })).toBeVisible();
	await page.getByRole('combobox', { name: 'Add a child' }).click();
	await page.keyboard.type('genshin_impact');
	await page.keyboard.press('Enter');
	await expect(page.getByText('genshin_impact → hu_tao → genshin_impact would make a loop')).toBeVisible();

	await page.getByRole('region', { name: 'Images' }).getByRole('link', { name: 'first.png' }).click();

	const viewer = page.getByRole('dialog');
	const genshinImpact = viewer.getByRole('listitem').filter({ has: page.getByRole('link', { name: 'genshin_impact', exact: true }) });
	await genshinImpact.getByRole('img').hover();
	await expect(page.getByRole('tooltip')).toHaveText('Implied by hu_tao');
	await page.keyboard.press('Escape');
	await expect(page).toHaveTitle('hu_tao | kura');
	await page.getByRole('link', { name: 'Tags', exact: true }).click();
	await tags.getByRole('link', { name: 'hutao', exact: true }).click();
	await page.getByLabel('Name').fill('hu_tao');
	await page.getByRole('button', { name: 'Save' }).click();
	const merging = page.getByRole('alertdialog');
	await expect(merging).toContainText('Merge hutao into hu_tao?');
	const deleteTag = page.getByRole('main').getByRole('button', { name: 'Delete' });
	const merge = await holdNext(page, 'PATCH', (url) => /\/tags\/\d+$/.test(url.pathname));
	await merging.getByRole('button', { name: 'Merge' }).click();
	await merge.sent;
	await expect(merging).toHaveCount(0);
	await deleteTag.focus();
	await page.keyboard.press('Enter');
	await expect(page.getByRole('alertdialog')).toHaveCount(0);
	merge.release();

	await expect(page).toHaveTitle('hu_tao | kura');
	await expect(page.getByRole('main')).toContainText('Character · 2 images');
	const aliases = page.getByRole('region', { name: 'Aliases' });
	await expect(aliases).toContainText('hutao');
	await aliases.getByRole('button', { name: 'Remove the alias hutao' }).focus();
	await page.keyboard.press('Enter');
	await expect(aliases.getByRole('textbox', { name: 'Add an alias' })).toBeFocused();
	const parents = page.getByRole('region', { name: 'Parents' });
	await parents.getByRole('button', { name: 'Stop implying genshin_impact' }).focus();
	await page.keyboard.press('Enter');
	await expect(parents.getByRole('combobox', { name: 'Add a parent' })).toBeFocused();
	const children = page.getByRole('region', { name: 'Children' });
	await children.getByRole('combobox', { name: 'Add a child' }).click();
	await page.keyboard.type('genshin_impact');
	await page.keyboard.press('Enter');
	await expect(children.getByRole('button', { name: 'Stop genshin_impact implying it' })).toBeVisible();
	await children.getByRole('button', { name: 'Stop genshin_impact implying it' }).focus();
	await page.keyboard.press('Enter');
	await expect(children.getByRole('combobox', { name: 'Add a child' })).toBeFocused();
	const held = await holdNext(page, 'DELETE', (url) => /\/tags\/\d+$/.test(url.pathname));
	await deleteTag.click();
	const deleting = page.getByRole('alertdialog');
	await expect(deleting).toContainText('It comes off its 2 images');
	await deleting.getByRole('button', { name: 'Delete' }).click();
	await held.sent;
	await expect(deleting).toHaveCount(0);
	await expect(deleteTag).toBeFocused();
	await page.keyboard.press('Enter');
	await expect(deleting).toHaveCount(0);
	await page.getByLabel('Description').fill('Typed as it goes.');
	await expect(page.getByRole('button', { name: 'Save' })).toBeDisabled();
	held.release();

	await expect(page).toHaveTitle('teyvat tags | kura');
	await expect(tags).toHaveCount(1);
	await expect(tags.first()).toContainText('genshin_impact');
	await expect(tags.first()).toContainText('0 images');
	await page.getByRole('button', { name: 'New tag' }).click();
	const adding = page.getByRole('dialog');
	await adding.getByLabel('Name').fill('Raiden Shogun');
	await adding.getByRole('button', { name: 'Category' }).click();
	await page.getByRole('menuitemradio', { name: 'Character' }).click();
	await adding.getByRole('button', { name: 'Make tag' }).click();

	await expect(page).toHaveTitle('raiden_shogun | kura');
	await expect(page.getByRole('main')).toContainText('Character · 0 images');
});

test("an image opened from a tag's page steps through the tag's images, and Esc goes back to the tag's page (regression: previous and next were the whole library's)", async ({ page, kura }) => {
	const folder = await kura.folder('genshin');
	await kura.images(folder, 'frame-%03d.png', 5);
	const libraryId = await addLibrary(page, folder, 5);
	const images = await imageIds(page, libraryId);
	const newest = Object.keys(images).sort((a, b) => images[b] - images[a]);
	const tagged = [newest[0], newest[2], newest[4]];
	let tagId = 0;
	for (const file of tagged) {
		const response = await page.request.post(`/api/libraries/${libraryId}/images/${images[file]}/tags`, { data: { name: 'bikini' } });
		tagId = ((await response.json()) as { tagId: number }).tagId;
	}
	await page.goto(`/libraries/genshin/tags/${tagId}`);
	const viewer = page.getByRole('dialog');

	await page.getByRole('region', { name: 'Images' }).getByRole('link', { name: tagged[0] }).click();

	await expect(viewer.getByRole('heading', { name: tagged[0] })).toBeVisible();
	await page.keyboard.press('ArrowRight');
	await expect(viewer.getByRole('heading', { name: tagged[1] })).toBeVisible();
	await page.keyboard.press('ArrowRight');
	await expect(viewer.getByRole('heading', { name: tagged[2] })).toBeVisible();
	await page.keyboard.press('ArrowLeft');
	await expect(viewer.getByRole('heading', { name: tagged[1] })).toBeVisible();
	await page.keyboard.press('Escape');
	await expect(page).toHaveTitle('bikini | kura');
});

test("a tag's unsaved changes stay while its aliases and implications change, and Save shows the name as saved (regression: adding a parent before saving put the category back to general, and a name saved in other capitals stayed as typed)", async ({ page, kura }) => {
	const folder = await kura.folder('archive');
	await kura.image(folder, 'asuna.png', 'navy');
	const libraryId = await addLibrary(page, folder, 1);
	const images = await imageIds(page, libraryId);
	const tagged = await page.request.post(`/api/libraries/${libraryId}/images/${images['asuna.png']}/tags`, { data: { name: 'asuna' } });
	const { tagId } = (await tagged.json()) as { tagId: number };
	await page.goto(`/libraries/archive/tags/${tagId}`);
	const save = page.getByRole('button', { name: 'Save' });

	await page.getByLabel('Name').fill('Asuna');
	await save.click();

	await expect(page.getByLabel('Name')).toHaveValue('asuna');
	await expect(save).toBeDisabled();
	await page.getByLabel('Name').fill('ichinose_asuna');
	await page.getByRole('region', { name: 'Tag', exact: true }).getByRole('button', { name: 'Category' }).click();
	await page.getByRole('menuitemradio', { name: 'Character' }).click();
	await page.getByRole('combobox', { name: 'Add a parent' }).click();
	await page.keyboard.type('series:blue_archive');
	await page.keyboard.press('Enter');
	await expect(page.getByRole('region', { name: 'Parents' }).getByRole('link', { name: 'blue_archive', exact: true })).toBeVisible();
	await save.click();

	await expect(page).toHaveTitle('ichinose_asuna | kura');
	await expect(page.getByRole('main')).toContainText('Character · 1 image');
});

test("the tags page and a tag's parents and children open a tag by its name and its images by their count, and Least images lists unused tags first", async ({ page, kura }) => {
	const folder = await kura.folder('teyvat');
	await kura.image(folder, 'first.png', 'maroon', '300x200');
	await kura.image(folder, 'second.png', 'olive', '200x200');
	const libraryId = await addLibrary(page, folder, 2);
	const images = await imageIds(page, libraryId);
	for (const [file, name] of [['first.png', 'hu_tao'], ['first.png', 'smile'], ['second.png', 'smile']]) {
		expect((await page.request.post(`/api/libraries/${libraryId}/images/${images[file]}/tags`, { data: { name } })).status()).toBe(200);
	}
	const huTao = (await (await page.request.get(`/api/libraries/${libraryId}/tags/find?name=hu_tao`)).json()) as { id: number };
	expect((await page.request.post(`/api/libraries/${libraryId}/tags/${huTao.id}/parents`, { data: { name: 'genshin_impact' } })).ok()).toBe(true);
	expect((await page.request.post(`/api/libraries/${libraryId}/tags/${huTao.id}/children`, { data: { name: 'boo_tao' } })).ok()).toBe(true);
	await page.goto('/libraries/teyvat/tags');
	const tags = page.getByRole('main').getByRole('listitem');
	const row = (name: string) => tags.filter({ has: page.getByRole('link', { name, exact: true }) });
	await expect(tags.first()).toContainText('smile');

	await page.getByRole('button', { name: 'Most images' }).click();
	await page.getByRole('menuitemradio', { name: 'Least images' }).click();

	await expect(tags.first()).toContainText('boo_tao');
	await expect(tags.last()).toContainText('smile');
	await expect(page).toHaveURL(/sort=least/);
	await expect(row('boo_tao')).toContainText('0 images');
	await expect(row('boo_tao').getByRole('link')).toHaveCount(1);
	await row('hu_tao').getByRole('link', { name: '1 image' }).click();
	await expect(page).toHaveURL(/\/libraries\/teyvat\?q=hu_tao$/);
	await expect(page.getByRole('link', { name: 'first.png' })).toBeVisible();
	await expect(page.getByRole('link', { name: 'second.png' })).toHaveCount(0);
	await page.goBack();
	await row('hu_tao').getByRole('link', { name: 'hu_tao', exact: true }).click();
	await expect(page).toHaveTitle('hu_tao | kura');

	const parents = page.getByRole('region', { name: 'Parents' });
	const children = page.getByRole('region', { name: 'Children' });
	await expect(children.getByRole('listitem').getByRole('link')).toHaveCount(1);
	await children.getByRole('link', { name: 'boo_tao', exact: true }).click();
	await expect(page).toHaveTitle('boo_tao | kura');
	await parents.getByRole('link', { name: 'hu_tao', exact: true }).click();
	await expect(page).toHaveTitle('hu_tao | kura');
	await parents.getByRole('link', { name: '1 image' }).click();
	await expect(page).toHaveURL(/\/libraries\/teyvat\?q=genshin_impact$/);
});

test("deleting from the tags page: an unused tag goes at once and one with images is asked about, the focus moves to the next tag's Delete, a failure keeps the tag and the focus, and the second click of a double-click doesn't delete the tag that moved up", async ({ page, kura }) => {
	const folder = await kura.folder('teyvat');
	await kura.image(folder, 'first.png', 'maroon', '300x200');
	const libraryId = await addLibrary(page, folder, 1);
	const images = await imageIds(page, libraryId);
	for (const name of ['ahoge', 'bow', 'cape', 'dress']) {
		expect((await page.request.post(`/api/libraries/${libraryId}/tags`, { data: { name } })).ok()).toBe(true);
	}
	expect((await page.request.post(`/api/libraries/${libraryId}/images/${images['first.png']}/tags`, { data: { name: 'smile' } })).status()).toBe(200);
	await page.goto('/libraries/teyvat/tags?sort=least');
	const tags = page.getByRole('main').getByRole('listitem');
	const remove = (name: string) => page.getByRole('button', { name: `Delete ${name}` });
	const dialog = page.getByRole('alertdialog');
	await expect(tags).toHaveCount(5);
	let fail = true;
	await page.route('**/api/libraries/*/tags/*', async (route) => {
		if (route.request().method() !== 'DELETE') return route.continue();
		await new Promise((resolve) => setTimeout(resolve, 300));
		if (fail) return route.fulfill({ status: 500, json: { error: "Couldn't delete the tag." } });
		return route.continue();
	});

	await remove('ahoge').focus();
	await page.keyboard.press('Enter');
	await expect(remove('ahoge')).toBeDisabled();
	await expect(page.getByText("Couldn't delete the tag.")).toBeVisible();
	await expect(remove('ahoge')).toBeFocused();
	fail = false;
	await page.keyboard.press('Enter');

	await expect(remove('bow')).toBeFocused();
	await expect(tags).toHaveCount(4);
	await expect(dialog).toHaveCount(0);
	await expect(page.getByText("Couldn't delete the tag.")).toHaveCount(0);
	await expect(page.getByText('4 tags')).toBeVisible();

	const box = await remove('bow').boundingBox();
	if (!box) throw new Error('Delete has no box');
	const spot = { x: box.x + box.width / 2, y: box.y + box.height / 2 };
	await page.mouse.click(spot.x, spot.y);
	await expect(tags).toHaveCount(3);
	await page.mouse.down({ clickCount: 2 });
	await page.mouse.up({ clickCount: 2 });
	await expect(remove('cape')).toBeEnabled();
	await page.mouse.click(spot.x, spot.y);
	await expect(remove('cape')).toHaveCount(0);
	await expect(tags).toHaveCount(2);

	await remove('smile').focus();
	await page.keyboard.press('Enter');
	await expect(dialog).toContainText('Delete smile?');
	await dialog.getByRole('button', { name: 'Cancel' }).click();
	await expect(remove('smile')).toBeFocused();
	await page.keyboard.press('Enter');
	await dialog.getByRole('button', { name: 'Delete' }).click();
	await expect(dialog).toHaveCount(0);
	await expect(remove('smile')).toHaveCount(0);
	await expect(remove('dress')).toBeFocused();
	await page.keyboard.press('Enter');

	await expect(page.getByText('No tags yet')).toBeVisible();
	await expect(page.getByRole('searchbox', { name: 'Search tags' })).toBeFocused();
});

test("on the tags page a held Enter deletes one tag, a tag given to an image since the list loaded is asked about, and deleting a tag brings the counts of those it implied up to date", async ({ page, kura }) => {
	const folder = await kura.folder('teyvat');
	await kura.image(folder, 'first.png', 'maroon', '300x200');
	const libraryId = await addLibrary(page, folder, 1);
	const images = await imageIds(page, libraryId);
	const give = async (name: string) => {
		expect((await page.request.post(`/api/libraries/${libraryId}/images/${images['first.png']}/tags`, { data: { name } })).status()).toBe(200);
	};
	for (const name of ['ahoge', 'bow', 'cape']) {
		expect((await page.request.post(`/api/libraries/${libraryId}/tags`, { data: { name } })).ok()).toBe(true);
	}
	await give('hu_tao');
	const huTao = (await (await page.request.get(`/api/libraries/${libraryId}/tags/find?name=hu_tao`)).json()) as { id: number };
	expect((await page.request.post(`/api/libraries/${libraryId}/tags/${huTao.id}/parents`, { data: { name: 'genshin_impact' } })).ok()).toBe(true);
	await page.goto('/libraries/teyvat/tags?sort=name');
	const tags = page.getByRole('main').getByRole('listitem');
	const row = (name: string) => tags.filter({ has: page.getByRole('link', { name, exact: true }) });
	const remove = (name: string) => page.getByRole('button', { name: `Delete ${name}` });
	const dialog = page.getByRole('alertdialog');
	await expect(row('genshin_impact')).toContainText('1 image');

	await remove('ahoge').focus();
	await page.keyboard.down('Enter');
	await expect(remove('bow')).toBeFocused();
	await page.keyboard.down('Enter');
	await page.keyboard.down('Enter');
	await page.keyboard.up('Enter');
	await give('bow');
	await page.keyboard.press('Enter');

	await expect(dialog).toContainText('Delete bow?');
	await expect(dialog).toContainText('It comes off its image');
	await dialog.getByRole('button', { name: 'Cancel' }).click();
	await expect(remove('bow')).toBeFocused();
	await expect(row('bow')).toContainText('1 image');

	const deleting = await holdNext(page, 'DELETE', (url) => /\/tags\/\d+$/.test(url.pathname));
	await remove('hu_tao').click();
	await dialog.getByRole('button', { name: 'Delete' }).click();
	await deleting.sent;
	await expect(dialog).toHaveCount(0);
	await expect(remove('hu_tao')).toBeDisabled();
	deleting.release();

	await expect(row('hu_tao')).toHaveCount(0);
	await expect(row('genshin_impact')).toContainText('0 images');
	await expect(tags).toHaveCount(3);
});

test("tags that can't be loaded as one is typed say so in the search box and the tag field, until typing on finds them (regression: they said no tags match, and the tag field that Enter makes a new one)", async ({ page, kura }) => {
	const folder = await kura.folder('lookup');
	await kura.image(folder, 'a.png', 'red', '300x200');
	const libraryId = await addLibrary(page, folder, 1);
	expect((await page.request.post(`/api/libraries/${libraryId}/tags`, { data: { name: 'long_hair', categoryId: null } })).ok()).toBe(true);
	const failing = (url: URL): boolean => url.pathname.endsWith('/tags/autocomplete');
	const failed = page.getByText("Couldn't load the tags that match. The disk is full.");
	const fail = (): Promise<unknown> => page.route(failing, (route) => route.fulfill({ status: 500, json: { error: 'The disk is full.' } }));
	await page.goto(`/libraries/${libraryId}`);

	await fail();
	await page.getByRole('combobox', { name: 'Search' }).click();
	await page.keyboard.type('long');
	await expect(failed).toBeVisible();
	await page.unroute(failing);
	await page.keyboard.type('_');
	await expect(page.getByRole('option', { name: /long_hair/ })).toBeVisible();
	await expect(failed).toBeHidden();

	await page.goto(`/libraries/${libraryId}`);
	await page.getByRole('link', { name: /^a\.png/ }).click();
	await expect(page.getByRole('heading', { name: 'a.png' })).toBeVisible();
	await fail();
	await page.keyboard.press('t');
	await page.keyboard.type('long');
	await expect(failed).toBeVisible();
	await expect(page.getByText('No tags match')).toBeHidden();
	await page.unroute(failing);
	await page.keyboard.type('_');
	await expect(page.getByRole('option', { name: /long_hair/ })).toBeVisible();
});

test("New tag from the tags page filtered by a category that's been deleted starts in the default one (regression: it had no category and couldn't be made)", async ({ page, kura }) => {
	const libraryId = await addLibrary(page, await kura.folder('empty'), 0);
	const categories = (await (await page.request.get(`/api/libraries/${libraryId}/categories`)).json()) as { id: number; name: string; default: boolean }[];
	const artist = categories.find((category) => category.name === 'artist')!;
	const general = categories.find((category) => category.default)!;
	expect((await page.request.delete(`/api/libraries/${libraryId}/categories/${artist.id}?moveTagsTo=${general.id}`)).ok()).toBe(true);
	await page.goto(`/libraries/${libraryId}/tags?category=${artist.id}`);

	await page.getByRole('button', { name: 'New tag' }).click();
	await page.getByRole('dialog').getByLabel('Name').fill('smile');
	await page.getByRole('dialog').getByRole('button', { name: 'Make tag' }).click();

	await expect(page).toHaveTitle('smile | kura');
	await expect(page.getByRole('main')).toContainText('General · 0 images');
});

test("a tag's images stay shown while its aliases change, a half-typed alias and the error of one still being added stay off the next tag's page, and a merge into a tag renamed since renames this one, keeping its unsaved category (regression: the images flashed to placeholders, the alias carried over, and the page kept the old name)", async ({ page, kura }) => {
	const folder = await kura.folder('teyvat');
	await kura.image(folder, 'first.png', 'maroon');
	const libraryId = await addLibrary(page, folder, 1);
	const image = (await imageIds(page, libraryId))['first.png'];
	const ids: Record<string, number> = {};
	for (const name of ['hutao', 'hu_tao']) {
		const tagged = await page.request.post(`/api/libraries/${libraryId}/images/${image}/tags`, { data: { name } });
		ids[name] = ((await tagged.json()) as { tagId: number }).tagId;
	}
	const parent = await page.request.post(`/api/libraries/${libraryId}/tags/${ids['hutao']}/parents`, { data: { name: 'genshin_impact' } });
	expect(parent.ok()).toBe(true);
	await page.goto(`/libraries/${libraryId}/tags/${ids['hutao']}`);
	const alias = page.getByRole('textbox', { name: 'Add an alias' });
	const tile = await page.getByRole('region', { name: 'Images' }).getByRole('img', { name: 'first.png' }).elementHandle();

	await alias.fill('walnut');
	await page.keyboard.press('Enter');
	await page.getByRole('button', { name: 'Remove the alias walnut' }).click();
	await expect(page.getByRole('button', { name: 'Remove the alias walnut' })).toHaveCount(0);

	expect(await tile!.evaluate((element) => element.isConnected)).toBe(true);
	const adding = await holdNext(page, 'POST', (url) => url.pathname.endsWith('/aliases'));
	await alias.fill('hu_tao');
	await page.keyboard.press('Enter');
	await adding.sent;
	await page.getByRole('region', { name: 'Parents' }).getByRole('link', { name: 'genshin_impact', exact: true }).click();
	await expect(page).toHaveTitle('genshin_impact | kura');
	await expect(alias).toHaveValue('');
	await alias.fill('genshin');
	const refused = page.waitForResponse((response) => response.url().endsWith('/aliases') && response.status() === 409);
	adding.release();
	await (await refused).finished();
	await page.keyboard.press('Enter');
	await expect(page.getByRole('button', { name: 'Remove the alias genshin' })).toBeVisible();
	await expect(page.getByText("Couldn't")).toHaveCount(0);

	await page.getByRole('region', { name: 'Children' }).getByRole('link', { name: 'hutao', exact: true }).click();
	await expect(page).toHaveTitle('hutao | kura');
	await page.getByRole('region', { name: 'Tag', exact: true }).getByRole('button', { name: 'Category' }).click();
	await page.getByRole('menuitemradio', { name: 'Character' }).click();
	await page.getByLabel('Name').fill('hu_tao');
	await page.getByRole('button', { name: 'Save' }).click();
	const merging = page.getByRole('alertdialog');
	await expect(merging).toContainText('Merge hutao into hu_tao?');
	const renamed = await page.request.patch(`/api/libraries/${libraryId}/tags/${ids['hu_tao']}`, { data: { name: 'walnut_girl' } });
	expect(renamed.ok()).toBe(true);
	await merging.getByRole('button', { name: 'Merge' }).click();

	await expect(page.getByRole('heading', { name: 'hu_tao', level: 1 })).toBeVisible();
	await expect(page).toHaveTitle('hu_tao | kura');
	await expect(page.getByRole('main')).toContainText('General · 1 image');
	await page.getByRole('button', { name: 'Save' }).click();
	await expect(page.getByRole('main')).toContainText('Character · 1 image');
});

test("a rename still being looked up when another tag opens saves what was chosen for the first tag, leaves the second one's Save working, and an error from the first visit stays off the tag when it's opened again (regression: the first tag was given the second one's category and description)", async ({ page, kura }) => {
	const libraryId = await addLibrary(page, await kura.folder('empty'), 0);
	const ids: Record<string, number> = {};
	for (const name of ['hutao', 'genshin_impact']) {
		const made = await page.request.post(`/api/libraries/${libraryId}/tags`, { data: { name } });
		ids[name] = ((await made.json()) as { id: number }).id;
	}
	const hutao = `/api/libraries/${libraryId}/tags/${ids['hutao']}`;
	expect((await page.request.post(`${hutao}/parents`, { data: { name: 'genshin_impact' } })).ok()).toBe(true);
	await page.goto(`/libraries/${libraryId}/tags/${ids['hutao']}`);
	const alias = page.getByRole('textbox', { name: 'Add an alias' });
	const save = page.getByRole('button', { name: 'Save' });
	const parent = page.getByRole('region', { name: 'Parents' }).getByRole('link', { name: 'genshin_impact', exact: true });
	const child = page.getByRole('region', { name: 'Children' }).getByRole('link', { name: /^hu_?tao$/ });

	const adding = await holdNext(page, 'POST', (url) => url.pathname.endsWith('/aliases'));
	await alias.fill('genshin_impact');
	await page.keyboard.press('Enter');
	const refused = await adding.sent;
	await parent.click();
	await expect(page).toHaveTitle('genshin_impact | kura');
	await child.click();
	await expect(page).toHaveTitle('hutao | kura');
	await alias.fill('walnut');
	adding.release();
	await (await refused.response())!.finished();
	await page.getByLabel('Description').fill('Director of the funeral parlor');
	await expect(alias).toHaveValue('walnut');
	await expect(page.getByText("Couldn't")).toHaveCount(0);

	const finding = await holdNext(page, 'GET', (url) => url.pathname.endsWith('/tags/find'));
	await page.getByLabel('Name').fill('hu_tao');
	await save.click();
	await finding.sent;
	await parent.click();
	await expect(page).toHaveTitle('genshin_impact | kura');
	await page.getByLabel('Description').fill('A game');
	await expect(save).toBeEnabled();
	finding.release();

	await expect
		.poll(async () => {
			const details = (await (await page.request.get(hutao)).json()) as { tag: { name: string }; description: string };
			return [details.tag.name, details.description];
		})
		.toEqual(['hu_tao', 'Director of the funeral parlor']);
	await expect(page).toHaveTitle('genshin_impact | kura');
	await expect(page.getByLabel('Description')).toHaveValue('A game');
});

test("a tag's images stay shown while the ones a new child brings load (regression: they flashed to placeholders)", async ({ page, kura }) => {
	const folder = await kura.folder('teyvat');
	await kura.image(folder, 'first.png', 'maroon');
	await kura.image(folder, 'second.png', 'navy');
	const libraryId = await addLibrary(page, folder, 2);
	const images = await imageIds(page, libraryId);
	const tagged = await page.request.post(`/api/libraries/${libraryId}/images/${images['first.png']}/tags`, { data: { name: 'genshin_impact' } });
	const { tagId } = (await tagged.json()) as { tagId: number };
	expect((await page.request.post(`/api/libraries/${libraryId}/images/${images['second.png']}/tags`, { data: { name: 'zhongli' } })).ok()).toBe(true);
	await page.goto(`/libraries/${libraryId}/tags/${tagId}`);
	const shown = page.getByRole('region', { name: 'Images' }).getByRole('img');
	await expect(shown).toHaveCount(1);
	const loading = await holdNext(page, 'GET', (url) => url.pathname.endsWith('/images') && url.searchParams.has('tag'));

	await page.getByLabel('Add a child').fill('zhongli');
	await page.keyboard.press('Enter');
	await loading.sent;

	await expect(page.getByRole('main')).toContainText('2 images');
	await expect(shown).toHaveCount(1);
	loading.release();
	await expect(shown).toHaveCount(2);
});
