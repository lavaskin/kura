import { afterNextRender, Component, computed, effect, inject, Injector, input, LOCALE_ID, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ParamMap, Router, RouterLink } from '@angular/router';
import { injectConfirmBigChange } from '@app/components/big-change-dialog/big-change-dialog';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { LoadError } from '@app/components/load-error/load-error';
import { TagImagesLink } from '@app/components/tag-images-link/tag-images-link';
import { TagPageLink } from '@app/components/tag-page-link/tag-page-link';
import { Tag, TagSort } from '@app/models/tag';
import { tagDeletion } from '@app/pages/tag/tag-deletion';
import { CategoriesService } from '@app/services/categories.service';
import { TagsService } from '@app/services/tags.service';
import { apiErrorMessage, attempt, isConflict } from '@app/shared/api';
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
import { TagList, TagQuery } from './tag-list';

const SEARCH_AFTER_MS = 150;

const SORT_LABELS: Record<TagSort, string> = { count: 'Most images', least: 'Least images', name: 'Name' };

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
	providers: [TagList, provideIcons({ lucideArrowDownUp, lucideArrowLeft, lucideListFilter, lucidePlus, lucideTags, lucideTrash2 })],
	host: { class: 'flex flex-1 flex-col' },
	templateUrl: './tags.page.html',
})
export class TagsPage {
	readonly id = input.required<string>();

	private readonly tagsService = inject(TagsService);
	private readonly injector = inject(Injector);
	private readonly router = inject(Router);
	private readonly route = inject(ActivatedRoute);
	private readonly queryParams = toSignal(this.route.queryParamMap, { requireSync: true });
	private readonly newTag = injectNewTag();
	private readonly confirm = injectConfirmBigChange();
	private readonly locale = inject(LOCALE_ID);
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

	protected readonly list = inject(TagList);
	protected readonly ready = computed(() => this.list.loaded() && this.categories().ready());
	protected readonly loadError = computed(() => this.list.error() ?? this.categories().failed());

	protected readonly deleting = signal<ReadonlySet<number>>(new Set());
	protected readonly actionError = signal<string | null>(null);

	constructor() {
		let opened: string | undefined;
		effect((onCleanup) => {
			const libraryId = this.library()?.id;
			const query = this.query();
			if (libraryId === undefined) return;
			if (libraryId !== opened) {
				opened = libraryId;
				untracked(() => void this.list.load(libraryId, query));
				return;
			}
			const timer = setTimeout(() => untracked(() => void this.list.load(libraryId, query)), SEARCH_AFTER_MS);
			onCleanup(() => clearTimeout(timer));
		});
		effect(() => {
			this.id();
			this.query();
			this.actionError.set(null);
		});
	}

	protected reload(): void {
		const libraryId = this.library()?.id;
		if (libraryId !== undefined) void this.list.load(libraryId, this.query());
		if (this.categories().failed()) void this.categories().reload();
	}

	protected makeTag(): void {
		const libraryId = this.library()?.id;
		if (libraryId === undefined) return;
		const chosen = this.query().categories;
		const only = chosen.length === 1 ? this.categories().byId().get(chosen[0]) : undefined;
		this.newTag(libraryId, (only ?? this.categories().default())?.id);
	}

	protected ignoreHeldKey(event: Event): void {
		if ((event as KeyboardEvent).repeat) event.preventDefault();
	}

	protected async delete(tag: Tag, event: MouseEvent): Promise<void> {
		const libraryId = this.library()?.id;
		if (libraryId === undefined || this.deleting().has(tag.id)) return;
		if (tag.count === 0 && event.detail > 1) return;
		this.actionError.set(null);
		const toConfirm = tag.count === 0 ? await this.deleteUnused(libraryId, tag) : tag;
		if (toConfirm === null || libraryId !== this.library()?.id) return;
		if (!(await this.confirm(tagDeletion(toConfirm, this.locale)))) return;
		this.markDeleting(tag.id, true);
		await attempt({ error: this.actionError, here: () => libraryId === this.library()?.id }, async () => {
			await this.tagsService.delete(libraryId, tag.id);
			this.list.deleted(libraryId, tag.id);
		});
		this.markDeleting(tag.id, false);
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

	private markDeleting(tagId: number, deleting: boolean): void {
		this.deleting.update((ids) => new Set(deleting ? [...ids, tagId] : [...ids].filter((id) => id !== tagId)));
	}

	private async deleteUnused(libraryId: string, tag: Tag): Promise<Tag | null> {
		this.markDeleting(tag.id, true);
		let usedSince: Tag | null = null;
		try {
			await this.tagsService.deleteUnused(libraryId, tag.id);
			this.list.deleted(libraryId, tag.id);
		} catch (error) {
			usedSince = isConflict(error) ? await this.ifUsed(libraryId, tag.id) : null;
			if (usedSince === null) this.actionError.set(apiErrorMessage(error));
		} finally {
			this.markDeleting(tag.id, false);
		}
		if (usedSince !== null) {
			void this.list.refresh();
			await new Promise<void>((resolve) => afterNextRender(() => resolve(), { injector: this.injector }));
		}
		return usedSince;
	}

	private async ifUsed(libraryId: string, tagId: number): Promise<Tag | null> {
		try {
			const { tag } = await this.tagsService.details(libraryId, tagId);
			return tag.count > 0 ? tag : null;
		} catch {
			return null;
		}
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
}
