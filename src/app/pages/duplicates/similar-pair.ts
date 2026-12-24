import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SafeModeCover } from '@app/components/safe-mode-cover/safe-mode-cover';
import { SafeThumbnail } from '@app/components/safe-thumbnail/safe-thumbnail';
import { SimilarPair } from '@app/models/duplicate';
import { LibraryImage } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';
import { CLOSE_GOES_BACK } from '@app/shared/back-to-grid';
import { BytesPipe } from '@app/shared/bytes-pipe';
import { CountPipe } from '@app/shared/count-pipe';
import { hiddenName, safeModeHides } from '@app/shared/safe-mode';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSliderImports } from '@spartan-ng/helm/slider';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';

type Comparing = 'side' | 'overlay';

function pairKey(pair: SimilarPair): string {
	return pair.images.map((image) => image.id).join('-');
}

export function keepSimilarId(pair: SimilarPair, image: number): string {
	return `keep-similar-${pairKey(pair)}-${image}`;
}

export function notDuplicatesId(pair: SimilarPair): string {
	return `not-duplicates-${pairKey(pair)}`;
}

@Component({
	selector: 'li[kura-similar-pair]',
	imports: [
		DecimalPipe,
		RouterLink,
		BytesPipe,
		CountPipe,
		SafeModeCover,
		SafeThumbnail,
		HlmBadgeImports,
		HlmButtonImports,
		HlmSliderImports,
		HlmToggleGroupImports,
	],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-4 rounded-lg border bg-card p-4' },
	templateUrl: './similar-pair.html',
})
export class SimilarPairCard {
	readonly libraryId = input.required<string>();
	readonly pair = input.required<SimilarPair>();
	readonly safe = input(false);
	readonly acting = input(false);
	readonly kept = output<LibraryImage>();
	readonly notDuplicates = output();

	private readonly images = inject(ImagesService);

	protected readonly comparing = signal<Comparing>('side');
	protected readonly blend = signal([50]);
	protected readonly closeGoesBack = CLOSE_GOES_BACK;

	protected viewerQuery(image: LibraryImage): Record<string, string> {
		return { q: `similar:${image.id}` };
	}

	protected compare(value: Comparing | Comparing[] | null | undefined): void {
		if (value === 'side' || value === 'overlay') this.comparing.set(value);
	}

	protected hides(image: LibraryImage): boolean {
		return this.safe() && safeModeHides(image.rating);
	}

	protected alt(image: LibraryImage): string {
		return hiddenName(image.fileName, this.hides(image));
	}

	protected thumbnail(image: LibraryImage): string {
		return this.images.thumbnail(this.libraryId(), image.sha256);
	}

	protected shown(image: LibraryImage): string {
		return image.mediaType === 'video' || this.hides(image)
			? this.thumbnail(image)
			: this.images.original(this.libraryId(), image.sha256);
	}

	protected formatOf(image: LibraryImage): string {
		const dot = image.fileName.lastIndexOf('.');
		const extension = dot < 0 ? '' : image.fileName.slice(dot + 1).toUpperCase();
		return extension === 'JPG' ? 'JPEG' : extension || 'No extension';
	}

	protected keepId(image: LibraryImage): string {
		return keepSimilarId(this.pair(), image.id);
	}

	protected notDuplicatesId(): string {
		return notDuplicatesId(this.pair());
	}

	protected nameId(image: LibraryImage): string {
		return `similar-${pairKey(this.pair())}-${image.id}`;
	}
}
