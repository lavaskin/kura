import { existsSync } from 'node:fs';
import { copyFile, mkdir, utimes } from 'node:fs/promises';
import path from 'node:path';
import { addLibrary, expect, holdNext, imageIds, test } from './fixtures';

const HOUR = 60 * 60;

async function copied(original: string, folder: string, relativePath: string): Promise<string> {
	const copy = path.join(folder, relativePath);
	await mkdir(path.dirname(copy), { recursive: true });
	await copyFile(original, copy);
	const modified = Date.now() / 1000 - HOUR;
	await utimes(copy, modified, modified);
	return copy;
}

async function older(file: string): Promise<string> {
	const modified = Date.now() / 1000 - 2 * HOUR;
	await utimes(file, modified, modified);
	return file;
}

test('duplicates are listed with their files, and keeping one, keeping all and keeping the suggested files clear them', async ({ page, kura }) => {
	const folder = await kura.folder('pictures');
	const hutao = await older(await kura.image(folder, 'genshin/hu tao.png', 'red'));
	const hutaoCopy = await copied(hutao, folder, '_tosort/hu tao.png');
	const miku = await older(await kura.image(folder, 'vocaloid/miku.png', 'teal'));
	const mikuCopy = await copied(miku, folder, 'vocaloid/miku copy.png');
	const raiden = await older(await kura.image(folder, 'genshin/raiden.png', 'purple'));
	const raidenCopy = await copied(raiden, folder, 'downloads/raiden.png');
	const aru = await older(await kura.image(folder, 'blue archive/aru.png', 'orange'));
	const aruCopy = await copied(aru, folder, '_tosort/aru.png');
	await older(await kura.image(folder, 'single.png', 'white'));
	await addLibrary(page, folder, 5);
	await page.goto('/libraries/pictures');
	await page.getByRole('link', { name: 'Settings' }).click();
	const main = page.getByRole('main');
	const settings = main.getByRole('region', { name: 'Files' });
	const duplicates = settings.getByRole('link', { name: 'Open Duplicates' });
	const cards = main.getByRole('listitem').filter({ has: page.getByRole('button', { name: 'Keep all' }) });
	const card = (name: string) => cards.filter({ hasText: name });
	const file = (name: string, folderName: string) => card(name).getByRole('listitem').filter({ hasText: folderName });

	await expect(settings).toContainText('4 images are saved more than once.');
	await duplicates.click();

	await expect(page).toHaveURL('/libraries/pictures/duplicates');
	await expect(page).toHaveTitle('pictures duplicates | kura');
	await expect(cards).toHaveCount(4);
	await expect(file('hu tao.png', 'genshin')).toContainText('Suggested');
	await expect(file('hu tao.png', '_tosort')).not.toContainText('Suggested');

	await file('hu tao.png', '_tosort').getByRole('button', { name: 'Keep this, delete the other' }).click();

	await expect(cards).toHaveCount(3);
	await expect(card('hu tao.png')).toHaveCount(0);
	await expect(page.locator(':focus')).toHaveAccessibleName('Keep this, delete the other');
	expect(existsSync(hutaoCopy)).toBe(true);
	expect(existsSync(hutao)).toBe(false);
	expect(existsSync(path.join(kura.trash, 'files', 'hu tao.png'))).toBe(true);

	await card('miku.png').getByRole('button', { name: 'Keep all' }).click();

	await expect(cards).toHaveCount(2);
	expect(existsSync(miku) && existsSync(mikuCopy)).toBe(true);
	await main.getByRole('link', { name: 'Settings', exact: true }).click();
	await expect(page).toHaveURL('/libraries/pictures/settings');
	await expect(settings).toContainText('2 images are saved more than once.');
	await duplicates.click();

	await main.getByRole('button', { name: 'Keep the suggested files' }).click();
	const dialog = page.getByRole('alertdialog');
	await expect(dialog).toContainText('Each of the 2 images keeps its suggested file, and their other 2 files go to the trash.');
	await dialog.getByRole('button', { name: 'Delete 2 files' }).click();

	await expect(main.getByRole('heading', { name: 'No duplicates' })).toBeVisible();
	await expect(main.getByRole('link', { name: 'Settings', exact: true })).toBeFocused();
	expect([existsSync(raiden), existsSync(raidenCopy), existsSync(aru), existsSync(aruCopy)]).toEqual([true, false, true, false]);
	expect(existsSync(path.join(kura.trash, 'files', 'raiden.png'))).toBe(true);
	expect(existsSync(path.join(kura.trash, 'files', 'aru.png'))).toBe(true);
	await main.getByRole('link', { name: 'Settings', exact: true }).click();
	await expect(settings).toContainText('Every image in this library has one file, or keeps all of its files, and none looks like another.');
	await expect(duplicates).toHaveCount(0);
	await main.getByRole('link', { name: 'pictures', exact: true }).click();
	await expect(main.getByRole('link', { name: /^miku/ })).toBeVisible();
});

test("similar images are found from the viewer and listed in pairs, compared, kept with the other's tags and rating, or marked not duplicates, hidden by safe mode unless rated general or sensitive (regression: safe mode showed their thumbnails)", async ({ page, kura }) => {
	const folder = await kura.folder('pictures');
	const hutao = await kura.picture(folder, 'genshin/hu tao.png', 'testsrc2');
	const small = await kura.resized(folder, hutao, 'downloads/hu tao small.jpg', '320x240');
	const raiden = await kura.resized(folder, hutao, 'genshin/raiden.png', '640x480', true);
	await kura.resized(folder, raiden, 'downloads/raiden.webp', '400x300');
	await kura.picture(folder, 'mandelbrot.png', 'mandelbrot');
	await addLibrary(page, folder, 5);
	const ids = await imageIds(page, 'pictures');
	expect((await page.request.post(`/api/libraries/pictures/images/${ids['hu tao small.jpg']}/tags`, { data: { name: 'character:hu_tao' } })).ok()).toBe(true);
	expect((await page.request.patch('/api/libraries/pictures/images', { data: { ids: [ids['hu tao small.jpg']], rating: 'explicit' } })).ok()).toBe(true);
	expect((await page.request.patch('/api/libraries/pictures/images', { data: { ids: [ids['hu tao.png']], rating: 'general' } })).ok()).toBe(true);
	const main = page.getByRole('main');
	const settings = main.getByRole('region', { name: 'Files' });

	await page.goto('/libraries/pictures/settings');
	await expect(settings).toContainText('2 pairs of images look alike.');

	await page.goto(`/libraries/pictures/images/${ids['raiden.png']}`);
	await page.getByRole('link', { name: 'Similar images' }).click();

	await expect(page).toHaveURL(`/libraries/pictures?q=similar:${ids['raiden.png']}`);
	await expect(main.getByRole('link', { name: /^raiden/ })).toHaveCount(2);

	await page.goto('/libraries/pictures/settings');
	await settings.getByRole('link', { name: 'Open Duplicates' }).click();
	await page.getByRole('switch', { name: 'Safe mode' }).click();
	const pairs = main.getByRole('listitem').filter({ has: page.getByRole('button', { name: 'Not duplicates' }) });
	const pair = (name: string) => pairs.filter({ hasText: name });
	const image = (name: string) => pairs.getByRole('listitem').filter({ hasText: name });

	await expect(pairs).toHaveCount(2);
	await expect(image('hu tao.png')).toContainText('Suggested');
	await expect(image('hu tao.png')).toContainText('640 × 480');
	await expect(image('hu tao small.jpg')).toContainText('320 × 240');
	await expect(image('hu tao small.jpg')).toContainText('JPEG');
	await expect(image('hu tao small.jpg')).not.toContainText('Suggested');
	await expect(image('hu tao small.jpg').getByRole('img', { name: 'hu tao small.jpg, hidden by safe mode' })).toBeVisible();
	await expect(image('hu tao.png').getByRole('img', { name: 'hu tao.png', exact: true })).toBeVisible();
	await expect(image('raiden.webp').getByRole('img', { name: 'raiden.webp, hidden by safe mode' })).toBeVisible();

	const identical = ((await (await page.request.get('/api/libraries/pictures/similar')).json()) as { alike: number }[]).filter(
		(listed) => listed.alike === 100,
	).length;
	const cutoff = main.getByRole('slider', { name: 'Alike at least 75%' });
	await cutoff.focus();
	await page.keyboard.press('End');

	await expect(main.getByRole('slider', { name: 'Alike at least 100%' })).toBeFocused();
	await expect(pairs).toHaveCount(identical);
	await expect.poll(async () => ((await (await page.request.get('/api/libraries/pictures')).json()) as { similarCount: number }).similarCount).toBe(identical);

	await page.keyboard.press('Home');

	await expect(pairs).toHaveCount(2);
	await expect.poll(async () => ((await (await page.request.get('/api/libraries/pictures')).json()) as { similarAlike: number }).similarAlike).toBe(70);
	await pair('hu tao.png').getByRole('button', { name: 'Overlaid' }).click();

	await expect(pair('hu tao.png').getByRole('slider', { name: 'Blend between them' })).toBeVisible();
	await expect(pair('hu tao.png').getByRole('img')).toHaveCount(2);

	await image('hu tao.png').getByRole('button', { name: 'Keep this, delete the other' }).click();

	await expect(pairs).toHaveCount(1);
	await expect(page.locator(':focus')).toHaveAccessibleName('Keep this, delete the other');
	expect(existsSync(small)).toBe(false);
	expect(existsSync(path.join(kura.trash, 'files', 'hu tao small.jpg'))).toBe(true);

	await pair('raiden.png').getByRole('button', { name: 'Not duplicates' }).click();

	await expect(main.getByRole('heading', { name: 'No duplicates' })).toBeVisible();
	await page.goto(`/libraries/pictures/images/${ids['hu tao.png']}`);
	await expect(page.getByRole('link', { name: 'hu_tao', exact: true })).toBeVisible();
	await expect(page.getByRole('button', { name: 'Explicit', pressed: true })).toBeVisible();
	await expect(page.getByRole('link', { name: 'Similar images' })).toHaveCount(0);
});

test('the similar images cut-off is saved where it was left when it moves during a save (regressions: it jumped back to the value saved, and moved back to that value it was never saved)', async ({ page, kura }) => {
	const folder = await kura.folder('pictures');
	const hutao = await kura.picture(folder, 'hu tao.png', 'testsrc2');
	await kura.resized(folder, hutao, 'hu tao small.jpg', '320x240');
	await addLibrary(page, folder, 2);
	const saving = await holdNext(page, 'PATCH', (url) => url.pathname === '/api/libraries/pictures');
	const main = page.getByRole('main');
	const similarAlike = async () => ((await (await page.request.get('/api/libraries/pictures')).json()) as { similarAlike: number }).similarAlike;

	await page.goto('/libraries/pictures/duplicates');
	await main.getByRole('slider', { name: 'Alike at least 75%' }).focus();
	await page.keyboard.press('End');
	await saving.sent;
	for (let step = 0; step < 25; step++) await page.keyboard.press('ArrowLeft');
	const firstSaved = page.waitForResponse((response) => response.request().method() === 'PATCH' && response.request().postDataJSON().similarAlike === 100);
	saving.release();
	await firstSaved;

	await expect(main.getByRole('slider', { name: 'Alike at least 75%' })).toBeFocused();
	await expect.poll(similarAlike).toBe(75);
	await expect(main.getByRole('slider', { name: 'Alike at least 75%' })).toBeFocused();

	await page.keyboard.press('ArrowLeft');

	await expect.poll(similarAlike).toBe(74);
});

test('a file saved again while Duplicates is loading is listed once it has loaded (regression: the change was dropped, and the page said there were none)', async ({ page, kura }) => {
	const folder = await kura.folder('pictures');
	const miku = await kura.image(folder, 'miku.png', 'teal');
	await addLibrary(page, folder, 1);
	let release = (): void => {};
	const released = new Promise<void>((resolve) => (release = resolve));
	let read = (): void => {};
	const readBefore = new Promise<void>((resolve) => (read = resolve));
	await page.route(
		(url) => url.pathname === '/api/libraries/pictures/duplicates',
		async (route) => {
			const response = await route.fetch();
			read();
			await released;
			await route.fulfill({ response });
		},
		{ times: 1 },
	);
	let similarLoads = 0;
	page.on('request', (request) => {
		if (new URL(request.url()).pathname === '/api/libraries/pictures/similar') similarLoads++;
	});
	await page.goto('/libraries/pictures/duplicates');
	await readBefore;
	await expect.poll(() => similarLoads).toBe(1);

	await copied(miku, folder, 'miku copy.png');
	await expect.poll(async () => ((await (await page.request.get('/api/libraries/pictures')).json()) as { duplicateCount: number }).duplicateCount, { timeout: 15_000 }).toBe(1);
	await expect.poll(() => similarLoads).toBeGreaterThan(1);
	release();

	await expect(page.getByRole('main').getByText('miku copy.png')).toBeVisible();
});

test('leaving Duplicates straight after moving the cut-off saves it, and leaving before Keep all answers logs no error (regressions: the cut-off was lost; NG0911 was logged)', async ({ page, kura }) => {
	const folder = await kura.folder('pictures');
	const hutao = await kura.picture(folder, 'hu tao.png', 'testsrc2');
	await kura.resized(folder, hutao, 'hu tao small.jpg', '320x240');
	const miku = await kura.image(folder, 'miku.png', 'teal');
	await copied(miku, folder, 'miku copy.png');
	await addLibrary(page, folder, 3);
	const errors: string[] = [];
	page.on('console', (message) => {
		if (message.type() === 'error') errors.push(message.text());
	});
	const main = page.getByRole('main');
	const settings = main.getByRole('link', { name: 'Settings', exact: true });
	const files = main.getByRole('region', { name: 'Files' });
	await page.goto('/libraries/pictures/duplicates');

	await main.getByRole('slider', { name: 'Alike at least 75%' }).focus();
	await page.keyboard.press('End');
	await settings.click();

	await expect(page).toHaveURL('/libraries/pictures/settings');
	await expect.poll(async () => ((await (await page.request.get('/api/libraries/pictures')).json()) as { similarAlike: number }).similarAlike).toBe(100);

	await files.getByRole('link', { name: 'Open Duplicates' }).click();
	const keeping = await holdNext(page, 'POST', (url) => url.pathname === '/api/libraries/pictures/duplicates/keep-all');
	await main.getByRole('button', { name: 'Keep all' }).click();
	await keeping.sent;
	await settings.click();
	await expect(files).toContainText('1 image is saved more than once');
	const kept = page.waitForResponse((response) => response.url().endsWith('/duplicates/keep-all'));
	keeping.release();
	await (await kept).finished();

	await expect(files).toContainText('Every image in this library has one file');
	expect(errors).toEqual([]);
});
