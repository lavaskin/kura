import { A11yModule } from '@angular/cdk/a11y';
import { DecimalPipe } from '@angular/common';
import {
	afterNextRender,
	ChangeDetectionStrategy,
	Component,
	computed,
	effect,
	ElementRef,
	inject,
	input,
	signal,
	untracked,
	viewChild,
} from '@angular/core';
import { ImageStage } from '@app/components/image-stage/image-stage';
import { KeyList } from '@app/components/key-list/key-list';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { LoadError } from '@app/components/load-error/load-error';
import { QueueEnd } from '@app/components/queue-end/queue-end';
import { TagEditor } from '@app/components/tag-editor/tag-editor';
import { TagKeysBar } from '@app/components/tag-keys-bar/tag-keys-bar';
import { Rating } from '@app/models/library-image';
import { ImageTag } from '@app/models/tag';
import { BucketsService } from '@app/services/buckets.service';
import { injectBackToGrid } from '@app/shared/back-to-grid';
import { injectBrowseQuery } from '@app/shared/browse-query';
import { Undone } from '@app/shared/image-edits';
import { injectImageQueue, queueQuery, queueWords, tallied } from '@app/shared/image-queue';
import { keysWith } from '@app/shared/keys';
import { injectOpenLibrary } from '@app/shared/open-library';
import { injectFocusAfterClick, onShortcut } from '@app/shared/shortcuts';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArchive, lucideArrowLeft, lucideTrash2 } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { injectBucketsDialog } from './buckets-dialog';
import { bucketsAction, bucketsKeys } from './buckets-keys';

@Component({
	selector: 'kura-buckets-page',
	imports: [
		A11yModule,
		DecimalPipe,
		NgIcon,
		ImageStage,
		KeyList,
		LibraryFallback,
		LoadError,
		QueueEnd,
		TagEditor,
		TagKeysBar,
		HlmBadgeImports,
		HlmButtonImports,
		HlmLabelImports,
		HlmSkeletonImports,
		HlmSwitchImports,
	],
	providers: [provideIcons({ lucideArchive, lucideArrowLeft, lucideTrash2 })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: {
		class: 'fixed inset-0 z-40 flex flex-col bg-background outline-none',
		role: 'dialog',
		'aria-modal': 'true',
		'aria-labelledby': 'buckets-title',
		tabindex: '-1',
		'(click)': 'clicked($event)',
	},
	templateUrl: './buckets.page.html',
})
export class BucketsPage {
	readonly id = input.required<string>();

	protected readonly library = injectOpenLibrary(this.id);
	private readonly bucketsService = inject(BucketsService);
	private readonly editBuckets = injectBucketsDialog();
	private readonly tagEditor = viewChild(TagEditor);
	private readonly stage = viewChild(ImageStage);

	protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
	protected readonly clicked = injectFocusAfterClick(this.host);
	protected readonly buckets = computed(() => this.bucketsService.of(this.id()));
	protected readonly ratings = computed(() => this.library()?.ratings === true);
	protected readonly archiving = signal(true);
	protected readonly keys = computed(() => keysWith(bucketsKeys(this.archiving()), this.ratings()));
	protected readonly query = injectBrowseQuery(this.library, queueQuery);
	protected readonly words = computed(() => queueWords(this.query()));
	protected readonly queue = injectImageQueue(this.id, this.library, this.query);
	protected readonly edits = this.queue.edits;
	protected readonly close = injectBackToGrid(this.id);
	private readonly placed = signal<ReadonlyMap<number, ReadonlyMap<number, number>>>(new Map());
	protected readonly counts = computed(() => new Map([...this.placed()].map(([tagId, images]) => [tagId, images.size])));

	constructor() {
		afterNextRender(() => this.host.focus());
		effect(() => {
			const id = this.id();
			untracked(() => this.bucketsService.fresh(id));
		});
		onShortcut((event) => this.shortcut(event));
	}

	protected async bucket(key: number, stay: boolean): Promise<void> {
		const bucket = this.buckets().byKey().get(key);
		const image = this.queue.image();
		if (!bucket || !image || !this.queue.ready()) return;
		const tagId = bucket.tag.id;
		const put = async (): Promise<boolean> => {
			const done = await this.edits.bucket(tagId, !stay && this.archiving());
			if (done) this.place(tagId, image.id, 1);
			return done;
		};
		await (stay ? this.queue.finishHere(put) : this.queue.finish(put));
	}

	protected delete(): Promise<void> {
		return this.queue.finish(() => this.edits.delete());
	}

	protected undo(): Promise<void> {
		return this.queue.undo((undone) => this.unplace(undone));
	}

	protected async addTag(tag: string): Promise<void> {
		if (this.queue.ready()) await this.edits.tag(tag);
	}

	protected async removeTag(tag: ImageTag): Promise<void> {
		if (this.queue.ready()) await this.edits.untag(tag);
	}

	protected async removeLastTag(): Promise<void> {
		if (this.queue.ready()) await this.edits.untagLast();
	}

	protected async rate(rating: Rating, toggles = false): Promise<void> {
		if (this.queue.ready()) await this.edits.rate(rating, toggles);
	}

	protected showBuckets(): void {
		this.editBuckets(this.id(), false, this.host);
	}

	private place(tagId: number, imageId: number, by: 1 | -1): void {
		this.placed.update((placed) => new Map(placed).set(tagId, tallied(placed.get(tagId) ?? new Map(), imageId, by)));
	}

	private unplace(undone: Undone): void {
		if (undone.bucket !== undefined) this.place(undone.bucket, undone.imageId, -1);
	}

	private shortcut(event: KeyboardEvent): boolean {
		const action = bucketsAction(event);
		switch (action?.kind) {
			case 'bucket':
				void this.bucket(action.key, action.stay);
				return true;
			case 'next':
				void this.queue.step(this.queue.details()?.next);
				return true;
			case 'previous':
				void this.queue.stepBack();
				return true;
			case 'delete':
				void this.delete();
				return true;
			case 'tag':
				this.tagEditor()?.focus();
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
			default:
				return false;
		}
	}
}
