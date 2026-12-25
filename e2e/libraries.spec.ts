import { existsSync } from 'node:fs';
import { rename } from 'node:fs/promises';
import path from 'node:path';
import { expect, expectStaysOpen, holdNext, test } from './fixtures';

test('adding a folder as a library, typed or chosen in the folder picker, and skipping importing its folders, shows its images, and a file put in the folder while it is open appears', async ({ page, kura }) => {
	const folder = await kura.folder('Holiday');
	await kura.image(folder, 'beach.png', 'red');
	await kura.image(folder, 'evening/dusk.jpg', 'orange');
	let startedIn: unknown;
	await page.route('**/api/folders/choose', async (route) => {
		startedIn = route.request().postDataJSON().from;
		await route.fulfill({ json: { path: folder } });
	});
	await page.goto('/');

	await page.getByRole('button', { name: 'Add a library' }).click();
	await page.getByLabel('Folder').fill(`${folder}-typo`);
	await page.getByRole('button', { name: 'Add library' }).click();
	await expect(page.getByRole('dialog')).toContainText(`there's no folder at ${folder}-typo`);
	await page.getByRole('button', { name: 'Choose…' }).click();
	await expect(page.getByLabel('Folder')).toHaveValue(folder);
	expect(startedIn).toBe(`${folder}-typo`);
	await expect(page.getByRole('dialog')).not.toContainText("there's no folder");
	await expect(page.getByRole('button', { name: 'Add library' })).toBeFocused();
	await page.keyboard.press('Enter');
	await expect(page).toHaveURL('/libraries/holiday/import');
	await page.getByRole('link', { name: 'Skip' }).click();

	await expect(page).toHaveURL('/libraries/holiday');
	await expect(page).toHaveTitle('Holiday | kura');
	await expect(page.getByRole('img', { name: 'beach.png' })).toBeVisible();
	await expect(page.getByRole('img', { name: 'dusk.jpg' })).toBeVisible();

	await kura.image(folder, 'later.png', 'blue');

	await expect(page.getByRole('img', { name: 'later.png' })).toBeVisible({ timeout: 15_000 });
	await expect(page.getByRole('main').getByText('3 images')).toBeVisible();
});

test("a library being added can't be cancelled, and opens once it's added unless the page is left with Back (regression: the dialog closed, and the library's page opened anyway)", async ({ page, kura }) => {
	const folder = await kura.folder('Holiday');
	await kura.image(folder, 'beach.png', 'red');
	await page.goto('/');
	await page.getByRole('button', { name: 'Add a library' }).click();
	const dialog = page.getByRole('dialog', { name: 'Add a library' });
	await page.getByLabel('Folder').fill(folder);
	const adding = await holdNext(page, 'POST', (url) => url.pathname === '/api/libraries');

	await page.keyboard.press('Enter');
	await adding.sent;

	await expect(dialog.getByRole('button', { name: 'Cancel' })).toBeDisabled();
	await page.keyboard.press('Escape');
	await dialog.getByRole('button', { name: 'Close' }).click();
	await page.mouse.click(5, 400);
	await page.mouse.click(5, 400, { button: 'right' });
	await expectStaysOpen(dialog);
	adding.release();

	await expect(page).toHaveURL('/libraries/holiday');
	await expect(dialog).toBeHidden();

	const second = await kura.folder('Winter');
	await kura.image(second, 'snow.png', 'white');
	await page.getByRole('banner').getByRole('button', { name: 'Holiday' }).click();
	await page.getByRole('menuitem', { name: 'Add a library' }).click();
	await page.getByLabel('Folder').fill(second);
	const addingSecond = await holdNext(page, 'POST', (url) => url.pathname === '/api/libraries');
	await page.keyboard.press('Enter');
	await addingSecond.sent;
	await page.goBack();
	await expect(dialog).toBeHidden();
	const offered = page.waitForResponse((response) => response.url().includes('/api/libraries/winter/'));
	addingSecond.release();
	await (await offered).finished();

	await expect(page.getByRole('main').getByRole('link', { name: 'Winter' })).toBeVisible();
	await expect(page).toHaveURL('/');
});

test('the top bar switches between libraries, and a library opens from its address', async ({ page, kura }) => {
	for (const name of ['cats', 'dogs']) {
		const folder = await kura.folder(name);
		await kura.image(folder, `${name}.png`, name === 'cats' ? 'gray' : 'brown');
		expect((await page.request.post('/api/libraries', { data: { path: folder } })).status()).toBe(201);
	}

	await page.goto('/libraries/cats');
	await expect(page.getByRole('heading', { name: 'cats' })).toBeVisible();
	await page.getByRole('banner').getByRole('button', { name: 'cats' }).click();
	await page.getByRole('menuitem', { name: 'dogs' }).click();

	await expect(page).toHaveURL('/libraries/dogs');
	await expect(page.getByRole('img', { name: 'dogs.png' })).toBeVisible();
	await expect(page).toHaveTitle('dogs | kura');
});

test('an open page keeps up with the library after kura restarts, though the events stream was refused once (regression: the page stopped hearing about changes until it was reloaded)', async ({ page, kura }) => {
	const folder = await kura.folder('notes');
	await kura.image(folder, 'first.png', 'green');
	expect((await page.request.post('/api/libraries', { data: { path: folder } })).status()).toBe(201);
	await page.goto('/libraries/notes');
	await expect(page.getByRole('img', { name: 'first.png' })).toBeVisible();

	await page.route('**/api/events', (route) => route.fulfill({ status: 502 }), { times: 1 });
	await kura.stop();
	await kura.start();
	await kura.image(folder, 'after-restart.png', 'purple');

	await expect(page.getByRole('img', { name: 'after-restart.png' })).toBeVisible({ timeout: 20_000 });
});

test('removing a library asks first, then takes it off kura and leaves its .kura folder in place', async ({ page, kura }) => {
	const folder = await kura.folder('scans');
	await kura.image(folder, 'receipt.png', 'white');
	expect((await page.request.post('/api/libraries', { data: { path: folder } })).status()).toBe(201);
	await page.goto('/');

	await page.getByRole('button', { name: 'Remove scans from kura' }).click();
	await page.getByRole('alertdialog').getByRole('button', { name: 'Cancel' }).click();
	await expect(page.getByRole('alertdialog')).toHaveCount(0);
	await expect(page.getByRole('link', { name: /scans/ })).toBeVisible();

	await page.getByRole('button', { name: 'Remove scans from kura' }).click();
	await page.getByRole('alertdialog').getByRole('button', { name: 'Remove' }).click();

	await expect(page.getByRole('heading', { name: 'No libraries yet' })).toBeVisible();
	await page.getByRole('banner').getByRole('button', { name: 'Libraries' }).click();
	await expect(page.getByRole('menuitem', { name: 'All libraries' })).toBeVisible();
	await expect(page.getByRole('menuitem', { name: 'scans' })).toHaveCount(0);
	expect(existsSync(path.join(folder, '.kura', 'library.db'))).toBe(true);
});

test("a library whose folder goes while it's open says why it can't open, and opens again once the folder is back", async ({ page, kura }) => {
	const folder = await kura.folder('travel');
	await kura.image(folder, 'paris.png', 'navy');
	expect((await page.request.post('/api/libraries', { data: { path: folder } })).status()).toBe(201);
	await page.goto('/libraries/travel');
	await expect(page.getByRole('img', { name: 'paris.png' })).toBeVisible();

	await rename(folder, `${folder}-elsewhere`);

	await expect(page.getByRole('heading', { name: "Couldn't load the images" })).toBeVisible();
	await expect(page.getByText(`there's no folder at ${folder} any more`)).toBeVisible();
	await rename(`${folder}-elsewhere`, folder);
	await page.getByRole('button', { name: 'Try again' }).click();

	await expect(page.getByRole('img', { name: 'paris.png' })).toBeVisible();
});

test('removing libraries with the keyboard moves focus to the next Remove button, then the previous, then Add a library (regression: focus fell to the page)', async ({ page, kura }) => {
	for (const name of ['alpha', 'beta', 'gamma']) {
		const folder = await kura.folder(name);
		await kura.image(folder, `${name}.png`, 'gray');
		expect((await page.request.post('/api/libraries', { data: { path: folder } })).status()).toBe(201);
	}
	await page.goto('/');
	const alert = page.getByRole('alertdialog');

	const confirmRemove = async (name: string): Promise<void> => {
		await page.getByRole('button', { name: `Remove ${name} from kura` }).focus();
		await page.keyboard.press('Enter');
		await alert.getByRole('button', { name: 'Remove' }).focus();
		await page.keyboard.press('Enter');
		await expect(alert).toBeHidden();
	};

	await confirmRemove('beta');
	await expect(page.getByRole('button', { name: 'Remove gamma from kura' })).toBeFocused();

	await confirmRemove('gamma');
	await expect(page.getByRole('button', { name: 'Remove alpha from kura' })).toBeFocused();

	await confirmRemove('alpha');
	await expect(page.getByRole('heading', { name: 'No libraries yet' })).toBeVisible();
	await expect(page.getByRole('button', { name: 'Add a library' })).toBeFocused();
});
