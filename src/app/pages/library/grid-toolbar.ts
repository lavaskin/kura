import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { injectBucketsDialog } from '@app/pages/buckets/buckets-dialog';
import { MediaType } from '@app/models/library-image';
import { SessionService } from '@app/services/session.service';
import { CLOSE_GOES_BACK } from '@app/shared/back-to-grid';
import { BrowseQuery, browseQueryParams, changeQuery, ImageSort, MEDIA_LABELS, MEDIA_TYPES, newSeed, orderOf, Shown, SHOWN, SORT_LABELS } from '@app/shared/browse-query';
import { PhoneWidth } from '@app/shared/phone-width';
import { withoutOrder } from '@app/shared/search';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
	lucideArrowDownUp,
	lucideBoxes,
	lucideGrid2x2,
	lucideGrid3x3,
	lucideListChecks,
	lucideListFilter,
	lucideShuffle,
	lucideSquare,
} from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { ImageList } from './image-list';
import { PHONE_THUMBNAIL_SIZES, PhoneThumbnailSize, THUMBNAIL_SIZES, ThumbnailSize, ThumbnailSizes } from './thumbnail-size';

type Toggled<T> = T | T[] | null | undefined;

const SHOWN_LABELS: Record<Shown, string> = { all: 'All', inbox: 'Inbox', archived: 'Archived' };
const SIZE_OPTIONS: Record<ThumbnailSize, { icon: string; label: string }> = {
	small: { icon: 'lucideGrid3x3', label: 'Small thumbnails' },
	medium: { icon: 'lucideGrid2x2', label: 'Medium thumbnails' },
	large: { icon: 'lucideSquare', label: 'Large thumbnails' },
};
const PHONE_SIZE_OPTIONS: Record<PhoneThumbnailSize, { icon: string; label: string }> = {
	small: SIZE_OPTIONS.small,
	large: { icon: 'lucideGrid2x2', label: 'Large thumbnails' },
};

@Component({
	selector: 'kura-grid-toolbar',
	imports: [NgIcon, RouterLink, HlmBadgeImports, HlmButtonImports, HlmDropdownMenuImports, HlmToggleGroupImports],
	providers: [
		provideIcons({
			lucideArrowDownUp,
			lucideBoxes,
			lucideGrid2x2,
			lucideGrid3x3,
			lucideListChecks,
			lucideListFilter,
			lucideShuffle,
			lucideSquare,
		}),
	],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-2' },
	templateUrl: './grid-toolbar.html',
})
export class GridToolbar {
	protected readonly list = inject(ImageList);
	protected readonly sizes = inject(ThumbnailSizes);
	protected readonly thisPc = inject(SessionService).thisPc;
	protected readonly buttonSize = inject(PhoneWidth).buttonSize;
	private readonly router = inject(Router);
	private readonly route = inject(ActivatedRoute);
	private readonly bucketsDialog = injectBucketsDialog();

	protected readonly query = this.list.query;
	protected readonly closeGoesBack = CLOSE_GOES_BACK;
	protected readonly sorts = (Object.keys(SORT_LABELS) as ImageSort[]).map((value) => ({ value, label: SORT_LABELS[value] }));
	protected readonly mediaTypes = MEDIA_TYPES.map((value) => ({ value, label: MEDIA_LABELS[value] }));
	protected readonly shown = SHOWN.map((value) => ({ value, label: SHOWN_LABELS[value] }));
	protected readonly thumbnailSizes = THUMBNAIL_SIZES.map((value) => ({ value, ...SIZE_OPTIONS[value] }));
	protected readonly phoneThumbnailSizes = PHONE_THUMBNAIL_SIZES.map((value) => ({ value, ...PHONE_SIZE_OPTIONS[value] }));
	protected readonly order = computed(() => orderOf(this.query()));
	protected readonly sortLabel = computed(() => SORT_LABELS[this.order()]);
	protected readonly filters = computed(() => this.query().media.length + (this.query().show === 'all' ? 0 : 1));

	protected sortBy(sort: ImageSort): void {
		this.change({ sort, search: withoutOrder(this.query().search) });
	}

	protected reshuffle(): void {
		this.change({ seed: newSeed() });
	}

	protected showMedia(media: Toggled<MediaType>): void {
		this.change({ media: MEDIA_TYPES.filter((type) => (Array.isArray(media) ? media.includes(type) : media === type)) });
	}

	protected toggleMedia(type: MediaType): void {
		const media = this.query().media;
		this.showMedia(media.includes(type) ? media.filter((shown) => shown !== type) : [...media, type]);
	}

	protected show(shown: Toggled<Shown>): void {
		if (typeof shown === 'string') this.change({ show: shown });
	}

	protected chooseBuckets(libraryId: string): void {
		this.bucketsDialog.start(libraryId);
	}

	protected resize(size: Toggled<ThumbnailSize>): void {
		if (typeof size === 'string') this.sizes.size.set(size);
	}

	protected resizeOnPhone(size: Toggled<PhoneThumbnailSize>): void {
		if (typeof size === 'string') this.sizes.phoneSize.set(size);
	}

	private change(change: Partial<BrowseQuery>): void {
		void this.router.navigate([], {
			relativeTo: this.route,
			queryParams: browseQueryParams(changeQuery(this.query(), change)),
			queryParamsHandling: 'merge',
			replaceUrl: true,
		});
	}
}
