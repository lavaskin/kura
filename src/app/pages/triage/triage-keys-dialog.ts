import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { BrnDialogRef } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';

const KEYS: readonly { keys: readonly string[]; does: string }[] = [
	{ keys: ['Enter'], does: 'Archive and go to the next image' },
	{ keys: ['→', '←'], does: 'Next or previous image, without archiving' },
	{ keys: ['Delete'], does: 'Delete and go to the next image' },
	{ keys: ['/', 't'], does: 'Type a tag (Esc leaves the field)' },
	{ keys: ['1–9'], does: "Put a preset's tag on, or take it off" },
	{ keys: ['Shift+1–4'], does: 'Rate general, sensitive, questionable or explicit' },
	{ keys: ['Shift+0'], does: 'Unrated' },
	{ keys: ['c'], does: "Copy the previous image's tags and rating" },
	{ keys: ['Ctrl+Z'], does: 'Undo, going back to its image' },
	{ keys: ['?'], does: 'Show these keys' },
	{ keys: ['Esc'], does: 'Back to the grid' },
];

@Component({
	selector: 'kura-triage-keys-dialog',
	imports: [HlmButtonImports, HlmDialogImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './triage-keys-dialog.html',
})
export class TriageKeysDialog {
	protected readonly dialog = inject(BrnDialogRef);
	protected readonly keys = KEYS;
}

export function injectTriageKeys(): () => void {
	const dialogs = inject(HlmDialogService);
	return () => dialogs.open(TriageKeysDialog);
}
