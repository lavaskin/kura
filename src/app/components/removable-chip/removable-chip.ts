import { ChangeDetectionStrategy, Component, ElementRef, inject, input, output, viewChild } from '@angular/core';
import { PhoneWidth } from '@app/shared/phone-width';
import { Removable } from '@app/shared/removal-focus';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideX } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';

@Component({
	selector: 'li[kura-removable-chip]',
	imports: [NgIcon, Removable, HlmButtonImports],
	providers: [provideIcons({ lucideX })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex items-center gap-1 rounded-md border py-0.5 pr-0.5 pl-2 text-sm' },
	template: `
		<ng-content />
		<button
			#remove
			hlmBtn
			kuraRemovable
			variant="ghost"
			[size]="buttonSize('icon-xs')"
			type="button"
			[attr.id]="buttonId()"
			[attr.aria-label]="removeLabel()"
			(click)="removed.emit()"
		>
			<ng-icon name="lucideX" aria-hidden="true" />
		</button>
	`,
})
export class RemovableChip {
	readonly removeLabel = input.required<string>();
	readonly buttonId = input<string | null>(null);
	readonly removed = output();

	private readonly button = viewChild.required<ElementRef<HTMLButtonElement>>('remove');
	protected readonly buttonSize = inject(PhoneWidth).buttonSize;

	focus(): void {
		this.button().nativeElement.focus();
	}
}
