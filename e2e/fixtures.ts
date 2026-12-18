import { expect, test as base } from '@playwright/test';
import { type ChildProcess, execFileSync, spawn } from 'node:child_process';
import { existsSync } from 'node:fs';
import { mkdir, mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import path from 'node:path';

export { expect };

const APP = path.resolve('artifacts/kura');
const LISTENING = /Now listening on: (http:\/\/127\.0\.0\.1:\d+)/;

export interface Kura {
	readonly url: string;
	folder(relativePath: string): Promise<string>;
	image(folder: string, relativePath: string, colour: string): Promise<string>;
	stop(): Promise<void>;
	start(): Promise<void>;
}

class KuraProcess implements Kura {
	url = '';
	private app: ChildProcess | undefined;

	constructor(readonly work: string) {}

	async start(): Promise<void> {
		const port = this.url ? new URL(this.url).port : '0';
		const app = spawn('./Kura', ['--urls', `http://127.0.0.1:${port}`, '--Kura:ConfigFolder', path.join(this.work, 'config')], {
			cwd: APP,
			stdio: ['ignore', 'pipe', 'inherit'],
		});
		this.app = app;
		this.url = await new Promise<string>((resolve, reject) => {
			let output = '';
			const read = (chunk: Buffer): void => {
				output += chunk.toString();
				const listening = LISTENING.exec(output);
				if (!listening) return;
				app.stdout?.off('data', read).resume();
				app.off('exit', exited);
				resolve(listening[1]);
			};
			const exited = (code: number | null): void => reject(new Error(`kura exited with ${code} before it was listening:\n${output}`));
			app.stdout?.on('data', read);
			app.on('exit', exited);
		});
	}

	async stop(): Promise<void> {
		const app = this.app;
		if (!app || app.exitCode !== null || app.signalCode !== null) return;
		const exited = new Promise((resolve) => app.once('exit', resolve));
		app.kill('SIGTERM');
		await exited;
	}

	async folder(relativePath: string): Promise<string> {
		const folder = path.join(this.work, 'folders', relativePath);
		await mkdir(folder, { recursive: true });
		return folder;
	}

	async image(folder: string, relativePath: string, colour: string): Promise<string> {
		const file = path.join(folder, relativePath);
		await mkdir(path.dirname(file), { recursive: true });
		execFileSync('ffmpeg', ['-v', 'error', '-nostdin', '-y', '-f', 'lavfi', '-i', `color=c=${colour}:s=96x64`, '-frames:v', '1', file]);
		return file;
	}
}

export const test = base.extend<{ kura: Kura; pageErrors: void }>({
	kura: async ({}, use) => {
		if (!existsSync(path.join(APP, 'Kura'))) {
			throw new Error('There is no published app in artifacts/kura: run npm run build and npm run publish first.');
		}
		const kura = new KuraProcess(await mkdtemp(path.join(tmpdir(), 'kura-e2e-')));
		await kura.start();

		await use(kura);

		await kura.stop();
		await rm(kura.work, { recursive: true, force: true });
	},
	baseURL: async ({ kura }, use) => {
		await use(kura.url);
	},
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
