import { DOCUMENT } from '@angular/common';
import { DestroyRef, Directive, inject, input, output, signal } from '@angular/core';

export interface DroppedFiles {
	files: File[];
	folders: number;
}

@Directive({
	selector: '[kuraFileDrop]',
	exportAs: 'kuraFileDrop',
	host: {
		'(dragenter)': 'entered($event)',
		'(dragover)': 'over($event)',
		'(drop)': 'dropped($event)',
	},
})
export class FileDrop {
	readonly filesDropped = output<DroppedFiles>({ alias: 'kuraFileDrop' });
	readonly enabled = input(true, { alias: 'kuraFileDropEnabled' });
	readonly dragging = signal(false);

	private hovered: EventTarget | null = null;
	private ownDrag = false;

	constructor() {
		const document = inject(DOCUMENT);
		const started = (): void => {
			this.ownDrag = true;
		};
		const ended = (): void => {
			this.ownDrag = false;
		};
		const elsewhere = (event: DragEvent): void => {
			if (event.defaultPrevented || !this.fromOutside(event) || !event.dataTransfer) return;
			event.preventDefault();
			event.dataTransfer.dropEffect = 'none';
		};
		document.addEventListener('dragstart', started, true);
		document.addEventListener('dragend', ended, true);
		document.addEventListener('dragover', elsewhere);
		document.addEventListener('drop', elsewhere);
		document.addEventListener('drop', ended);
		inject(DestroyRef).onDestroy(() => {
			this.hover(null);
			document.removeEventListener('dragstart', started, true);
			document.removeEventListener('dragend', ended, true);
			document.removeEventListener('dragover', elsewhere);
			document.removeEventListener('drop', elsewhere);
			document.removeEventListener('drop', ended);
		});
	}

	protected entered(event: DragEvent): void {
		if (!this.carriesFiles(event)) return;
		event.preventDefault();
		this.hover(event.target);
	}

	protected over(event: DragEvent): void {
		if (!this.carriesFiles(event) || !event.dataTransfer) return;
		event.preventDefault();
		event.dataTransfer.dropEffect = 'copy';
	}

	private readonly left = (event: Event): void => {
		if (event.target === this.hovered) this.hover(null);
	};

	private hover(target: EventTarget | null): void {
		this.hovered?.removeEventListener('dragleave', this.left);
		this.hovered = target;
		this.hovered?.addEventListener('dragleave', this.left);
		this.dragging.set(target !== null);
	}

	protected dropped(event: DragEvent): void {
		if (!this.carriesFiles(event) || !event.dataTransfer) return;
		event.preventDefault();
		this.hover(null);
		const files: File[] = [];
		let folders = 0;
		for (const item of event.dataTransfer.items) {
			if (item.kind !== 'file') continue;
			if (item.webkitGetAsEntry()?.isDirectory) {
				folders++;
				continue;
			}
			const file = item.getAsFile();
			if (file) files.push(file);
		}
		if (files.length > 0 || folders > 0) this.filesDropped.emit({ files, folders });
	}

	private carriesFiles(event: DragEvent): boolean {
		return this.enabled() && this.fromOutside(event);
	}

	private fromOutside(event: DragEvent): boolean {
		return !this.ownDrag && (event.dataTransfer?.types.includes('Files') ?? false);
	}
}
