import { Dialog } from '@angular/cdk/dialog';
import { inject, Signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { map, merge } from 'rxjs';

export function injectDialogOpen(): Signal<boolean> {
	const dialogs = inject(Dialog);
	const open = (): boolean => dialogs.openDialogs.length > 0;
	return toSignal(merge(dialogs.afterOpened, dialogs.afterAllClosed).pipe(map(open)), { initialValue: open() });
}
