import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, inject, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LoadError } from '@app/components/load-error/load-error';
import { LibrariesService } from '@app/services/libraries.service';
import { CountPipe } from '@app/shared/count-pipe';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideFolderX, lucideSettings } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { ImageGrid } from './image-grid';
import { UnreadableFiles } from './unreadable-files';

@Component({
	selector: 'kura-library-page',
	imports: [CountPipe, RouterLink, NgIcon, EmptyState, LoadError, ImageGrid, UnreadableFiles, HlmButtonImports, HlmSkeletonImports],
	providers: [provideIcons({ lucideFolderX, lucideSettings })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	templateUrl: './library.page.html',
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
