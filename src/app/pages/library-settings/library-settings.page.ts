import { DatePipe, formatNumber } from '@angular/common';
import {
	Component,
	computed,
	inject,
	input,
	linkedSignal,
	LOCALE_ID,
	resource,
	signal,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { injectConfirmBigChange } from '@app/components/big-change-dialog/big-change-dialog';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { FolderLevels } from '@app/components/folder-levels/folder-levels';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { LoadError } from '@app/components/load-error/load-error';
import { SectionCard } from '@app/components/section-card/section-card';
import { SwitchRow } from '@app/components/switch-row/switch-row';
import { injectTidyDialog } from '@app/components/tidy-dialog/tidy-dialog';
import { FolderLevelChoices, Library, Snapshot, SnapshotKind } from '@app/models/library';
import { CategoriesService } from '@app/services/categories.service';
import { LibrariesService } from '@app/services/libraries.service';
import { saveChoice } from '@app/shared/api';
import { BACK_TO_SETTINGS } from '@app/shared/back-to-settings';
import { BytesPipe } from '@app/shared/bytes-pipe';
import { count, CountPipe } from '@app/shared/count-pipe';
import { folderLevelsOf } from '@app/shared/folder-levels';
import { injectOpenLibrary, injectReloadWhenChanged } from '@app/shared/open-library';
import { placeOf } from '@app/shared/place';
import { injectReload } from '@app/shared/reload';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArchiveRestore, lucideArrowLeft, lucideDatabaseBackup, lucideFolderTree } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { CategorySettings } from './category-settings';
import { SuggestionSettings } from './suggestion-settings';
import { injectRestoreSnapshot } from './restore-snapshot-dialog';

const SNAPSHOT_KINDS: Record<SnapshotKind, string> = {
	daily: 'Daily',
	beforeMigration: 'Before an upgrade',
	beforeRestore: 'Before a restore',
};

@Component({
	selector: 'kura-library-settings-page',
	imports: [
		DatePipe,
		BytesPipe,
		CountPipe,
		RouterLink,
		NgIcon,
		EmptyState,
		LibraryFallback,
		LoadError,
		SectionCard,
		CategorySettings,
		FolderLevels,
		SuggestionSettings,
		SwitchRow,
		HlmButtonImports,
		HlmSkeletonImports,
		HlmSwitchImports,
	],
	providers: [provideIcons({ lucideArchiveRestore, lucideArrowLeft, lucideDatabaseBackup, lucideFolderTree })],
	host: { class: 'flex flex-1 flex-col' },
	templateUrl: './library-settings.page.html',
})
export class LibrarySettingsPage {
	readonly id = input.required<string>();

	private readonly service = inject(LibrariesService);
	private readonly categories = inject(CategoriesService);
	private readonly locale = inject(LOCALE_ID);

	protected readonly library = injectOpenLibrary(this.id);
	private readonly libraryId = computed(() => this.library()?.id);

	protected readonly snapshots = resource({
		params: () => this.libraryId(),
		loader: ({ params }) => this.service.snapshots(params),
	});
	private readonly reloadSnapshots = injectReload(this.snapshots);
	protected readonly place = computed(() => {
		const library = this.library();
		return library ? placeOf(library.levels, this.categories.of(library.id), library.fallbackCategoryId) : 'its place';
	});
	protected readonly backToSettings = BACK_TO_SETTINGS;
	protected readonly unreadableTotal = computed(() => (this.library()?.unreadableCount ?? 0) + (this.library()?.ignoredCount ?? 0));
	protected readonly unreadableSummary = computed(() => {
		const total = this.unreadableTotal();
		const ignored = this.library()?.ignoredCount ?? 0;
		if (total === 0) return 'kura has read every file in this library.';
		const couldnt = `kura couldn't read ${count(total, this.locale, 'file')} in this library`;
		if (ignored === 0) return `${couldnt}.`;
		if (ignored === total) return `${couldnt}, and ${total === 1 ? "it's" : "they're"} ignored.`;
		return `${couldnt}, and ${formatNumber(ignored, this.locale)} of them ${ignored === 1 ? 'is' : 'are'} ignored.`;
	});
	protected readonly duplicateSummary = computed(() => {
		const duplicates = this.library()?.duplicateCount ?? 0;
		const similar = this.library()?.similarCount ?? 0;
		if (duplicates === 0 && similar === 0) return 'Every image in this library has one file, or keeps all of its files, and none looks like another.';
		const saved = `${count(duplicates, this.locale, 'image')} ${duplicates === 1 ? 'is' : 'are'} saved more than once`;
		const alike = `${count(similar, this.locale, 'pair')} of images ${similar === 1 ? 'looks' : 'look'} alike`;
		if (similar === 0) return `${saved}.`;
		if (duplicates === 0) return `${alike}.`;
		return `${saved}, and ${alike}.`;
	});
	protected readonly hasDuplicates = computed(() => (this.library()?.duplicateCount ?? 0) + (this.library()?.similarCount ?? 0) > 0);
	protected readonly ratings = linkedSignal(() => this.library()?.ratings ?? true);
	protected readonly ratingsError = signal<string | null>(null);
	protected readonly keepSorted = linkedSignal(() => this.library()?.keepSorted ?? false);
	protected readonly keepSortedError = signal<string | null>(null);
	protected readonly openTidy = injectTidyDialog();
	private readonly confirm = injectConfirmBigChange();
	private readonly confirmRestore = injectRestoreSnapshot();
	protected readonly snapshotKinds = SNAPSHOT_KINDS;
	protected readonly restored = signal<{ madeAt: string; movedAside: string | null } | null>(null);
	protected readonly levelCategories = computed(() => {
		const library = this.library();
		return library ? this.categories.of(library.id) : null;
	});
	private readonly savedLevels = computed(
		() => {
			const library = this.library();
			return {
				levels: folderLevelsOf(this.levelCategories()?.list() ?? []),
				nested: library?.nestedLevels ?? true,
				fallback: library?.fallbackCategoryId ?? null,
			};
		},
		{ equal: (a, b) => a.levels.join() === b.levels.join() && a.nested === b.nested && a.fallback === b.fallback },
	);
	protected readonly folderLevels = linkedSignal<FolderLevelChoices>(() => this.savedLevels());
	protected readonly folderLevelsError = signal<string | null>(null);

	constructor() {
		injectReloadWhenChanged(this.library, (library) => [library.state, library.restoredAt], this.reloadSnapshots);
	}

	protected async setRatings(id: string, ratings: boolean): Promise<void> {
		const saved = (): boolean => this.library()?.ratings ?? !ratings;
		await saveChoice({ field: this.ratings, saved, error: this.ratingsError }, ratings, () => this.service.change(id, { ratings }));
	}

	protected changeLevels(id: string, levels: number[]): Promise<void> {
		const fallback = this.folderLevels().fallback;
		return this.saveLevels(id, { ...this.folderLevels(), levels, fallback: fallback !== null && levels.includes(fallback) ? null : fallback });
	}

	protected changeNested(id: string, nested: boolean): Promise<void> {
		return this.saveLevels(id, { ...this.folderLevels(), nested });
	}

	protected changeFallback(id: string, fallback: number | null): Promise<void> {
		return this.saveLevels(id, { ...this.folderLevels(), fallback });
	}

	private async saveLevels(id: string, choices: FolderLevelChoices): Promise<void> {
		this.folderLevels.set(choices);
		this.folderLevelsError.set(null);
		if (this.library()?.keepSorted) {
			const confirmed = await this.confirm({
				title: 'Change the folder levels?',
				description: 'Keep sorted turns off until the next Tidy, whose summary shows what the new levels would move.',
				confirm: 'Change the levels',
			});
			if (!confirmed) {
				this.folderLevels.set(this.savedLevels());
				return;
			}
		}
		await saveChoice({ field: this.folderLevels, saved: this.savedLevels, error: this.folderLevelsError }, choices, async () => {
			await this.categories.of(id).saveFolderLevels(choices);
			this.service.folderLevelsSaved(id, choices);
		});
	}

	protected async restore(library: Library, snapshot: Snapshot): Promise<void> {
		this.restored.set(null);
		const restored = await this.confirmRestore(library, snapshot);
		if (restored && this.libraryId() === library.id) this.restored.set({ madeAt: snapshot.madeAt, movedAside: restored.movedAside });
	}

	protected async setKeepSorted(id: string, keepSorted: boolean): Promise<void> {
		const saved = (): boolean => this.library()?.keepSorted ?? !keepSorted;
		await saveChoice({ field: this.keepSorted, saved, error: this.keepSortedError }, keepSorted, () => this.service.change(id, { keepSorted }));
	}
}
