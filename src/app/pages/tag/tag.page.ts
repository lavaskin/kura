import {
	Component,
	computed,
	inject,
	input,
	linkedSignal,
	LOCALE_ID,
	numberAttribute,
	resource,
	WritableSignal,
} from '@angular/core';
import { Title } from '@angular/platform-browser';
import { Router, RouterLink } from '@angular/router';
import { BigChange, injectConfirmBigChange } from '@app/components/big-change-dialog/big-change-dialog';
import { CategoryPicker } from '@app/components/category-picker/category-picker';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { LoadError } from '@app/components/load-error/load-error';
import { RemovableChip } from '@app/components/removable-chip/removable-chip';
import { SectionCard } from '@app/components/section-card/section-card';
import { SetBadge } from '@app/components/set-badge/set-badge';
import { TagField } from '@app/components/tag-field/tag-field';
import { TagImagesLink } from '@app/components/tag-images-link/tag-images-link';
import { TagPageLink } from '@app/components/tag-page-link/tag-page-link';
import { LibraryImage } from '@app/models/library-image';
import { Tag, TagDetails } from '@app/models/tag';
import { CategoriesService } from '@app/services/categories.service';
import { ImagesService } from '@app/services/images.service';
import { TagsService } from '@app/services/tags.service';
import { attempt, isNotFound, unlessNotFound } from '@app/shared/api';
import { CLOSE_GOES_BACK } from '@app/shared/back-to-grid';
import { count, CountPipe } from '@app/shared/count-pipe';
import { injectOpenLibrary } from '@app/shared/open-library';
import { RemovalFocusImports } from '@app/shared/removal-focus';
import { injectReload } from '@app/shared/reload';
import { SafeMode } from '@app/shared/safe-mode';
import { searchTermFor } from '@app/shared/search';
import { tileImages } from '@app/shared/tiles';
import { pageTitle } from '@app/shared/title-strategy';
import { injectVisit } from '@app/shared/visit';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowLeft, lucideImages, lucideSearch, lucideTag, lucideTrash2, lucideX } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTextareaImports } from '@spartan-ng/helm/textarea';
import { tagDeletion } from './tag-deletion';

const PREVIEW = 24;

interface PreviewLoad {
	readonly of: string | undefined;
	readonly loaded: LibraryImage[] | undefined;
	readonly failed: boolean;
}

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
		SectionCard,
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
	private readonly confirm = injectConfirmBigChange();
	private readonly locale = inject(LOCALE_ID);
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
	protected readonly previewTiles = linkedSignal<PreviewLoad, LibraryImage[] | undefined>({
		source: () => {
			const of = this.previewOf();
			return {
				of: of && JSON.stringify([of.libraryId, of.tagId, of.safe]),
				loaded: this.preview.hasValue() ? this.preview.value().images : undefined,
				failed: this.preview.error() !== undefined,
			};
		},
		computation: ({ of, loaded, failed }, previous) => {
			const same = !failed && previous?.source.of === of;
			return loaded ?? (same && previous?.value?.length ? previous.value : undefined);
		},
	});
	protected readonly previewShown = computed(() => {
		if (!this.preview.hasValue()) return null;
		const count = this.current()?.tag.count ?? 0;
		const tiles = this.preview.value().images;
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
	private readonly visit = injectVisit(() => [this.id(), this.tagId()]);
	protected readonly changing = this.visit.state(false);
	protected readonly saveError = this.visit.state<string | null>(null);
	protected readonly actionError = this.visit.state<string | null>(null);
	protected readonly alias = this.visit.state('');
	protected readonly aliasError = this.visit.state<string | null>(null);
	protected readonly parentError = this.visit.state<string | null>(null);
	protected readonly childError = this.visit.state<string | null>(null);

	protected readonly categories = computed(() => this.categoriesService.of(this.id()));
	protected readonly shown = computed(() => (this.categories().ready() ? this.current() : undefined));
	protected readonly loadError = computed(() => this.details.error() ?? this.categories().failed());
	protected readonly closeGoesBack = CLOSE_GOES_BACK;
	protected readonly previewPlaceholders = Array.from({ length: 8 }, (_, i) => i);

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
		if (!details || libraryId === undefined || this.changing()) return;
		const here = this.visit.begin();
		const change = { name: this.name().trim(), categoryId: this.categoryId(), description: this.description() };
		await attempt({ busy: this.changing, error: this.saveError, here }, async () => {
			const into = change.name === details.tag.name ? undefined : await unlessNotFound(this.tags.find(libraryId, change.name));
			if (into && into.id !== details.tag.id) {
				if (!here() || !(await this.confirm(this.merging(details.tag, into)))) return;
				const merged = await this.tags.change(libraryId, details.tag.id, { name: change.name, merge: true });
				if (!here()) return this.reloadIfOpen(details.tag);
				return this.showMerged(libraryId, details.tag, merged);
			}
			const saved = await this.tags.change(libraryId, details.tag.id, change);
			if (!here()) return this.reloadIfOpen(details.tag);
			this.showNamed(saved);
			this.categoryId.set(saved.tag.categoryId);
			this.description.set(saved.description);
		});
	}

	protected async addAlias(event: Event): Promise<void> {
		event.preventDefault();
		const name = this.alias().trim();
		if (!name) return;
		const added = await this.act(this.aliasError, (libraryId, tag) => this.tags.addAlias(libraryId, tag.id, name));
		if (added && this.alias().trim() === name) this.alias.set('');
	}

	protected async removeAlias(name: string): Promise<void> {
		await this.act(this.aliasError, (libraryId, tag) => this.tags.removeAlias(libraryId, tag.id, name));
	}

	protected async addParent(name: string): Promise<void> {
		await this.act(this.parentError, (libraryId, tag) => this.tags.addParent(libraryId, tag.id, name));
	}

	protected async removeParent(parent: Tag): Promise<void> {
		await this.act(this.parentError, (libraryId, tag) => this.tags.removeParent(libraryId, tag.id, parent.id));
	}

	protected async addChild(name: string): Promise<void> {
		await this.act(this.childError, (libraryId, tag) => this.tags.addChild(libraryId, tag.id, name));
	}

	protected async removeChild(child: Tag): Promise<void> {
		await this.act(this.childError, (libraryId, tag) => this.tags.removeChild(libraryId, tag.id, child.id));
	}

	protected async delete(): Promise<void> {
		const details = this.current();
		const libraryId = this.libraryId();
		if (!details || libraryId === undefined || this.changing()) return;
		this.actionError.set(null);
		const here = this.visit.begin();
		if (!(await this.confirm(tagDeletion(details.tag, this.locale)))) return;
		const deleted = await attempt({ busy: this.changing, error: this.actionError, here }, () =>
			this.tags.delete(libraryId, details.tag.id),
		);
		if (!here()) return this.reloadIfOpen(details.tag);
		if (deleted) await this.router.navigate(['/libraries', libraryId, 'tags'], { replaceUrl: true });
	}

	private merging(tag: Tag, into: Tag): BigChange {
		const images = tag.count === 1 ? 'the image' : `the ${count(tag.count, this.locale, 'image')}`;
		const gives = tag.count > 0 ? `gives ${images} tagged ${tag.name} the tag ${into.name} instead, ` : '';
		return {
			title: `Merge ${tag.name} into ${into.name}?`,
			description: `There's already a tag called ${into.name}. Merging ${gives}moves its aliases and implications to ${into.name}, and makes ${tag.name} an alias of it. It can't be undone.`,
			confirm: 'Merge',
		};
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

	private reloadIfOpen(tag: Tag): void {
		if (this.tagId() === tag.id) this.reloadDetails();
	}

	private showMerged(libraryId: string, tag: Tag, merged: TagDetails): void {
		if (merged.tag.id === tag.id) this.showNamed(merged);
		else void this.router.navigate(['/libraries', libraryId, 'tags', merged.tag.id], { replaceUrl: true });
	}

	private showNamed(details: TagDetails): void {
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
		const here = this.visit.begin();
		const done = await attempt({ error, here }, () => action(libraryId, details.tag));
		if (done) this.reloadIfOpen(details.tag);
		return done && here();
	}
}
