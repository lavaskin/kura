import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { LoadError } from '@app/components/load-error/load-error';
import { FolderGives, ImportChoices, ImportFolder, ImportName, ImportReview } from '@app/models/folder';
import { CategoriesService } from '@app/services/categories.service';
import { FolderImportService } from '@app/services/folder-import.service';
import { apiErrorMessage } from '@app/shared/api';
import { injectOpenLibrary } from '@app/shared/open-library';
import { categoryWords } from '@app/shared/tags';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowLeft } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { injectFolderDialog } from './folder-dialog';
import { FolderLevels } from './folder-levels';
import { FolderList } from './folder-list';
import { RepeatedNames } from './repeated-names';

interface NameChoice {
	same: boolean;
	gives: FolderGives | null;
}

@Component({
	selector: 'kura-folder-import-page',
	imports: [
		RouterLink,
		NgIcon,
		LibraryFallback,
		LoadError,
		FolderLevels,
		FolderList,
		RepeatedNames,
		HlmButtonImports,
		HlmCheckboxImports,
		HlmLabelImports,
		HlmSkeletonImports,
	],
	providers: [provideIcons({ lucideArrowLeft })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	templateUrl: './folder-import.page.html',
})
export class FolderImportPage {
	readonly id = input.required<string>();

	private readonly service = inject(FolderImportService);
	private readonly router = inject(Router);
	private readonly categoriesService = inject(CategoriesService);
	private readonly openDialog = injectFolderDialog();

	protected readonly library = injectOpenLibrary(this.id);
	private readonly libraryId = computed(() => this.library()?.id);
	protected readonly categories = computed(() => this.categoriesService.of(this.id()));

	private readonly levels = signal<number[] | null>(null);
	private readonly nested = signal<boolean | null>(null);
	private readonly names = signal<ReadonlyMap<string, NameChoice>>(new Map());
	private readonly corrections = signal<ReadonlyMap<string, FolderGives>>(new Map());
	protected readonly implications = signal(true);

	protected readonly review = signal<ImportReview | null>(null);
	protected readonly reviewing = signal(false);
	private readonly error = signal<unknown>(null);
	protected readonly ready = computed(() => this.review() !== null && this.categories().ready());
	protected readonly loadError = computed(() => (this.review() === null ? this.error() : null) ?? this.categories().failed());
	protected readonly reviewError = computed(() => (this.review() !== null && this.error() ? apiErrorMessage(this.error()) : null));
	protected readonly implying = computed(() => {
		const review = this.review();
		if (!review?.nested) return null;
		const [first, second] = review.levels;
		const parent = first === undefined ? undefined : this.categories().byId().get(first);
		const child = second === undefined ? undefined : this.categories().byId().get(second);
		return parent && child ? { parent: categoryWords(parent.name), child: categoryWords(child.name) } : null;
	});
	protected readonly importing = signal(false);
	protected readonly importError = signal<string | null>(null);
	protected readonly placeholders = [0, 1, 2, 3, 4, 5];
	private generation = 0;

	constructor() {
		effect(() => {
			const libraryId = this.libraryId();
			if (libraryId === undefined) return;
			untracked(() => {
				this.levels.set(null);
				this.nested.set(null);
				this.names.set(new Map());
				this.corrections.set(new Map());
				this.review.set(null);
				void this.load(libraryId);
			});
		});
	}

	protected reload(): void {
		const libraryId = this.libraryId();
		if (libraryId !== undefined) void this.load(libraryId);
		if (this.categories().failed()) void this.categories().reload();
	}

	protected changeLevels(libraryId: string, levels: number[]): void {
		this.levels.set(levels);
		void this.load(libraryId);
	}

	protected changeNested(libraryId: string, nested: boolean): void {
		this.nested.set(nested);
		void this.load(libraryId);
	}

	protected chooseSame(libraryId: string, name: ImportName, same: boolean): void {
		this.names.update((names) => new Map(names).set(name.name, { same, gives: names.get(name.name)?.gives ?? null }));
		void this.load(libraryId);
	}

	protected editName(libraryId: string, ratingsOn: boolean, name: ImportName): void {
		this.openDialog({
			libraryId,
			title: `Every folder named ${name.name}`,
			description: `The ${name.folders} folders named ${name.name}, and the folders inside them, give their images these tags and rating.`,
			inboxHint: 'Their images, and those in the folders inside them, wait in the inbox to be sorted.',
			gives: name.gives,
			ratingsOn,
			corrected: false,
			save: (gives) => {
				this.names.update((names) => new Map(names).set(name.name, { same: true, gives }));
				void this.load(libraryId);
			},
		});
	}

	protected editFolder(libraryId: string, ratingsOn: boolean, folder: ImportFolder): void {
		const own = folder.path === '';
		this.openDialog({
			libraryId,
			title: own ? folder.name : folder.path,
			description: own
				? "Every image in the library gets this folder's tags and rating."
				: 'Images in this folder, and in the folders inside it, get these tags and rating.',
			inboxHint: own
				? 'The files loose in it wait in the inbox to be sorted.'
				: 'Its images, and those in the folders inside it, wait in the inbox to be sorted.',
			gives: folder.gives,
			ratingsOn,
			corrected: folder.origin === 'corrected',
			save: (gives) => {
				this.corrections.update((corrections) => {
					const next = new Map(corrections);
					if (gives) next.set(folder.path, gives);
					else next.delete(folder.path);
					return next;
				});
				void this.load(libraryId);
			},
		});
	}

	protected async import(libraryId: string): Promise<void> {
		this.importing.set(true);
		this.importError.set(null);
		try {
			await this.service.import(libraryId, { ...this.choices(), implications: this.implying() !== null && this.implications() });
			await this.router.navigate(['/libraries', libraryId]);
		} catch (error) {
			this.importError.set(apiErrorMessage(error));
		} finally {
			this.importing.set(false);
		}
	}

	private choices(): ImportChoices {
		return {
			levels: this.levels(),
			nested: this.nested(),
			names: [...this.names()].map(([name, choice]) => ({ name, ...choice })),
			folders: [...this.corrections()].map(([path, gives]) => ({ path, gives })),
			implications: false,
		};
	}

	private async load(libraryId: string): Promise<void> {
		const generation = ++this.generation;
		this.reviewing.set(true);
		this.error.set(null);
		try {
			const review = await this.service.review(libraryId, this.choices());
			if (generation === this.generation) this.review.set(review);
		} catch (error) {
			if (generation === this.generation) this.error.set(error);
		} finally {
			if (generation === this.generation) this.reviewing.set(false);
		}
	}
}
