import { DatePipe, DOCUMENT, formatNumber } from '@angular/common';
import {
	afterNextRender,
	ChangeDetectionStrategy,
	Component,
	computed,
	effect,
	inject,
	Injector,
	input,
	LOCALE_ID,
	resource,
	signal,
	untracked,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { BigChange, injectConfirmBigChange } from '@app/components/big-change-dialog/big-change-dialog';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { LoadError } from '@app/components/load-error/load-error';
import { Duplicate, DuplicateFile } from '@app/models/duplicate';
import { DuplicatesService } from '@app/services/duplicates.service';
import { ImagesService } from '@app/services/images.service';
import { apiErrorMessage } from '@app/shared/api';
import { CLOSE_GOES_BACK } from '@app/shared/back-to-grid';
import { BytesPipe } from '@app/shared/bytes-pipe';
import { count, CountPipe } from '@app/shared/count-pipe';
import { injectOpenLibrary } from '@app/shared/open-library';
import { SafeMode } from '@app/shared/safe-mode';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowLeft, lucideCopyCheck, lucideEyeOff, lucideFiles, lucideFolderOpen, lucideListChecks } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';

const BACK_ID = 'duplicates-back';
const KEEP_SUGGESTED_ID = 'keep-suggested';

type Acted = { kind: 'keep' | 'keepAll'; index: number; control: string } | { kind: 'keepSuggested'; control: string };

interface Outcome {
	warning: string | null;
	resolved: number[];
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
		HlmBadgeImports,
		HlmButtonImports,
		HlmSkeletonImports,
		HlmTooltipImports,
	],
	providers: [provideIcons({ lucideArrowLeft, lucideCopyCheck, lucideEyeOff, lucideFiles, lucideFolderOpen, lucideListChecks })],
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
	private readonly injector = inject(Injector);
	private readonly locale = inject(LOCALE_ID);
	private readonly safeMode = inject(SafeMode);

	protected readonly library = injectOpenLibrary(this.id);
	private readonly libraryId = computed(() => this.library()?.id);
	private readonly safe = computed(() => this.safeMode.appliesTo(this.library()));
	private readonly listChanges = computed(() => {
		const library = this.library();
		if (!library) return null;
		return {
			id: library.id,
			version: [library.state, library.duplicateCount, library.imageCount, library.indexedAt, library.movedAt].join(':'),
		};
	});

	protected readonly duplicates = resource({
		params: () => {
			const id = this.libraryId();
			return id === undefined ? undefined : { id, safe: this.safe() };
		},
		loader: ({ params }) => this.service.list(params.id, params.safe),
	});
	protected readonly placeholders = [1, 2, 3];
	protected readonly backId = BACK_ID;
	protected readonly keepSuggestedId = KEEP_SUGGESTED_ID;
	protected readonly closeGoesBack = CLOSE_GOES_BACK;
	protected readonly viewerQuery = { q: 'duplicates' };
	protected readonly list = computed(() => (this.duplicates.hasValue() ? this.duplicates.value().duplicates : []));
	protected readonly hidden = computed(() => (this.duplicates.hasValue() ? this.duplicates.value().hidden : 0));
	protected readonly leftOut = computed(() => (this.hidden() === 0 ? '' : `, leaving out ${formatNumber(this.hidden(), this.locale)} that safe mode hides`));
	protected readonly files = computed(() => this.list().reduce((files, duplicate) => files + duplicate.files.length, 0));
	private readonly trashing = computed(() => this.files() - this.list().length);
	protected readonly acting = signal(false);
	protected readonly actionError = signal<string | null>(null);

	constructor() {
		let seen: { id: string; version: string } | null = null;
		effect(() => {
			const changes = this.listChanges();
			if (changes === null) return;
			if (seen?.id === changes.id && seen.version !== changes.version) untracked(() => this.duplicates.reload());
			seen = changes;
		});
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

	protected othersOf(duplicate: Duplicate): string {
		const others = duplicate.files.length - 1;
		return others === 1 ? 'the other' : `the ${formatNumber(others, this.locale)} others`;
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
			resolved = gone.size > 0;
			this.duplicates.update((listed) => listed && { ...listed, duplicates: listed.duplicates.filter((duplicate) => !gone.has(duplicate.image.id)) });
		} catch (error) {
			this.actionError.set(apiErrorMessage(error));
		} finally {
			this.acting.set(false);
			this.duplicates.reload();
		}
		afterNextRender(() => this.refocus(acted, resolved), { injector: this.injector });
	}

	private refocus(acted: Acted, resolved: boolean): void {
		const listed = this.list();
		let control = acted.control;
		if (resolved && acted.kind !== 'keepSuggested') {
			const next = listed[acted.index] ?? listed[acted.index - 1];
			if (next) {
				control = acted.kind === 'keepAll' ? this.keepAllId(next) : this.keepId(next.suggested);
			}
		}
		(this.document.getElementById(control) ?? this.document.getElementById(KEEP_SUGGESTED_ID) ?? this.document.getElementById(BACK_ID))?.focus();
	}
}
