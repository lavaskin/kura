import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LoadError } from '@app/components/load-error/load-error';
import { Library } from '@app/models/library';
import { LibraryImage } from '@app/models/library-image';
import { ImagesService } from '@app/services/images.service';
import { InView } from '@app/shared/in-view';
import { provideIcons } from '@ng-icons/core';
import { lucideImages } from '@ng-icons/lucide';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

const PLACEHOLDERS = Array.from({ length: 30 }, (_, i) => i);

@Component({
	selector: 'kura-image-grid',
	imports: [EmptyState, LoadError, InView, HlmSkeletonImports],
	providers: [provideIcons({ lucideImages })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	template: `
		@if (error()) {
			<kura-load-error title="Couldn't load the images" [error]="error()" (retry)="reload()" />
		} @else if (!loaded()) {
			<ul class="grid grid-cols-6 gap-2 xl:grid-cols-8 2xl:grid-cols-10">
				@for (tile of placeholders; track tile) {
					<li><hlm-skeleton class="aspect-square w-full" /></li>
				}
			</ul>
		} @else if (images().length === 0) {
			<kura-empty-state
				icon="lucideImages"
				title="No images yet"
				[description]="library().indexing ? 'kura is indexing this library. Images show here as it finds them.' : 'Images you put in ' + library().path + ' show here.'"
			/>
		} @else {
			<ul class="grid grid-cols-6 gap-2 xl:grid-cols-8 2xl:grid-cols-10">
				@for (image of images(); track image.id) {
					<li class="aspect-square overflow-hidden rounded-md bg-card">
						<img class="size-full object-contain" loading="lazy" decoding="async" [src]="thumbnail(image)" [alt]="image.fileName" />
					</li>
				}
				@if (loadingMore()) {
					@for (tile of placeholders; track tile) {
						<li><hlm-skeleton class="aspect-square w-full" /></li>
					}
				}
			</ul>
			<div kuraInView class="h-px"></div>
		}
	`,
})
export class ImageGrid {
	readonly library = input.required<Library>();

	private readonly service = inject(ImagesService);
	private readonly libraryId = computed(() => this.library().id);
	private readonly newestImageId = computed(() => this.library().newestImageId);
	private readonly end = viewChild(InView);

	protected readonly placeholders = PLACEHOLDERS;
	protected readonly images = signal<LibraryImage[]>([]);
	protected readonly loaded = signal(false);
	protected readonly error = signal<unknown>(null);
	protected readonly more = signal(false);
	protected readonly loadingMore = signal(false);

	private generation = 0;
	private fetchingNewer = false;
	private newerAgain = false;

	constructor() {
		effect(() => {
			this.libraryId();
			untracked(() => void this.reload());
		});
		effect(() => {
			const newest = this.newestImageId();
			untracked(() => {
				if (newest > (this.images()[0]?.id ?? 0)) void this.loadNewer();
			});
		});
		effect(() => {
			if (this.end()?.visible() && this.more() && !this.loadingMore()) {
				untracked(() => void this.loadMore());
			}
		});
	}

	protected thumbnail(image: LibraryImage): string {
		return this.service.thumbnail(this.libraryId(), image.sha256);
	}

	protected async reload(): Promise<void> {
		const generation = ++this.generation;
		this.loaded.set(false);
		this.error.set(null);
		this.more.set(false);
		this.loadingMore.set(false);
		try {
			const page = await this.service.page(this.libraryId());
			if (generation !== this.generation) return;
			this.images.set(page.images);
			this.more.set(page.more);
			this.loaded.set(true);
		} catch (error) {
			if (generation === this.generation) this.error.set(error);
		}
	}

	private async loadMore(): Promise<void> {
		const last = this.images().at(-1);
		if (!last) return;
		const generation = this.generation;
		this.loadingMore.set(true);
		try {
			const page = await this.service.page(this.libraryId(), { before: last.id });
			if (generation !== this.generation) return;
			this.images.update((images) => [...images, ...page.images]);
			this.more.set(page.more);
			this.loadingMore.set(false);
		} catch (error) {
			if (generation === this.generation) this.error.set(error);
		}
	}

	private async loadNewer(): Promise<void> {
		if (!this.loaded()) return;
		if (this.fetchingNewer) {
			this.newerAgain = true;
			return;
		}
		this.fetchingNewer = true;
		try {
			do {
				this.newerAgain = false;
				const generation = this.generation;
				const page = await this.service.page(this.libraryId(), { after: this.images()[0]?.id ?? 0 });
				if (generation !== this.generation) return;
				if (page.more) {
					const first = await this.service.page(this.libraryId());
					if (generation !== this.generation) return;
					this.images.set(first.images);
					this.more.set(first.more);
				} else if (page.images.length > 0) {
					this.images.update((images) => [...page.images, ...images]);
				}
			} while (this.newerAgain);
		} catch {
			this.newerAgain = false;
		} finally {
			this.fetchingNewer = false;
		}
	}
}
