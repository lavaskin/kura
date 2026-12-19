import { ChangeDetectionStrategy, Component, input } from '@angular/core';

export interface KeyHint {
	keys: string;
	does: string;
}

@Component({
	selector: 'kura-key-list',
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-2' },
	template: `
		<h3 class="text-xs font-semibold text-muted-foreground">Keys</h3>
		<dl class="flex flex-col gap-1 text-xs">
			@for (hint of keys(); track hint.keys) {
				<div class="flex gap-4">
					<dt class="w-16 shrink-0 text-muted-foreground">{{ hint.keys }}</dt>
					<dd>{{ hint.does }}</dd>
				</div>
			}
		</dl>
	`,
})
export class KeyList {
	readonly keys = input.required<readonly KeyHint[]>();
}
