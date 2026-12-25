import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Library } from '@app/models/library';
import { LibrariesService } from '@app/services/libraries.service';
import { injectDialogRequest, injectRequestDialog } from '@app/shared/dialog-request';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';

export type RemoveResult = { error: string } | undefined;

@Component({
	selector: 'kura-remove-library-dialog',
	imports: [HlmButtonImports, HlmDialogImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	template: `
		<hlm-dialog-header>
			<h2 hlmDialogTitle>Remove {{ library.name }} from kura?</h2>
			<p hlmDialogDescription>
				Nothing in {{ library.path }} is deleted, its .kura folder included: adding the folder again brings the library back as it was.
			</p>
		</hlm-dialog-header>
		<hlm-dialog-footer>
			<button hlmBtn variant="outline" type="button" [disabled]="removing()" (click)="dialog.close()">Cancel</button>
			<button hlmBtn type="button" [disabled]="removing()" (click)="remove()">Remove</button>
		</hlm-dialog-footer>
	`,
})
export class RemoveLibraryDialog {
	protected readonly dialog = inject<BrnDialogRef<RemoveResult>>(BrnDialogRef);
	private readonly service = inject(LibrariesService);
	private readonly request = injectDialogRequest<RemoveResult>();

	protected readonly library = injectBrnDialogContext<{ library: Library }>().library;
	protected readonly removing = this.request.busy;

	protected async remove(): Promise<void> {
		await this.request.run(
			async () => {
				await this.service.remove(this.library.id);
				return undefined;
			},
			(error) => ({ error }),
		);
	}
}

export function injectRemoveLibrary(): (library: Library) => Promise<RemoveResult> {
	const open = injectRequestDialog<RemoveResult, { library: Library }>(RemoveLibraryDialog);
	return (library) => open({ library });
}
