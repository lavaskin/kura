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
		'(dragleave)': 'left($event)',
		'(drop)': 'dropped($event)',
	},
})
export class FileDrop {
	readonly filesDropped = output<DroppedFiles>({ alias: 'kuraFileDrop' });
	readonly enabled = input(true, { alias: 'kuraFileDropEnabled' });
	readonly dragging = signal(false);

	private depth = 0;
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
		this.depth++;
		this.dragging.set(true);
	}

	protected over(event: DragEvent): void {
		if (!this.carriesFiles(event) || !event.dataTransfer) return;
		event.preventDefault();
		event.dataTransfer.dropEffect = 'copy';
	}

	protected left(event: DragEvent): void {
		if (!this.carriesFiles(event)) return;
		this.depth = Math.max(0, this.depth - 1);
		if (this.depth === 0) this.dragging.set(false);
	}

	protected dropped(event: DragEvent): void {
		if (!this.carriesFiles(event) || !event.dataTransfer) return;
		event.preventDefault();
		this.depth = 0;
		this.dragging.set(false);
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
