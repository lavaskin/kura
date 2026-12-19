import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { KeyHint, KeyList } from '@app/components/key-list/key-list';
import { ImageDetails, ImageFile, MediaType } from '@app/models/library-image';
import { AspectRatioPipe } from '@app/shared/aspect-ratio-pipe';
import { BytesPipe } from '@app/shared/bytes-pipe';
import { DurationPipe } from '@app/shared/duration-pipe';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideFolderOpen } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';

const MEDIA_TYPE_LABELS: Record<MediaType, string> = { image: 'Picture', animation: 'Animation', video: 'Video' };

const RATING_KEYS: KeyHint = { keys: '1–4 0', does: 'Rate general to explicit, or unrated: the same again clears it' };

const KEYS: readonly KeyHint[] = [
	{ keys: '← →', does: 'Previous and next' },
	{ keys: 'Esc', does: 'Back to the grid' },
	{ keys: '+ − F', does: 'Zoom in, out and fit' },
	{ keys: 'T', does: 'Add a tag' },
	RATING_KEYS,
	{ keys: 'Ctrl+Z', does: 'Undo the last change' },
	{ keys: 'A', does: 'Archive or move to inbox' },
	{ keys: 'I', does: 'Show or hide this panel' },
	{ keys: 'Delete', does: 'Delete' },
];

@Component({
	selector: 'kura-image-info',
	imports: [DatePipe, DecimalPipe, AspectRatioPipe, BytesPipe, DurationPipe, KeyList, NgIcon, HlmBadgeImports, HlmButtonImports],
	providers: [provideIcons({ lucideFolderOpen })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col gap-6' },
	templateUrl: './image-info.html',
})
export class ImageInfo {
	readonly details = input.required<ImageDetails>();
	readonly ratings = input.required<boolean>();
	readonly showInFolder = output<ImageFile>();

	protected readonly mediaTypes = MEDIA_TYPE_LABELS;
	protected readonly keys = computed(() => KEYS.filter((hint) => hint !== RATING_KEYS || this.ratings()));
}
