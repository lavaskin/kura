import { Component, inject } from '@angular/core';
import { injectAlertDialog } from '@app/shared/alert-dialog';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';
import { firstValueFrom } from 'rxjs';

export interface BigChange {
	title: string;
	description: string;
	confirm: string;
	destructive?: boolean;
}

@Component({
	selector: 'kura-big-change-dialog',
	imports: [HlmButtonImports, HlmDialogImports],
	host: { class: 'flex flex-col gap-6' },
	template: `
		<hlm-dialog-header>
			<h2 hlmDialogTitle>{{ change.title }}</h2>
			<p hlmDialogDescription>{{ change.description }}</p>
		</hlm-dialog-header>
		<hlm-dialog-footer>
			<button hlmBtn variant="outline" type="button" (click)="dialog.close(false)">Cancel</button>
			<button hlmBtn type="button" [variant]="change.destructive ? 'destructive' : 'default'" (click)="dialog.close(true)">{{ change.confirm }}</button>
		</hlm-dialog-footer>
	`,
})
export class BigChangeDialog {
	protected readonly dialog = inject<BrnDialogRef<boolean>>(BrnDialogRef);
	protected readonly change = injectBrnDialogContext<{ change: BigChange }>().change;
}

export function injectConfirmBigChange(): (change: BigChange) => Promise<boolean> {
	const open = injectAlertDialog<boolean, { change: BigChange }>(BigChangeDialog);
	return async (change) => (await firstValueFrom(open({ change }).closed$)) === true;
}
