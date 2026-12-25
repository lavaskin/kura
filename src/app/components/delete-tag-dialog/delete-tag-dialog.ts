import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Tag } from '@app/models/tag';
import { TagsService } from '@app/services/tags.service';
import { CountPipe } from '@app/shared/count-pipe';
import { injectDialogRequest, injectRequestDialog } from '@app/shared/dialog-request';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';

export type DeleteTagResult = { deleted: true } | { error: string } | undefined;

interface DeleteTagContext {
	libraryId: string;
	tag: Tag;
}

@Component({
	selector: 'kura-delete-tag-dialog',
	imports: [CountPipe, HlmButtonImports, HlmDialogImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	template: `
		<hlm-dialog-header>
			<h2 hlmDialogTitle>Delete {{ tag.name }}?</h2>
			<p hlmDialogDescription>
				@if (tag.count === 0) {
					No images have it. Its aliases and implications go with it.
				} @else {
					It comes off {{ tag.count === 1 ? 'its image, which stays' : 'its ' + (tag.count | count: 'image') + ', which stay' }}
					in the library, and its aliases and implications go with it.
				}
			</p>
		</hlm-dialog-header>
		<hlm-dialog-footer>
			<button hlmBtn variant="outline" type="button" [disabled]="deleting()" (click)="dialog.close()">Cancel</button>
			<button hlmBtn variant="destructive" type="button" [disabled]="deleting()" (click)="delete()">Delete</button>
		</hlm-dialog-footer>
	`,
})
export class DeleteTagDialog {
	protected readonly dialog = inject<BrnDialogRef<DeleteTagResult>>(BrnDialogRef);
	private readonly service = inject(TagsService);
	private readonly context = injectBrnDialogContext<DeleteTagContext>();
	private readonly request = injectDialogRequest<DeleteTagResult>();

	protected readonly tag = this.context.tag;
	protected readonly deleting = this.request.busy;

	protected async delete(): Promise<void> {
		await this.request.run(
			async () => {
				await this.service.delete(this.context.libraryId, this.tag.id);
				return { deleted: true };
			},
			(error) => ({ error }),
		);
	}
}

export function injectDeleteTag(): (libraryId: string, tag: Tag) => Promise<DeleteTagResult> {
	const open = injectRequestDialog<DeleteTagResult, DeleteTagContext>(DeleteTagDialog);
	return (libraryId, tag) => open({ libraryId, tag });
}
