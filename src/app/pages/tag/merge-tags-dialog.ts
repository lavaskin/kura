import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Tag, TagDetails } from '@app/models/tag';
import { TagsService } from '@app/services/tags.service';
import { CountPipe } from '@app/shared/count-pipe';
import { injectDialogRequest, injectRequestDialog } from '@app/shared/dialog-request';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';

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
	private readonly request = injectDialogRequest<MergeTagsResult>();

	protected readonly tag = this.context.tag;
	protected readonly into = this.context.into;
	protected readonly merging = this.request.busy;

	protected async merge(): Promise<void> {
		await this.request.run(
			async () => ({ merged: await this.service.change(this.context.libraryId, this.tag.id, { name: this.context.name, merge: true }) }),
			(error) => ({ error }),
		);
	}
}

export function injectMergeTags(): (libraryId: string, tag: Tag, into: Tag, name: string) => Promise<MergeTagsResult> {
	const open = injectRequestDialog<MergeTagsResult, MergeTagsContext>(MergeTagsDialog);
	return (libraryId, tag, into, name) => open({ libraryId, tag, into, name });
}
