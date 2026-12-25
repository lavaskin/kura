import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Library, RestoredSnapshot, Snapshot } from '@app/models/library';
import { LibrariesService } from '@app/services/libraries.service';
import { injectDialogRequest, injectRequestDialog } from '@app/shared/dialog-request';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';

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
	private readonly request = injectDialogRequest<RestoredSnapshot>();

	protected readonly library = this.context.library;
	protected readonly snapshot = this.context.snapshot;
	protected readonly restoring = this.request.busy;
	protected readonly error = this.request.error;

	protected async restore(): Promise<void> {
		await this.request.run(() => this.service.restoreSnapshot(this.library.id, this.snapshot.fileName));
	}
}

export function injectRestoreSnapshot(): (library: Library, snapshot: Snapshot) => Promise<RestoredSnapshot | undefined> {
	const open = injectRequestDialog<RestoredSnapshot, RestoreSnapshotContext>(RestoreSnapshotDialog);
	return (library, snapshot) => open({ library, snapshot });
}
