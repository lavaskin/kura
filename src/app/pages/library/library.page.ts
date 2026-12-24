import { CdkVirtualScrollableElement } from '@angular/cdk/scrolling';
import { DecimalPipe, NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, viewChild } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { injectTidyDialog } from '@app/components/tidy-dialog/tidy-dialog';
import { CategoriesService } from '@app/services/categories.service';
import { SessionService } from '@app/services/session.service';
import { ADDABLE_ACCEPT } from '@app/shared/addable-files';
import { CountPipe } from '@app/shared/count-pipe';
import { injectOpenLibrary } from '@app/shared/open-library';
import { PhoneWidth } from '@app/shared/phone-width';
import { RemovalFocusImports } from '@app/shared/removal-focus';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowUp, lucideEllipsis, lucideFilePlus, lucideFileWarning, lucideFolderX, lucideSettings, lucideTags } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { injectAddFilesDialog } from './add-files-dialog';
import { DroppedFiles, FileDrop } from './file-drop';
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
		CdkVirtualScrollableElement,
		CountPipe,
		DecimalPipe,
		NgTemplateOutlet,
		RouterLink,
		RouterOutlet,
		NgIcon,
		LibraryFallback,
		FileDrop,
		GridToolbar,
		ImageGrid,
		SearchBox,
		SelectionPanel,
		RemovalFocusImports,
		HlmBadgeImports,
		HlmButtonImports,
		HlmDropdownMenuImports,
	],
	providers: [
		ImageList,
		SelectionSummary,
		GridEdits,
		provideIcons({ lucideArrowUp, lucideEllipsis, lucideFilePlus, lucideFileWarning, lucideFolderX, lucideSettings, lucideTags }),
	],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-h-0 flex-1 flex-col' },
	templateUrl: './library.page.html',
})
export class LibraryPage {
	readonly id = input.required<string>();

	protected readonly list = inject(ImageList);
	protected readonly library = injectOpenLibrary(this.id);
	protected readonly openTidy = injectTidyDialog();
	protected readonly accept = ADDABLE_ACCEPT;
	protected readonly thisPc = inject(SessionService).thisPc;
	protected readonly phone = inject(PhoneWidth).phone;
	protected readonly grid = viewChild(ImageGrid);
	protected readonly scrolledDown = computed(() => !!this.grid()?.scrolledDown());
	private readonly addFiles = injectAddFilesDialog();

	constructor() {
		const categories = inject(CategoriesService);
		effect(() => categories.of(this.id()));
	}

	protected picked(libraryId: string, picker: HTMLInputElement): void {
		const files = [...(picker.files ?? [])];
		picker.value = '';
		if (files.length > 0) this.addFiles({ libraryId, files, folders: 0 });
	}

	protected dropped(libraryId: string, dropped: DroppedFiles): void {
		this.addFiles({ libraryId, ...dropped });
	}
}
