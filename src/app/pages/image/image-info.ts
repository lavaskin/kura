import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, ElementRef, inject, input, output, viewChild } from '@angular/core';
import { KeyList } from '@app/components/key-list/key-list';
import { ImageDetails, ImageFile, MediaType } from '@app/models/library-image';
import { SessionService } from '@app/services/session.service';
import { AspectRatioPipe } from '@app/shared/aspect-ratio-pipe';
import { BytesPipe } from '@app/shared/bytes-pipe';
import { DurationPipe } from '@app/shared/duration-pipe';
import { ImageEdits } from '@app/shared/image-edits';
import { keysWith } from '@app/shared/keys';
import { PhoneWidth } from '@app/shared/phone-width';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideFolderOpen } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { ImageSourceRow } from './image-source-row';
import { SET_HINT, VIEW_ONLY_KEYS, VIEWER_KEYS } from './viewer-keys';

export type SetControl = 'makeBase' | 'removeFromSet';

const MEDIA_TYPE_LABELS: Record<MediaType, string> = { image: 'Picture', animation: 'Animation', video: 'Video' };

@Component({
	selector: 'kura-image-info',
	imports: [DatePipe, DecimalPipe, AspectRatioPipe, BytesPipe, DurationPipe, ImageSourceRow, KeyList, NgIcon, HlmBadgeImports, HlmButtonImports],
	providers: [provideIcons({ lucideFolderOpen })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col gap-6' },
	templateUrl: './image-info.html',
})
export class ImageInfo {
	readonly details = input.required<ImageDetails>();
	readonly ratings = input.required<boolean>();
	readonly edits = input.required<ImageEdits>();
	readonly setBusy = input(false);
	readonly showInFolder = output<ImageFile>();
	readonly makeBase = output<void>();
	readonly removeFromSet = output<void>();

	protected readonly mediaTypes = MEDIA_TYPE_LABELS;
	protected readonly thisPc = inject(SessionService).thisPc;
	private readonly phoneWidth = inject(PhoneWidth);
	protected readonly phone = this.phoneWidth.phone;
	protected readonly buttonSize = this.phoneWidth.buttonSize;
	private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
	private readonly makeBaseButton = viewChild<ElementRef<HTMLButtonElement>>('makeBaseButton');
	private readonly removeButton = viewChild<ElementRef<HTMLButtonElement>>('removeButton');
	protected readonly setIndex = computed(() => {
		const set = this.details().set;
		return set ? set.images.findIndex((image) => image.id === this.details().image.id) : -1;
	});
	protected readonly keys = computed(() => {
		const base = this.thisPc() ? keysWith(VIEWER_KEYS, this.ratings()) : VIEW_ONLY_KEYS;
		return this.details().set ? base : base.filter((hint) => hint !== SET_HINT);
	});

	focusSetControl(control: SetControl): boolean {
		const makeBase = this.makeBaseButton()?.nativeElement;
		const remove = this.removeButton()?.nativeElement;
		const nearest = (control === 'makeBase' ? [makeBase, remove] : [remove, makeBase]).find(
			(button) => button !== undefined && !button.disabled,
		);
		const target = nearest ?? this.host.querySelector<HTMLElement>('button:not(:disabled)');
		target?.focus();
		return target !== null;
	}
}
