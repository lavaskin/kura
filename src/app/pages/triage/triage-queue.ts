import { BrowseQuery, Shown } from '@app/shared/browse-query';

export interface QueueWords {
	label: string;
	again: string;
	none: string;
	noMore: string;
}

const FILTERED: Omit<QueueWords, 'label'> = {
	again: 'what still matches the filters you chose',
	none: 'No images match the filters you chose.',
	noMore: 'No more images match the filters you chose.',
};

const SHOWN: Readonly<Record<Shown, QueueWords>> = {
	all: { label: 'All images', again: 'every image', none: 'This library has no images yet.', noMore: 'No images are left.' },
	inbox: { label: 'Inbox', again: "what's still in the inbox", none: 'The inbox is empty.', noMore: 'The inbox is empty.' },
	archived: { label: 'Archived', again: 'the archived images', none: 'No images are archived.', noMore: 'No archived images are left.' },
};

export function triageQuery(query: BrowseQuery): BrowseQuery {
	return query.search === '' ? { ...query, sort: 'oldest' } : query;
}

export function queueWords(query: BrowseQuery): QueueWords {
	const { search } = query;
	if (search !== '') {
		return { label: search, again: `what still matches ${search}`, none: `No images match ${search}.`, noMore: `No more images match ${search}.` };
	}
	return query.media.length > 0 ? { ...FILTERED, label: SHOWN[query.show].label } : SHOWN[query.show];
}
