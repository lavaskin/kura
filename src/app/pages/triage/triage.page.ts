import { A11yModule } from '@angular/cdk/a11y';
import { DecimalPipe } from '@angular/common';
import {
	afterNextRender,
	ChangeDetectionStrategy,
	Component,
	computed,
	effect,
	ElementRef,
	inject,
	input,
	signal,
	untracked,
	viewChild,
} from '@angular/core';
import { ImageStage } from '@app/components/image-stage/image-stage';
import { KeyList } from '@app/components/key-list/key-list';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { LoadError } from '@app/components/load-error/load-error';
import { QueueEnd } from '@app/components/queue-end/queue-end';
import { TagEditor } from '@app/components/tag-editor/tag-editor';
import { TagKeysBar } from '@app/components/tag-keys-bar/tag-keys-bar';
import { Rating } from '@app/models/library-image';
import { ImageTag, Tag } from '@app/models/tag';
import { CategoriesService } from '@app/services/categories.service';
import { PresetsService } from '@app/services/presets.service';
import { injectBackToGrid } from '@app/shared/back-to-grid';
import { injectBrowseQuery } from '@app/shared/browse-query';
import { injectImageQueue, queueQuery, queueWords } from '@app/shared/image-queue';
import { keysWith } from '@app/shared/keys';
import { injectOpenLibrary } from '@app/shared/open-library';
import { injectFocusAfterClick, onShortcut } from '@app/shared/shortcuts';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArchive, lucideArrowLeft, lucideTrash2 } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { injectPresetsDialog } from './presets-dialog';
import { TRIAGE_KEYS, triageAction } from './triage-keys';

const RECENT_TAGS = 10;

@Component({
	selector: 'kura-triage-page',
	imports: [
		A11yModule,
		DecimalPipe,
		NgIcon,
		ImageStage,
		KeyList,
		LibraryFallback,
		LoadError,
		QueueEnd,
		TagEditor,
		TagKeysBar,
		HlmBadgeImports,
		HlmButtonImports,
		HlmSkeletonImports,
	],
	providers: [provideIcons({ lucideArchive, lucideArrowLeft, lucideTrash2 })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: {
		class: 'fixed inset-0 z-40 flex flex-col bg-background outline-none',
		role: 'dialog',
		'aria-modal': 'true',
		'aria-labelledby': 'triage-title',
		tabindex: '-1',
		'(click)': 'clicked($event)',
	},
	templateUrl: './triage.page.html',
})
export class TriagePage {
	readonly id = input.required<string>();

	protected readonly library = injectOpenLibrary(this.id);
	private readonly presetsService = inject(PresetsService);
	private readonly categoriesService = inject(CategoriesService);
	private readonly editPresets = injectPresetsDialog();
	private readonly tagEditor = viewChild(TagEditor);
	private readonly stage = viewChild(ImageStage);

	protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
	protected readonly clicked = injectFocusAfterClick(this.host);
	protected readonly categories = computed(() => this.categoriesService.of(this.id()));
	protected readonly presets = computed(() => this.presetsService.of(this.id()));
	protected readonly ratings = computed(() => this.library()?.ratings === true);
	protected readonly keys = computed(() => keysWith(TRIAGE_KEYS, this.ratings()));
	protected readonly query = injectBrowseQuery(this.library, queueQuery);
	protected readonly words = computed(() => queueWords(this.query()));
	protected readonly queue = injectImageQueue(this.id, this.library, this.query);
	protected readonly edits = this.queue.edits;
	protected readonly close = injectBackToGrid(this.id);
	protected readonly recent = signal<Tag[]>([]);

	constructor() {
		afterNextRender(() => this.host.focus());
		effect(() => {
			const id = this.id();
			untracked(() => this.presetsService.fresh(id));
		});
		onShortcut((event) => this.shortcut(event));
	}

	protected archive(): Promise<void> {
		return this.queue.finish(() => this.edits.archive());
	}

	protected delete(): Promise<void> {
		return this.queue.finish(() => this.edits.delete());
	}

	protected async addTag(tag: string | number, remember = false): Promise<void> {
		if (!this.queue.ready()) return;
		const added = await this.edits.tag(tag);
		if (remember && added) this.remember(added);
	}

	protected async removeTag(tag: ImageTag): Promise<void> {
		if (this.queue.ready()) await this.edits.untag(tag);
	}

	protected async removeLastTag(): Promise<void> {
		if (this.queue.ready()) await this.edits.untagLast();
	}

	protected async rate(rating: Rating, toggles = false): Promise<void> {
		if (this.queue.ready()) await this.edits.rate(rating, toggles);
	}

	protected async togglePreset(key: number): Promise<void> {
		const preset = this.presets().byKey().get(key);
		if (preset && this.queue.ready()) await this.edits.toggle(preset.tag.id);
	}

	protected async copyPrevious(): Promise<void> {
		const from = this.queue.shownBefore;
		if (from && this.queue.ready()) await this.edits.copy(from, this.ratings());
	}

	protected showPresets(): void {
		this.editPresets(this.id(), this.host);
	}

	protected focusTagField(): void {
		this.tagEditor()?.focus();
	}

	private remember(tag: Tag): void {
		const { id, name, categoryId, count } = tag;
		this.recent.update((recent) => [{ id, name, categoryId, count }, ...recent.filter((had) => had.id !== id)].slice(0, RECENT_TAGS));
	}

	private shortcut(event: KeyboardEvent): boolean {
		const action = triageAction(event);
		switch (action?.kind) {
			case 'archive':
				void this.archive();
				return true;
			case 'next':
				void this.queue.step(this.queue.details()?.next);
				return true;
			case 'previous':
				void this.queue.stepBack();
				return true;
			case 'delete':
				void this.delete();
				return true;
			case 'tag':
				this.focusTagField();
				return true;
			case 'copy':
				void this.copyPrevious();
				return true;
			case 'undo':
				void this.queue.undo();
				return true;
			case 'zoom':
				this.stage()?.zoom(action.zoom);
				return true;
			case 'close':
				this.close();
				return true;
			case 'preset':
				void this.togglePreset(action.key);
				return true;
			case 'rate':
				if (this.ratings()) void this.rate(action.rating, true);
				return true;
			default:
				return false;
		}
	}
}
