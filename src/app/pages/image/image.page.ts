import { A11yModule } from '@angular/cdk/a11y';
import { Location } from '@angular/common';
import {
	afterNextRender,
	ChangeDetectionStrategy,
	Component,
	computed,
	effect,
	ElementRef,
	inject,
	Injector,
	input,
	numberAttribute,
	signal,
	untracked,
	viewChild,
} from '@angular/core';
import { Router } from '@angular/router';
import { injectDeleteImages } from '@app/components/delete-images-dialog/delete-images-dialog';
import { LoadError } from '@app/components/load-error/load-error';
import { ImageDetails, ImageFile, LibraryImage, Rating } from '@app/models/library-image';
import { ImageTag } from '@app/models/tag';
import { ImageList } from '@app/pages/library/image-list';
import { ImagesService } from '@app/services/images.service';
import { LibrariesService } from '@app/services/libraries.service';
import { apiErrorMessage } from '@app/shared/api';
import { BrowseQuery, browseQueryKey } from '@app/shared/browse-query';
import { onShortcut } from '@app/shared/shortcuts';
import { ratingKey } from '@app/shared/keys';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
	lucideArchive,
	lucideArrowLeft,
	lucideFolderOpen,
	lucideInbox,
	lucideInfo,
	lucideTrash2,
} from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { EditResult, ImageEdits } from './image-edits';
import { ImageInfo } from './image-info';
import { ImageStage } from './image-stage';
import { TagEditor } from './tag-editor';
import { ViewerState } from './viewer-state';

const INFO_KEY = 'kura.viewerInfo';

@Component({
	selector: 'kura-image-page',
	imports: [A11yModule, NgIcon, LoadError, ImageInfo, ImageStage, TagEditor, HlmButtonImports, HlmSkeletonImports],
	providers: [
		ImageEdits,
		provideIcons({
			lucideArchive,
			lucideArrowLeft,
			lucideFolderOpen,
			lucideInbox,
			lucideInfo,
			lucideTrash2,
		}),
	],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: {
		class: 'fixed inset-0 z-40 flex flex-col bg-background outline-none',
		role: 'dialog',
		'aria-modal': 'true',
		'aria-labelledby': 'viewer-title',
		tabindex: '-1',
	},
	templateUrl: './image.page.html',
})
export class ImagePage {
	readonly id = input.required<string>();
	readonly imageId = input.required<number, unknown>({ transform: numberAttribute });

	private readonly service = inject(ImagesService);
	private readonly library = inject(LibrariesService).open;
	private readonly list = inject(ImageList);
	private readonly router = inject(Router);
	private readonly location = inject(Location);
	private readonly deleteImages = injectDeleteImages();
	protected readonly query = this.list.query;
	private readonly tagEditor = viewChild(TagEditor);
	private readonly stage = viewChild.required(ImageStage);

	protected readonly edits = inject(ImageEdits);
	protected readonly details = signal<ImageDetails | null>(null);
	protected readonly error = signal<unknown>(null);
	protected readonly actionError = signal<string | null>(null);
	protected readonly acting = signal(false);
	protected readonly showInfo = signal(localStorage.getItem(INFO_KEY) !== 'hidden');
	protected readonly image = computed(() => this.details()?.image ?? null);
	protected readonly firstFile = computed(() => this.details()?.files.find((file) => !file.missing) ?? null);
	protected readonly ratings = computed(() => this.library()?.ratings === true);

	private readonly injector = inject(Injector);
	private generation = 0;

	protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

	constructor() {
		afterNextRender(() => this.host.focus());
		effect(() => {
			const id = this.id();
			const imageId = this.imageId();
			const query = this.query();
			untracked(() => void this.load(id, imageId, query));
		});
		effect(() => localStorage.setItem(INFO_KEY, this.showInfo() ? 'shown' : 'hidden'));
		onShortcut((event) => {
			if ((event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey && event.key.toLowerCase() === 'z') {
				void this.undo();
				return true;
			}
			if (event.ctrlKey || event.metaKey || event.altKey) return false;
			const rating = ratingKey(event);
			if (rating) {
				if (this.ratings()) void this.rate(rating, true);
				return true;
			}
			return this.shortcut(event.key);
		});
	}

	protected reload(): void {
		void this.load(this.id(), this.imageId(), this.query());
	}

	protected close(): void {
		if ((this.location.getState() as ViewerState | null)?.closeGoesBack) {
			this.location.back();
		} else {
			void this.router.navigate(['/libraries', this.id()], { queryParamsHandling: 'preserve' });
		}
	}

	protected step(to: LibraryImage | null | undefined): void {
		if (to) this.goTo(to.id);
	}

	private goTo(imageId: number): void {
		void this.router.navigate(['/libraries', this.id(), 'images', imageId], {
			queryParamsHandling: 'preserve',
			replaceUrl: true,
			state: { closeGoesBack: (this.location.getState() as ViewerState | null)?.closeGoesBack ?? false },
		});
	}

	protected async toggleArchived(): Promise<void> {
		const image = this.image();
		if (!image || this.acting()) return;
		const archived = !image.archived;
		this.acting.set(true);
		this.actionError.set(null);
		try {
			await this.list.archive([image.id], archived);
			this.details.update((details) =>
				details?.image.id === image.id ? { ...details, image: { ...details.image, archived } } : details,
			);
		} catch (error) {
			this.actionError.set(apiErrorMessage(error));
		} finally {
			this.acting.set(false);
		}
	}

	protected async delete(): Promise<void> {
		const details = this.details();
		if (!details) return;
		this.actionError.set(null);
		const result = await this.deleteImages(this.id(), [details.image]);
		if (result === undefined) return;
		if ('error' in result) {
			this.actionError.set(result.error);
			void this.list.reload();
			this.reload();
			return;
		}
		this.list.removed([details.image.id]);
		const to = details.next ?? details.previous;
		if (to) {
			this.step(to);
		} else {
			this.close();
		}
	}

	protected async addTag(name: string): Promise<void> {
		const image = this.image();
		if (!image) return;
		this.apply(await this.edits.tag(this.id(), image.id, name, () => this.tagsOf(image.id)));
	}

	protected async removeTag(tag: ImageTag): Promise<void> {
		const image = this.image();
		if (!image) return;
		this.apply(await this.edits.untag(this.id(), image.id, tag));
	}

	protected async removeLastTag(): Promise<void> {
		const image = this.image();
		const last = image ? this.edits.lastAdded(image.id, this.tagsOf(image.id)) : undefined;
		if (last) await this.removeTag(last);
	}

	protected async rate(rating: Rating, toggles = false): Promise<void> {
		const image = this.image();
		if (!image) return;
		this.apply(await this.edits.rate(this.id(), image.id, rating, () => this.ratingOf(image), toggles));
	}

	protected async undo(): Promise<void> {
		const result = await this.edits.undo(this.id());
		if (!result) return;
		if (result.imageId === this.image()?.id) {
			this.apply(result);
		} else {
			this.goTo(result.imageId);
		}
	}

	protected async showInFolder(file: ImageFile | null): Promise<void> {
		if (!file) return;
		this.actionError.set(null);
		try {
			await this.service.showInFolder(this.id(), file.id);
		} catch (error) {
			this.actionError.set(apiErrorMessage(error));
		}
	}

	private tagsOf(imageId: number): readonly ImageTag[] {
		const details = this.details();
		return details?.image.id === imageId ? details.tags : [];
	}

	private ratingOf(image: LibraryImage): Rating {
		const details = this.details();
		return details?.image.id === image.id ? details.image.rating : image.rating;
	}

	private apply(result: EditResult | undefined): void {
		const details = this.details();
		if (!result || details?.image.id !== result.imageId) return;
		this.details.set({
			...details,
			tags: result.tags ?? details.tags,
			image: { ...details.image, rating: result.rating ?? details.image.rating },
		});
	}

	private focusTagField(): void {
		const editor = this.tagEditor();
		if (editor) {
			editor.focus();
			return;
		}
		this.showInfo.set(true);
		afterNextRender(() => this.tagEditor()?.focus(), { injector: this.injector });
	}

	private async load(id: string, imageId: number, query: BrowseQuery): Promise<void> {
		const generation = ++this.generation;
		this.error.set(null);
		this.actionError.set(null);
		this.edits.error.set(null);
		try {
			const details = await this.service.details(id, imageId, query);
			if (generation !== this.generation) return;
			this.details.set(details);
			this.list.lastViewed.set({ id: details.image.id, query: browseQueryKey(query) });
		} catch (error) {
			if (generation !== this.generation) return;
			this.details.set(null);
			this.error.set(error);
		}
	}

	private shortcut(key: string): boolean {
		const details = this.details();
		switch (key) {
			case 'ArrowLeft':
				this.step(details?.previous);
				return true;
			case 'ArrowRight':
				this.step(details?.next);
				return true;
			case 'Escape':
				this.close();
				return true;
			case '+':
			case '=':
				this.stage().zoomIn();
				return true;
			case '-':
				this.stage().zoomOut();
				return true;
			case 'f':
			case 'F':
				this.stage().fit();
				return true;
			case 't':
			case 'T':
				this.focusTagField();
				return true;
			case 'a':
			case 'A':
				void this.toggleArchived();
				return true;
			case 'i':
			case 'I':
				this.showInfo.update((shown) => !shown);
				return true;
			case 'Delete':
				void this.delete();
				return true;
			default:
				return false;
		}
	}
}
