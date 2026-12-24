import { CdkTrapFocus } from '@angular/cdk/a11y';
import { DecimalPipe, NgTemplateOutlet } from '@angular/common';
import {
	afterNextRender,
	ChangeDetectionStrategy,
	Component,
	computed,
	contentChild,
	Directive,
	ElementRef,
	inject,
	input,
	output,
	TemplateRef,
	viewChild,
} from '@angular/core';
import { ImageStage } from '@app/components/image-stage/image-stage';
import { ImageSuggestionsPanel } from '@app/components/image-suggestions/image-suggestions';
import { KeyList } from '@app/components/key-list/key-list';
import { LoadError } from '@app/components/load-error/load-error';
import { QueueEnd } from '@app/components/queue-end/queue-end';
import { TagEditor } from '@app/components/tag-editor/tag-editor';
import { Rating } from '@app/models/library-image';
import { ImageTag } from '@app/models/tag';
import { injectBackToGrid } from '@app/shared/back-to-grid';
import { Undone } from '@app/shared/image-edits';
import { ImageQueue, queueWords } from '@app/shared/image-queue';
import { ImageAction, KeyHint } from '@app/shared/keys';
import { injectFocusAfterClick, videoFocusedByPointer } from '@app/shared/shortcuts';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArchive, lucideArrowLeft, lucideTrash2 } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

const TITLE_ID = 'queue-title';

@Directive({
	hostDirectives: [CdkTrapFocus],
	host: {
		class: 'fixed inset-0 z-40 flex flex-col bg-background outline-none',
		role: 'dialog',
		'aria-modal': 'true',
		'aria-labelledby': TITLE_ID,
		tabindex: '-1',
		'(click)': 'clicked($event)',
		'(focusin)': 'focused($event)',
	},
})
export class QueueHost {
	readonly element = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
	protected readonly clicked = injectFocusAfterClick(this.element);

	constructor() {
		afterNextRender(() => this.focus());
	}

	focus(): void {
		this.element.focus();
	}

	protected focused(event: FocusEvent): void {
		if (videoFocusedByPointer(event)) this.focus();
	}
}

@Directive({ selector: 'ng-template[queuePanel]' })
export class QueuePanel {
	readonly template = inject(TemplateRef);
}

@Component({
	selector: 'kura-queue-screen',
	imports: [
		DecimalPipe,
		NgIcon,
		NgTemplateOutlet,
		ImageStage,
		ImageSuggestionsPanel,
		KeyList,
		LoadError,
		QueueEnd,
		TagEditor,
		HlmBadgeImports,
		HlmButtonImports,
		HlmSkeletonImports,
	],
	providers: [provideIcons({ lucideArchive, lucideArrowLeft, lucideTrash2 })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-h-0 flex-1 flex-col' },
	templateUrl: './queue-screen.html',
})
export class QueueScreen {
	readonly heading = input.required<string>();
	readonly emptyTitle = input.required<string>();
	readonly libraryId = input.required<string>();
	readonly queue = input.required<ImageQueue>();
	readonly keys = input.required<readonly KeyHint[]>();
	readonly ratings = input.required<boolean>();
	readonly tagged = output<ImageTag>();
	readonly undone = output<Undone>();

	protected readonly host = inject(QueueHost);
	protected readonly titleId = TITLE_ID;
	protected readonly panel = contentChild(QueuePanel);
	protected readonly words = computed(() => queueWords(this.queue().query()));
	protected readonly close = injectBackToGrid(this.libraryId);
	private readonly tagEditor = viewChild(TagEditor);
	private readonly stage = viewChild(ImageStage);

	act(action: ImageAction): boolean {
		const queue = this.queue();
		switch (action.kind) {
			case 'next':
				void queue.skip();
				return true;
			case 'previous':
				void queue.stepBack();
				return true;
			case 'delete':
				void this.delete();
				return true;
			case 'tag':
				this.tagEditor()?.focus();
				return true;
			case 'accept':
				if (queue.ready()) void queue.edits.accept();
				return true;
			case 'undo':
				void this.undo();
				return true;
			case 'zoom':
				this.stage()?.zoom(action.zoom);
				return true;
			case 'close':
				this.close();
				return true;
			case 'rate':
				if (this.ratings()) void this.rate(action.rating, true);
				return true;
		}
	}

	protected delete(): Promise<void> {
		const queue = this.queue();
		return queue.finish(() => queue.edits.delete());
	}

	protected undo(): Promise<void> {
		return this.queue().undo((undone) => this.undone.emit(undone));
	}

	protected async addTag(name: string): Promise<void> {
		const queue = this.queue();
		if (!queue.ready()) return;
		const added = await queue.edits.tag(name);
		if (added) this.tagged.emit(added);
	}

	protected async removeTag(tag: ImageTag): Promise<void> {
		const queue = this.queue();
		if (queue.ready()) await queue.edits.untag(tag);
	}

	protected async removeLastTag(): Promise<void> {
		const queue = this.queue();
		if (queue.ready()) await queue.edits.untagLast();
	}

	protected async rate(rating: Rating, toggles = false): Promise<void> {
		const queue = this.queue();
		if (queue.ready()) await queue.edits.rate(rating, toggles);
	}
}
