import { booleanAttribute, ChangeDetectionStrategy, Component, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LoadError } from '@app/components/load-error/load-error';
import { LibrariesService } from '@app/services/libraries.service';
import { PhoneWidth } from '@app/shared/phone-width';
import { provideIcons } from '@ng-icons/core';
import { lucideFolderX } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

@Component({
	selector: 'kura-library-fallback',
	imports: [RouterLink, EmptyState, LoadError, HlmButtonImports, HlmSkeletonImports],
	providers: [provideIcons({ lucideFolderX })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	template: `
		@if (libraries.hasValue()) {
			<kura-empty-state
				icon="lucideFolderX"
				title="Library not found"
				description="There's no library at this address. It may have been removed from kura."
			>
				<a hlmBtn variant="outline" [size]="buttonSize('default')" routerLink="/">Go to libraries</a>
			</kura-empty-state>
		} @else if (libraries.error()) {
			<kura-load-error title="Couldn't load the library" [error]="libraries.error()" (retry)="libraries.reload()" />
		} @else if (grid()) {
			<div class="flex flex-1 flex-col gap-6 p-6">
				<div class="flex flex-col gap-1">
					<hlm-skeleton class="h-8 w-48" />
					<hlm-skeleton class="h-5 w-80" />
				</div>
			</div>
		} @else {
			<div class="mx-auto flex w-full max-w-5xl flex-col gap-6 p-6">
				<hlm-skeleton class="h-8 w-40" />
				<hlm-skeleton class="h-48 w-full" />
			</div>
		}
	`,
})
export class LibraryFallback {
	readonly grid = input(false, { transform: booleanAttribute });

	protected readonly libraries = inject(LibrariesService).libraries;
	protected readonly buttonSize = inject(PhoneWidth).buttonSize;
}
