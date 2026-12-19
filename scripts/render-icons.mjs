#!/usr/bin/env node
import { mkdir } from 'node:fs/promises';
import { join, relative } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { chromium } from '@playwright/test';

const ROOT = fileURLToPath(new URL('..', import.meta.url));
const MARK = join(ROOT, 'public/favicon.svg');
const ICONS = join(ROOT, 'public/icons');
const SIZES = [192, 512];

await mkdir(ICONS, { recursive: true });
const browser = await chromium.launch();
try {
	for (const size of SIZES) {
		const page = await browser.newPage({ viewport: { width: size, height: size } });
		await page.goto(pathToFileURL(MARK).href);
		const icon = join(ICONS, `kura-${size}.png`);
		await page.screenshot({ path: icon, omitBackground: true });
		await page.close();
		console.log(`Rendered ${relative(ROOT, icon)} from public/favicon.svg.`);
	}
} finally {
	await browser.close();
}
