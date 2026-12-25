import { ComponentType } from '@angular/cdk/portal';
import { DOCUMENT } from '@angular/common';
import { DestroyRef, inject, signal, Signal, WritableSignal } from '@angular/core';
import { apiErrorMessage } from '@app/shared/api';
import { BRN_ALERT_DIALOG_DEFAULT_OPTIONS } from '@spartan-ng/brain/alert-dialog';
import { BrnDialogRef } from '@spartan-ng/brain/dialog';
import { HlmDialogService } from '@spartan-ng/helm/dialog';
import { firstValueFrom } from 'rxjs';

const CLICKS = ['click', 'auxclick', 'contextmenu'] as const;

const answers = new WeakMap<BrnDialogRef<unknown>, Promise<unknown>>();

export interface DialogRequest<Result> {
	readonly busy: Signal<boolean>;
	readonly error: WritableSignal<string | null>;
	run(request: () => Promise<Result>, refused?: (error: string) => Result): Promise<Result | undefined>;
}

function holdOpenWhile(held: () => boolean): void {
	const document = inject(DOCUMENT);
	const holdEscape = (event: KeyboardEvent): void => {
		if (event.key === 'Escape' && held()) event.preventDefault();
	};
	const holdClick = (event: Event): void => {
		if (!held()) return;
		event.preventDefault();
		event.stopPropagation();
	};
	document.addEventListener('keydown', holdEscape, true);
	for (const click of CLICKS) document.addEventListener(click, holdClick, true);
	inject(DestroyRef).onDestroy(() => {
		document.removeEventListener('keydown', holdEscape, true);
		for (const click of CLICKS) document.removeEventListener(click, holdClick, true);
	});
}

export function injectDialogRequest<Result>(): DialogRequest<Result> {
	const dialog = inject<BrnDialogRef<Result>>(BrnDialogRef);
	const busy = signal(false);
	const error = signal<string | null>(null);
	holdOpenWhile(() => busy() && dialog.open);

	const run = async (request: () => Promise<Result>, refused?: (error: string) => Result): Promise<Result | undefined> => {
		if (busy()) return undefined;
		busy.set(true);
		error.set(null);
		const answering = request();
		answers.set(
			dialog,
			answering.catch((caught) => refused?.(apiErrorMessage(caught))),
		);
		try {
			const result = await answering;
			if (!dialog.open) return undefined;
			dialog.close(result);
			return result;
		} catch (caught) {
			const message = apiErrorMessage(caught);
			if (refused) {
				dialog.close(refused(message));
			} else {
				answers.delete(dialog);
				error.set(message);
				busy.set(false);
			}
			return undefined;
		}
	};

	return { busy: busy.asReadonly(), error, run };
}

export function injectRequestDialog<Result, Context extends object>(
	component: ComponentType<unknown>,
): (context: Context) => Promise<Result | undefined> {
	const dialogs = inject(HlmDialogService);
	return async (context) => {
		const dialog = dialogs.open<Result, Context>(component, {
			...BRN_ALERT_DIALOG_DEFAULT_OPTIONS,
			context,
			showCloseButton: false,
		});
		await firstValueFrom(dialog.closed$, { defaultValue: undefined });
		return answers.get(dialog) as Promise<Result | undefined> | undefined;
	};
}
