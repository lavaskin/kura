import { Component, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { QueueHost, QueueScreen } from '@app/components/queue-screen/queue-screen';
import { TagKeysBar } from '@app/components/tag-keys-bar/tag-keys-bar';
import { BucketsService } from '@app/services/buckets.service';
import { Undone } from '@app/shared/image-edits';
import { injectImageQueue } from '@app/shared/image-queue';
import { keysWith, repeatDropped } from '@app/shared/keys';
import { injectOpenLibrary } from '@app/shared/open-library';
import { onShortcut } from '@app/shared/shortcuts';
import { Tally } from '@app/shared/tally';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { injectBucketsDialog } from './buckets-dialog';
import { bucketsAction, bucketsKeys } from './buckets-keys';

@Component({
	selector: 'kura-buckets-page',
	imports: [LibraryFallback, QueueScreen, TagKeysBar, HlmLabelImports, HlmSwitchImports],
	hostDirectives: [QueueHost],
	templateUrl: './buckets.page.html',
})
export class BucketsPage {
	readonly id = input.required<string>();

	protected readonly library = injectOpenLibrary(this.id);
	private readonly bucketsService = inject(BucketsService);
	private readonly bucketsDialog = injectBucketsDialog();
	private readonly host = inject(QueueHost);
	private readonly screen = viewChild(QueueScreen);

	protected readonly buckets = computed(() => this.bucketsService.of(this.id()));
	protected readonly ratings = computed(() => this.library()?.ratings === true);
	protected readonly suggestions = computed(() => this.library()?.suggestions === true);
	protected readonly archiving = signal(true);
	protected readonly keys = computed(() => keysWith(bucketsKeys(this.archiving()), this.ratings(), this.suggestions()));
	protected readonly queue = injectImageQueue(this.id, this.library);
	private readonly placed = signal<ReadonlyMap<number, Tally>>(new Map());
	protected readonly counts = computed(() => new Map([...this.placed()].map(([tagId, images]) => [tagId, images.size])));

	constructor() {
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
			const done = await this.queue.edits.bucket(tagId, !stay && this.archiving());
			if (done) this.place(tagId, image.id, 1);
			return done;
		};
		await (stay ? this.queue.finishHere(put) : this.queue.finish(put));
	}

	protected showBuckets(): void {
		this.bucketsDialog.edit(this.id(), this.host.element);
	}

	protected unplace(undone: Undone): void {
		if (undone.bucketTagId !== undefined) this.place(undone.bucketTagId, undone.imageId, -1);
	}

	private place(tagId: number, imageId: number, by: 1 | -1): void {
		this.placed.update((placed) => new Map(placed).set(tagId, (placed.get(tagId) ?? Tally.empty).with(imageId, by)));
	}

	private shortcut(event: KeyboardEvent): boolean {
		const action = bucketsAction(event, this.buckets().list().length);
		if (!action) return false;
		if (repeatDropped(event, action)) return true;
		if (action.kind === 'bucket') {
			void this.bucket(action.key, action.stay);
			return true;
		}
		return this.screen()?.act(action) ?? false;
	}
}
