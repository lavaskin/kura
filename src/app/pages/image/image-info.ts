import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { ImageDetails, ImageFile, MediaType } from '@app/models/library-image';
import { AspectRatioPipe } from '@app/shared/aspect-ratio-pipe';
import { BytesPipe } from '@app/shared/bytes-pipe';
import { DurationPipe } from '@app/shared/duration-pipe';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideFolderOpen } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';

const MEDIA_TYPE_LABELS: Record<MediaType, string> = { image: 'Picture', animation: 'Animation', video: 'Video' };

@Component({
	selector: 'kura-image-info',
	imports: [DatePipe, DecimalPipe, AspectRatioPipe, BytesPipe, DurationPipe, NgIcon, HlmBadgeImports, HlmButtonImports],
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
}
