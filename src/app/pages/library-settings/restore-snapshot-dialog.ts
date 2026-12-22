import { DatePipe, DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, inject, signal } from '@angular/core';
import { Library, RestoredSnapshot, Snapshot } from '@app/models/library';
import { LibrariesService } from '@app/services/libraries.service';
import { apiErrorMessage } from '@app/shared/api';
import { BRN_ALERT_DIALOG_DEFAULT_OPTIONS } from '@spartan-ng/brain/alert-dialog';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { firstValueFrom } from 'rxjs';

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
	protected readonly dialog = inject<BrnDialogRef<RestoredSnapshot>>(BrnDialogRef);
	private readonly service = inject(LibrariesService);
	private readonly context = injectBrnDialogContext<RestoreSnapshotContext>();

	protected readonly library = this.context.library;
	protected readonly snapshot = this.context.snapshot;
	protected readonly restoring = signal(false);
	protected readonly error = signal<string | null>(null);

	constructor() {
		const document = inject(DOCUMENT);
		const holdWhileRestoring = (event: KeyboardEvent): void => {
			if (event.key === 'Escape' && this.restoring()) event.preventDefault();
		};
		document.addEventListener('keydown', holdWhileRestoring, true);
		inject(DestroyRef).onDestroy(() => document.removeEventListener('keydown', holdWhileRestoring, true));
	}

	protected async restore(): Promise<void> {
		if (this.restoring()) return;
		this.restoring.set(true);
		this.error.set(null);
		try {
			this.dialog.close(await this.service.restoreSnapshot(this.library.id, this.snapshot.fileName));
		} catch (error) {
			this.error.set(apiErrorMessage(error));
		} finally {
			this.restoring.set(false);
		}
	}
}

export function injectRestoreSnapshot(): (library: Library, snapshot: Snapshot) => Promise<RestoredSnapshot | undefined> {
	const dialogs = inject(HlmDialogService);
	return (library, snapshot) =>
		firstValueFrom(
			dialogs.open<RestoredSnapshot, RestoreSnapshotContext>(RestoreSnapshotDialog, {
				...BRN_ALERT_DIALOG_DEFAULT_OPTIONS,
				context: { library, snapshot },
				showCloseButton: false,
			}).closed$,
			{ defaultValue: undefined },
		);
}
