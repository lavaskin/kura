import { A11yModule } from '@angular/cdk/a11y';
import { Dialog } from '@angular/cdk/dialog';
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
import { EmptyState } from '@app/components/empty-state/empty-state';
import { ImageStage } from '@app/components/image-stage/image-stage';
import { KeyList } from '@app/components/key-list/key-list';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { LoadError } from '@app/components/load-error/load-error';
import { TagEditor } from '@app/components/tag-editor/tag-editor';
import { ImageDetails, LibraryImage, Rating } from '@app/models/library-image';
import { ImageTag, Tag } from '@app/models/tag';
import { CategoriesService } from '@app/services/categories.service';
import { ImagesService } from '@app/services/images.service';
import { PresetsService } from '@app/services/presets.service';
import { injectBackToGrid } from '@app/shared/back-to-grid';
import { injectBrowseQuery } from '@app/shared/browse-query';
import { CountPipe } from '@app/shared/count-pipe';
import { injectImageEdits } from '@app/shared/image-edits';
import { keysWith } from '@app/shared/keys';
import { injectOpenLibrary } from '@app/shared/open-library';
import { onShortcut } from '@app/shared/shortcuts';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
	lucideArchive,
	lucideArrowLeft,
	lucideCircleCheck,
	lucideInbox,
	lucideTrash2,
} from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { PresetsBar } from './presets-bar';
import { injectPresetsDialog } from './presets-dialog';
import { TRIAGE_KEYS, triageAction } from './triage-keys';
import { queueWords, triageQuery } from './triage-queue';

const RECENT_TAGS = 10;

interface Ended {
	stillMatching: boolean;
}

@Component({
	selector: 'kura-triage-page',
	imports: [
		A11yModule,
		CountPipe,
		DecimalPipe,
		NgIcon,
		EmptyState,
		ImageStage,
		KeyList,
		LibraryFallback,
		LoadError,
		PresetsBar,
		TagEditor,
		HlmBadgeImports,
		HlmButtonImports,
		HlmSkeletonImports,
	],
	providers: [
		provideIcons({
			lucideArchive,
			lucideArrowLeft,
			lucideCircleCheck,
			lucideInbox,
			lucideTrash2,
		}),
	],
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
	private readonly service = inject(ImagesService);
	private readonly presetsService = inject(PresetsService);
	private readonly categoriesService = inject(CategoriesService);
	private readonly editPresets = injectPresetsDialog();
	private readonly dialogs = inject(Dialog);
	private readonly tagEditor = viewChild(TagEditor);
	private readonly stage = viewChild(ImageStage);

	protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
	protected readonly categories = computed(() => this.categoriesService.of(this.id()));
	protected readonly presets = computed(() => this.presetsService.of(this.id()));
	private readonly listed = computed(() => this.library() !== undefined);
	private readonly unavailable = computed(() => this.library()?.state === 'unavailable');
	protected readonly ratings = computed(() => this.library()?.ratings === true);
	protected readonly keys = computed(() => keysWith(TRIAGE_KEYS, this.ratings()));
	protected readonly query = injectBrowseQuery(this.library, triageQuery);
	protected readonly queue = computed(() => queueWords(this.query()));

	protected readonly details = signal<ImageDetails | null>(null);
	protected readonly edits = injectImageEdits(this.id, this.details);
	protected readonly close = injectBackToGrid(this.id);
	protected readonly error = signal<unknown>(null);
	protected readonly ended = signal<Ended | null>(null);
	private readonly moves = signal(0);
	protected readonly moving = computed(() => this.moves() > 0);
	private readonly finished = signal<ReadonlyMap<number, number>>(new Map());
	protected readonly done = computed(() => this.finished().size);
	protected readonly recent = signal<Tag[]>([]);
	protected readonly image = computed(() => this.details()?.image ?? null);
	protected readonly left = computed(() => this.details()?.remaining ?? 0);
	protected readonly given = computed(
		() => new Set((this.details()?.tags ?? []).filter((tag) => tag.source !== null).map((tag) => tag.id)),
	);

	private generation = 0;
	private lastLeft: ImageDetails | null = null;
	private lastLoad: () => Promise<ImageDetails | Ended> = () => Promise.resolve({ stillMatching: false });

	constructor() {
		afterNextRender(() => this.host.focus());
		effect(() => {
			const listed = this.listed();
			this.query();
			if (listed) untracked(() => void this.start());
		});
		effect(() => {
			const unavailable = this.unavailable();
			untracked(() => {
				if (!unavailable && this.error() !== null) void this.reload();
			});
		});
		effect(() => {
			const id = this.id();
			untracked(() => this.presetsService.fresh(id));
		});
		onShortcut((event) => this.shortcut(event));
	}

	protected start(): Promise<void> {
		return this.go(async () => {
			const first = await this.first();
			return first ? this.service.details(this.id(), first.id, this.query(), true) : { stillMatching: false };
		});
	}

	protected reload(): Promise<void> {
		return this.go(this.lastLoad);
	}

	protected async step(to: LibraryImage | null | undefined): Promise<void> {
		if (!to || this.moving()) return;
		await this.move(async () => {
			await this.edits.settled();
			await this.show(to.id);
		});
	}

	protected archive(): Promise<void> {
		return this.finish(() => this.edits.archive());
	}

	protected delete(): Promise<void> {
		return this.finish(() => this.edits.delete());
	}

	protected async undo(): Promise<void> {
		await this.move(async () => {
			const undone = await this.edits.undo();
			if (!undone) return;
			if (undone.kind === 'archived' || undone.kind === 'deleted') this.count(undone.imageId, -1);
			if (this.moves() > 1 || undone.imageId !== this.image()?.id) await this.show(undone.imageId);
			if (undone.warning) this.edits.error.set(undone.warning);
		});
	}

	protected async addTag(tag: string | number, remember = false): Promise<void> {
		if (!this.image() || this.moving()) return;
		const added = await this.edits.tag(tag);
		if (remember && added) this.remember(added);
	}

	protected async removeTag(tag: ImageTag): Promise<void> {
		if (!this.image() || this.moving()) return;
		await this.edits.untag(tag);
	}

	protected async removeLastTag(): Promise<void> {
		if (!this.image() || this.moving()) return;
		await this.edits.untagLast();
	}

	protected async rate(rating: Rating, toggles = false): Promise<void> {
		if (!this.image() || this.moving()) return;
		await this.edits.rate(rating, toggles);
	}

	protected async togglePreset(key: number): Promise<void> {
		const preset = this.presets().byKey().get(key);
		if (!preset || !this.image() || this.moving()) return;
		await this.edits.toggle(preset.tag.id);
	}

	protected async copyPrevious(): Promise<void> {
		const from = this.lastLeft;
		if (!this.image() || !from || this.moving()) return;
		await this.edits.copy(from, this.ratings());
	}

	protected showPresets(): void {
		this.editPresets(this.id(), this.host);
	}

	protected focusTagField(): void {
		this.tagEditor()?.focus();
	}

	protected clicked(event: MouseEvent): void {
		const button = event.target instanceof Element && event.target.closest('button') !== null;
		if (button && event.detail > 0 && this.dialogs.openDialogs.length === 0) this.host.focus();
	}

	private async move(task: () => Promise<void>): Promise<void> {
		this.moves.update((moves) => moves + 1);
		try {
			await task();
		} finally {
			this.moves.update((moves) => moves - 1);
		}
	}

	private async finish(done: () => Promise<boolean>): Promise<void> {
		const details = this.details();
		if (!details || this.moving()) return;
		await this.move(async () => {
			if (!(await done())) return;
			this.count(details.image.id, 1);
			await this.moveOn(details);
		});
	}

	private async moveOn(from: ImageDetails): Promise<void> {
		if (from.next) {
			await this.show(from.next.id);
			return;
		}
		await this.go(async () => ({ stillMatching: (await this.first()) !== undefined }));
	}

	private async first(): Promise<LibraryImage | undefined> {
		return (await this.service.page(this.id(), this.query(), { limit: 1 })).images[0];
	}

	private show(imageId: number): Promise<void> {
		return this.go(() => this.service.details(this.id(), imageId, this.query(), true));
	}

	private async go(load: () => Promise<ImageDetails | Ended>): Promise<void> {
		const generation = ++this.generation;
		const leaving = this.details();
		this.lastLoad = load;
		this.error.set(null);
		this.edits.error.set(null);
		try {
			const loaded = await load();
			if (generation !== this.generation) return;
			if (leaving && ('stillMatching' in loaded || leaving.image.id !== loaded.image.id)) this.lastLeft = leaving;
			if ('stillMatching' in loaded) {
				this.details.set(null);
				this.ended.set(loaded);
				return;
			}
			this.ended.set(null);
			this.details.set(loaded);
		} catch (error) {
			if (generation !== this.generation) return;
			if (leaving) this.lastLeft = leaving;
			this.details.set(null);
			this.error.set(error);
		}
	}

	private count(imageId: number, by: 1 | -1): void {
		this.finished.update((finished) => {
			const times = (finished.get(imageId) ?? 0) + by;
			const next = new Map(finished);
			if (times > 0) {
				next.set(imageId, times);
			} else {
				next.delete(imageId);
			}
			return next;
		});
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
				void this.step(this.details()?.next);
				return true;
			case 'previous':
				void this.stepBack();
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
				void this.undo();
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

	private async stepBack(): Promise<void> {
		const details = this.details();
		const lastLeft = this.lastLeft;
		if (details) {
			await this.step(details.previous);
		} else if (this.ended() && lastLeft && !this.moving()) {
			await this.move(() => this.show(lastLeft.image.id));
		}
	}
}
