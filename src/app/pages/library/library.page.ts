import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, inject, input } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { injectTidyDialog } from '@app/pages/library-settings/tidy-dialog';
import { CategoriesService } from '@app/services/categories.service';
import { CountPipe } from '@app/shared/count-pipe';
import { injectOpenLibrary } from '@app/shared/open-library';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideFileWarning, lucideFolderX, lucideSettings, lucideTags } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { GridEdits } from './grid-edits';
import { GridToolbar } from './grid-toolbar';
import { ImageGrid } from './image-grid';
import { ImageList } from './image-list';
import { SearchBox } from './search-box';
import { SelectionPanel } from './selection-panel';
import { SelectionSummary } from './selection-summary';

@Component({
	selector: 'kura-library-page',
	imports: [
		CountPipe,
		DecimalPipe,
		RouterLink,
		RouterOutlet,
		NgIcon,
		LibraryFallback,
		GridToolbar,
		ImageGrid,
		SearchBox,
		SelectionPanel,
		HlmBadgeImports,
		HlmButtonImports,
	],
	providers: [ImageList, SelectionSummary, GridEdits, provideIcons({ lucideFileWarning, lucideFolderX, lucideSettings, lucideTags })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-h-0 flex-1 flex-col' },
	templateUrl: './library.page.html',
})
export class LibraryPage {
	readonly id = input.required<string>();

	protected readonly list = inject(ImageList);
	protected readonly library = injectOpenLibrary(this.id);
	protected readonly tidy = injectTidyDialog();

	constructor() {
		const categories = inject(CategoriesService);
		effect(() => categories.of(this.id()));
	}
}
