import {
	ChangeDetectionStrategy,
	Component,
	computed,
	DestroyRef,
	effect,
	inject,
	input,
	linkedSignal,
	numberAttribute,
	resource,
	signal,
	WritableSignal,
} from '@angular/core';
import { Title } from '@angular/platform-browser';
import { Router, RouterLink } from '@angular/router';
import { CategoryPicker } from '@app/components/category-picker/category-picker';
import { injectDeleteTag } from '@app/components/delete-tag-dialog/delete-tag-dialog';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { LoadError } from '@app/components/load-error/load-error';
import { RemovableChip } from '@app/components/removable-chip/removable-chip';
import { SetBadge } from '@app/components/set-badge/set-badge';
import { TagField } from '@app/components/tag-field/tag-field';
import { TagImagesLink } from '@app/components/tag-images-link/tag-images-link';
import { TagPageLink } from '@app/components/tag-page-link/tag-page-link';
import { Tag, TagDetails } from '@app/models/tag';
import { CategoriesService } from '@app/services/categories.service';
import { ImagesService } from '@app/services/images.service';
import { TagsService } from '@app/services/tags.service';
import { apiErrorMessage, isNotFound } from '@app/shared/api';
import { CLOSE_GOES_BACK } from '@app/shared/back-to-grid';
import { CountPipe } from '@app/shared/count-pipe';
import { injectOpenLibrary } from '@app/shared/open-library';
import { RemovalFocusImports } from '@app/shared/removal-focus';
import { injectReload } from '@app/shared/reload';
import { SafeMode } from '@app/shared/safe-mode';
import { searchTermFor } from '@app/shared/search';
import { tileImages } from '@app/shared/tiles';
import { pageTitle } from '@app/shared/title-strategy';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowLeft, lucideImages, lucideSearch, lucideTag, lucideTrash2, lucideX } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTextareaImports } from '@spartan-ng/helm/textarea';
import { injectMergeTags } from './merge-tags-dialog';

const PREVIEW = 24;

@Component({
	selector: 'kura-tag-page',
	imports: [
		CountPipe,
		RouterLink,
		NgIcon,
		CategoryPicker,
		EmptyState,
		LibraryFallback,
		LoadError,
		RemovableChip,
		RemovalFocusImports,
		SetBadge,
		TagField,
		TagImagesLink,
		TagPageLink,
		HlmButtonImports,
		HlmInputImports,
		HlmLabelImports,
		HlmSkeletonImports,
		HlmTextareaImports,
	],
	providers: [provideIcons({ lucideArrowLeft, lucideImages, lucideSearch, lucideTag, lucideTrash2, lucideX })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	templateUrl: './tag.page.html',
})
export class TagPage {
	readonly id = input.required<string>();
	readonly tagId = input.required<number, unknown>({ transform: numberAttribute });

	private readonly tags = inject(TagsService);
	private readonly images = inject(ImagesService);
	private readonly router = inject(Router);
	private readonly title = inject(Title);
	private readonly destroyRef = inject(DestroyRef);
	private readonly mergeTags = injectMergeTags();
	private readonly deleteTag = injectDeleteTag();
	private readonly categoriesService = inject(CategoriesService);
	private readonly safeMode = inject(SafeMode);

	protected readonly library = injectOpenLibrary(this.id);
	private readonly libraryId = computed(() => this.library()?.id);
	protected readonly safe = computed(() => this.safeMode.appliesTo(this.library()));

	protected readonly details = resource({
		params: () => {
			const libraryId = this.libraryId();
			return libraryId === undefined ? undefined : { libraryId, tagId: this.tagId() };
		},
		loader: ({ params }) => this.tags.details(params.libraryId, params.tagId),
	});
	private readonly reloadDetails = injectReload(this.details);
	protected readonly current = computed(() => (this.details.hasValue() ? this.details.value() : undefined));
	protected readonly notFound = computed(() => isNotFound(this.details.error()));
	private readonly previewOf = computed(
		() => {
			const details = this.current();
			const libraryId = this.libraryId();
			return details && libraryId !== undefined
				? { libraryId, tagId: details.tag.id, count: details.tag.count, safe: this.safe() }
				: undefined;
		},
		{ equal: (a, b) => JSON.stringify(a) === JSON.stringify(b) },
	);
	protected readonly preview = resource({
		params: () => this.previewOf(),
		loader: ({ params }) => this.images.tagged(params.libraryId, params.tagId, PREVIEW, params.safe),
	});
	protected readonly previewShown = computed(() => {
		const count = this.current()?.tag.count ?? 0;
		const tiles = this.preview.hasValue() ? this.preview.value().images : [];
		const shown = tiles.reduce((sum, image) => sum + tileImages(image).length, 0);
		if (shown === 0 || shown >= count) return null;
		return { shown, hidden: this.safe() && tiles.length < PREVIEW ? count - shown : null };
	});
	protected readonly search = computed(() => searchTermFor(this.current()?.tag.name ?? ''));

	protected readonly name = linkedSignal(this.saved((details) => details.tag.name, ''));
	protected readonly categoryId = linkedSignal(this.saved<number | undefined>((details) => details.tag.categoryId, undefined));
	protected readonly description = linkedSignal(this.saved((details) => details.description, ''));
	protected readonly changed = computed(() => {
		const details = this.current();
		return (
			details !== undefined &&
			(this.name().trim() !== details.tag.name ||
				this.categoryId() !== details.tag.categoryId ||
				this.description().trim() !== details.description)
		);
	});
	protected readonly saving = signal(false);
	protected readonly saveError = signal<string | null>(null);
	protected readonly actionError = signal<string | null>(null);
	protected readonly alias = signal('');
	protected readonly aliasError = signal<string | null>(null);
	protected readonly parentError = signal<string | null>(null);
	protected readonly childError = signal<string | null>(null);

	protected readonly categories = computed(() => this.categoriesService.of(this.id()));
	protected readonly shown = computed(() => (this.categories().ready() ? this.current() : undefined));
	protected readonly loadError = computed(() => this.details.error() ?? this.categories().failed());
	protected readonly closeGoesBack = CLOSE_GOES_BACK;
	protected readonly previewPlaceholders = Array.from({ length: 8 }, (_, i) => i);

	constructor() {
		effect(() => {
			this.id();
			this.tagId();
			this.saveError.set(null);
			this.actionError.set(null);
			this.alias.set('');
			this.aliasError.set(null);
			this.parentError.set(null);
			this.childError.set(null);
		});
	}

	protected retry(): void {
		if (this.details.error()) this.details.reload();
		if (this.categories().failed()) void this.categories().reload();
	}

	protected thumbnail(sha256: string): string {
		return this.images.thumbnail(this.id(), sha256);
	}

	protected edit(field: 'name' | 'description' | 'alias', event: Event): void {
		const value = (event.target as HTMLInputElement | HTMLTextAreaElement).value;
		if (field === 'alias') {
			this.alias.set(value);
			this.aliasError.set(null);
		} else {
			this[field].set(value);
			this.saveError.set(null);
		}
	}

	protected async save(event: Event): Promise<void> {
		event.preventDefault();
		const details = this.current();
		const libraryId = this.libraryId();
		if (!details || libraryId === undefined || this.saving()) return;
		const name = this.name().trim();
		this.saving.set(true);
		this.saveError.set(null);
		try {
			const into = name === details.tag.name ? null : await this.existing(libraryId, name);
			if (into && into.id !== details.tag.id) {
				const result = await this.mergeTags(libraryId, details.tag, into, name);
				if (!this.showing(libraryId, details.tag)) return;
				if (result && 'error' in result) this.saveError.set(result.error);
				if (result && 'merged' in result) this.showMerged(libraryId, details.tag, result.merged);
				return;
			}
			const saved = await this.tags.change(libraryId, details.tag.id, {
				name,
				categoryId: this.categoryId(),
				description: this.description(),
			});
			if (!this.showing(libraryId, details.tag)) return;
			this.showRenamed(saved);
			this.categoryId.set(saved.tag.categoryId);
			this.description.set(saved.description);
		} catch (error) {
			if (this.showing(libraryId, details.tag)) this.saveError.set(apiErrorMessage(error));
		} finally {
			this.saving.set(false);
		}
	}

	protected async addAlias(event: Event): Promise<void> {
		event.preventDefault();
		const name = this.alias().trim();
		if (!name) return;
		const added = await this.act(this.aliasError, (libraryId, tag) => this.tags.addAlias(libraryId, tag.id, name));
		if (added) this.alias.set('');
	}

	protected removeAlias(name: string): Promise<boolean> {
		return this.act(this.aliasError, (libraryId, tag) => this.tags.removeAlias(libraryId, tag.id, name));
	}

	protected addParent(name: string): Promise<boolean> {
		return this.act(this.parentError, (libraryId, tag) => this.tags.addParent(libraryId, tag.id, name));
	}

	protected removeParent(parent: Tag): Promise<boolean> {
		return this.act(this.parentError, (libraryId, tag) => this.tags.removeParent(libraryId, tag.id, parent.id));
	}

	protected addChild(name: string): Promise<boolean> {
		return this.act(this.childError, (libraryId, tag) => this.tags.addChild(libraryId, tag.id, name));
	}

	protected removeChild(child: Tag): Promise<boolean> {
		return this.act(this.childError, (libraryId, tag) => this.tags.removeChild(libraryId, tag.id, child.id));
	}

	protected async delete(): Promise<void> {
		const details = this.current();
		const libraryId = this.libraryId();
		if (!details || libraryId === undefined) return;
		this.actionError.set(null);
		const result = await this.deleteTag(libraryId, details.tag);
		if (!this.showing(libraryId, details.tag)) return;
		if (result && 'error' in result) this.actionError.set(result.error);
		if (result && 'deleted' in result) await this.router.navigate(['/libraries', libraryId, 'tags'], { replaceUrl: true });
	}

	private saved<T>(read: (details: TagDetails) => T, fallback: T): () => T {
		const saved = computed(
			() => {
				const details = this.current();
				return { tagId: details?.tag.id, value: details ? read(details) : fallback };
			},
			{ equal: (a, b) => a.tagId === b.tagId && a.value === b.value },
		);
		return () => saved().value;
	}

	private async existing(libraryId: string, name: string): Promise<Tag | null> {
		try {
			return await this.tags.find(libraryId, name);
		} catch (error) {
			if (isNotFound(error)) return null;
			throw error;
		}
	}

	private showing(libraryId: string, tag: Tag): boolean {
		return !this.destroyRef.destroyed && this.libraryId() === libraryId && this.tagId() === tag.id;
	}

	private showMerged(libraryId: string, tag: Tag, merged: TagDetails): void {
		if (merged.tag.id === tag.id) this.showRenamed(merged);
		else void this.router.navigate(['/libraries', libraryId, 'tags', merged.tag.id], { replaceUrl: true });
	}

	private showRenamed(details: TagDetails): void {
		this.title.setTitle(pageTitle(details.tag.name));
		this.details.set(details);
		this.name.set(details.tag.name);
	}

	private async act(
		error: WritableSignal<string | null>,
		action: (libraryId: string, tag: Tag) => Promise<void>,
	): Promise<boolean> {
		const details = this.current();
		const libraryId = this.libraryId();
		if (!details || libraryId === undefined) return false;
		error.set(null);
		try {
			await action(libraryId, details.tag);
			if (!this.showing(libraryId, details.tag)) return false;
			this.reloadDetails();
			return true;
		} catch (caught) {
			if (this.showing(libraryId, details.tag)) error.set(apiErrorMessage(caught));
			return false;
		}
	}
}
