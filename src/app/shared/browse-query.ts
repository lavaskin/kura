import { HttpParams } from '@angular/common/http';
import { ParamMap, Params } from '@angular/router';
import { MediaType } from '@app/models/library-image';

export const SORTS = ['newest', 'oldest', 'modified', 'size', 'resolution', 'random'] as const;
export const MEDIA_TYPES = ['image', 'animation', 'video'] as const satisfies readonly MediaType[];
export const SHOWN = ['all', 'inbox', 'archived'] as const;

export type ImageSort = (typeof SORTS)[number];
export type Shown = (typeof SHOWN)[number];

export interface BrowseQuery {
	sort: ImageSort;
	seed: number;
	media: MediaType[];
	show: Shown;
}

export const DEFAULT_QUERY: BrowseQuery = { sort: 'newest', seed: 0, media: [], show: 'all' };

const SEEDS = 2 ** 31;

function oneOf<T extends string>(values: readonly T[], value: string | null, fallback: T): T {
	return values.find((known) => known === value) ?? fallback;
}

export function browseQueryFrom(params: ParamMap): BrowseQuery {
	const sort = oneOf(SORTS, params.get('sort'), DEFAULT_QUERY.sort);
	const seed = Number.parseInt(params.get('seed') ?? '', 10);
	const media = (params.get('media') ?? '').split(',');
	return {
		sort,
		seed: sort === 'random' && Number.isInteger(seed) && Math.abs(seed) < SEEDS ? seed : 0,
		media: MEDIA_TYPES.filter((type) => media.includes(type)),
		show: oneOf(SHOWN, params.get('show'), DEFAULT_QUERY.show),
	};
}

export function browseQueryParams(query: BrowseQuery): Params {
	return {
		sort: query.sort === DEFAULT_QUERY.sort ? null : query.sort,
		seed: query.sort === 'random' ? query.seed : null,
		media: query.media.length > 0 ? query.media.join(',') : null,
		show: query.show === DEFAULT_QUERY.show ? null : query.show,
	};
}

export function browseApiParams(query: BrowseQuery): HttpParams {
	let params = new HttpParams().set('sort', query.sort);
	if (query.sort === 'random') params = params.set('seed', query.seed);
	for (const type of query.media) params = params.append('media', type);
	if (query.show !== 'all') params = params.set('archived', query.show === 'archived');
	return params;
}

export function browseQueryKey(query: BrowseQuery): string {
	return browseApiParams(query).toString();
}

export function newSeed(): number {
	return Math.floor(Math.random() * SEEDS);
}
