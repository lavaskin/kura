import { expect, test as base, type Locator, type Page, type Request } from '@playwright/test';
import { type ChildProcess, execFileSync, spawn } from 'node:child_process';
import { existsSync, readdirSync, readFileSync, statSync, utimesSync } from 'node:fs';
import { createServer, type Server } from 'node:http';
import { mkdir, mkdtemp, rm, writeFile } from 'node:fs/promises';
import { networkInterfaces, tmpdir } from 'node:os';
import path from 'node:path';
import { DatabaseSync } from 'node:sqlite';

export { expect };

const APP = path.resolve('artifacts/kura');
const SETTLED_MS = 5_000;
const LISTENING = /Now listening on: http:\/\/(?:127\.0\.0\.1|0\.0\.0\.0):(\d+)/;

export interface DanbooruPost {
	id: number;
	rating: string;
	source?: string;
	tag_string_artist?: string;
	tag_string_copyright?: string;
	tag_string_character?: string;
	tag_string_general?: string;
}

export interface Kura {
	readonly danbooru: Map<string, DanbooruPost>;
	readonly url: string;
	readonly onTheNetwork: string;
	readonly trash: string;
	folder(relativePath: string): Promise<string>;
	image(folder: string, relativePath: string, colour: string, size?: string): Promise<string>;
	images(folder: string, pattern: string, count: number): Promise<string>;
	picture(folder: string, relativePath: string, source: 'testsrc2' | 'mandelbrot'): Promise<string>;
	resized(folder: string, original: string, relativePath: string, size: string, flipped?: boolean): Promise<string>;
	animation(folder: string, relativePath: string): Promise<string>;
	video(folder: string, relativePath: string, seconds: number): Promise<string>;
	stop(): Promise<void>;
	start(): Promise<void>;
	pause(): Promise<void>;
	resume(): Promise<void>;
}

function isUp(name: string): boolean {
	try {
		return readFileSync(`/sys/class/net/${name}/operstate`, 'utf8').trim() === 'up';
	} catch {
		return false;
	}
}

function lanAddress(): string {
	const address = Object.entries(networkInterfaces())
		.filter(([name]) => isUp(name))
		.flatMap(([, addresses]) => addresses ?? [])
		.find((candidate) => candidate.family === 'IPv4' && !candidate.internal)?.address;
	if (!address) throw new Error("This machine has no IPv4 address on a network, so kura can't be opened from another device.");
	return address;
}

class KuraProcess implements Kura {
	url = '';
	onTheNetwork = '';
	private app: ChildProcess | undefined;

	readonly danbooru = new Map<string, DanbooruPost>();
	private standIn: Server | undefined;

	readonly trash: string;
	private readonly paused: string;

	constructor(
		readonly work: string,
		private readonly network: boolean,
	) {
		this.trash = path.join(work, 'trash');
		this.paused = path.join(work, 'paused');
	}

	async start(): Promise<void> {
		const port = this.url ? new URL(this.url).port : '0';
		const settings = [
			'--Kura:DanbooruUrl',
			await this.danbooruUrl(),
			'--Kura:DanbooruEvery',
			'00:00:00.01',
			'--Kura:ConfigFolder',
			path.join(this.work, 'config'),
			'--Kura:TrashFolder',
			this.trash,
			'--Kura:PauseCommand',
			`test -e '${this.paused}'`,
			'--Kura:PauseCheckEvery',
			'00:00:00.1',
			'--Kura:KeepSortedAfter',
			'00:00:00.1',
			'--Kura:FileSettle',
			'00:00:00',
			'--Kura:Network',
			String(this.network),
		];
		const app = spawn('./Kura', ['--urls', `http://127.0.0.1:${port}`, ...settings], {
			cwd: APP,
			env: { ...process.env, DBUS_SESSION_BUS_ADDRESS: '' },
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
				resolve(`http://127.0.0.1:${listening[1]}`);
			};
			const exited = (code: number | null): void => reject(new Error(`kura exited with ${code} before it was listening:\n${output}`));
			app.stdout?.on('data', read);
			app.on('exit', exited);
		});
		if (this.network) this.onTheNetwork = `http://${lanAddress()}:${new URL(this.url).port}`;
	}

	async close(): Promise<void> {
		await this.stop();
		await new Promise((resolve) => (this.standIn ? this.standIn.close(resolve) : resolve(undefined)));
	}

	private async danbooruUrl(): Promise<string> {
		if (!this.standIn) {
			const server = createServer((request, response) => {
				const tags = new URL(request.url ?? '/', 'http://danbooru').searchParams.get('tags') ?? '';
				const md5s = (/^md5:(\S*)/.exec(tags)?.[1] ?? '').split(',');
				response.setHeader('Content-Type', 'application/json');
				response.end(JSON.stringify(md5s.flatMap((md5) => (this.danbooru.has(md5) ? [{ md5, ...this.danbooru.get(md5) }] : []))));
			});
			await new Promise<void>((resolve) => server.listen(0, '127.0.0.1', resolve));
			this.standIn = server;
		}
		const address = this.standIn.address();
		if (address === null || typeof address === 'string') throw new Error('The stand-in for Danbooru has no port.');
		return `http://127.0.0.1:${address.port}`;
	}

	async stop(): Promise<void> {
		const app = this.app;
		if (!app || app.exitCode !== null || app.signalCode !== null) return;
		const exited = new Promise((resolve) => app.once('exit', resolve));
		app.kill('SIGTERM');
		await exited;
	}

	async pause(): Promise<void> {
		await writeFile(this.paused, '');
	}

	async resume(): Promise<void> {
		await rm(this.paused, { force: true });
	}

	async folder(relativePath: string): Promise<string> {
		const folder = path.join(this.work, 'folders', relativePath);
		await mkdir(folder, { recursive: true });
		return folder;
	}

	image(folder: string, relativePath: string, colour: string, size = '96x64'): Promise<string> {
		return this.ffmpeg(folder, relativePath, ['-f', 'lavfi', '-i', `color=c=${colour}:s=${size}`, '-frames:v', '1']);
	}

	images(folder: string, pattern: string, count: number): Promise<string> {
		return this.ffmpeg(folder, pattern, ['-f', 'lavfi', '-i', 'testsrc=size=96x64:rate=1', '-frames:v', String(count)]);
	}

	picture(folder: string, relativePath: string, source: 'testsrc2' | 'mandelbrot'): Promise<string> {
		return this.ffmpeg(folder, relativePath, ['-f', 'lavfi', '-i', `${source}=size=640x480`, '-frames:v', '1']);
	}

	resized(folder: string, original: string, relativePath: string, size: string, flipped = false): Promise<string> {
		const scale = `scale=${size.replace('x', ':')}`;
		return this.ffmpeg(folder, relativePath, ['-i', original, '-vf', flipped ? `${scale},vflip` : scale, '-frames:v', '1']);
	}

	animation(folder: string, relativePath: string): Promise<string> {
		return this.ffmpeg(folder, relativePath, ['-f', 'lavfi', '-i', 'testsrc=duration=0.6:size=96x64:rate=5']);
	}

	video(folder: string, relativePath: string, seconds: number): Promise<string> {
		return this.ffmpeg(folder, relativePath, [
			'-f', 'lavfi', '-i', `testsrc=duration=${seconds}:size=96x64:rate=10`,
			'-c:v', 'libaom-av1', '-cpu-used', '8', '-pix_fmt', 'yuv420p',
		]);
	}

	private async ffmpeg(folder: string, relativePath: string, input: string[]): Promise<string> {
		const file = path.join(folder, relativePath);
		await mkdir(path.dirname(file), { recursive: true });
		execFileSync('ffmpeg', ['-v', 'error', '-nostdin', '-y', ...input, file]);
		this.settle(file);
		return file;
	}

	private settle(file: string): void {
		const folder = path.dirname(file);
		const made = file.includes('%') ? readdirSync(folder).map((name) => path.join(folder, name)) : [file];
		for (const each of made) {
			const { mtimeMs } = statSync(each);
			if (Date.now() - mtimeMs < SETTLED_MS) utimesSync(each, new Date(), new Date(mtimeMs - SETTLED_MS));
		}
	}
}

export const test = base.extend<{ kura: Kura; pageErrors: void; network: boolean }>({
	network: [false, { option: true }],
	kura: async ({ network }, use) => {
		if (!existsSync(path.join(APP, 'Kura'))) {
			throw new Error('There is no published app in artifacts/kura: run npm run build and npm run publish first.');
		}
		const kura = new KuraProcess(await mkdtemp(path.join(tmpdir(), 'kura-e2e-')), network);
		await kura.start();

		await use(kura);

		await kura.close();
		await rm(kura.work, { recursive: true, force: true });
	},
	baseURL: async ({ kura }, use) => {
		await use(kura.url);
	},
	storageState: async ({ kura }, use) => {
		const safeModeOff = [{ name: 'kura.safeMode', value: 'off' }];
		const origins = [kura.url, kura.onTheNetwork].filter(Boolean).map((origin) => ({ origin, localStorage: safeModeOff }));
		await use({ cookies: [], origins });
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

export async function addLibrary(page: Page, folder: string, images: number): Promise<string> {
	const added = await page.request.post('/api/libraries', { data: { path: folder } });
	expect(added.status()).toBe(201);
	const { id } = (await added.json()) as { id: string };
	await expect
		.poll(async () => {
			const library = (await (await page.request.get(`/api/libraries/${id}`)).json()) as { imageCount: number; indexing: unknown };
			return library.indexing === null ? library.imageCount : -1;
		}, { timeout: 15_000 })
		.toBe(images);
	return id;
}

export async function imageIds(page: Page, libraryId: string): Promise<Record<string, number>> {
	const listed = (await (await page.request.get(`/api/libraries/${libraryId}/images?limit=500`)).json()) as { images: { id: number; fileName: string }[] };
	return Object.fromEntries(listed.images.map((image) => [image.fileName, image.id]));
}

interface FolderGives {
	tags: { name: string; categoryId: number | null }[];
	ratings: string[];
	inbox: boolean;
}

interface ImportChoices {
	names?: { name: string; same: boolean; gives: FolderGives }[];
	folders?: { path: string; gives: FolderGives }[];
	implications?: boolean;
}

export async function importFolders(page: Page, libraryId: string, choices: ImportChoices = {}): Promise<void> {
	const imported = await page.request.post(`/api/libraries/${libraryId}/import`, {
		data: { levels: null, nested: null, names: null, folders: null, implications: false, ...choices },
	});
	expect(imported.status()).toBe(202);
	await expect
		.poll(async () => ((await (await page.request.get(`/api/libraries/${libraryId}`)).json()) as { importedAt: string | null }).importedAt)
		.not.toBeNull();
}

export function failOn(folder: string, change: string): () => void {
	const trigger = `failing_${change.replace(/\W+/g, '_')}`;
	const run = (sql: string): void => {
		const database = new DatabaseSync(path.join(folder, '.kura', 'library.db'), { timeout: 5_000 });
		database.exec(sql);
		database.close();
	};
	run(`CREATE TRIGGER ${trigger} BEFORE ${change} BEGIN SELECT RAISE(ABORT, 'failing on purpose'); END;`);
	return () => run(`DROP TRIGGER ${trigger};`);
}

export function imageTiles(page: Page): Locator {
	return page.getByRole('main').getByRole('link').filter({ has: page.getByRole('img') });
}

export async function expectTiles(page: Page, fileNames: string[]): Promise<void> {
	await expect(imageTiles(page)).toHaveCount(fileNames.length);
	for (const fileName of fileNames) await expect(page.getByRole('link', { name: new RegExp(`^${fileName}`) })).toBeVisible();
}

export async function holdNextAnswer(page: Page, matches: (url: URL) => boolean): Promise<{ answered: Promise<void>; release: () => void }> {
	let release = (): void => {};
	const released = new Promise<void>((resolve) => (release = resolve));
	let answer = (): void => {};
	const answered = new Promise<void>((resolve) => (answer = resolve));
	await page.route(
		matches,
		async (route) => {
			const response = await route.fetch();
			answer();
			await released;
			await route.fulfill({ response });
		},
		{ times: 1 },
	);
	return { answered, release };
}

export async function expectStaysOpen(dialog: Locator): Promise<void> {
	await dialog.page().evaluate(async () => {
		const ending = document.getAnimations().filter((animation) => animation.effect?.getComputedTiming().endTime !== Infinity);
		await Promise.allSettled(ending.map((animation) => animation.finished));
		for (let frame = 0; frame < 3; frame++) await new Promise((resolve) => requestAnimationFrame(resolve));
	});
	await expect(dialog).toBeVisible();
}

export async function holdNext(page: Page, method: string, matches: (url: URL) => boolean): Promise<{ sent: Promise<Request>; release: () => void }> {
	let release = (): void => {};
	const released = new Promise<void>((resolve) => (release = resolve));
	let send = (_: Request): void => {};
	const sent = new Promise<Request>((resolve) => (send = resolve));
	let held = false;
	await page.route(matches, async (route) => {
		if (held || route.request().method() !== method) return route.fallback();
		held = true;
		send(route.request());
		await released;
		await route.continue();
	});
	return { sent, release };
}
