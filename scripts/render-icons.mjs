#!/usr/bin/env node
import { mkdir } from 'node:fs/promises';
import { join, relative } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { chromium } from '@playwright/test';

const ROOT = fileURLToPath(new URL('..', import.meta.url));
const MARK = join(ROOT, 'public/favicon.svg');
const ICONS = [
	{ file: 'public/icons/kura-192.png', size: 192, square: false },
	{ file: 'public/icons/kura-512.png', size: 512, square: false },
	{ file: 'public/apple-touch-icon.png', size: 180, square: true },
];

await mkdir(join(ROOT, 'public/icons'), { recursive: true });
const browser = await chromium.launch();
try {
	for (const { file, size, square } of ICONS) {
		const page = await browser.newPage({ viewport: { width: size, height: size } });
		await page.goto(pathToFileURL(MARK).href);
		if (square) {
			await page.locator('rect').evaluate(tile => tile.setAttribute('rx', '0'));
		}
		await page.screenshot({ path: join(ROOT, file), omitBackground: !square });
		await page.close();
		console.log(`Rendered ${file} from ${relative(ROOT, MARK)}.`);
	}
} finally {
	await browser.close();
}
