import { computed, effect, inject, signal, Signal, untracked } from '@angular/core';
import { TagCompletion } from '@app/models/tag';
import { apiErrorMessage } from '@app/shared/api';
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
	readonly failure: Signal<string | null>;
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

interface Completed {
	wordStart: number;
	tags: TagCompletion[];
	failure: string | null;
}

const NOTHING: Completed = { wordStart: 0, tags: [], failure: null };

export function injectTagCompletions(request: () => TagCompletionRequest | null): TagCompletions {
	const service = inject(TagsService);
	const requested = computed(request, { equal: sameRequest });
	const completed = signal(NOTHING);
	const loading = signal(false);
	const current = computed(() => {
		const done = completed();
		return done.wordStart === requested()?.wordStart ? done : NOTHING;
	});
	const tags = computed(() => current().tags);

	effect((onCleanup) => {
		const request = requested();
		if (request === null) {
			completed.set(NOTHING);
			loading.set(false);
			return;
		}
		let cancelled = false;
		loading.set(untracked(tags).length === 0);
		const timer = setTimeout(async () => {
			try {
				const found = await service.autocomplete(request.libraryId, request.typed, request);
				if (!cancelled) completed.set({ wordStart: request.wordStart, tags: found, failure: null });
			} catch (error) {
				const failure = `Couldn't load the tags that match. ${apiErrorMessage(error)}`;
				if (!cancelled) completed.set({ wordStart: request.wordStart, tags: [], failure });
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
		failure: computed(() => current().failure),
		clear: () => completed.set(NOTHING),
	};
}
