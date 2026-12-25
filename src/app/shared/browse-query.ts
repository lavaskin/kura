import { HttpParams } from '@angular/common/http';
import { computed, inject, Signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ParamMap, Params } from '@angular/router';
import { Library } from '@app/models/library';
import { ImageFilter, LibraryImage, MediaType } from '@app/models/library-image';
import { SafeMode } from '@app/shared/safe-mode';
import { searchOrder, withoutOrder } from '@app/shared/search';

export const SORTS = ['newest', 'oldest', 'modified', 'size', 'resolution', 'random', 'tagcount'] as const;
export const MEDIA_TYPES = ['image', 'animation', 'video'] as const satisfies readonly MediaType[];
export const SHOWN = ['all', 'inbox', 'archived'] as const;

export type ImageSort = (typeof SORTS)[number];
export type Shown = (typeof SHOWN)[number];

export const SORT_LABELS: Readonly<Record<ImageSort, string>> = {
	newest: 'Newest added',
	oldest: 'Oldest added',
	modified: 'Recently modified',
	size: 'Largest files',
	resolution: 'Highest resolution',
	random: 'Random',
	tagcount: 'Most tags',
};

export const MEDIA_LABELS: Readonly<Record<MediaType, string>> = { image: 'Pictures', animation: 'Animations', video: 'Videos' };

export interface BrowseQuery {
	sort: ImageSort;
	seed: number;
	media: MediaType[];
	show: Shown;
	search: string;
	safe: boolean;
}

export const DEFAULT_QUERY: BrowseQuery = { sort: 'newest', seed: 0, media: [], show: 'all', search: '', safe: false };

const SEEDS = 2 ** 31;

function oneOf<T extends string>(values: readonly T[], value: string | null, fallback: T): T {
	return values.find((known) => known === value) ?? fallback;
}

export function orderOf(query: Pick<BrowseQuery, 'sort' | 'search'>): ImageSort {
	return searchOrder(query.search) ?? query.sort;
}

export function browseQueryFrom(params: ParamMap, safe: boolean): BrowseQuery {
	const sort = oneOf(SORTS, params.get('sort'), DEFAULT_QUERY.sort);
	const search = (params.get('q') ?? '').trim();
	const seed = Number.parseInt(params.get('seed') ?? '', 10);
	const media = (params.get('media') ?? '').split(',');
	return {
		sort,
		seed: orderOf({ sort, search }) === 'random' && Number.isInteger(seed) && Math.abs(seed) < SEEDS ? seed : 0,
		media: MEDIA_TYPES.filter((type) => media.includes(type)),
		show: oneOf(SHOWN, params.get('show'), DEFAULT_QUERY.show),
		search,
		safe,
	};
}

export function injectBrowseQuery(
	library: Signal<Library | null | undefined>,
	adjust: (query: BrowseQuery) => BrowseQuery = (query) => query,
): Signal<BrowseQuery> {
	const params = toSignal(inject(ActivatedRoute).queryParamMap, { requireSync: true });
	const safeMode = inject(SafeMode);
	return computed(() => adjust(browseQueryFrom(params(), safeMode.appliesTo(library()))), {
		equal: (a, b) => browseQueryKey(a) === browseQueryKey(b),
	});
}

export function changeQuery(query: BrowseQuery, change: Partial<BrowseQuery>): BrowseQuery {
	const next = { ...query, ...change };
	return orderOf(next) === 'random' && orderOf(query) !== 'random' ? { ...next, seed: newSeed() } : next;
}

export function withSearch(query: BrowseQuery, search: string): BrowseQuery {
	return changeQuery(query, { search, sort: searchOrder(search) ? DEFAULT_QUERY.sort : query.sort });
}

export function browseQueryParams(query: BrowseQuery): Params {
	return {
		q: query.search === '' ? null : query.search,
		sort: query.sort === DEFAULT_QUERY.sort ? null : query.sort,
		seed: orderOf(query) === 'random' ? query.seed : null,
		media: query.media.length > 0 ? query.media.join(',') : null,
		show: query.show === DEFAULT_QUERY.show ? null : query.show,
	};
}

export function browseApiParams(query: BrowseQuery): HttpParams {
	let params = new HttpParams().set('sort', query.sort);
	if (orderOf(query) === 'random') params = params.set('seed', query.seed);
	for (const type of query.media) params = params.append('media', type);
	if (query.show !== 'all') params = params.set('archived', query.show === 'archived');
	if (query.search !== '') params = params.set('q', query.search);
	if (query.safe) params = params.set('safe', true);
	return params;
}

export function browseFilter(query: BrowseQuery): ImageFilter {
	return {
		media: query.media,
		archived: query.show === 'all' ? null : query.show === 'archived',
		search: query.search === '' ? null : query.search,
		safe: query.safe,
	};
}

export function filterLeavesOut({ media, show }: Pick<BrowseQuery, 'media' | 'show'>, image: Pick<LibraryImage, 'mediaType' | 'archived'>): boolean {
	return (media.length > 0 && !media.includes(image.mediaType)) || (show !== 'all' && image.archived !== (show === 'archived'));
}

export function browseFilterKey(query: BrowseQuery): string {
	return JSON.stringify({ ...browseFilter(query), search: withoutOrder(query.search) });
}

export function browseQueryKey(query: BrowseQuery): string {
	return browseApiParams(query).toString();
}

export function newSeed(): number {
	return Math.floor(Math.random() * SEEDS);
}
