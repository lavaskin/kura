import { CdkDrag, CdkDragDrop, CdkDragPlaceholder, CdkDropList } from '@angular/cdk/drag-drop';
import { afterRenderEffect, ChangeDetectionStrategy, Component, ElementRef, inject, input, output, viewChild } from '@angular/core';
import { LibraryImage } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';
import { hiddenBySafeMode } from '@app/shared/safe-mode';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideEyeOff } from '@ng-icons/lucide';

export interface SetMove {
	imageId: number;
	before: number | null;
}

@Component({
	selector: 'kura-set-strip',
	imports: [CdkDropList, CdkDrag, CdkDragPlaceholder, NgIcon],
	providers: [provideIcons({ lucideEyeOff })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex shrink-0 border-t bg-card' },
	templateUrl: './set-strip.html',
})
export class SetStrip {
	readonly libraryId = input.required<string>();
	readonly images = input.required<readonly LibraryImage[]>();
	readonly currentId = input.required<number>();
	readonly safe = input(false);
	readonly revealed = input<ReadonlySet<number>>(new Set());
	readonly busy = input(false);

	readonly selected = output<number>();
	readonly reordered = output<SetMove>();

	private readonly service = inject(ImagesService);
	private readonly strip = viewChild.required<ElementRef<HTMLElement>>('strip');

	constructor() {
		afterRenderEffect(() => {
			this.currentId();
			this.images();
			const active = this.strip().nativeElement.querySelector<HTMLElement>('[aria-current="true"]');
			active?.scrollIntoView({ block: 'nearest', inline: 'nearest' });
		});
	}

	protected thumbnail(image: LibraryImage): string {
		return this.service.thumbnail(this.libraryId(), image.sha256);
	}

	protected isHidden(image: LibraryImage): boolean {
		return this.safe() && hiddenBySafeMode(image.rating) && !this.revealed().has(image.id);
	}

	protected dropped(event: CdkDragDrop<readonly LibraryImage[]>): void {
		if (event.previousIndex === event.currentIndex) return;
		const next = [...this.images()];
		const [moved] = next.splice(event.previousIndex, 1);
		next.splice(event.currentIndex, 0, moved);
		const before = next[event.currentIndex + 1]?.id ?? null;
		this.reordered.emit({ imageId: moved.id, before });
	}
}
