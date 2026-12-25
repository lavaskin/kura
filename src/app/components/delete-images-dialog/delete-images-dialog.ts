import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { apiErrorMessage } from '@app/shared/api';
import { CountPipe } from '@app/shared/count-pipe';
import { injectHoldOpenWhile } from '@app/shared/hold-open';
import { BRN_ALERT_DIALOG_DEFAULT_OPTIONS } from '@spartan-ng/brain/alert-dialog';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { firstValueFrom } from 'rxjs';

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

	protected readonly images = this.context.images;
	protected readonly remembered = REMEMBERED_DELETES;
	protected readonly deleting = signal(false);

	constructor() {
		injectHoldOpenWhile(this.deleting);
	}

	protected async delete(): Promise<void> {
		this.deleting.set(true);
		try {
			this.dialog.close({ deleted: await this.context.delete() });
		} catch (error) {
			this.dialog.close({ error: apiErrorMessage(error) });
		}
	}
}

export function injectDeleteImages(): <T>(images: ImagesToDelete, deleting: () => Promise<T>) => Promise<DeleteResult<T>> {
	const dialogs = inject(HlmDialogService);
	return <T>(images: ImagesToDelete, deleting: () => Promise<T>) =>
		firstValueFrom(
			dialogs.open<DeleteResult<T>, DeleteContext>(DeleteImagesDialog, {
				...BRN_ALERT_DIALOG_DEFAULT_OPTIONS,
				context: { images, delete: deleting },
				showCloseButton: false,
			}).closed$,
			{ defaultValue: undefined },
		);
}
