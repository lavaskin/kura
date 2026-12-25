import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ParamMap, Router, RouterLink } from '@angular/router';
import { injectDeleteTag } from '@app/components/delete-tag-dialog/delete-tag-dialog';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { LoadError } from '@app/components/load-error/load-error';
import { TagImagesLink } from '@app/components/tag-images-link/tag-images-link';
import { TagPageLink } from '@app/components/tag-page-link/tag-page-link';
import { Tag, TagSort } from '@app/models/tag';
import { CategoriesService } from '@app/services/categories.service';
import { TagsService } from '@app/services/tags.service';
import { apiErrorMessage } from '@app/shared/api';
import { CountPipe } from '@app/shared/count-pipe';
import { injectOpenLibrary } from '@app/shared/open-library';
import { RemovalFocusImports } from '@app/shared/removal-focus';
import { categoryLabel, COLOUR_TEXT } from '@app/shared/tags';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowDownUp, lucideArrowLeft, lucideListFilter, lucidePlus, lucideTags, lucideTrash2 } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { injectNewTag } from './new-tag-dialog';

const PAGE_SIZE = 200;
const SEARCH_AFTER_MS = 150;

const SORT_LABELS: Record<TagSort, string> = { count: 'Most images', least: 'Least images', name: 'Name' };

interface TagQuery {
	search: string;
	categories: number[];
	sort: TagSort;
}

function tagQueryFrom(params: ParamMap): TagQuery {
	const sort = params.get('sort');
	return {
		search: params.get('q') ?? '',
		categories: (params.get('category') ?? '')
			.split(',')
			.filter((id) => id !== '')
			.map(Number)
			.filter((id) => Number.isInteger(id)),
		sort: sort === 'least' || sort === 'name' ? sort : 'count',
	};
}

@Component({
	selector: 'kura-tags-page',
	imports: [
		CountPipe,
		RouterLink,
		NgIcon,
		EmptyState,
		LibraryFallback,
		LoadError,
		RemovalFocusImports,
		TagImagesLink,
		TagPageLink,
		HlmButtonImports,
		HlmDropdownMenuImports,
		HlmInputImports,
		HlmSkeletonImports,
		HlmTooltipImports,
	],
	providers: [provideIcons({ lucideArrowDownUp, lucideArrowLeft, lucideListFilter, lucidePlus, lucideTags, lucideTrash2 })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	templateUrl: './tags.page.html',
})
export class TagsPage {
	readonly id = input.required<string>();

	private readonly tagsService = inject(TagsService);
	private readonly router = inject(Router);
	private readonly route = inject(ActivatedRoute);
	private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });
	private readonly newTag = injectNewTag();
	private readonly deleteTag = injectDeleteTag();
	private readonly categoriesService = inject(CategoriesService);

	protected readonly library = injectOpenLibrary(this.id);
	protected readonly query = computed(() => tagQueryFrom(this.queryParams()), {
		equal: (a, b) => JSON.stringify(a) === JSON.stringify(b),
	});
	protected readonly categories = computed(() => this.categoriesService.of(this.id()));
	protected readonly label = categoryLabel;
	protected readonly colours = COLOUR_TEXT;
	protected readonly categoryFilter = computed(() => {
		const chosen = this.query().categories;
		if (chosen.length === 0) return 'All categories';
		const only = chosen.length === 1 ? this.categories().label(chosen[0]) : '';
		return only || (chosen.length === 1 ? '1 category' : `${chosen.length} categories`);
	});
	protected readonly sorts = (Object.keys(SORT_LABELS) as TagSort[]).map((value) => ({ value, label: SORT_LABELS[value] }));
	protected readonly sortLabel = computed(() => SORT_LABELS[this.query().sort]);
	protected readonly filtered = computed(() => this.query().search.trim() !== '' || this.query().categories.length > 0);
	protected readonly placeholders = Array.from({ length: 8 }, (_, i) => i);

	protected readonly tags = signal<Tag[]>([]);
	protected readonly total = signal(0);
	private readonly loaded = signal(false);
	private readonly error = signal<unknown>(null);
	protected readonly ready = computed(() => this.loaded() && this.categories().ready());
	protected readonly loadError = computed(() => this.error() ?? this.categories().failed());
	protected readonly loadingMore = signal(false);
	protected readonly more = computed(() => this.tags().length < this.total());

	protected readonly deleting = signal<ReadonlySet<number>>(new Set());
	protected readonly actionError = signal<string | null>(null);

	private generation = 0;
	private loading = false;

	constructor() {
		let first = true;
		effect((onCleanup) => {
			const libraryId = this.library()?.id;
			const query = this.query();
			if (libraryId === undefined) return;
			const timer = setTimeout(() => untracked(() => void this.load(libraryId, query)), first ? 0 : SEARCH_AFTER_MS);
			first = false;
			onCleanup(() => clearTimeout(timer));
		});
		effect(() => {
			this.query();
			this.actionError.set(null);
		});
	}

	protected reload(): void {
		const libraryId = this.library()?.id;
		if (libraryId !== undefined) void this.load(libraryId, this.query());
		if (this.categories().failed()) void this.categories().reload();
	}

	protected async loadMore(): Promise<void> {
		const libraryId = this.library()?.id;
		if (libraryId === undefined || this.loadingMore()) return;
		const generation = this.generation;
		this.loadingMore.set(true);
		try {
			const page = await this.tagsService.list(libraryId, { ...this.query(), offset: this.tags().length, limit: PAGE_SIZE });
			if (generation !== this.generation) return;
			const known = new Set(this.tags().map((tag) => tag.id));
			this.tags.update((tags) => [...tags, ...page.tags.filter((tag) => !known.has(tag.id))]);
			this.total.set(page.total);
		} catch (error) {
			if (generation === this.generation) this.error.set(error);
		} finally {
			if (generation === this.generation) this.loadingMore.set(false);
		}
	}

	protected makeTag(): void {
		const libraryId = this.library()?.id;
		const categories = this.query().categories;
		if (libraryId !== undefined) this.newTag(libraryId, categories.length === 1 ? categories[0] : this.categories().default()?.id);
	}

	protected async delete(tag: Tag, event: MouseEvent): Promise<void> {
		const libraryId = this.library()?.id;
		if (libraryId === undefined) return;
		if (tag.count === 0) {
			if (event.detail <= 1) await this.deleteUnused(libraryId, tag);
			return;
		}
		this.actionError.set(null);
		const result = await this.deleteTag(libraryId, tag);
		if (result && 'error' in result) this.actionError.set(result.error);
		if (result && 'deleted' in result) this.forget(libraryId, tag);
	}

	protected search(event: Event): void {
		this.change({ search: (event.target as HTMLInputElement).value });
	}

	protected toggleCategory(categoryId: number): void {
		const chosen = this.query().categories;
		const ids = chosen.includes(categoryId) ? chosen.filter((id) => id !== categoryId) : [...chosen, categoryId];
		this.change({ categories: this.categories().list().map((category) => category.id).filter((id) => ids.includes(id)) });
	}

	protected showAllCategories(): void {
		this.change({ categories: [] });
	}

	protected sortBy(sort: TagSort): void {
		this.change({ sort });
	}

	private async deleteUnused(libraryId: string, tag: Tag): Promise<void> {
		if (this.deleting().has(tag.id)) return;
		this.actionError.set(null);
		this.deleting.update((ids) => new Set([...ids, tag.id]));
		try {
			await this.tagsService.delete(libraryId, tag.id);
			this.forget(libraryId, tag);
		} catch (error) {
			this.actionError.set(apiErrorMessage(error));
		} finally {
			this.deleting.update((ids) => new Set([...ids].filter((id) => id !== tag.id)));
		}
	}

	private forget(libraryId: string, tag: Tag): void {
		if (libraryId !== this.library()?.id) return;
		if (this.tags().some((listed) => listed.id === tag.id)) {
			this.tags.update((tags) => tags.filter((listed) => listed.id !== tag.id));
			this.total.update((total) => total - 1);
		}
		const outOfDate = this.loading || this.loadingMore() || (this.tags().length === 0 && this.more());
		if (outOfDate) void this.load(libraryId, this.query());
	}

	private change(change: Partial<TagQuery>): void {
		const query = { ...this.query(), ...change };
		void this.router.navigate([], {
			relativeTo: this.route,
			queryParams: {
				q: query.search || null,
				category: query.categories.length > 0 ? query.categories.join(',') : null,
				sort: query.sort === 'count' ? null : query.sort,
			},
			replaceUrl: true,
		});
	}

	private async load(libraryId: string, query: TagQuery): Promise<void> {
		const generation = ++this.generation;
		this.loading = true;
		this.error.set(null);
		this.loadingMore.set(false);
		try {
			const page = await this.tagsService.list(libraryId, { ...query, limit: PAGE_SIZE });
			if (generation !== this.generation) return;
			this.tags.set(page.tags);
			this.total.set(page.total);
			this.loaded.set(true);
		} catch (error) {
			if (generation === this.generation) this.error.set(error);
		} finally {
			if (generation === this.generation) this.loading = false;
		}
	}
}
