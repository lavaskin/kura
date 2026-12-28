import { booleanAttribute, Component, input, output } from '@angular/core';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';

@Component({
	selector: 'div[kura-switch-row]',
	imports: [HlmLabelImports, HlmSwitchImports],
	host: { class: 'flex items-start justify-between gap-6' },
	templateUrl: './switch-row.html',
})
export class SwitchRow {
	readonly name = input.required<string>();
	readonly label = input.required<string>();
	readonly level = input<2 | 3 | null>(null);
	readonly checked = input.required<boolean>();
	readonly disabled = input(false, { transform: booleanAttribute });
	readonly checkedChange = output<boolean>();
}
