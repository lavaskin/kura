import { ChangeDetectionStrategy, Component, computed, ElementRef, inject, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
import { injectAddLibrary } from '@app/components/add-library-dialog/add-library-dialog';
import { LibrariesService } from '@app/services/libraries.service';
import { SessionService } from '@app/services/session.service';
import { PhoneWidth } from '@app/shared/phone-width';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCheck, lucideChevronsUpDown, lucideFolderPlus, lucideLibrary } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';

@Component({
	selector: 'kura-library-switcher',
	imports: [RouterLink, NgIcon, HlmButtonImports, HlmDropdownMenuImports],
	providers: [provideIcons({ lucideCheck, lucideChevronsUpDown, lucideFolderPlus, lucideLibrary })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-w-0 flex-1' },
	templateUrl: './library-switcher.html',
})
export class LibrarySwitcher {
	private readonly service = inject(LibrariesService);
	private readonly trigger = viewChild.required<ElementRef<HTMLButtonElement>>('trigger');

	protected readonly open = this.service.open;
	protected readonly libraries = computed(() => (this.service.libraries.hasValue() ? this.service.libraries.value() : []));
	protected readonly add = injectAddLibrary();
	protected readonly thisPc = inject(SessionService).thisPc;
	protected readonly buttonSize = inject(PhoneWidth).buttonSize;

	focus(): void {
		this.trigger().nativeElement.focus();
	}
}
