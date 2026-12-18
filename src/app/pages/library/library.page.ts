import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LoadError } from '@app/components/load-error/load-error';
import { LibrariesService } from '@app/services/libraries.service';
import { provideIcons } from '@ng-icons/core';
import { lucideFolderX } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { ImageGrid } from './image-grid';
import { UnreadableFiles } from './unreadable-files';

@Component({
	selector: 'kura-library-page',
	imports: [DecimalPipe, RouterLink, EmptyState, LoadError, ImageGrid, UnreadableFiles, HlmButtonImports, HlmSkeletonImports],
	providers: [provideIcons({ lucideFolderX })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	template: `
		@if (library(); as library) {
			<div class="flex flex-1 flex-col gap-6 p-6">
				<div class="flex items-end justify-between gap-4">
					<div class="flex min-w-0 flex-col gap-1">
						<h1 class="truncate text-title font-semibold">{{ library.name }}</h1>
						<p class="truncate text-sm text-muted-foreground">{{ library.path }}</p>
					</div>
					<p class="shrink-0 text-sm text-muted-foreground">
						{{ library.imageCount | number }} {{ library.imageCount === 1 ? 'image' : 'images' }}
					</p>
				</div>
				@if (library.unreadableCount > 0) {
					<kura-unreadable-files [library]="library" />
				}
				<kura-image-grid [library]="library" />
			</div>
		} @else if (libraries.hasValue()) {
			<kura-empty-state
				icon="lucideFolderX"
				title="Library not found"
				description="There's no library at this address. It may have been removed from kura."
			>
				<a hlmBtn variant="outline" routerLink="/">Go to libraries</a>
			</kura-empty-state>
		} @else if (libraries.error()) {
			<kura-load-error title="Couldn't load the library" [error]="libraries.error()" (retry)="libraries.reload()" />
		} @else {
			<div class="flex flex-1 flex-col gap-6 p-6">
				<div class="flex flex-col gap-1">
					<hlm-skeleton class="h-8 w-48" />
					<hlm-skeleton class="h-5 w-80" />
				</div>
			</div>
		}
	`,
})
export class LibraryPage {
	readonly id = input.required<string>();

	private readonly service = inject(LibrariesService);

	protected readonly libraries = this.service.libraries;
	protected readonly library = computed(() =>
		this.libraries.hasValue() ? this.libraries.value().find((library) => library.id === this.id()) : undefined,
	);

	constructor() {
		effect(() => this.service.openId.set(this.id()));
		inject(DestroyRef).onDestroy(() => this.service.openId.set(null));
	}
}
