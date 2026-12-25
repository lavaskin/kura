import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RemovableChip } from '@app/components/removable-chip/removable-chip';
import { LeftOutTag, TagField } from '@app/components/tag-field/tag-field';
import { TypedTagName } from '@app/components/typed-tag-name/typed-tag-name';
import { FolderGives, ImportFolder, ImportName } from '@app/models/folder';
import { Rating } from '@app/models/library-image';
import { TypedTag } from '@app/models/tag';
import { TagsService } from '@app/services/tags.service';
import { apiErrorMessage } from '@app/shared/api';
import { RemovalFocus } from '@app/shared/removal-focus';
import { RATING_LABELS, RATINGS } from '@app/shared/tags';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { firstValueFrom } from 'rxjs';

export interface FolderDialogContext {
	libraryId: string;
	ratingsOn: boolean;
	target: { name: ImportName } | { folder: ImportFolder };
	corrected: boolean;
}

interface FolderDialogWords {
	title: string;
	description: string;
	inboxHint: string;
	reset: string;
}

function wordsFor(target: FolderDialogContext['target']): FolderDialogWords {
	if ('name' in target) {
		const { name } = target;
		return {
			title: `Every folder named ${name.name}`,
			description: `The ${name.folders} folders named ${name.name}, and the folders inside them, give their images these tags and rating.`,
			inboxHint: 'Their images, and those in the folders inside them, wait in the inbox to be sorted.',
			reset: 'Decide later',
		};
	}
	const { folder } = target;
	return folder.path === ''
		? {
				title: folder.name,
				description: "Every image in the library gets this folder's tags and rating.",
				inboxHint: 'The files loose in it wait in the inbox to be sorted.',
				reset: 'Use the suggestion',
			}
		: {
				title: folder.path,
				description: 'Images in this folder, and in the folders inside it, get these tags and rating.',
				inboxHint: 'Its images, and those in the folders inside it, wait in the inbox to be sorted.',
				reset: 'Use the suggestion',
			};
}

function givesOf(target: FolderDialogContext['target']): FolderGives {
	if ('folder' in target) return target.folder.gives;
	return target.name.decided ? target.name.gives : target.name.suggested;
}

@Component({
	selector: 'kura-folder-dialog',
	imports: [RemovableChip, RemovalFocus, TagField, TypedTagName, HlmButtonImports, HlmDialogImports, HlmLabelImports, HlmSwitchImports, HlmToggleGroupImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './folder-dialog.html',
})
export class FolderDialog {
	protected readonly dialog = inject<BrnDialogRef<FolderGives | null>>(BrnDialogRef);
	protected readonly context = injectBrnDialogContext<FolderDialogContext>();
	private readonly tagsService = inject(TagsService);

	protected readonly words = wordsFor(this.context.target);
	private readonly gives = givesOf(this.context.target);
	protected readonly tags = signal<TypedTag[]>([...this.gives.tags]);
	protected readonly existing = computed(() =>
		this.tags().flatMap((tag): LeftOutTag[] => (tag.id === null ? [] : [{ id: tag.id, name: tag.name }])),
	);
	protected readonly oneOfItsTags = (tag: LeftOutTag): string => `${tag.name} is one of its tags already.`;
	protected readonly ratings = signal<Rating[]>([...this.gives.ratings]);
	protected readonly inbox = signal(this.gives.inbox);
	protected readonly error = signal<string | null>(null);
	protected readonly choices = RATINGS;
	protected readonly ratingLabels = RATING_LABELS;

	protected async add(typed: string): Promise<void> {
		this.error.set(null);
		try {
			const tag = await this.tagsService.resolve(this.context.libraryId, typed);
			if (!this.tags().some((other) => other.name === tag.name)) this.tags.update((tags) => [...tags, tag]);
		} catch (error) {
			this.error.set(apiErrorMessage(error));
		}
	}

	protected remove(tag: TypedTag): void {
		this.tags.update((tags) => tags.filter((other) => other !== tag));
	}

	protected removeLast(): void {
		this.tags.update((tags) => tags.slice(0, -1));
	}

	protected rate(ratings: Rating | Rating[] | null | undefined): void {
		this.ratings.set(Array.isArray(ratings) ? ratings : ratings ? [ratings] : []);
	}

	protected save(event: Event): void {
		event.preventDefault();
		this.dialog.close({ tags: this.tags(), ratings: this.ratings(), inbox: this.inbox() });
	}

	protected reset(): void {
		this.dialog.close(null);
	}
}

export function injectFolderDialog(): (context: FolderDialogContext) => Promise<FolderGives | null | undefined> {
	const dialogs = inject(HlmDialogService);
	return (context) =>
		firstValueFrom(
			dialogs.open<FolderGives | null, FolderDialogContext>(FolderDialog, { context, autoFocus: '#folder-dialog-tag' }).closed$,
			{ defaultValue: undefined },
		);
}
