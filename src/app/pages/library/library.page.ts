import { ChangeDetectionStrategy, Component, effect, inject, input } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { CategoriesService } from '@app/services/categories.service';
import { CountPipe } from '@app/shared/count-pipe';
import { injectOpenLibrary } from '@app/shared/open-library';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideSettings, lucideTags } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { GridToolbar } from './grid-toolbar';
import { ImageGrid } from './image-grid';
import { ImageList } from './image-list';
import { UnreadableFiles } from './unreadable-files';

@Component({
	selector: 'kura-library-page',
	imports: [CountPipe, RouterLink, RouterOutlet, NgIcon, LibraryFallback, GridToolbar, ImageGrid, UnreadableFiles, HlmButtonImports],
	providers: [ImageList, provideIcons({ lucideSettings, lucideTags })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-h-0 flex-1 flex-col' },
	templateUrl: './library.page.html',
})
export class LibraryPage {
	readonly id = input.required<string>();

	protected readonly list = inject(ImageList);
	protected readonly library = injectOpenLibrary(this.id);

	constructor() {
		const categories = inject(CategoriesService);
		effect(() => categories.of(this.id()));
	}
}
