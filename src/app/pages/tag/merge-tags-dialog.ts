import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Tag, TagDetails } from '@app/models/tag';
import { TagsService } from '@app/services/tags.service';
import { apiErrorMessage } from '@app/shared/api';
import { CountPipe } from '@app/shared/count-pipe';
import { injectHoldOpenWhile } from '@app/shared/hold-open';
import { BRN_ALERT_DIALOG_DEFAULT_OPTIONS } from '@spartan-ng/brain/alert-dialog';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { firstValueFrom } from 'rxjs';

export type MergeTagsResult = { merged: TagDetails } | { error: string } | undefined;

interface MergeTagsContext {
	libraryId: string;
	tag: Tag;
	into: Tag;
	name: string;
}

@Component({
	selector: 'kura-merge-tags-dialog',
	imports: [CountPipe, HlmButtonImports, HlmDialogImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	template: `
		<hlm-dialog-header>
			<h2 hlmDialogTitle>Merge {{ tag.name }} into {{ into.name }}?</h2>
			<p hlmDialogDescription>
				There's already a tag called {{ into.name }}. Merging
				@if (tag.count > 0) {
					gives {{ tag.count === 1 ? 'the image' : 'the ' + (tag.count | count: 'image') }} tagged {{ tag.name }} the tag
					{{ into.name }} instead,
				}
				moves its aliases and implications to {{ into.name }}, and makes {{ tag.name }} an alias of it. It can't be undone.
			</p>
		</hlm-dialog-header>
		<hlm-dialog-footer>
			<button hlmBtn variant="outline" type="button" [disabled]="merging()" (click)="dialog.close()">Cancel</button>
			<button hlmBtn type="button" [disabled]="merging()" (click)="merge()">Merge</button>
		</hlm-dialog-footer>
	`,
})
export class MergeTagsDialog {
	protected readonly dialog = inject<BrnDialogRef<MergeTagsResult>>(BrnDialogRef);
	private readonly service = inject(TagsService);
	private readonly context = injectBrnDialogContext<MergeTagsContext>();

	protected readonly tag = this.context.tag;
	protected readonly into = this.context.into;
	protected readonly merging = signal(false);

	constructor() {
		injectHoldOpenWhile(this.merging);
	}

	protected async merge(): Promise<void> {
		this.merging.set(true);
		try {
			const merged = await this.service.change(this.context.libraryId, this.tag.id, { name: this.context.name, merge: true });
			this.dialog.close({ merged });
		} catch (error) {
			this.dialog.close({ error: apiErrorMessage(error) });
		}
	}
}

export function injectMergeTags(): (libraryId: string, tag: Tag, into: Tag, name: string) => Promise<MergeTagsResult> {
	const dialogs = inject(HlmDialogService);
	return (libraryId, tag, into, name) =>
		firstValueFrom(
			dialogs.open<MergeTagsResult, MergeTagsContext>(MergeTagsDialog, {
				...BRN_ALERT_DIALOG_DEFAULT_OPTIONS,
				context: { libraryId, tag, into, name },
				showCloseButton: false,
			}).closed$,
			{ defaultValue: undefined },
		);
}
