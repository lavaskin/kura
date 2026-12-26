import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { CountPipe } from '@app/shared/count-pipe';
import { injectDialogRequest, injectRequestDialog } from '@app/shared/dialog-request';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';

const REMEMBERED_DELETES = 200;

export type DeleteResult<T> = { deleted: T } | { error: string } | undefined;

export interface ImagesToDelete {
	count: number;
	files: number;
	name: string | null;
}

interface DeleteContext {
	images: ImagesToDelete;
	delete: () => Promise<unknown>;
}

@Component({
	selector: 'kura-delete-images-dialog',
	imports: [CountPipe, DecimalPipe, HlmButtonImports, HlmDialogImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	template: `
		<hlm-dialog-header>
			@if (images.count === 1) {
				<h2 hlmDialogTitle>Delete {{ images.name ?? 'this image' }}?</h2>
				<p hlmDialogDescription>
					{{ images.files === 1 ? 'Its file goes' : 'Its ' + (images.files | count: 'file') + ' go' }} to the trash. If it comes back,
					kura marks it as deleted before.
				</p>
			} @else {
				<h2 hlmDialogTitle>Delete {{ images.count | count: 'image' }}?</h2>
				<p hlmDialogDescription>
					Their {{ images.files | count: 'file' }} go to the trash. If they come back, kura marks them as deleted before.
				</p>
				@if (images.count > remembered) {
					<p hlmDialogDescription>
						Ctrl+Z can't bring them back: kura only remembers the last {{ remembered | number }} images deleted, so look for their files in the
						trash.
					</p>
				}
			}
		</hlm-dialog-header>
		<hlm-dialog-footer>
			<button hlmBtn variant="outline" type="button" [disabled]="deleting()" (click)="dialog.close()">Cancel</button>
			<button hlmBtn variant="destructive" type="button" [disabled]="deleting()" (click)="delete()">Delete</button>
		</hlm-dialog-footer>
	`,
})
export class DeleteImagesDialog {
	protected readonly dialog = inject<BrnDialogRef<DeleteResult<unknown>>>(BrnDialogRef);
	private readonly context = injectBrnDialogContext<DeleteContext>();
	private readonly request = injectDialogRequest<DeleteResult<unknown>>();

	protected readonly images = this.context.images;
	protected readonly remembered = REMEMBERED_DELETES;
	protected readonly deleting = this.request.busy;

	protected async delete(): Promise<void> {
		await this.request.run(
			async () => ({ deleted: await this.context.delete() }),
			(error) => ({ error }),
		);
	}
}

export function injectDeleteImages(): <T>(images: ImagesToDelete, deleting: () => Promise<T>) => Promise<DeleteResult<T>> {
	const open = injectRequestDialog<DeleteResult<unknown>, DeleteContext>(DeleteImagesDialog);
	return <T>(images: ImagesToDelete, deleting: () => Promise<T>) => open({ images, delete: deleting }) as Promise<DeleteResult<T>>;
}
