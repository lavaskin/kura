import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, inject, input } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LoadError } from '@app/components/load-error/load-error';
import { LibrariesService } from '@app/services/libraries.service';
import { CountPipe } from '@app/shared/count-pipe';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideFolderX, lucideSettings, lucideTags } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { GridToolbar } from './grid-toolbar';
import { ImageGrid } from './image-grid';
import { ImageList } from './image-list';
import { UnreadableFiles } from './unreadable-files';

@Component({
	selector: 'kura-library-page',
	imports: [
		CountPipe,
		RouterLink,
		RouterOutlet,
		NgIcon,
		EmptyState,
		LoadError,
		GridToolbar,
		ImageGrid,
		UnreadableFiles,
		HlmButtonImports,
		HlmSkeletonImports,
	],
	providers: [ImageList, provideIcons({ lucideFolderX, lucideSettings, lucideTags })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-h-0 flex-1 flex-col' },
	templateUrl: './library.page.html',
})
export class LibraryPage {
	readonly id = input.required<string>();

	private readonly service = inject(LibrariesService);

	protected readonly list = inject(ImageList);
	protected readonly libraries = this.service.libraries;
	protected readonly library = computed(() =>
		this.libraries.hasValue() ? this.libraries.value().find((library) => library.id === this.id()) : undefined,
	);

	constructor() {
		effect(() => this.service.openId.set(this.id()));
		inject(DestroyRef).onDestroy(() => this.service.openId.set(null));
	}
}
