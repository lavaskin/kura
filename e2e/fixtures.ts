import { expect, test as base } from '@playwright/test';

export { expect };

export const test = base.extend<{ pageErrors: void }>({
	pageErrors: [
		async ({ page }, use) => {
			const errors: string[] = [];
			page.on('pageerror', (error) => errors.push(error.stack ?? error.message));

			await use();

			expect(errors, 'Errors the page threw').toEqual([]);
		},
		{ auto: true },
	],
});
