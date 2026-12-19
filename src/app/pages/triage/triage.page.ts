import { A11yModule } from '@angular/cdk/a11y';
import { DecimalPipe, Location } from '@angular/common';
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
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { LoadError } from '@app/components/load-error/load-error';
import { ImageDetails, LibraryImage, Rating } from '@app/models/library-image';
import { Preset } from '@app/models/preset';
import { ImageTag, Tag } from '@app/models/tag';
import { Copied, EditResult, ImageEdits } from '@app/pages/image/image-edits';
import { TagEditor } from '@app/pages/image/tag-editor';
import { ViewerState } from '@app/pages/image/viewer-state';
import { CategoriesService } from '@app/services/categories.service';
import { ImagesService } from '@app/services/images.service';
import { PresetsService } from '@app/services/presets.service';
import { browseQueryFrom, browseQueryKey } from '@app/shared/browse-query';
import { CountPipe } from '@app/shared/count-pipe';
import { injectOpenLibrary } from '@app/shared/open-library';
import { SafeMode } from '@app/shared/safe-mode';
import { onShortcut } from '@app/shared/shortcuts';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
	lucideArchive,
	lucideArrowLeft,
	lucideCheck,
	lucideChevronLeft,
	lucideChevronRight,
	lucideCircleCheck,
	lucideInbox,
	lucideKeyboard,
	lucidePencil,
	lucideTrash2,
} from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { injectPresetsDialog } from './presets-dialog';
import { triageAction } from './triage-keys';
import { injectTriageKeys } from './triage-keys-dialog';

const TRIAGE_SEARCH = 'inbox order:added_asc';

const RECENT_TAGS = 10;

interface Ended {
	left: boolean;
}

@Component({
	selector: 'kura-triage-page',
	imports: [
		A11yModule,
		CountPipe,
		DecimalPipe,
		NgIcon,
		EmptyState,
		LibraryFallback,
		LoadError,
		TagEditor,
		HlmButtonImports,
		HlmSkeletonImports,
		HlmTooltipImports,
	],
	providers: [
		ImageEdits,
		provideIcons({
			lucideArchive,
			lucideArrowLeft,
			lucideCheck,
			lucideChevronLeft,
			lucideChevronRight,
			lucideCircleCheck,
			lucideInbox,
			lucideKeyboard,
			lucidePencil,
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
	},
	templateUrl: './triage.page.html',
})
export class TriagePage {
	readonly id = input.required<string>();

	protected readonly library = injectOpenLibrary(this.id);
	private readonly service = inject(ImagesService);
	private readonly presetsService = inject(PresetsService);
	private readonly categoriesService = inject(CategoriesService);
	private readonly safeMode = inject(SafeMode);
	private readonly router = inject(Router);
	private readonly location = inject(Location);
	private readonly queryParams = toSignal(inject(ActivatedRoute).queryParamMap, { requireSync: true });
	private readonly editPresets = injectPresetsDialog();
	private readonly keys = injectTriageKeys();
	private readonly tagEditor = viewChild(TagEditor);

	protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
	protected readonly edits = inject(ImageEdits);
	protected readonly categories = computed(() => this.categoriesService.of(this.id()));
	protected readonly ready = computed(() => this.library() !== undefined);
	protected readonly ratings = computed(() => this.library()?.ratings === true);
	protected readonly query = computed(
		() => {
			const query = browseQueryFrom(this.queryParams(), this.safeMode.appliesTo(this.library()));
			return query.search === '' ? { ...query, search: TRIAGE_SEARCH } : query;
		},
		{ equal: (a, b) => browseQueryKey(a) === browseQueryKey(b) },
	);

	protected readonly details = signal<ImageDetails | null>(null);
	protected readonly error = signal<unknown>(null);
	protected readonly ended = signal<Ended | null>(null);
	protected readonly moving = signal(false);
	protected readonly done = signal(0);
	protected readonly recent = signal<Tag[]>([]);
	protected readonly presets = signal<Preset[]>([]);
	protected readonly presetsLoaded = signal(false);
	protected readonly presetsError = signal<unknown>(null);
	protected readonly image = computed(() => this.details()?.image ?? null);
	protected readonly left = computed(() => {
		const details = this.details();
		return details ? (details.remaining ?? 0) + 1 : 0;
	});
	protected readonly given = computed(
		() => new Set((this.details()?.tags ?? []).filter((tag) => tag.source !== null).map((tag) => tag.id)),
	);

	private generation = 0;
	private previous: Copied | null = null;
	private lastShown: number | null = null;
	private lastLoad: () => Promise<ImageDetails | Ended> = () => Promise.resolve({ left: false });

	constructor() {
		afterNextRender(() => this.host.focus());
		effect(() => {
			const ready = this.ready();
			this.query();
			if (ready) untracked(() => void this.start());
		});
		effect(() => {
			const id = this.id();
			untracked(() => void this.loadPresets(id));
		});
		onShortcut((event) => this.shortcut(event));
	}

	protected original(image: LibraryImage): string {
		return this.service.original(this.id(), image.sha256);
	}

	protected close(): void {
		if ((this.location.getState() as ViewerState | null)?.closeGoesBack) {
			this.location.back();
		} else {
			void this.router.navigate(['/libraries', this.id()], { queryParamsHandling: 'preserve' });
		}
	}

	protected start(): Promise<void> {
		return this.go(async () => {
			const first = (await this.service.page(this.id(), this.query(), { limit: 1 })).images[0];
			return first ? this.service.details(this.id(), first.id, this.query(), true) : { left: false };
		});
	}

	protected reload(): Promise<void> {
		return this.go(this.lastLoad);
	}

	protected async step(to: LibraryImage | null | undefined): Promise<void> {
		if (!to || this.moving()) return;
		this.moving.set(true);
		await this.show(to.id);
		this.moving.set(false);
	}

	protected async archive(): Promise<void> {
		const details = this.details();
		if (!details || this.moving()) return;
		this.moving.set(true);
		const result = await this.edits.archive(this.id(), details.image.id, () => this.details()?.image.archived ?? details.image.archived);
		if (result) {
			this.done.update((done) => done + 1);
			await this.moveOn(details);
		}
		this.moving.set(false);
	}

	protected async delete(): Promise<void> {
		const details = this.details();
		if (!details || this.moving()) return;
		this.moving.set(true);
		const result = await this.edits.delete(this.id(), details.image.id);
		if (result) {
			this.done.update((done) => done + 1);
			await this.moveOn(details);
		}
		this.moving.set(false);
	}

	protected async undo(): Promise<void> {
		const result = await this.edits.undo(this.id());
		if (!result) return;
		if (result.archived !== undefined || result.restored) this.done.update((done) => Math.max(0, done - 1));
		if (result.imageId === this.details()?.image.id) {
			this.apply(result);
		} else {
			await this.show(result.imageId);
		}
	}

	protected async addTag(tag: string | number, remember = false): Promise<void> {
		const image = this.image();
		if (!image || this.moving()) return;
		const result = await this.edits.tag(this.id(), image.id, tag, () => this.tagsOf(image.id));
		this.apply(result);
		const added = result?.tags?.find((had) => had.id === result.tagId);
		if (remember && added) this.remember(added);
	}

	protected async removeTag(tag: ImageTag): Promise<void> {
		const image = this.image();
		if (!image || this.moving()) return;
		this.apply(await this.edits.untag(this.id(), image.id, tag));
	}

	protected async removeLastTag(): Promise<void> {
		const image = this.image();
		const last = image ? this.edits.lastAdded(image.id, this.tagsOf(image.id)) : undefined;
		if (last) await this.removeTag(last);
	}

	protected async rate(rating: Rating): Promise<void> {
		const image = this.image();
		if (!image || this.moving()) return;
		this.apply(await this.edits.rate(this.id(), image.id, rating, () => this.copiedOf(image.id)?.rating ?? image.rating));
	}

	protected async togglePreset(key: number): Promise<void> {
		const preset = this.presets().find((candidate) => candidate.key === key);
		if (!preset) return;
		const given = this.details()?.tags.find((tag) => tag.id === preset.tag.id && tag.source !== null);
		await (given ? this.removeTag(given) : this.addTag(preset.tag.id));
	}

	protected async copyPrevious(): Promise<void> {
		const image = this.image();
		const from = this.previous;
		if (!image || !from || this.moving()) return;
		const result = await this.edits.copy(this.id(), image.id, from, this.ratings(), () => this.copiedOf(image.id) ?? from);
		if (result) {
			this.apply(result);
		} else {
			await this.show(image.id);
		}
	}

	protected showPresets(): void {
		this.editPresets(this.id(), this.presets);
	}

	protected showKeys(): void {
		this.keys();
	}

	protected async loadPresets(libraryId: string): Promise<void> {
		this.presetsError.set(null);
		try {
			this.presets.set(await this.presetsService.list(libraryId));
			this.presetsLoaded.set(true);
		} catch (error) {
			this.presetsError.set(error);
		}
	}

	protected focusTagField(): void {
		this.tagEditor()?.focus();
	}

	private async moveOn(from: ImageDetails): Promise<void> {
		if (from.next) {
			await this.show(from.next.id);
			return;
		}
		await this.go(async () => {
			const first = (await this.service.page(this.id(), this.query(), { limit: 1 })).images[0];
			return { left: first !== undefined };
		});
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
			if (leaving && ('left' in loaded || leaving.image.id !== loaded.image.id)) this.leave(leaving);
			if ('left' in loaded) {
				this.details.set(null);
				this.ended.set(loaded);
				return;
			}
			this.ended.set(null);
			this.details.set(loaded);
			for (const neighbour of [loaded.next, loaded.previous]) {
				if (neighbour && neighbour.mediaType !== 'video') new Image().src = this.original(neighbour);
			}
		} catch (error) {
			if (generation !== this.generation) return;
			if (leaving) this.leave(leaving);
			this.details.set(null);
			this.error.set(error);
		}
	}

	private leave(image: ImageDetails): void {
		this.previous = { tags: image.tags, rating: image.image.rating };
		this.lastShown = image.image.id;
	}

	private apply(result: EditResult | undefined): void {
		const details = this.details();
		if (!result || details?.image.id !== result.imageId) return;
		this.details.set({
			...details,
			tags: result.tags ?? details.tags,
			image: {
				...details.image,
				rating: result.rating ?? details.image.rating,
				archived: result.archived ?? details.image.archived,
			},
		});
	}

	private remember(tag: Tag): void {
		const { id, name, categoryId, count } = tag;
		this.recent.update((recent) => [{ id, name, categoryId, count }, ...recent.filter((had) => had.id !== id)].slice(0, RECENT_TAGS));
	}

	private tagsOf(imageId: number): readonly ImageTag[] {
		const details = this.details();
		return details?.image.id === imageId ? details.tags : [];
	}

	private copiedOf(imageId: number): Copied | undefined {
		const details = this.details();
		return details?.image.id === imageId ? { tags: details.tags, rating: details.image.rating } : undefined;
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
			case 'keys':
				this.showKeys();
				return true;
			case 'close':
				this.close();
				return true;
			case 'preset':
				void this.togglePreset(action.key);
				return true;
			case 'rate':
				if (this.ratings()) void this.rate(action.rating);
				return true;
			default:
				return false;
		}
	}

	private async stepBack(): Promise<void> {
		const details = this.details();
		if (details) {
			await this.step(details.previous);
		} else if (this.ended() && this.lastShown !== null && !this.moving()) {
			this.moving.set(true);
			await this.show(this.lastShown);
			this.moving.set(false);
		}
	}
}
