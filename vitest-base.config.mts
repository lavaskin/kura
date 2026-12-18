import { defineConfig } from 'vitest/config';

export default defineConfig({
	test: {
		isolate: true,
		maxWorkers: '100%',
		testTimeout: 15_000,
	},
});
