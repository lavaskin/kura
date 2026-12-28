import { BigChange } from '@app/components/big-change-dialog/big-change-dialog';
import { Tag } from '@app/models/tag';
import { count } from '@app/shared/count-pipe';

export function tagDeletion(tag: Tag, locale: string): BigChange {
	const images = tag.count === 1 ? 'its image, which stays' : `its ${count(tag.count, locale, 'image')}, which stay`;
	return {
		title: `Delete ${tag.name}?`,
		description:
			tag.count === 0
				? 'No images have it. Its aliases and implications go with it.'
				: `It comes off ${images} in the library, and its aliases and implications go with it.`,
		confirm: 'Delete',
		destructive: true,
	};
}
