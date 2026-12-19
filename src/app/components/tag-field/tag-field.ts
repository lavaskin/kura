import { DecimalPipe } from '@angular/common';
import {
	ChangeDetectionStrategy,
	Component,
	computed,
	ElementRef,
	effect,
	inject,
	input,
	output,
	signal,
	untracked,
	viewChild,
} from '@angular/core';
import { TagCompletion } from '@app/models/tag';
import { CategoriesService } from '@app/services/categories.service';
import { TagsService } from '@app/services/tags.service';
import { categoryWords, COLOUR_TEXT } from '@app/shared/tags';
import { BrnAutocomplete } from '@spartan-ng/brain/autocomplete';
import { HlmAutocompleteImports } from '@spartan-ng/helm/autocomplete';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

const COMPLETE_AFTER_MS = 100;

@Component({
	selector: 'kura-tag-field',
	imports: [DecimalPipe, HlmAutocompleteImports, HlmSkeletonImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	templateUrl: './tag-field.html',
})
export class TagField {
	readonly libraryId = input.required<string>();
	readonly inputId = input.required<string>();
	readonly placeholder = input('Add a tag…');
	readonly added = output<string>();
	readonly removeLast = output<void>();
	readonly undo = output<void>();
	readonly left = output<void>();

	private readonly tags = inject(TagsService);
	private readonly categoriesService = inject(CategoriesService);
	private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
	private readonly autocomplete = viewChild(BrnAutocomplete);
	private readonly categories = computed(() => this.categoriesService.of(this.libraryId()));

	protected readonly text = signal('');
	protected readonly completions = signal<TagCompletion[]>([]);
	protected readonly loading = signal(false);
	protected readonly nameOf = (completion: TagCompletion): string => completion.name;
	protected readonly hint = computed(() => {
		const categories = this.categories();
		const chosen = categories.default();
		if (!chosen) return 'No tags match. Enter makes a new tag.';
		const other = categories.list().find((category) => !category.default);
		const made = `No tags match. Enter makes a new ${categoryWords(chosen.name)} tag`;
		return other ? `${made}, or start with a category for another (${other.name}:).` : `${made}.`;
	});

	constructor() {
		effect((onCleanup) => {
			const typed = this.text().trim();
			const libraryId = this.libraryId();
			if (!typed) {
				this.completions.set([]);
				this.loading.set(false);
				untracked(() => this.autocomplete()?.close());
				return;
			}
			let cancelled = false;
			this.loading.set(untracked(this.completions).length === 0);
			const timer = setTimeout(async () => {
				try {
					const found = await this.tags.autocomplete(libraryId, typed);
					if (!cancelled) this.completions.set(found);
				} catch {
					if (!cancelled) this.completions.set([]);
				} finally {
					if (!cancelled) this.loading.set(false);
				}
			}, COMPLETE_AFTER_MS);
			onCleanup(() => {
				cancelled = true;
				clearTimeout(timer);
			});
		});
	}

	focus(): void {
		this.host.querySelector('input')?.focus();
	}

	protected colourOf(completion: TagCompletion): string {
		const category = this.categories().byId().get(completion.categoryId);
		return category ? COLOUR_TEXT[category.colour] : '';
	}

	protected pick(completion: TagCompletion | null | undefined): void {
		if (!completion) return;
		this.add(completion.name);
	}

	protected keydown(event: KeyboardEvent): void {
		const typed = this.text().trim();
		if (event.key === 'Enter') {
			if (typed) this.add(typed);
		} else if (event.key === 'Escape') {
			this.autocomplete()?.resetValue();
			(event.target as HTMLElement).blur();
			this.left.emit();
		} else if (event.key === 'Backspace' && this.text() === '') {
			this.removeLast.emit();
		} else if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'z' && this.text() === '') {
			event.preventDefault();
			this.undo.emit();
		}
	}

	private add(name: string): void {
		this.autocomplete()?.resetValue();
		const input = this.host.querySelector('input');
		if (input) input.value = '';
		this.completions.set([]);
		this.added.emit(name);
	}
}
