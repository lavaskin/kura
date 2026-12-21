import { DecimalPipe, DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, effect, ElementRef, inject, input, viewChild } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { injectTidyDialog } from '@app/pages/library-settings/tidy-dialog';
import { CategoriesService } from '@app/services/categories.service';
import { CountPipe } from '@app/shared/count-pipe';
import { injectOpenLibrary } from '@app/shared/open-library';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCopy, lucideFileWarning, lucideFolderX, lucideSettings, lucideTags } from '@ng-icons/lucide';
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
	providers: [ImageList, SelectionSummary, GridEdits, provideIcons({ lucideCopy, lucideFileWarning, lucideFolderX, lucideSettings, lucideTags })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-h-0 flex-1 flex-col' },
	templateUrl: './library.page.html',
})
export class LibraryPage {
	readonly id = input.required<string>();

	protected readonly list = inject(ImageList);
	protected readonly library = injectOpenLibrary(this.id);
	protected readonly openTidy = injectTidyDialog();
	private readonly document = inject(DOCUMENT);
	private readonly tagsLink = viewChild<ElementRef<HTMLElement>>('tagsLink');

	constructor() {
		const categories = inject(CategoriesService);
		effect(() => categories.of(this.id()));
	}

	protected unmovedLeft(event: FocusEvent): void {
		const button = event.target;
		if (event.relatedTarget !== null || !(button instanceof HTMLElement)) return;
		queueMicrotask(() => {
			if (!button.isConnected && this.document.activeElement === this.document.body) this.tagsLink()?.nativeElement.focus();
		});
	}
}
