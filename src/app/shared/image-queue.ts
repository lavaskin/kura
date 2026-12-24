import { computed, effect, inject, Signal, signal, untracked, WritableSignal } from '@angular/core';
import { Library } from '@app/models/library';
import { ImageDetails, LibraryImage } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';
import { BrowseQuery, injectBrowseQuery, Shown } from '@app/shared/browse-query';
import { ImageEdits, injectImageEdits, Undone } from '@app/shared/image-edits';
import { Tally } from '@app/shared/tally';

export interface Ended {
	stillMatching: boolean;
}

export interface QueueWords {
	label: string;
	again: string;
	none: string;
	noMore: string;
}

const FILTERED: Omit<QueueWords, 'label'> = {
	again: 'what still matches the filters you chose',
	none: 'No images match the filters you chose.',
	noMore: 'No more images match the filters you chose.',
};

const SHOWN: Readonly<Record<Shown, QueueWords>> = {
	all: { label: 'All images', again: 'every image', none: 'This library has no images yet.', noMore: 'No images are left.' },
	inbox: { label: 'Inbox', again: "what's still in the inbox", none: 'The inbox is empty.', noMore: 'The inbox is empty.' },
	archived: { label: 'Archived', again: 'the archived images', none: 'No images are archived.', noMore: 'No archived images are left.' },
};

const SAFE_SHOWN: Readonly<Record<Shown, Pick<QueueWords, 'none' | 'noMore'>>> = {
	all: { none: 'No images are general or sensitive.', noMore: 'No more general or sensitive images are left.' },
	inbox: { none: 'No general or sensitive images are in the inbox.', noMore: 'No more general or sensitive images are in the inbox.' },
	archived: { none: 'No archived images are general or sensitive.', noMore: 'No more archived general or sensitive images are left.' },
};

const SAFE_HIDES = 'Safe mode hides the others: turn it off in the top bar to see them.';

const FINISHING: ReadonlySet<Undone['kind']> = new Set(['archived', 'deleted', 'bucketed']);

function queueQuery(query: BrowseQuery): BrowseQuery {
	return query.search === '' ? { ...query, sort: 'oldest' } : query;
}

export function queueWords(query: BrowseQuery): QueueWords {
	const words = shownWords(query);
	if (!query.safe) return words;
	const safe = safeWords(query);
	return { ...words, none: `${safe.none} ${SAFE_HIDES}`, noMore: `${safe.noMore} ${SAFE_HIDES}` };
}

function shownWords(query: BrowseQuery): QueueWords {
	const { search } = query;
	if (search !== '') {
		return { label: search, again: `what still matches ${search}`, none: `No images match ${search}.`, noMore: `No more images match ${search}.` };
	}
	return query.media.length > 0 ? { ...FILTERED, label: SHOWN[query.show].label } : SHOWN[query.show];
}

function safeWords(query: BrowseQuery): Pick<QueueWords, 'none' | 'noMore'> {
	const { search } = query;
	if (search !== '') {
		return { none: `No general or sensitive images match ${search}.`, noMore: `No more general or sensitive images match ${search}.` };
	}
	if (query.media.length > 0) {
		return { none: 'No general or sensitive images match the filters you chose.', noMore: 'No more general or sensitive images match the filters you chose.' };
	}
	return SAFE_SHOWN[query.show];
}

export class ImageQueue {
	readonly error = signal<unknown>(null);
	readonly ended = signal<Ended | null>(null);
	readonly image = computed(() => this.details()?.image ?? null);
	readonly left = computed(() => this.details()?.remaining ?? 0);
	readonly given = computed(
		() => new Set((this.details()?.tags ?? []).filter((tag) => tag.source !== null).map((tag) => tag.id)),
	);

	private readonly moves = signal(0);
	readonly moving = computed(() => this.moves() > 0);
	readonly ready = computed(() => this.image() !== null && !this.moving());
	private readonly finished = signal(Tally.empty);
	readonly done = computed(() => this.finished().size);

	private generation = 0;
	private lastLeft: ImageDetails | null = null;
	private lastLoad: () => Promise<ImageDetails | Ended> = () => Promise.resolve({ stillMatching: false });

	constructor(
		private readonly service: ImagesService,
		readonly edits: ImageEdits,
		readonly details: WritableSignal<ImageDetails | null>,
		private readonly libraryId: () => string,
		readonly query: Signal<BrowseQuery>,
	) {}

	get shownBefore(): ImageDetails | null {
		return this.lastLeft;
	}

	start(): Promise<void> {
		return this.go(async () => {
			const first = await this.first();
			return first ? this.service.details(this.libraryId(), first.id, this.query(), { remaining: true, fold: false }) : { stillMatching: false };
		});
	}

	reload(): Promise<void> {
		return this.go(this.lastLoad);
	}

	async step(to: LibraryImage | null | undefined): Promise<void> {
		if (!to || this.moving()) return;
		await this.move(async () => {
			await this.edits.settled();
			await this.show(to.id);
		});
	}

	async skip(): Promise<void> {
		const details = this.details();
		if (!details || this.moving()) return;
		await this.move(async () => {
			await this.edits.settled();
			await this.moveOn(details);
		});
	}

	async stepBack(): Promise<void> {
		const details = this.details();
		const lastLeft = this.lastLeft;
		if (details) {
			await this.step(details.previous);
		} else if (this.ended() && lastLeft && !this.moving()) {
			await this.move(() => this.show(lastLeft.image.id));
		}
	}

	async finish(change: () => Promise<boolean>): Promise<void> {
		const details = this.details();
		if (!details || this.moving()) return;
		await this.move(async () => {
			if (!(await change())) return;
			this.count(details.image.id, 1);
			await this.moveOn(details);
		});
	}

	async finishHere(change: () => Promise<boolean>): Promise<void> {
		const image = this.image();
		if (!image || this.moving()) return;
		if (await change()) this.count(image.id, 1);
	}

	async undo(undone?: (undone: Undone) => void): Promise<void> {
		await this.move(async () => {
			const last = await this.edits.undo();
			if (!last) return;
			if (FINISHING.has(last.kind)) this.count(last.imageId, -1);
			undone?.(last);
			if (this.moves() > 1 || FINISHING.has(last.kind) || last.imageId !== this.image()?.id) await this.show(last.imageId);
			if (last.warning) this.edits.error.set(last.warning);
		});
	}

	private async move(task: () => Promise<void>): Promise<void> {
		this.moves.update((moves) => moves + 1);
		try {
			await task();
		} finally {
			this.moves.update((moves) => moves - 1);
		}
	}

	private async moveOn(from: ImageDetails): Promise<void> {
		if (from.next) {
			await this.show(from.next.id);
			return;
		}
		await this.go(async () => ({ stillMatching: (await this.first()) !== undefined }));
	}

	private async first(): Promise<LibraryImage | undefined> {
		return (await this.service.page(this.libraryId(), this.query(), { limit: 1, fold: false })).images[0];
	}

	private show(imageId: number): Promise<void> {
		return this.go(() => this.service.details(this.libraryId(), imageId, this.query(), { remaining: true, fold: false }));
	}

	private async go(load: () => Promise<ImageDetails | Ended>): Promise<void> {
		const generation = ++this.generation;
		const leaving = this.details();
		this.lastLoad = load;
		this.error.set(null);
		this.edits.error.set(null);
		try {
			const loaded = await load();
			if (generation !== this.generation) return;
			if (leaving && ('stillMatching' in loaded || leaving.image.id !== loaded.image.id)) this.lastLeft = leaving;
			if ('stillMatching' in loaded) {
				this.details.set(null);
				this.ended.set(loaded);
				return;
			}
			this.ended.set(null);
			this.details.set(loaded);
		} catch (error) {
			if (generation !== this.generation) return;
			if (leaving) this.lastLeft = leaving;
			this.details.set(null);
			this.error.set(error);
		}
	}

	private count(imageId: number, by: 1 | -1): void {
		this.finished.update((finished) => finished.with(imageId, by));
	}
}

export function injectImageQueue(libraryId: Signal<string>, library: Signal<Library | null | undefined>): ImageQueue {
	const details = signal<ImageDetails | null>(null);
	const query = injectBrowseQuery(library, queueQuery);
	const queue = new ImageQueue(inject(ImagesService), injectImageEdits(libraryId, details), details, libraryId, query);
	const listed = computed(() => library() !== undefined);
	const unavailable = computed(() => library()?.state === 'unavailable');
	effect(() => {
		const shown = listed();
		query();
		if (shown) untracked(() => void queue.start());
	});
	effect(() => {
		const gone = unavailable();
		untracked(() => {
			if (!gone && queue.error() !== null) void queue.reload();
		});
	});
	return queue;
}
