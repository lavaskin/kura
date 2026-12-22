import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { Library, RestoredSnapshot, Snapshot } from '@app/models/library';
import { LibrariesService } from '@app/services/libraries.service';
import { apiErrorMessage } from '@app/shared/api';
import { BRN_ALERT_DIALOG_DEFAULT_OPTIONS } from '@spartan-ng/brain/alert-dialog';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { firstValueFrom } from 'rxjs';

export type RestoreSnapshotResult = { restored: RestoredSnapshot } | { error: string } | undefined;

interface RestoreSnapshotContext {
	library: Library;
	snapshot: Snapshot;
}

@Component({
	selector: 'kura-restore-snapshot-dialog',
	imports: [DatePipe, HlmButtonImports, HlmDialogImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './restore-snapshot-dialog.html',
})
export class RestoreSnapshotDialog {
	protected readonly dialog = inject<BrnDialogRef<RestoreSnapshotResult>>(BrnDialogRef);
	private readonly service = inject(LibrariesService);
	private readonly context = injectBrnDialogContext<RestoreSnapshotContext>();

	protected readonly library = this.context.library;
	protected readonly snapshot = this.context.snapshot;
	protected readonly restoring = signal(false);

	protected async restore(): Promise<void> {
		this.restoring.set(true);
		try {
			this.dialog.close({ restored: await this.service.restoreSnapshot(this.library.id, this.snapshot.fileName) });
		} catch (error) {
			this.dialog.close({ error: apiErrorMessage(error) });
		}
	}
}

export function injectRestoreSnapshot(): (library: Library, snapshot: Snapshot) => Promise<RestoreSnapshotResult> {
	const dialogs = inject(HlmDialogService);
	return (library, snapshot) =>
		firstValueFrom(
			dialogs.open<RestoreSnapshotResult, RestoreSnapshotContext>(RestoreSnapshotDialog, {
				...BRN_ALERT_DIALOG_DEFAULT_OPTIONS,
				context: { library, snapshot },
				showCloseButton: false,
			}).closed$,
			{ defaultValue: undefined },
		);
}
