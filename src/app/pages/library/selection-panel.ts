import { Dialog } from '@angular/cdk/dialog';
import { DecimalPipe, DOCUMENT } from '@angular/common';
import { afterRenderEffect, ChangeDetectionStrategy, Component, computed, ElementRef, inject, untracked, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { CategoryTagsImports } from '@app/components/category-tags/category-tags';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { KeyList } from '@app/components/key-list/key-list';
import { LoadError } from '@app/components/load-error/load-error';
import { LoadErrorLine } from '@app/components/load-error-line/load-error-line';
import { RatingPicker } from '@app/components/rating-picker/rating-picker';
import { LeftOutTag, TagField } from '@app/components/tag-field/tag-field';
import { CategoriesService } from '@app/services/categories.service';
import { CountPipe } from '@app/shared/count-pipe';
import { focusLost } from '@app/shared/focus-lost';
import { RemovalFocus } from '@app/shared/removal-focus';
import { tagGroups } from '@app/shared/tags';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
	lucideArchive,
	lucideCheckCheck,
	lucideInbox,
	lucideLayers,
	lucideListChecks,
	lucidePlus,
	lucideSquareDashedMousePointer,
	lucideTrash2,
	lucideUngroup,
	lucideX,
} from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { GridEdits } from './grid-edits';
import { GRID_KEYS } from './grid-keys';
import { ImageList } from './image-list';
import { MatchingImages } from './matching-images';
import { SelectionSummary } from './selection-summary';

const FOCUSABLE = 'button, a[href], input, [tabindex]:not([tabindex="-1"])';

@Component({
	selector: 'kura-selection-panel',
	imports: [
		CountPipe,
		DecimalPipe,
		NgIcon,
		CategoryTagsImports,
		EmptyState,
		KeyList,
		LoadError,
		LoadErrorLine,
		RatingPicker,
		TagField,
		HlmButtonImports,
		HlmLabelImports,
		HlmSkeletonImports,
		HlmTooltipImports,
	],
	providers: [
		provideIcons({
			lucideArchive,
			lucideCheckCheck,
			lucideInbox,
			lucideLayers,
			lucideListChecks,
			lucidePlus,
			lucideSquareDashedMousePointer,
			lucideTrash2,
			lucideUngroup,
			lucideX,
		}),
	],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-h-0 shrink-0' },
	templateUrl: './selection-panel.html',
})
export class SelectionPanel {
	protected readonly list = inject(ImageList);
	protected readonly edits = inject(GridEdits);
	protected readonly summary = inject(SelectionSummary);
	protected readonly matching = inject(MatchingImages);
	private readonly categories = inject(CategoriesService);
	private readonly dialogs = inject(Dialog);
	private readonly document = inject(DOCUMENT);
	private readonly panel = viewChild.required<ElementRef<HTMLElement>>('panel');
	private readonly removals = viewChild(RemovalFocus);
	private lost: { element: HTMLElement; index: number } | null = null;

	protected readonly keys = GRID_KEYS;
	protected readonly placeholders = [0, 1, 2];
	protected readonly libraryId = computed(() => this.list.libraryId() ?? '');
	protected readonly ratings = computed(() => this.list.library()?.ratings === true);
	protected readonly selected = this.summary.selected;
	protected readonly selectAll = this.summary.selectAllState;
	protected readonly total = computed(() => {
		const selectAll = this.selectAll();
		return 'total' in selectAll ? selectAll.total : 0;
	});
	protected readonly countError = computed(() => {
		const selectAll = this.selectAll();
		return selectAll.kind === 'failed' ? selectAll.error : null;
	});
	protected readonly groups = computed(() => {
		const categories = this.categories.of(this.libraryId());
		return tagGroups(this.selected()?.tags ?? [], (categoryId) => categories.label(categoryId));
	});
	protected readonly onThemAll = computed(() => {
		const selected = this.selected();
		if (selected === null || this.summary.stale()) return [];
		return selected.tags.filter((tag) => tag.count === selected.count);
	});
	protected readonly onThemAllAlready = (tag: LeftOutTag): string => `${tag.name} is on them all already.`;
	protected readonly canMakeSet = computed(() => {
		const selected = this.selected();
		return selected !== null && selected.count >= 2 && !(selected.inSet === selected.count && selected.sets === 1);
	});
	protected readonly canRemoveFromSet = computed(() => (this.selected()?.inSet ?? 0) > 0);

	constructor() {
		afterRenderEffect(() => {
			this.edits.acting();
			this.list.selectedCount();
			this.selected();
			this.selectAll();
			untracked(() => this.restoreFocus());
		});
		this.dialogs.afterAllClosed.pipe(takeUntilDestroyed()).subscribe(() => this.restoreFocus());
	}

	protected focusLeft(event: FocusEvent): void {
		const element = event.target;
		const toDialog = event.relatedTarget !== null && this.dialogs.openDialogs.length > 0;
		if (!(element instanceof HTMLElement) || (event.relatedTarget !== null && !toDialog) || this.removals()?.handles(element)) return;
		this.lost = { element, index: this.focusables().indexOf(element) };
		queueMicrotask(() => {
			if (this.lost?.element === element && element.isConnected && !element.matches(':disabled')) this.lost = null;
			this.restoreFocus();
		});
	}

	private restoreFocus(): void {
		const lost = this.lost;
		if (!lost || this.dialogs.openDialogs.length > 0) return;
		if (!focusLost(this.document)) {
			this.lost = null;
			return;
		}
		if (lost.element.isConnected) {
			if (lost.element.matches(':disabled')) return;
			lost.element.focus();
		} else {
			const now = this.focusables();
			now[Math.min(Math.max(lost.index - 1, 0), now.length - 1)]?.focus();
		}
		this.lost = null;
	}

	private focusables(): HTMLElement[] {
		return [...this.panel().nativeElement.querySelectorAll<HTMLElement>(FOCUSABLE)].filter((element) => !element.matches(':disabled'));
	}
}
