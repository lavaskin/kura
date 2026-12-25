import { CdkTrapFocus } from '@angular/cdk/a11y';
import { DecimalPipe, Location, NgTemplateOutlet } from '@angular/common';
import {
	afterNextRender,
	ChangeDetectionStrategy,
	Component,
	computed,
	DestroyRef,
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
import { Router, RouterLink } from '@angular/router';
import { injectDeleteImages } from '@app/components/delete-images-dialog/delete-images-dialog';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { ImageStage } from '@app/components/image-stage/image-stage';
import { LoadError } from '@app/components/load-error/load-error';
import { ImageSuggestionsPanel } from '@app/components/image-suggestions/image-suggestions';
import { TagEditor } from '@app/components/tag-editor/tag-editor';
import { ImageDetails, ImageFile, ImageSet, LibraryImage, Rating } from '@app/models/library-image';
import { ImageList } from '@app/pages/library/image-list';
import { ImagesService } from '@app/services/images.service';
import { LibrariesService } from '@app/services/libraries.service';
import { SessionService } from '@app/services/session.service';
import { SetsService } from '@app/services/sets.service';
import { apiErrorMessage } from '@app/shared/api';
import { BackToGridState, injectBackToGrid } from '@app/shared/back-to-grid';
import { BrowseQuery, browseQueryKey } from '@app/shared/browse-query';
import { injectDialogOpen } from '@app/shared/dialog-open';
import { injectRefocusIfLost } from '@app/shared/focus-lost';
import { changed, injectImageEdits } from '@app/shared/image-edits';
import { repeatDropped } from '@app/shared/keys';
import { PhoneWidth } from '@app/shared/phone-width';
import { safeModeHides } from '@app/shared/safe-mode';
import { onShortcut } from '@app/shared/shortcuts';
import { RATING_LABELS } from '@app/shared/tags';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
	lucideArchive,
	lucideArrowLeft,
	lucideEyeOff,
	lucideFolderOpen,
	lucideImages,
	lucideInbox,
	lucideInfo,
	lucideTimer,
	lucideTrash2,
	lucideX,
} from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSheet, HlmSheetImports } from '@spartan-ng/helm/sheet';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmToggleImports } from '@spartan-ng/helm/toggle';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';
import { injectIdle } from './idle';
import { ImageInfo, SetControl } from './image-info';
import { SetMove, SetStrip } from './set-strip';
import { SheetSwipe } from './sheet-swipe';
import { changesImage, showsControls, viewerAction } from './viewer-keys';

const INFO_KEY = 'kura.viewerInfo';
const AUTO_HIDE_KEY = 'kura.viewerAutoHide';
const CONTROLS = '[data-control]';

@Component({
	selector: 'kura-image-page',
	imports: [
		DecimalPipe,
		NgIcon,
		NgTemplateOutlet,
		RouterLink,
		EmptyState,
		LoadError,
		ImageInfo,
		ImageStage,
		SetStrip,
		ImageSuggestionsPanel,
		TagEditor,
		HlmButtonImports,
		HlmSheetImports,
		HlmSkeletonImports,
		HlmToggleImports,
		HlmTooltipImports,
	],
	providers: [
		provideIcons({
			lucideArchive,
			lucideArrowLeft,
			lucideEyeOff,
			lucideFolderOpen,
			lucideImages,
			lucideInbox,
			lucideInfo,
			lucideTimer,
			lucideTrash2,
			lucideX,
		}),
	],
	changeDetection: ChangeDetectionStrategy.OnPush,
	hostDirectives: [CdkTrapFocus],
	host: {
		class: 'fixed inset-0 z-40 flex flex-col bg-background outline-none',
		role: 'dialog',
		'aria-modal': 'true',
		'aria-labelledby': 'viewer-title',
		tabindex: '-1',
		'(pointermove)': 'pointed($event)',
		'(pointerdown)': 'pointed($event)',
		'(pointerleave)': 'overControls.set(false)',
		'(wheel)': 'idle.wake()',
		'(focusin)': 'focused($event)',
		'(focusout)': 'focusInControls.set(false)',
	},
	templateUrl: './image.page.html',
	styles: `
		/* Not Tailwind: a share of the window's height needs a bracket value */
		.info-sheet {
			max-height: 75dvh;
		}
	`,
})
export class ImagePage {
	readonly id = input.required<string>();
	readonly imageId = input.required<number, unknown>({ transform: numberAttribute });

	private readonly service = inject(ImagesService);
	private readonly sets = inject(SetsService);
	private readonly library = inject(LibrariesService).open;
	private readonly list = inject(ImageList);
	private readonly router = inject(Router);
	private readonly location = inject(Location);
	private readonly deleteImages = injectDeleteImages();
	protected readonly query = this.list.query;
	private readonly tagEditor = viewChild(TagEditor);
	private readonly stage = viewChild.required(ImageStage);
	private readonly info = viewChild(ImageInfo);
	private readonly infoSheet = viewChild(HlmSheet);
	private readonly sheetBody = viewChild<ElementRef<HTMLElement>>('sheetBody');
	private readonly sheetSwipe = new SheetSwipe();
	protected readonly sheetOffset = signal(0);
	protected readonly sheetDragging = signal(false);
	protected readonly sheetTranslate = computed(() => (this.sheetOffset() === 0 ? null : `0 ${this.sheetOffset()}px`));

	protected readonly details = signal<ImageDetails | null>(null);
	protected readonly edits = injectImageEdits(this.id, this.details);
	protected readonly close = injectBackToGrid(this.id);
	protected readonly error = signal<unknown>(null);
	protected readonly actionError = signal<string | null>(null);
	protected readonly acting = signal(false);
	protected readonly setBusy = signal(false);
	protected readonly showInfo = signal(localStorage.getItem(INFO_KEY) !== 'hidden');
	protected readonly revealed = signal<ReadonlySet<number>>(new Set());
	protected readonly isHidden = (image: LibraryImage): boolean =>
		this.query().safe && safeModeHides(image.rating) && !this.revealed().has(image.id);
	protected readonly image = computed(() => this.details()?.image ?? null);
	protected readonly setImages = computed(() => this.details()?.set?.images ?? []);
	protected readonly hidden = computed(() => {
		const image = this.image();
		return image !== null && this.isHidden(image);
	});
	protected readonly hiddenInSet = computed(
		() => new Set(this.setImages().filter((image) => this.isHidden(image)).map((image) => image.id)),
	);
	protected readonly setNeighbours = computed(() => {
		const next = this.setNeighbour(1);
		const previous = this.setNeighbour(-1);
		const neighbours = next?.id === previous?.id ? [next] : [next, previous];
		return neighbours.filter((neighbour): neighbour is LibraryImage => neighbour !== undefined && !this.isHidden(neighbour));
	});
	protected readonly firstFile = computed(() => this.details()?.files.find((file) => !file.missing) ?? null);
	protected readonly ratings = computed(() => this.library()?.ratings === true);
	protected readonly thisPc = inject(SessionService).thisPc;
	private readonly phoneWidth = inject(PhoneWidth);
	protected readonly phone = this.phoneWidth.phone;
	protected readonly buttonSize = this.phoneWidth.buttonSize;
	protected readonly barsShown = signal(true);
	protected readonly stripImage = computed(() => (this.setImages().length > 0 && (this.barsShown() || !this.phone()) ? this.image() : null));
	protected readonly autoHide = signal(localStorage.getItem(AUTO_HIDE_KEY) === 'on');
	protected readonly overlaid = computed(() => this.autoHide() && !this.phone());
	protected readonly overControls = signal(false);
	protected readonly focusInControls = signal(false);
	protected readonly failedFile = signal<number | null>(null);
	private readonly dialogOpen = injectDialogOpen();
	private readonly controlsHeld = computed(
		() =>
			this.overControls() ||
			this.focusInControls() ||
			this.dialogOpen() ||
			this.actionError() !== null ||
			this.edits.error() !== null ||
			this.error() !== null ||
			this.image() === null ||
			this.failedFile() === this.image()?.id,
	);
	protected readonly idle = injectIdle(computed(() => this.overlaid() && !this.controlsHeld()));
	protected readonly controlsHidden = this.idle.idle;
	protected readonly panelShown = computed(() => !this.phone() && this.showInfo() && this.details() !== null);
	protected readonly position = computed(() => {
		const image = this.image();
		if (!image || this.list.more()) return null;
		const tiles = this.list.images();
		const tile = this.list.tileFor(image.id);
		const index = tile ? tiles.indexOf(tile) : -1;
		return index < 0 ? null : { index: index + 1, total: tiles.length };
	});

	private readonly injector = inject(Injector);
	private readonly refocusIfLost = injectRefocusIfLost();
	private readonly movedAt = computed(() => this.library()?.movedAt ?? null);
	private seenMovedAt: string | null | undefined;
	private generation = 0;

	protected readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;

	constructor() {
		afterNextRender(() => this.host.focus());
		effect(() => {
			const id = this.id();
			const imageId = this.imageId();
			const query = this.query();
			untracked(() => {
				this.actionError.set(null);
				this.edits.error.set(null);
				void this.load(id, imageId, query);
			});
		});
		effect(() => localStorage.setItem(INFO_KEY, this.showInfo() ? 'shown' : 'hidden'));
		effect(() => localStorage.setItem(AUTO_HIDE_KEY, this.autoHide() ? 'on' : 'off'));
		effect(() => {
			if (!this.query().safe) this.revealed.set(new Set());
		});
		effect(() => {
			const movedAt = this.movedAt();
			untracked(() => {
				if (this.seenMovedAt !== undefined && movedAt !== this.seenMovedAt) void this.refreshFiles();
				this.seenMovedAt = movedAt;
			});
		});
		effect(() => {
			const sheet = this.infoSheet();
			if (!this.phone()) untracked(() => sheet?.close());
		});
		inject(DestroyRef).onDestroy(() => this.infoSheet()?.close());
		onShortcut((event) => this.shortcut(event));
	}

	protected pointed(event: PointerEvent): void {
		this.overControls.set(event.target instanceof Element && event.target.closest(CONTROLS) !== null);
		this.idle.wake();
	}

	protected focused(event: FocusEvent): void {
		const target = event.target;
		this.focusInControls.set(target instanceof Element && target.closest(CONTROLS) !== null && target.matches(':focus-visible'));
	}

	protected openInfo(): void {
		if (!this.details()) return;
		this.sheetSwipe.reset();
		this.sheetDragging.set(false);
		this.sheetOffset.set(0);
		this.infoSheet()?.open();
	}

	protected sheetTouchStart(event: TouchEvent): void {
		if (event.touches.length !== 1) {
			if (this.sheetSwipe.cancel().kind === 'springBack') {
				this.sheetDragging.set(false);
				this.sheetOffset.set(0);
			}
			return;
		}
		const target = event.target instanceof Element ? event.target : null;
		if (target?.closest('input, textarea')) return;
		const [touch] = event.touches;
		this.sheetSwipe.start({ x: touch.clientX, y: touch.clientY }, event.timeStamp, target?.closest('[data-sheet-handle]') !== null);
	}

	protected sheetTouchMove(event: TouchEvent): void {
		if (event.touches.length !== 1) return;
		const [touch] = event.touches;
		const atTop = (this.sheetBody()?.nativeElement.scrollTop ?? 0) <= 0;
		const action = this.sheetSwipe.move({ x: touch.clientX, y: touch.clientY }, event.timeStamp, atTop);
		if (action.kind !== 'offset') return;
		event.preventDefault();
		this.sheetDragging.set(true);
		this.sheetOffset.set(action.offset);
	}

	protected sheetTouchEnd(event: TouchEvent, cancelled = false): void {
		const target = event.currentTarget instanceof HTMLElement ? event.currentTarget : null;
		const action = this.sheetSwipe.end(target?.clientHeight ?? 0, event.timeStamp, cancelled);
		this.sheetDragging.set(false);
		if (action.kind === 'dismiss') {
			this.infoSheet()?.close();
		} else if (action.kind === 'springBack') {
			this.sheetOffset.set(0);
		}
	}

	protected reload(): void {
		void this.load(this.id(), this.imageId(), this.query());
	}

	protected step(to: LibraryImage | null | undefined): void {
		if (to) this.goTo(to.id);
	}

	protected thumbnail(image: LibraryImage): string {
		return this.service.thumbnail(this.id(), image.sha256);
	}

	protected reveal(): void {
		const id = this.image()?.id;
		if (id === undefined) return;
		this.revealed.update((shown) => new Set([...shown, id]));
		afterNextRender(() => this.host.focus(), { injector: this.injector });
	}

	protected hiddenReason(rating: Rating): string {
		return rating === 'unrated' ? "This image isn't rated yet." : `This image is rated ${RATING_LABELS[rating].toLowerCase()}.`;
	}

	private setNeighbour(delta: -1 | 1): LibraryImage | undefined {
		const images = this.setImages();
		const index = images.findIndex((image) => image.id === this.image()?.id);
		if (index < 0 || images.length < 2) return undefined;
		return images[(index + delta + images.length) % images.length];
	}

	protected reorderSet(move: SetMove, focus: SetControl | null = null): Promise<void> {
		return this.changeSet(focus, async (details, set) => {
			const updated = await this.sets.move(this.id(), set.id, move.imageId, move.before);
			this.details.update((current) => (current?.image.id === details.image.id ? { ...current, set: updated } : current));
			this.list.syncSetOrder(updated);
		});
	}

	protected async makeBase(): Promise<void> {
		const details = this.details();
		const first = details?.set?.images[0];
		if (!details || !first || first.id === details.image.id) return;
		await this.reorderSet({ imageId: details.image.id, before: first.id }, 'makeBase');
	}

	protected removeFromSet(): Promise<void> {
		return this.changeSet('removeFromSet', async (details) => {
			const removed = await this.sets.remove(this.id(), { ids: [details.image.id] });
			this.list.unfoldedFromSets(removed.images, removed.endedSets);
			this.details.update((current) => (current?.image.id === details.image.id ? { ...current, set: null } : current));
		});
	}

	private async changeSet(focus: SetControl | null, change: (details: ImageDetails, set: ImageSet) => Promise<void>): Promise<void> {
		const details = this.details();
		if (!details?.set || this.setBusy()) return;
		this.setBusy.set(true);
		this.actionError.set(null);
		try {
			await change(details, details.set);
			void this.refreshNeighbours();
		} catch (error) {
			this.actionError.set(apiErrorMessage(error));
		} finally {
			this.setBusy.set(false);
			this.refocusIfLost(() => this.refocus(focus));
		}
	}

	private refocus(focus: SetControl | null): void {
		if (focus === null || !this.info()?.focusSetControl(focus)) this.host.focus();
	}

	protected goTo(imageId: number): void {
		void this.router.navigate(['/libraries', this.id(), 'images', imageId], {
			queryParamsHandling: 'preserve',
			replaceUrl: true,
			state: { closeGoesBack: (this.location.getState() as BackToGridState | null)?.closeGoesBack ?? false },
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
			this.details.update((details) => (details?.image.id === image.id ? changed(details, { archived }) : details));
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
		const { image, set } = details;
		const setIndex = set ? set.images.findIndex((item) => item.id === image.id) : -1;
		const setTarget = set && setIndex >= 0 ? (set.images[setIndex + 1] ?? set.images[setIndex - 1]) : undefined;
		const result = await this.deleteImages({ count: 1, files: image.fileCount, name: image.fileName }, () =>
			this.service.delete(this.id(), [image.id]),
		);
		if (result === undefined) return;
		if ('error' in result) {
			this.actionError.set(result.error);
			void this.list.reload();
			this.reload();
			return;
		}
		this.list.removed([image.id], result.deleted.endedSets);
		if (this.imageId() !== image.id) {
			this.reload();
			return;
		}
		if (setTarget) {
			this.goTo(setTarget.id);
		} else {
			const to = details.next ?? details.previous;
			if (to) {
				this.step(to);
			} else {
				this.close();
			}
		}
	}

	protected async undo(): Promise<void> {
		const undone = await this.edits.undo();
		if (undone) this.goTo(undone.imageId);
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

	private focusTagField(): void {
		if (this.phone()) {
			this.openInfo();
			return;
		}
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
		try {
			const landed = this.edits.landedOn(imageId);
			const details = await this.service.details(id, imageId, query);
			if (generation !== this.generation) return;
			if (this.edits.landedOn(imageId) !== landed) return await this.load(id, imageId, query);
			this.details.set(details);
			if (details.set) this.list.knowSet(details.set);
			this.list.lastViewed.set({ image: details.image, set: details.set?.images ?? [], query: browseQueryKey(query) });
		} catch (error) {
			if (generation !== this.generation) return;
			this.details.set(null);
			this.error.set(error);
		}
	}

	private async refreshFiles(): Promise<void> {
		const shown = this.details();
		if (!shown) return;
		const generation = this.generation;
		const fresh = await this.service.details(this.id(), shown.image.id, this.query()).catch(() => null);
		if (fresh === null || generation !== this.generation) return;
		this.details.update((details) => (details?.image.id === fresh.image.id ? { ...details, files: fresh.files } : details));
	}

	private async refreshNeighbours(): Promise<void> {
		const shown = this.details();
		if (!shown) return;
		const generation = this.generation;
		const fresh = await this.service.details(this.id(), shown.image.id, this.query()).catch(() => null);
		if (fresh === null || generation !== this.generation) return;
		if (fresh.set) this.list.knowSet(fresh.set);
		this.details.update((details) =>
			details?.image.id === fresh.image.id
				? { ...details, previous: fresh.previous, next: fresh.next, set: fresh.set }
				: details,
		);
	}

	private stepInSet(delta: -1 | 1): void {
		const target = this.setNeighbour(delta);
		if (target) this.goTo(target.id);
	}

	private shortcut(event: KeyboardEvent): boolean {
		const action = viewerAction(event);
		if (!action || (!this.thisPc() && changesImage(action))) return false;
		if (repeatDropped(event, action)) return true;
		const wasHidden = this.controlsHidden();
		if (showsControls(action) && (action.kind !== 'rate' || this.ratings())) this.idle.wake();
		const details = this.details();
		switch (action.kind) {
			case 'previous':
				this.step(details?.previous);
				return true;
			case 'next':
				this.step(details?.next);
				return true;
			case 'setPrevious':
				this.stepInSet(-1);
				return true;
			case 'setNext':
				this.stepInSet(1);
				return true;
			case 'close':
				this.close();
				return true;
			case 'zoom':
				this.stage().zoom(action.zoom);
				return true;
			case 'tag':
				this.focusTagField();
				return true;
			case 'rate':
				if (this.ratings()) void this.edits.toggleRating(action.rating);
				return true;
			case 'accept':
				void this.edits.accept();
				return true;
			case 'undo':
				void this.undo();
				return true;
			case 'archive':
				void this.toggleArchived();
				return true;
			case 'info':
				if (this.phone()) {
					this.openInfo();
				} else {
					this.showInfo.update((shown) => wasHidden || !shown);
				}
				return true;
			case 'delete':
				void this.delete();
				return true;
		}
	}
}
