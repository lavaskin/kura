import { DecimalPipe } from '@angular/common';
import { afterNextRender, ChangeDetectionStrategy, Component, computed, effect, inject, Injector, input, linkedSignal, output, signal, viewChild } from '@angular/core';
import { RemovableChip } from '@app/components/removable-chip/removable-chip';
import { TagEditor } from '@app/components/tag-editor/tag-editor';
import { TagField } from '@app/components/tag-field/tag-field';
import { TypedTagName } from '@app/components/typed-tag-name/typed-tag-name';
import { ImageDetails } from '@app/models/library-image';
import { SuggestedTag, SuggestionChoice } from '@app/models/suggestion';
import { CategoriesService } from '@app/services/categories.service';
import { LibrariesService } from '@app/services/libraries.service';
import { SessionService } from '@app/services/session.service';
import { ImageEdits } from '@app/shared/image-edits';
import { sourceLink } from '@app/shared/image-source';
import { PhoneWidth } from '@app/shared/phone-width';
import { RemovalFocusImports } from '@app/shared/removal-focus';
import { anySuggestions, everySuggestion, waitingSuggestions } from '@app/shared/suggestions';
import { RATING_LABELS, tagGroups } from '@app/shared/tags';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronRight, lucidePlus, lucideTags } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCollapsibleImports } from '@spartan-ng/helm/collapsible';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';

const OPEN_KEY = 'kura.suggestionsOpen';

@Component({
	selector: 'kura-image-suggestions',
	imports: [DecimalPipe, NgIcon, RemovableChip, RemovalFocusImports, TagField, TypedTagName, HlmBadgeImports, HlmButtonImports, HlmCollapsibleImports, HlmLabelImports, HlmTooltipImports],
	providers: [provideIcons({ lucideChevronRight, lucidePlus, lucideTags })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'empty:hidden' },
	templateUrl: './image-suggestions.html',
})
export class ImageSuggestionsPanel {
	readonly libraryId = input.required<string>();
	readonly details = input.required<ImageDetails>();
	readonly edits = input.required<ImageEdits>();
	readonly ready = input(true);
	readonly left = output();

	protected readonly editor = inject(TagEditor);
	private readonly categories = inject(CategoriesService);
	private readonly libraries = inject(LibrariesService);
	private readonly injector = inject(Injector);
	private readonly thisPc = inject(SessionService).thisPc;
	private readonly field = viewChild(TagField);
	private readonly phoneWidth = inject(PhoneWidth);
	protected readonly phone = this.phoneWidth.phone;
	protected readonly buttonSize = this.phoneWidth.buttonSize;
	protected readonly ratingLabels = RATING_LABELS;

	protected readonly waiting = computed(() => waitingSuggestions(this.details()));
	protected readonly shown = computed(() => this.thisPc() && anySuggestions(this.waiting()));
	protected readonly waitingCount = computed(() => this.waiting().tags.length + (this.waiting().rating === null ? 0 : 1));
	protected readonly open = signal(localStorage.getItem(OPEN_KEY) === 'yes');
	protected readonly everything = computed(() => everySuggestion(this.waiting()));
	protected readonly existingOnly = computed(() => this.libraries.open()?.suggestExistingOnly ?? false);
	protected readonly known = computed<SuggestionChoice | null>(() => {
		const known = this.waiting().tags.filter((tag) => tag.tagId !== null);
		return known.length === 0 ? null : { suggestions: known.map((tag) => tag.id), rating: false };
	});
	protected readonly source = computed(() => {
		const source = this.details().source;
		return source === null ? null : sourceLink(source);
	});
	protected readonly groups = computed(() => {
		const categories = this.categories.of(this.libraryId());
		return tagGroups(this.waiting().tags, (categoryId) => categories.label(categoryId));
	});
	private readonly aliasingContext = computed(() => ({ imageId: this.details().image.id, tags: this.waiting().tags }));
	protected readonly aliasing = linkedSignal<{ imageId: number; tags: SuggestedTag[] }, SuggestedTag | null>({
		source: this.aliasingContext,
		computation: (current, previous) => {
			const chosen = previous?.value;
			if (!chosen || previous?.source.imageId !== current.imageId) return null;
			return current.tags.find((tag) => tag.id === chosen.id && tag.tagId === null) ?? null;
		},
	});

	constructor() {
		effect(() => localStorage.setItem(OPEN_KEY, this.open() ? 'yes' : 'no'));
	}

	protected async accept(choice: SuggestionChoice): Promise<void> {
		if (this.ready()) await this.edits().accept(choice);
	}

	protected async dismiss(choice: SuggestionChoice): Promise<void> {
		if (this.ready()) await this.edits().dismiss(choice);
	}

	protected startAliasing(tag: SuggestedTag): void {
		this.aliasing.set(tag);
		afterNextRender(() => this.field()?.focus(), { injector: this.injector });
	}

	protected stopAliasing(): void {
		this.aliasing.set(null);
		this.left.emit();
	}

	protected async acceptAs(tag: SuggestedTag, typed: string): Promise<void> {
		if (this.ready() && (await this.edits().acceptAs(tag.id, tag.name, typed)) && this.aliasing() === tag) this.stopAliasing();
	}
}
