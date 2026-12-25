import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Library } from '@app/models/library';
import { LibrariesService } from '@app/services/libraries.service';
import { apiErrorMessage } from '@app/shared/api';
import { injectHoldOpenWhile } from '@app/shared/hold-open';
import { BRN_ALERT_DIALOG_DEFAULT_OPTIONS } from '@spartan-ng/brain/alert-dialog';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { firstValueFrom } from 'rxjs';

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

	protected readonly library = injectBrnDialogContext<{ library: Library }>().library;
	protected readonly removing = signal(false);

	constructor() {
		injectHoldOpenWhile(this.removing);
	}

	protected async remove(): Promise<void> {
		this.removing.set(true);
		try {
			await this.service.remove(this.library.id);
			this.dialog.close();
		} catch (error) {
			this.dialog.close({ error: apiErrorMessage(error) });
		}
	}
}

export function injectRemoveLibrary(): (library: Library) => Promise<RemoveResult> {
	const dialogs = inject(HlmDialogService);
	return (library) =>
		firstValueFrom(
			dialogs.open<RemoveResult, { library: Library }>(RemoveLibraryDialog, {
				...BRN_ALERT_DIALOG_DEFAULT_OPTIONS,
				context: { library },
				showCloseButton: false,
			}).closed$,
			{ defaultValue: undefined },
		);
}
