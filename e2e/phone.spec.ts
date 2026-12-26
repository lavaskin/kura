import { type CDPSession, type Locator, type Page } from '@playwright/test';
import { addLibrary, expect, imageIds, imageTiles, test } from './fixtures';

const FRAME = 1 / 60;
const HELD = 10;

interface Touch {
	x: number;
	y: number;
}

async function gesture(cdp: CDPSession, from: Touch[], to: Touch[], steps = 12): Promise<void> {
	const at = (step: number): Touch[] =>
		from.map((start, i) => ({ x: start.x + ((to[i].x - start.x) * step) / steps, y: start.y + ((to[i].y - start.y) * step) / steps }));
	const start = Date.now() / 1000;
	const time = (step: number): number => start + step * FRAME;
	await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: at(0), timestamp: time(0) });
	for (let step = 1; step <= steps; step++) {
		await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: at(step), timestamp: time(step) });
	}
	await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [], timestamp: time(steps + HELD) });
}

async function middleOf(locator: Locator): Promise<Touch> {
	const box = await locator.boundingBox();
	if (!box) throw new Error('It has no box to touch.');
	return { x: box.x + box.width / 2, y: box.y + box.height / 2 };
}

async function swipe(cdp: CDPSession, stage: Locator, by: number): Promise<void> {
	const middle = await middleOf(stage);
	await gesture(cdp, [{ x: middle.x - by / 2, y: middle.y }], [{ x: middle.x + by / 2, y: middle.y }]);
}

function scaleOf(image: Locator): Promise<number> {
	return image.evaluate((element) => new DOMMatrix(getComputedStyle(element).transform).a);
}

async function namesIn(page: Page, url: string): Promise<{ names: string[]; next: string | null }> {
	const listed = (await (await page.request.get(url)).json()) as { images: { fileName: string }[]; next: string | null };
	return { names: listed.images.map((image) => image.fileName), next: listed.next };
}

test('someone on a phone opens a library, sizes its thumbnails, scrolls its grid to the next page and back to the top, searches it, swipes, pinches and taps through its images, searches a tag from the info, and plays a video, which a swipe beside it steps past', async ({ page, kura }) => {
	const folder = await kura.folder('teyvat');
	await kura.images(folder, 'frame-%03d.png', 130);
	await kura.video(folder, 'clip.webm', 2);
	await kura.video(folder, 'clip-2.webm', 2);
	const libraryId = await addLibrary(page, folder, 132);
	const ids = await imageIds(page, libraryId);
	const ownTags: Record<string, string> = { 'frame-007.png': 'smile', 'frame-042.png': 'swimsuit' };
	for (const [name, tag] of Object.entries(ownTags)) {
		for (const given of ['hu_tao', tag]) {
			expect((await page.request.post(`/api/libraries/${libraryId}/images/${ids[name]}/tags`, { data: { name: given } })).status()).toBe(200);
		}
	}
	const firstPage = await namesIn(page, `/api/libraries/${libraryId}/images`);
	const secondPage = await namesIn(page, `/api/libraries/${libraryId}/images?cursor=${encodeURIComponent(firstPage.next ?? '')}`);
	const cdp = await page.context().newCDPSession(page);

	await page.goto('/');
	await page.getByRole('link', { name: /^teyvat/ }).tap();
	await expect(page).toHaveURL(`/libraries/${libraryId}`);
	const main = page.getByRole('main');
	const tiles = imageTiles(page);
	await expect(tiles.first()).toBeVisible();
	const rowOf = async (tile: Locator): Promise<number> => (await tile.boundingBox())?.y ?? -1;
	expect(await rowOf(tiles.nth(2))).toBe(await rowOf(tiles.nth(0)));
	await page.getByRole('button', { name: 'Large thumbnails' }).tap();
	await expect.poll(() => rowOf(tiles.nth(2))).toBeGreaterThan(await rowOf(tiles.nth(0)));
	expect(await rowOf(tiles.nth(1))).toBe(await rowOf(tiles.nth(0)));
	await page.getByRole('button', { name: 'Small thumbnails' }).tap();
	await expect.poll(() => rowOf(tiles.nth(2))).toBe(await rowOf(tiles.nth(0)));

	const screen = page.viewportSize();
	if (!screen) throw new Error('The page has no size.');
	const lastOfAll = main.getByRole('img', { name: secondPage.names.at(-1) });
	for (let drags = 0; drags < 40 && !(await lastOfAll.isVisible()); drags++) {
		await gesture(cdp, [{ x: screen.width / 2, y: screen.height - 40 }], [{ x: screen.width / 2, y: screen.height / 3 }]);
	}
	await expect(lastOfAll).toBeVisible();
	await expect(page.getByRole('button', { name: 'Filter' })).not.toBeInViewport();
	await expect(page.getByRole('combobox', { name: 'Search' })).toBeInViewport();
	await page.getByRole('button', { name: 'Back to the top' }).tap();
	await expect(main.getByRole('img', { name: firstPage.names[0] })).toBeInViewport();
	await expect(page.getByRole('button', { name: 'Filter' })).toBeInViewport();
	await expect(page.getByRole('button', { name: 'Back to the top' })).toBeHidden();

	await page.getByRole('combobox', { name: 'Search' }).fill('hu_tao');
	await page.keyboard.press('Enter');
	await expect(tiles).toHaveCount(2);
	const found = (await namesIn(page, `/api/libraries/${libraryId}/images?q=hu_tao`)).names;
	await tiles.first().tap();
	const viewer = page.getByRole('dialog');
	await expect(page.getByRole('dialog', { name: found[0] })).toBeVisible();
	await expect(viewer.getByText('1 of 2')).toBeVisible();

	const stage = viewer.locator('kura-image-stage');
	await swipe(cdp, stage, -250);
	await expect(page.getByRole('dialog', { name: found[1] })).toBeVisible();
	await expect(viewer.getByText('2 of 2')).toBeVisible();
	await swipe(cdp, stage, 250);
	await expect(page.getByRole('dialog', { name: found[0] })).toBeVisible();

	const image = viewer.getByRole('img', { name: found[0] });
	const middle = await middleOf(stage);
	await gesture(cdp, [{ x: middle.x - 20, y: middle.y }, { x: middle.x + 20, y: middle.y }], [{ x: middle.x - 120, y: middle.y }, { x: middle.x + 120, y: middle.y }]);
	await expect.poll(() => scaleOf(image)).toBeGreaterThan(4);
	const area = await stage.boundingBox();
	if (!area) throw new Error('The stage has no box.');
	await stage.tap({ position: { x: area.width - 30, y: area.height / 2 } });
	await expect(page.getByRole('dialog', { name: found[1] })).toBeVisible();
	await stage.tap({ position: { x: 30, y: area.height / 2 } });
	await expect(page.getByRole('dialog', { name: found[0] })).toBeVisible();

	const info = page.getByRole('dialog', { name: found[0] }).last();
	const infoHeading = info.getByRole('heading', { name: found[0], level: 3 });
	const openInfo = async (): Promise<void> => {
		await viewer.getByRole('button', { name: 'Info' }).tap();
		await expect(infoHeading).toBeVisible();
		await page.evaluate(() => Promise.all(document.getAnimations().map((animation) => animation.finished)));
	};
	await openInfo();
	const heading = await middleOf(infoHeading);
	await gesture(cdp, [heading], [{ x: heading.x, y: heading.y + 40 }]);
	await expect(infoHeading).toBeVisible();
	await expect.poll(async () => Math.round((await middleOf(infoHeading)).y)).toBe(Math.round(heading.y));
	await gesture(cdp, [heading], [{ x: heading.x, y: heading.y + 220 }]);
	await expect(infoHeading).toHaveCount(0);

	await openInfo();
	const ownTag = info.getByRole('link', { name: ownTags[found[0]], exact: true });
	const inBody = await middleOf(ownTag);
	await gesture(cdp, [inBody], [{ x: inBody.x, y: inBody.y + 220 }]);
	await expect(infoHeading).toHaveCount(0);

	await openInfo();
	await ownTag.tap();
	await expect(page).toHaveURL(`/libraries/${libraryId}?q=${ownTags[found[0]]}`);
	await expect(viewer).toHaveCount(0);
	await expect(tiles).toHaveCount(1);

	await page.getByRole('combobox', { name: 'Search' }).fill('');
	await page.keyboard.press('Enter');
	await page.getByRole('button', { name: 'Filter' }).tap();
	await page.getByRole('menuitemcheckbox', { name: 'Videos' }).tap();
	await page.keyboard.press('Escape');
	await expect(tiles).toHaveCount(2);
	const videos = (await namesIn(page, `/api/libraries/${libraryId}/images?media=video`)).names;
	await tiles.first().tap();
	const video = page.getByRole('dialog', { name: videos[0] }).getByLabel(videos[0], { exact: true });
	await expect.poll(() => video.evaluate((element: HTMLVideoElement) => element.currentTime)).toBeGreaterThan(0);
	await swipe(cdp, stage, -250);
	await expect(page.getByRole('dialog', { name: videos[1] })).toBeVisible();
});

test.describe('on a touchscreen at desktop width', () => {
	test.use({ viewport: { width: 1440, height: 900 }, isMobile: false });

	test("a finger dragged across the grid scrolls it rather than drawing a selection box", async ({ page, kura }) => {
		const folder = await kura.folder('teyvat');
		await kura.images(folder, 'frame-%03d.png', 100);
		const libraryId = await addLibrary(page, folder, 100);
		await page.goto(`/libraries/${libraryId}`);
		const main = page.getByRole('main');
		const viewport = main.locator('cdk-virtual-scroll-viewport');
		await expect(main.getByRole('img').first()).toBeVisible();
		const grid = await viewport.boundingBox();
		if (!grid) throw new Error('The grid has no box.');

		await gesture(await page.context().newCDPSession(page), [{ x: grid.x + 100, y: grid.y + grid.height - 40 }], [{ x: grid.x + 400, y: grid.y + 40 }]);

		await expect.poll(() => viewport.evaluate((element) => element.scrollTop)).toBeGreaterThan(0);
		await expect(page.getByRole('complementary', { name: 'Selected images' })).toContainText('No images selected');
		await expect(main.getByText('Selected', { exact: true })).toHaveCount(0);
	});
});
