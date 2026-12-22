import { CdkDrag, CdkDragDrop, CdkDragPlaceholder, CdkDropList } from '@angular/cdk/drag-drop';
import { afterRenderEffect, ChangeDetectionStrategy, Component, effect, ElementRef, inject, input, output, viewChild } from '@angular/core';
import { SetImage } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';

export interface SetMove {
	imageId: number;
	before: number | null;
}

@Component({
	selector: 'kura-set-strip',
	imports: [CdkDropList, CdkDrag, CdkDragPlaceholder],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex shrink-0 border-t bg-card' },
	templateUrl: './set-strip.html',
})
export class SetStrip {
	readonly libraryId = input.required<string>();
	readonly images = input.required<readonly SetImage[]>();
	readonly currentId = input.required<number>();
	readonly busy = input(false);

	readonly selected = output<number>();
	readonly reordered = output<SetMove>();

	private readonly service = inject(ImagesService);
	private readonly strip = viewChild.required<ElementRef<HTMLElement>>('strip');

	constructor() {
		effect(() => {
			const images = this.images();
			const index = images.findIndex((image) => image.id === this.currentId());
			if (index < 0) return;
			for (const neighbour of [images[index + 1], images[index - 1]]) {
				if (neighbour && neighbour.mediaType !== 'video') {
					new Image().src = this.service.original(this.libraryId(), neighbour.sha256);
				}
			}
		});
		afterRenderEffect(() => {
			this.currentId();
			this.images();
			const active = this.strip().nativeElement.querySelector<HTMLElement>('[aria-current="true"]');
			active?.scrollIntoView({ block: 'nearest', inline: 'nearest' });
		});
	}

	protected thumbnail(image: SetImage): string {
		return this.service.thumbnail(this.libraryId(), image.sha256);
	}

	protected dropped(event: CdkDragDrop<readonly SetImage[]>): void {
		if (event.previousIndex === event.currentIndex) return;
		const next = [...this.images()];
		const [moved] = next.splice(event.previousIndex, 1);
		next.splice(event.currentIndex, 0, moved);
		const before = next[event.currentIndex + 1]?.id ?? null;
		this.reordered.emit({ imageId: moved.id, before });
	}
}
