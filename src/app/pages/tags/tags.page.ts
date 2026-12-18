import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, inject, input, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ParamMap, Router, RouterLink } from '@angular/router';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LoadError } from '@app/components/load-error/load-error';
import { TagLink } from '@app/components/tag-link/tag-link';
import { Tag, TagCategory, TagSort } from '@app/models/tag';
import { LibrariesService } from '@app/services/libraries.service';
import { TagsService } from '@app/services/tags.service';
import { CountPipe } from '@app/shared/count-pipe';
import { CATEGORY_LABELS, TAG_CATEGORIES } from '@app/shared/tags';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowDownUp, lucideArrowLeft, lucideFolderX, lucidePlus, lucideTags } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { injectNewTag } from './new-tag-dialog';

const PAGE_SIZE = 200;
const SEARCH_AFTER_MS = 150;

const SORT_LABELS: Record<TagSort, string> = { count: 'Most images', name: 'Name' };

interface TagQuery {
	search: string;
	categories: TagCategory[];
	sort: TagSort;
}

function tagQueryFrom(params: ParamMap): TagQuery {
	const categories = (params.get('category') ?? '').split(',');
	return {
		search: params.get('q') ?? '',
		categories: TAG_CATEGORIES.filter((category) => categories.includes(category)),
		sort: params.get('sort') === 'name' ? 'name' : 'count',
	};
}

@Component({
	selector: 'kura-tags-page',
	imports: [
		CountPipe,
		RouterLink,
		NgIcon,
		EmptyState,
		LoadError,
		TagLink,
		HlmButtonImports,
		HlmDropdownMenuImports,
		HlmInputImports,
		HlmSkeletonImports,
		HlmToggleGroupImports,
	],
	providers: [provideIcons({ lucideArrowDownUp, lucideArrowLeft, lucideFolderX, lucidePlus, lucideTags })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	templateUrl: './tags.page.html',
})
export class TagsPage {
	readonly id = input.required<string>();

	private readonly libraries = inject(LibrariesService);
	private readonly tagsService = inject(TagsService);
	private readonly router = inject(Router);
	private readonly route = inject(ActivatedRoute);
	private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });
	private readonly newTag = injectNewTag();

	protected readonly list = this.libraries.libraries;
	protected readonly library = computed(() =>
		this.list.hasValue() ? this.list.value().find((library) => library.id === this.id()) : undefined,
	);
	protected readonly query = computed(() => tagQueryFrom(this.queryParams()), {
		equal: (a, b) => JSON.stringify(a) === JSON.stringify(b),
	});
	protected readonly categories = TAG_CATEGORIES.map((value) => ({ value, label: CATEGORY_LABELS[value] }));
	protected readonly categoryLabels = CATEGORY_LABELS;
	protected readonly sorts = (Object.keys(SORT_LABELS) as TagSort[]).map((value) => ({ value, label: SORT_LABELS[value] }));
	protected readonly sortLabel = computed(() => SORT_LABELS[this.query().sort]);
	protected readonly filtered = computed(() => this.query().search.trim() !== '' || this.query().categories.length > 0);
	protected readonly placeholders = Array.from({ length: 8 }, (_, i) => i);

	protected readonly tags = signal<Tag[]>([]);
	protected readonly total = signal(0);
	protected readonly loaded = signal(false);
	protected readonly error = signal<unknown>(null);
	protected readonly loadingMore = signal(false);
	protected readonly more = computed(() => this.tags().length < this.total());

	private generation = 0;

	constructor() {
		effect(() => this.libraries.openId.set(this.id()));
		inject(DestroyRef).onDestroy(() => this.libraries.openId.set(null));
		let first = true;
		effect((onCleanup) => {
			const libraryId = this.library()?.id;
			const query = this.query();
			if (libraryId === undefined) return;
			const timer = setTimeout(() => untracked(() => void this.load(libraryId, query)), first ? 0 : SEARCH_AFTER_MS);
			first = false;
			onCleanup(() => clearTimeout(timer));
		});
	}

	protected reload(): void {
		const libraryId = this.library()?.id;
		if (libraryId !== undefined) void this.load(libraryId, this.query());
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

	protected addTag(): void {
		const libraryId = this.library()?.id;
		const categories = this.query().categories;
		if (libraryId !== undefined) this.newTag(libraryId, categories.length === 1 ? categories[0] : 'general');
	}

	protected search(event: Event): void {
		this.change({ search: (event.target as HTMLInputElement).value });
	}

	protected showCategories(categories: TagCategory | TagCategory[] | null | undefined): void {
		this.change({ categories: TAG_CATEGORIES.filter((c) => (Array.isArray(categories) ? categories.includes(c) : categories === c)) });
	}

	protected sortBy(sort: TagSort): void {
		this.change({ sort });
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
		}
	}
}
