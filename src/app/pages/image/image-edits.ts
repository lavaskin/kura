import { inject, Injectable, signal } from '@angular/core';
import { Rating } from '@app/models/library-image';
import { ImageTag } from '@app/models/tag';
import { ImageList } from '@app/pages/library/image-list';
import { ImagesService } from '@app/services/images.service';
import { apiErrorMessage } from '@app/shared/api';

type Edit =
	| { kind: 'tagged'; imageId: number; tagId: number }
	| { kind: 'untagged'; imageId: number; name: string }
	| { kind: 'rated'; imageId: number; rating: Rating };

export type EditResult = { imageId: number; tags: ImageTag[] } | { imageId: number; rating: Rating };

@Injectable()
export class ImageEdits {
	private readonly service = inject(ImagesService);
	private readonly list = inject(ImageList);
	private readonly history: Edit[] = [];
	private readonly added = new Map<number, number[]>();
	private queue: Promise<unknown> = Promise.resolve();

	readonly error = signal<string | null>(null);

	tag(libraryId: string, imageId: number, name: string, current: () => readonly ImageTag[]): Promise<EditResult | undefined> {
		return this.run(async () => {
			const result = await this.service.addTag(libraryId, imageId, name);
			if ((current().find((tag) => tag.id === result.tagId)?.source ?? null) === null) {
				this.history.push({ kind: 'tagged', imageId, tagId: result.tagId });
				this.added.set(imageId, [...(this.added.get(imageId) ?? []), result.tagId]);
			}
			return { imageId, tags: result.tags };
		});
	}

	untag(libraryId: string, imageId: number, tag: ImageTag): Promise<EditResult | undefined> {
		return this.run(async () => {
			const result = await this.service.removeTag(libraryId, imageId, tag.id);
			if (tag.source !== null) this.history.push({ kind: 'untagged', imageId, name: tag.name });
			this.forget(imageId, tag.id);
			return { imageId, tags: result.tags };
		});
	}

	lastAdded(imageId: number, current: readonly ImageTag[]): ImageTag | undefined {
		const added = this.added.get(imageId) ?? [];
		for (let i = added.length - 1; i >= 0; i--) {
			const tag = current.find((candidate) => candidate.id === added[i] && candidate.source !== null);
			if (tag) return tag;
		}
		return undefined;
	}

	rate(imageId: number, rating: Rating, current: () => Rating): Promise<EditResult | undefined> {
		return this.run(async () => {
			const previous = current();
			if (rating === previous) return undefined;
			await this.list.rate([imageId], rating);
			this.history.push({ kind: 'rated', imageId, rating: previous });
			return { imageId, rating };
		});
	}

	undo(libraryId: string): Promise<EditResult | undefined> {
		return this.run(async () => {
			const edit = this.history.pop();
			switch (edit?.kind) {
				case 'tagged':
					this.forget(edit.imageId, edit.tagId);
					return { imageId: edit.imageId, tags: (await this.service.removeTag(libraryId, edit.imageId, edit.tagId)).tags };
				case 'untagged':
					return { imageId: edit.imageId, tags: (await this.service.addTag(libraryId, edit.imageId, edit.name)).tags };
				case 'rated':
					await this.list.rate([edit.imageId], edit.rating);
					return { imageId: edit.imageId, rating: edit.rating };
				default:
					return undefined;
			}
		});
	}

	private forget(imageId: number, tagId: number): void {
		const added = this.added.get(imageId);
		if (added) this.added.set(imageId, added.filter((id) => id !== tagId));
	}

	private run<T>(task: () => Promise<T>): Promise<T | undefined> {
		const next = this.queue.then(async () => {
			this.error.set(null);
			try {
				return await task();
			} catch (error) {
				this.error.set(apiErrorMessage(error));
				return undefined;
			}
		});
		this.queue = next;
		return next;
	}
}
