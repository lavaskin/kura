import { ComponentType } from '@angular/cdk/portal';
import { inject } from '@angular/core';
import { BRN_ALERT_DIALOG_DEFAULT_OPTIONS } from '@spartan-ng/brain/alert-dialog';
import { BrnDialogRef } from '@spartan-ng/brain/dialog';
import { HlmDialogService } from '@spartan-ng/helm/dialog';

export function injectAlertDialog<Result, Context extends object>(
	component: ComponentType<unknown>,
): (context: Context) => BrnDialogRef<Result> {
	const dialogs = inject(HlmDialogService);
	return (context) =>
		dialogs.open<Result, Context>(component, { ...BRN_ALERT_DIALOG_DEFAULT_OPTIONS, context, showCloseButton: false });
}
