import { DatePipe, DOCUMENT } from '@angular/common';
import {
	ChangeDetectionStrategy,
	Component,
	computed,
	effect,
	inject,
	input,
	LOCALE_ID,
	resource,
	signal,
	untracked,
	viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { BigChange, injectConfirmBigChange } from '@app/components/big-change-dialog/big-change-dialog';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { LoadError } from '@app/components/load-error/load-error';
import { SafeThumbnail } from '@app/components/safe-thumbnail/safe-thumbnail';
import { Duplicate, DuplicateFile, SimilarPair } from '@app/models/duplicate';
import { LibraryImage } from '@app/models/library-image';
import { DuplicatesService } from '@app/services/duplicates.service';
import { ImagesService } from '@app/services/images.service';
import { apiErrorMessage } from '@app/shared/api';
import { CLOSE_GOES_BACK } from '@app/shared/back-to-grid';
import { BytesPipe } from '@app/shared/bytes-pipe';
import { count, CountPipe } from '@app/shared/count-pipe';
import { injectRefocusIfLost } from '@app/shared/focus-lost';
import { injectOpenLibrary } from '@app/shared/open-library';
import { injectReload } from '@app/shared/reload';
import { SafeMode, safeModeHides } from '@app/shared/safe-mode';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowLeft, lucideCopyCheck, lucideFiles, lucideFolderOpen, lucideListChecks } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { KeptSimilarChoice, SimilarImages } from './similar-images';
import { keepSimilarId, notDuplicatesId } from './similar-pair';

const BACK_ID = 'duplicates-back';
const KEEP_SUGGESTED_ID = 'keep-suggested';

type Acted =
	| { kind: 'keep' | 'keepAll' | 'keepSimilar' | 'notDuplicates'; index: number; control: string }
	| { kind: 'keepSuggested'; control: string };

interface Outcome {
	warning: string | null;
	resolved: number[];
	pairsGone?: (pair: SimilarPair) => boolean;
}

function samePair(pair: SimilarPair, other: SimilarPair): boolean {
	return pair.images.every((image) => other.images.some((same) => same.id === image.id));
}

function othersOf(duplicate: Duplicate, keeping: number): number[] {
	return duplicate.files.filter((file) => file.id !== keeping).map((file) => file.id);
}

function resolvedBy(duplicates: Duplicate[], keeping: (duplicate: Duplicate) => number, trashed: number[]): number[] {
	const gone = new Set(trashed);
	return duplicates
		.filter((duplicate) => duplicate.files.every((file) => file.id === keeping(duplicate) || gone.has(file.id)))
		.map((duplicate) => duplicate.image.id);
}

@Component({
	selector: 'kura-duplicates-page',
	imports: [
		DatePipe,
		BytesPipe,
		CountPipe,
		RouterLink,
		NgIcon,
		EmptyState,
		LibraryFallback,
		LoadError,
		SafeThumbnail,
		SimilarImages,
		HlmBadgeImports,
		HlmButtonImports,
		HlmSkeletonImports,
		HlmTooltipImports,
	],
	providers: [provideIcons({ lucideArrowLeft, lucideCopyCheck, lucideFiles, lucideFolderOpen, lucideListChecks })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	templateUrl: './duplicates.page.html',
})
export class DuplicatesPage {
	readonly id = input.required<string>();

	private readonly service = inject(DuplicatesService);
	private readonly images = inject(ImagesService);
	private readonly confirm = injectConfirmBigChange();
	private readonly document = inject(DOCUMENT);
	private readonly refocusIfLost = injectRefocusIfLost();
	private readonly locale = inject(LOCALE_ID);

	protected readonly library = injectOpenLibrary(this.id);
	private readonly safeMode = inject(SafeMode);
	protected readonly safe = computed(() => this.safeMode.appliesTo(this.library()));
	private readonly libraryId = computed(() => this.library()?.id);
	private readonly listChanges = computed(() => {
		const library = this.library();
		if (!library) return null;
		return {
			id: library.id,
			version: [library.state, library.duplicateCount, library.similarCount, library.imageCount, library.indexedAt, library.movedAt].join(':'),
		};
	});

	protected readonly duplicates = resource({
		params: () => {
			const id = this.libraryId();
			return id === undefined ? undefined : { id };
		},
		loader: ({ params }) => this.service.list(params.id),
	});
	protected readonly similar = resource({
		params: () => {
			const id = this.libraryId();
			return id === undefined ? undefined : { id };
		},
		loader: ({ params }) => this.service.similar(params.id),
	});
	private readonly reloadDuplicates = injectReload(this.duplicates);
	private readonly reloadSimilar = injectReload(this.similar);
	protected readonly placeholders = [1, 2, 3];
	protected readonly backId = BACK_ID;
	protected readonly keepSuggestedId = KEEP_SUGGESTED_ID;
	protected readonly closeGoesBack = CLOSE_GOES_BACK;
	protected readonly viewerQuery = { q: 'duplicates' };
	private readonly list = computed(() => (this.duplicates.hasValue() ? this.duplicates.value() : []));
	private readonly similarImages = viewChild(SimilarImages);
	protected readonly loaded = computed(() => this.duplicates.hasValue() && this.similar.hasValue());
	protected readonly loadError = computed(() => this.duplicates.error() ?? this.similar.error());
	protected readonly files = computed(() => this.list().reduce((files, duplicate) => files + duplicate.files.length, 0));
	private readonly trashing = computed(() => this.files() - this.list().length);
	protected readonly acting = signal(false);
	protected readonly actionError = signal<string | null>(null);

	constructor() {
		let seen: { id: string; version: string } | null = null;
		effect(() => {
			const changes = this.listChanges();
			if (changes === null) return;
			if (seen?.id === changes.id && seen.version !== changes.version) untracked(() => this.reload());
			seen = changes;
		});
	}

	protected reload(): void {
		this.reloadDuplicates();
		this.reloadSimilar();
	}

	protected hides(image: LibraryImage): boolean {
		return this.safe() && safeModeHides(image.rating);
	}

	protected thumbnail(sha256: string): string {
		return this.images.thumbnail(this.libraryId() ?? '', sha256);
	}

	protected nameOf(path: string): string {
		return path.slice(path.lastIndexOf('/') + 1);
	}

	protected folderOf(path: string): string | null {
		const slash = path.lastIndexOf('/');
		return slash < 0 ? null : path.slice(0, slash);
	}

	protected otherFiles(duplicate: Duplicate): string {
		return duplicate.files.length === 2 ? 'the other' : 'the others';
	}

	protected keepId(fileId: number): string {
		return `keep-${fileId}`;
	}

	protected keepAllId(duplicate: Duplicate): string {
		return `keep-all-${duplicate.image.id}`;
	}

	protected keep(duplicate: Duplicate, file: DuplicateFile): Promise<void> {
		return this.act({ kind: 'keep', index: this.list().indexOf(duplicate), control: this.keepId(file.id) }, async (id) => {
			const kept = await this.service.keep(id, [file.id], othersOf(duplicate, file.id));
			return { warning: kept.warning, resolved: resolvedBy([duplicate], () => file.id, kept.trashed) };
		});
	}

	protected keepAll(duplicate: Duplicate): Promise<void> {
		return this.act({ kind: 'keepAll', index: this.list().indexOf(duplicate), control: this.keepAllId(duplicate) }, async (id) => {
			await this.service.keepAll(id, duplicate.files.map((file) => file.id));
			return { warning: null, resolved: [duplicate.image.id] };
		});
	}

	protected keepSimilar({ pair, image }: KeptSimilarChoice): Promise<void> {
		const other = pair.images.find((shown) => shown.id !== image.id);
		if (!other) return Promise.resolve();
		return this.act({ kind: 'keepSimilar', index: this.shownPairIndex(pair), control: keepSimilarId(pair, image.id) }, async (id) => {
			await this.service.keepSimilar(id, image.id, other.id);
			return { warning: null, resolved: [other.id], pairsGone: (listed) => listed.images.some((shown) => shown.id === other.id) };
		});
	}

	protected notDuplicates(pair: SimilarPair): Promise<void> {
		return this.act({ kind: 'notDuplicates', index: this.shownPairIndex(pair), control: notDuplicatesId(pair) }, async (id) => {
			await this.service.notDuplicates(
				id,
				pair.images.map((image) => image.id),
			);
			return { warning: null, resolved: [], pairsGone: (listed) => samePair(listed, pair) };
		});
	}

	private shownPairIndex(pair: SimilarPair): number {
		return this.similarImages()?.shown().indexOf(pair) ?? -1;
	}

	protected async keepSuggested(): Promise<void> {
		const listed = this.list();
		if (listed.length === 0 || !(await this.confirm(this.keepingSuggested(listed.length, this.trashing())))) return;
		await this.act({ kind: 'keepSuggested', control: KEEP_SUGGESTED_ID }, async (id) => {
			const kept = await this.service.keep(
				id,
				listed.map((duplicate) => duplicate.suggested),
				listed.flatMap((duplicate) => othersOf(duplicate, duplicate.suggested)),
			);
			return { warning: kept.warning, resolved: resolvedBy(listed, (duplicate) => duplicate.suggested, kept.trashed) };
		});
	}

	protected async showInFolder(file: DuplicateFile): Promise<void> {
		const id = this.libraryId();
		if (id === undefined) return;
		this.actionError.set(null);
		try {
			await this.images.showInFolder(id, file.id);
		} catch (error) {
			this.actionError.set(apiErrorMessage(error));
		}
	}

	private keepingSuggested(images: number, files: number): BigChange {
		const trashed = count(files, this.locale, 'file');
		const going = files === 1 ? 'goes' : 'go';
		return {
			title: 'Keep the suggested files?',
			description:
				images === 1
					? `The image keeps its suggested file, and its other ${files === 1 ? 'file' : trashed} ${going} to the trash.`
					: `Each of the ${count(images, this.locale, 'image')} keeps its suggested file, and their other ${trashed} ${going} to the trash.`,
			confirm: `Delete ${trashed}`,
			destructive: true,
		};
	}

	private async act(acted: Acted, action: (libraryId: string) => Promise<Outcome>): Promise<void> {
		const id = this.libraryId();
		if (id === undefined || this.acting()) return;
		this.actionError.set(null);
		this.acting.set(true);
		let resolved = false;
		try {
			const outcome = await action(id);
			this.actionError.set(outcome.warning);
			const gone = new Set(outcome.resolved);
			const pairsGone = outcome.pairsGone;
			resolved = gone.size > 0 || pairsGone !== undefined;
			this.duplicates.update((listed) => listed?.filter((duplicate) => !gone.has(duplicate.image.id)));
			if (pairsGone) this.similar.update((listed) => listed?.filter((pair) => !pairsGone(pair)));
		} catch (error) {
			this.actionError.set(apiErrorMessage(error));
		} finally {
			this.acting.set(false);
			this.reload();
		}
		this.refocusIfLost(() => this.refocus(acted, resolved));
	}

	private refocus(acted: Acted, resolved: boolean): void {
		let control = acted.control;
		if (resolved && (acted.kind === 'keepSimilar' || acted.kind === 'notDuplicates')) {
			control = this.similarImages()?.controlAt(acted.index, acted.kind) ?? control;
		} else if (resolved && acted.kind !== 'keepSuggested') {
			const listed = this.list();
			const next = listed[acted.index] ?? listed[acted.index - 1];
			if (next) {
				control = acted.kind === 'keepAll' ? this.keepAllId(next) : this.keepId(next.suggested);
			}
		}
		(this.document.getElementById(control) ?? this.document.getElementById(KEEP_SUGGESTED_ID) ?? this.document.getElementById(BACK_ID))?.focus();
	}
}
