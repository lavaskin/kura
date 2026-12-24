import { computed, effect, inject, signal, Signal, untracked } from '@angular/core';
import { TagCompletion } from '@app/models/tag';
import { TagCompletionLinking, TagsService } from '@app/services/tags.service';

const COMPLETE_AFTER_MS = 100;

export interface TagCompletionRequest extends TagCompletionLinking {
	libraryId: string;
	typed: string;
	wordStart: number;
}

export interface TagCompletions {
	readonly tags: Signal<TagCompletion[]>;
	readonly loading: Signal<boolean>;
	clear(): void;
}

function sameRequest(a: TagCompletionRequest | null, b: TagCompletionRequest | null): boolean {
	return (
		a?.libraryId === b?.libraryId &&
		a?.typed === b?.typed &&
		a?.wordStart === b?.wordStart &&
		a?.parentOf === b?.parentOf &&
		a?.childOf === b?.childOf &&
		sameIds(a?.except, b?.except)
	);
}

function sameIds(a: readonly number[] = [], b: readonly number[] = []): boolean {
	return a.length === b.length && a.every((id, index) => id === b[index]);
}

export function injectTagCompletions(request: () => TagCompletionRequest | null): TagCompletions {
	const service = inject(TagsService);
	const requested = computed(request, { equal: sameRequest });
	const completed = signal<{ wordStart: number; tags: TagCompletion[] }>({ wordStart: 0, tags: [] });
	const loading = signal(false);
	const tags = computed(() => {
		const wordStart = requested()?.wordStart;
		const done = completed();
		return done.wordStart === wordStart ? done.tags : [];
	});

	effect((onCleanup) => {
		const current = requested();
		if (current === null) {
			completed.set({ wordStart: 0, tags: [] });
			loading.set(false);
			return;
		}
		let cancelled = false;
		loading.set(untracked(tags).length === 0);
		const timer = setTimeout(async () => {
			try {
				const found = await service.autocomplete(current.libraryId, current.typed, current);
				if (!cancelled) completed.set({ wordStart: current.wordStart, tags: found });
			} catch {
				if (!cancelled) completed.set({ wordStart: current.wordStart, tags: [] });
			} finally {
				if (!cancelled) loading.set(false);
			}
		}, COMPLETE_AFTER_MS);
		onCleanup(() => {
			cancelled = true;
			clearTimeout(timer);
		});
	});

	return {
		tags,
		loading: loading.asReadonly(),
		clear: () => completed.update((done) => ({ ...done, tags: [] })),
	};
}
