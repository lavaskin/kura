import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { injectAddLibrary } from '@app/components/add-library-dialog/add-library-dialog';
import { LibrariesService } from '@app/services/libraries.service';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCheck, lucideChevronsUpDown, lucideFolderPlus, lucideLibrary } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';

@Component({
	selector: 'kura-library-switcher',
	imports: [RouterLink, NgIcon, HlmButtonImports, HlmDropdownMenuImports],
	providers: [provideIcons({ lucideCheck, lucideChevronsUpDown, lucideFolderPlus, lucideLibrary })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	template: `
		<button hlmBtn variant="ghost" type="button" [hlmDropdownMenuTrigger]="menu" align="start">
			{{ open()?.name ?? 'Libraries' }}
			<ng-icon name="lucideChevronsUpDown" aria-hidden="true" />
		</button>
		<ng-template #menu>
			<hlm-dropdown-menu class="w-64">
				@if (libraries().length > 0) {
					<hlm-dropdown-menu-label>Libraries</hlm-dropdown-menu-label>
					@for (library of libraries(); track library.id) {
						<a
							hlmDropdownMenuItem
							[routerLink]="['/libraries', library.id]"
							[attr.aria-current]="library.id === open()?.id ? 'page' : null"
						>
							<span class="truncate">{{ library.name }}</span>
							@if (library.id === open()?.id) {
								<ng-icon name="lucideCheck" class="ml-auto" aria-hidden="true" />
							}
						</a>
					}
					<hlm-dropdown-menu-separator />
				}
				<button hlmDropdownMenuItem type="button" (triggered)="add()">
					<ng-icon name="lucideFolderPlus" aria-hidden="true" />
					Add a library…
				</button>
				<a hlmDropdownMenuItem routerLink="/">
					<ng-icon name="lucideLibrary" aria-hidden="true" />
					All libraries
				</a>
			</hlm-dropdown-menu>
		</ng-template>
	`,
})
export class LibrarySwitcher {
	private readonly service = inject(LibrariesService);

	protected readonly open = this.service.open;
	protected readonly libraries = computed(() => (this.service.libraries.hasValue() ? this.service.libraries.value() : []));
	protected readonly add = injectAddLibrary();
}
