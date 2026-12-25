import { ChangeDetectionStrategy, Component, computed, effect, ElementRef, inject, input, signal, untracked, viewChild } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { FolderLevels } from '@app/components/folder-levels/folder-levels';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { LoadError } from '@app/components/load-error/load-error';
import { LoadErrorLine } from '@app/components/load-error-line/load-error-line';
import { FolderGives, ImportChoices, ImportFolder, ImportName, ImportReview, NameChoice } from '@app/models/folder';
import { CategoriesService } from '@app/services/categories.service';
import { FolderImportService } from '@app/services/folder-import.service';
import { apiErrorMessage } from '@app/shared/api';
import { injectBackLink } from '@app/shared/back-to-settings';
import { CountPipe } from '@app/shared/count-pipe';
import { injectRefocusIfLost } from '@app/shared/focus-lost';
import { injectOpenLibrary } from '@app/shared/open-library';
import { categoryWords } from '@app/shared/tags';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowLeft } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { injectFolderDialog } from './folder-dialog';
import { FolderList } from './folder-list';
import { RepeatedNames } from './repeated-names';

@Component({
	selector: 'kura-folder-import-page',
	imports: [
		CountPipe,
		RouterLink,
		NgIcon,
		LibraryFallback,
		LoadError,
		LoadErrorLine,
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
	private readonly refocusIfLost = injectRefocusIfLost();

	private readonly reviewErrorLine = viewChild(LoadErrorLine);
	private readonly importButton = viewChild<ElementRef<HTMLButtonElement>>('importButton');

	protected readonly library = injectOpenLibrary(this.id);
	private readonly libraryId = computed(() => this.library()?.id);
	protected readonly categories = computed(() => this.categoriesService.of(this.id()));
	protected readonly back = injectBackLink(this.library);

	private readonly levels = signal<number[] | null>(null);
	private readonly nested = signal<boolean | null>(null);
	private readonly names = signal<ReadonlyMap<string, NameChoice> | null>(null);
	private readonly corrections = signal<ReadonlyMap<string, FolderGives> | null>(null);
	protected readonly implications = signal(true);

	protected readonly review = signal<ImportReview | null>(null);
	protected readonly reviewing = signal(false);
	private readonly error = signal<unknown>(null);
	protected readonly ready = computed(() => this.review() !== null && this.categories().ready());
	protected readonly loadError = computed(() => (this.review() === null ? this.error() : null) ?? this.categories().failed());
	protected readonly reviewError = computed(() => (this.review() !== null ? this.error() : null));
	protected readonly shownLevels = computed(() => this.levels() ?? this.review()?.levels ?? []);
	protected readonly shownNested = computed(() => this.nested() ?? this.review()?.nested ?? true);
	protected readonly shownNames = computed(() =>
		(this.review()?.names ?? []).map((name) => ({ ...name, same: this.names()?.get(name.name)?.same ?? name.same })),
	);
	protected readonly undecided = computed(() => this.shownNames().filter((name) => name.same && !name.decided).length);
	protected readonly implication = computed(() => {
		const levels = this.shownLevels();
		if (!this.shownNested() || levels.length < 2) return null;
		if (levels.length > 2) return 'Make the tag of each folder at a level below the top imply the tag of the folder above it';
		const [parent, child] = levels.map((level) => this.categories().byId().get(level));
		return parent && child ? `Make each ${categoryWords(child.name)} tag imply the ${categoryWords(parent.name)} tag of the folder above it` : null;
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
				this.names.set(null);
				this.corrections.set(null);
				this.implications.set(true);
				this.review.set(null);
				this.importing.set(false);
				this.importError.set(null);
				void this.load(libraryId);
			});
		});
	}

	protected reload(): void {
		const libraryId = this.libraryId();
		if (libraryId !== undefined) void this.load(libraryId);
		if (this.categories().failed()) void this.categories().reload();
	}

	protected async reviewAgain(libraryId: string): Promise<void> {
		await this.load(libraryId);
		this.refocusIfLost(() => (this.reviewErrorLine() ?? this.importButton()?.nativeElement)?.focus());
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
		this.names.update((names) => new Map(names).set(name.name, { same, gives: names?.get(name.name)?.gives ?? null }));
		void this.load(libraryId);
	}

	protected async editName(libraryId: string, ratingsOn: boolean, name: ImportName): Promise<void> {
		const corrected = (this.names()?.get(name.name)?.gives ?? null) !== null;
		const gives = await this.openDialog({ libraryId, ratingsOn, target: { name }, corrected });
		if (gives === undefined) return;
		this.names.update((names) => new Map(names).set(name.name, { same: true, gives }));
		void this.load(libraryId);
	}

	protected async editFolder(libraryId: string, ratingsOn: boolean, folder: ImportFolder): Promise<void> {
		const gives = await this.openDialog({ libraryId, ratingsOn, target: { folder }, corrected: folder.origin === 'corrected' });
		if (gives === undefined) return;
		this.corrections.update((corrections) => {
			const next = new Map(corrections);
			if (gives) next.set(folder.path, gives);
			else next.delete(folder.path);
			return next;
		});
		void this.load(libraryId);
	}

	protected async import(libraryId: string): Promise<void> {
		this.importing.set(true);
		this.importError.set(null);
		try {
			await this.service.import(libraryId, this.choices());
			if (this.libraryId() === libraryId) await this.router.navigate(['/libraries', libraryId]);
		} catch (error) {
			if (this.libraryId() === libraryId) this.importError.set(apiErrorMessage(error));
		} finally {
			if (this.libraryId() === libraryId) this.importing.set(false);
		}
	}

	private choices(): ImportChoices {
		const names = this.names();
		const corrections = this.corrections();
		return {
			levels: this.levels(),
			nested: this.nested(),
			names: names && [...names].map(([name, choice]) => ({ name, ...choice })),
			folders: corrections && [...corrections].map(([path, gives]) => ({ path, gives })),
			implications: this.implication() !== null && this.implications(),
		};
	}

	private async load(libraryId: string): Promise<void> {
		const generation = ++this.generation;
		this.reviewing.set(true);
		this.error.set(null);
		try {
			const review = await this.service.review(libraryId, this.choices());
			if (generation !== this.generation) return;
			this.names.update(
				(names) =>
					names ??
					new Map(review.names.filter((name) => name.decided).map((name) => [name.name, { same: name.same, gives: name.same ? name.gives : null }])),
			);
			this.corrections.update(
				(corrections) =>
					corrections ?? new Map(review.folders.filter((folder) => folder.origin === 'corrected').map((folder) => [folder.path, folder.gives])),
			);
			this.review.set(review);
		} catch (error) {
			if (generation === this.generation) this.error.set(error);
		} finally {
			if (generation === this.generation) this.reviewing.set(false);
		}
	}
}
