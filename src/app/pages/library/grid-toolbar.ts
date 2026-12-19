import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { SelectionActions } from '@app/components/selection-actions/selection-actions';
import { MediaType } from '@app/models/library-image';
import { BrowseQuery, browseQueryParams, ImageSort, MEDIA_TYPES, newSeed, orderOf, Shown, SHOWN } from '@app/shared/browse-query';
import { withoutOrder } from '@app/shared/search';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
	lucideArchive,
	lucideArrowDownUp,
	lucideGrid2x2,
	lucideGrid3x3,
	lucideInbox,
	lucideShuffle,
	lucideSquare,
	lucideTrash2,
} from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { ImageList } from './image-list';
import { THUMBNAIL_SIZES, ThumbnailSize, ThumbnailSizes } from './thumbnail-size';

type Toggled<T> = T | T[] | null | undefined;

const SORT_LABELS: Record<ImageSort, string> = {
	newest: 'Newest added',
	oldest: 'Oldest added',
	modified: 'Recently modified',
	size: 'Largest files',
	resolution: 'Highest resolution',
	random: 'Random',
	tagcount: 'Most tags',
};

const MEDIA_LABELS: Record<MediaType, string> = { image: 'Pictures', animation: 'Animations', video: 'Videos' };
const SHOWN_LABELS: Record<Shown, string> = { all: 'All', inbox: 'Inbox', archived: 'Archived' };
const SIZE_OPTIONS: Record<ThumbnailSize, { icon: string; label: string }> = {
	small: { icon: 'lucideGrid3x3', label: 'Small thumbnails' },
	medium: { icon: 'lucideGrid2x2', label: 'Medium thumbnails' },
	large: { icon: 'lucideSquare', label: 'Large thumbnails' },
};

@Component({
	selector: 'kura-grid-toolbar',
	imports: [NgIcon, SelectionActions, HlmButtonImports, HlmDropdownMenuImports, HlmToggleGroupImports],
	providers: [
		provideIcons({
			lucideArchive,
			lucideArrowDownUp,
			lucideGrid2x2,
			lucideGrid3x3,
			lucideInbox,
			lucideShuffle,
			lucideSquare,
			lucideTrash2,
		}),
	],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-2' },
	templateUrl: './grid-toolbar.html',
})
export class GridToolbar {
	protected readonly list = inject(ImageList);
	protected readonly sizes = inject(ThumbnailSizes);
	private readonly router = inject(Router);
	private readonly route = inject(ActivatedRoute);

	protected readonly query = this.list.query;
	protected readonly sorts = (Object.keys(SORT_LABELS) as ImageSort[]).map((value) => ({ value, label: SORT_LABELS[value] }));
	protected readonly mediaTypes = MEDIA_TYPES.map((value) => ({ value, label: MEDIA_LABELS[value] }));
	protected readonly shown = SHOWN.map((value) => ({ value, label: SHOWN_LABELS[value] }));
	protected readonly thumbnailSizes = THUMBNAIL_SIZES.map((value) => ({ value, ...SIZE_OPTIONS[value] }));
	protected readonly order = computed(() => orderOf(this.query()));
	protected readonly sortLabel = computed(() => SORT_LABELS[this.order()]);
	protected readonly selected = this.list.selectedImages;
	protected readonly anyInInbox = computed(() => this.selected().some((image) => !image.archived));
	protected readonly anyArchived = computed(() => this.selected().some((image) => image.archived));

	protected sortBy(sort: ImageSort): void {
		const query = this.query();
		this.change({ sort, search: withoutOrder(query.search), seed: sort === 'random' && this.order() !== 'random' ? newSeed() : query.seed });
	}

	protected reshuffle(): void {
		this.change({ seed: newSeed() });
	}

	protected showMedia(media: Toggled<MediaType>): void {
		this.change({ media: MEDIA_TYPES.filter((type) => (Array.isArray(media) ? media.includes(type) : media === type)) });
	}

	protected show(shown: Toggled<Shown>): void {
		if (typeof shown === 'string') this.change({ show: shown });
	}

	protected resize(size: Toggled<ThumbnailSize>): void {
		if (typeof size === 'string') this.sizes.size.set(size);
	}

	private change(change: Partial<BrowseQuery>): void {
		void this.router.navigate([], {
			relativeTo: this.route,
			queryParams: browseQueryParams({ ...this.query(), ...change }),
			queryParamsHandling: 'merge',
			replaceUrl: true,
		});
	}
}
