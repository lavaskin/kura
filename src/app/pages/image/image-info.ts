import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { KeyList } from '@app/components/key-list/key-list';
import { ImageDetails, ImageFile, MediaType } from '@app/models/library-image';
import { AspectRatioPipe } from '@app/shared/aspect-ratio-pipe';
import { BytesPipe } from '@app/shared/bytes-pipe';
import { DurationPipe } from '@app/shared/duration-pipe';
import { keysWith } from '@app/shared/keys';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideFolderOpen } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { SET_HINT, VIEWER_KEYS } from './viewer-keys';

const MEDIA_TYPE_LABELS: Record<MediaType, string> = { image: 'Picture', animation: 'Animation', video: 'Video' };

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
	readonly setBusy = input(false);
	readonly showInFolder = output<ImageFile>();
	readonly makeBase = output<void>();
	readonly removeFromSet = output<void>();

	protected readonly mediaTypes = MEDIA_TYPE_LABELS;
	protected readonly setIndex = computed(() => {
		const set = this.details().set;
		return set ? set.images.findIndex((image) => image.id === this.details().image.id) : -1;
	});
	protected readonly keys = computed(() => {
		const base = keysWith(VIEWER_KEYS, this.ratings());
		return this.details().set ? base : base.filter((hint) => hint !== SET_HINT);
	});
}
