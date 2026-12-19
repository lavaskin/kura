import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { TagField } from '@app/components/tag-field/tag-field';
import { FolderGives } from '@app/models/folder';
import { Rating } from '@app/models/library-image';
import { TypedTag } from '@app/models/tag';
import { TagsService } from '@app/services/tags.service';
import { apiErrorMessage } from '@app/shared/api';
import { RATING_LABELS, RATINGS } from '@app/shared/tags';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideX } from '@ng-icons/lucide';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { TypedTagName } from './typed-tag-name';

export interface FolderDialogContext {
	libraryId: string;
	title: string;
	description: string;
	inboxHint: string;
	gives: FolderGives;
	ratingsOn: boolean;
	corrected: boolean;
	save: (gives: FolderGives | null) => void;
}

@Component({
	selector: 'kura-folder-dialog',
	imports: [NgIcon, TagField, TypedTagName, HlmButtonImports, HlmDialogImports, HlmLabelImports, HlmSwitchImports, HlmToggleGroupImports],
	providers: [provideIcons({ lucideX })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './folder-dialog.html',
})
export class FolderDialog {
	protected readonly dialog = inject(BrnDialogRef);
	protected readonly context = injectBrnDialogContext<FolderDialogContext>();
	private readonly tagsService = inject(TagsService);

	protected readonly tags = signal<TypedTag[]>([...this.context.gives.tags]);
	protected readonly ratings = signal<Rating[]>([...this.context.gives.ratings]);
	protected readonly inbox = signal(this.context.gives.inbox);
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
		this.context.save({ tags: this.tags(), ratings: this.ratings(), inbox: this.inbox() });
		this.dialog.close();
	}

	protected reset(): void {
		this.context.save(null);
		this.dialog.close();
	}
}

export function injectFolderDialog(): (context: FolderDialogContext) => void {
	const dialogs = inject(HlmDialogService);
	return (context) => dialogs.open<void, FolderDialogContext>(FolderDialog, { context, autoFocus: '#folder-dialog-tag' });
}
