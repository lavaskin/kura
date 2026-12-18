import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { LibraryImage } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';
import { apiErrorMessage } from '@app/shared/api';
import { CountPipe } from '@app/shared/count-pipe';
import { BRN_ALERT_DIALOG_DEFAULT_OPTIONS } from '@spartan-ng/brain/alert-dialog';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { firstValueFrom } from 'rxjs';

export type DeleteResult = { deleted: true } | { error: string } | undefined;

interface DeleteContext {
	libraryId: string;
	images: readonly LibraryImage[];
}

@Component({
	selector: 'kura-delete-images-dialog',
	imports: [CountPipe, HlmButtonImports, HlmDialogImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	template: `
		<hlm-dialog-header>
			@if (images.length === 1) {
				<h2 hlmDialogTitle>Delete {{ images[0].fileName }}?</h2>
				<p hlmDialogDescription>
					{{ files === 1 ? 'Its file goes' : 'Its ' + (files | count: 'file') + ' go' }} to the trash. If it comes back,
					kura marks it as deleted before.
				</p>
			} @else {
				<h2 hlmDialogTitle>Delete {{ images.length | count: 'image' }}?</h2>
				<p hlmDialogDescription>
					Their {{ files | count: 'file' }} go to the trash. If they come back, kura marks them as deleted before.
				</p>
			}
		</hlm-dialog-header>
		<hlm-dialog-footer>
			<button hlmBtn variant="outline" type="button" (click)="dialog.close()">Cancel</button>
			<button hlmBtn variant="destructive" type="button" [disabled]="deleting()" (click)="delete()">Delete</button>
		</hlm-dialog-footer>
	`,
})
export class DeleteImagesDialog {
	protected readonly dialog = inject<BrnDialogRef<DeleteResult>>(BrnDialogRef);
	private readonly service = inject(ImagesService);
	private readonly context = injectBrnDialogContext<DeleteContext>();

	protected readonly images = this.context.images;
	protected readonly files = this.images.reduce((total, image) => total + image.fileCount, 0);
	protected readonly deleting = signal(false);

	protected async delete(): Promise<void> {
		this.deleting.set(true);
		try {
			await this.service.delete(this.context.libraryId, this.images.map((image) => image.id));
			this.dialog.close({ deleted: true });
		} catch (error) {
			this.dialog.close({ error: apiErrorMessage(error) });
		}
	}
}

export function injectDeleteImages(): (libraryId: string, images: readonly LibraryImage[]) => Promise<DeleteResult> {
	const dialogs = inject(HlmDialogService);
	return (libraryId, images) =>
		firstValueFrom(
			dialogs.open<DeleteResult, DeleteContext>(DeleteImagesDialog, {
				...BRN_ALERT_DIALOG_DEFAULT_OPTIONS,
				context: { libraryId, images },
				showCloseButton: false,
			}).closed$,
			{ defaultValue: undefined },
		);
}
