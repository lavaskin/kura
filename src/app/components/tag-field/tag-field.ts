import { DecimalPipe } from '@angular/common';
import {
	booleanAttribute,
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
import { injectTagCompletions } from '@app/shared/tag-completions';
import { categoryWords, normaliseName } from '@app/shared/tags';
import { TypedEnter } from '@app/shared/typed-enter';
import { BrnAutocomplete } from '@spartan-ng/brain/autocomplete';
import { HlmAutocompleteImports } from '@spartan-ng/helm/autocomplete';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

export interface LeftOutTag {
	id: number;
	name: string;
}

@Component({
	selector: 'kura-tag-field',
	imports: [DecimalPipe, HlmAutocompleteImports, HlmSkeletonImports, TypedEnter],
	changeDetection: ChangeDetectionStrategy.OnPush,
	templateUrl: './tag-field.html',
})
export class TagField {
	readonly libraryId = input.required<string>();
	readonly inputId = input.required<string>();
	readonly placeholder = input('Add a tag…');
	readonly parentOf = input<number>();
	readonly childOf = input<number>();
	readonly existingOnly = input(false, { transform: booleanAttribute });
	readonly disabled = input(false, { transform: booleanAttribute });
	readonly except = input<readonly LeftOutTag[]>([]);
	readonly thereAlready = input<(tag: LeftOutTag) => string>();
	readonly added = output<string>();
	readonly removeLast = output<void>();
	readonly undo = output<void>();
	readonly left = output<void>();

	private readonly categoriesService = inject(CategoriesService);
	private readonly host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
	private readonly autocomplete = viewChild(BrnAutocomplete);
	protected readonly categories = computed(() => this.categoriesService.of(this.libraryId()));

	protected readonly text = signal('');
	private readonly completer = injectTagCompletions(() => {
		const typed = this.text().trim();
		return typed
			? {
					libraryId: this.libraryId(),
					typed,
					wordStart: 0,
					parentOf: this.parentOf(),
					childOf: this.childOf(),
					except: this.except().map((tag) => tag.id),
				}
			: null;
	});
	protected readonly completions = this.completer.tags;
	protected readonly loading = this.completer.loading;
	protected readonly nameOf = (completion: TagCompletion): string => completion.name;
	private readonly typedLeftOut = computed(() => {
		const typed = normaliseName(this.text());
		const colon = typed.indexOf(':');
		const prefix = colon > 0 ? typed.slice(0, colon) : null;
		const prefixed =
			prefix !== null &&
			this.categories()
				.list()
				.some((category) => category.name === prefix || category.prefixes.includes(prefix));
		const name = prefixed ? normaliseName(typed.slice(colon + 1)) : typed;
		return this.except().find((tag) => tag.name === name);
	});
	protected readonly hint = computed(() => {
		const leftOut = this.typedLeftOut();
		const thereAlready = this.thereAlready();
		if (leftOut && thereAlready) return thereAlready(leftOut);
		if (this.existingOnly()) return 'No tags match.';
		const categories = this.categories();
		const chosen = categories.default();
		if (!chosen) return 'No tags match. Enter makes a new tag.';
		const other = categories.list().find((category) => !category.default);
		const made = `No tags match. Enter makes a new ${categoryWords(chosen.name)} tag`;
		return other ? `${made}, or start with a category for another (${other.name}:).` : `${made}.`;
	});

	constructor() {
		effect(() => {
			if (this.text().trim() === '') untracked(() => this.autocomplete()?.close());
		});
	}

	focus(): void {
		this.host.querySelector('input')?.focus();
	}

	protected pick(completion: TagCompletion | null | undefined): void {
		if (!completion) return;
		this.add(completion.name);
	}

	protected addTyped(): void {
		const typed = this.text().trim();
		if (typed) this.add(typed);
	}

	protected keydown(event: KeyboardEvent): void {
		if (event.key === 'Escape') {
			this.autocomplete()?.resetValue();
			(event.target as HTMLElement).blur();
			this.left.emit();
		} else if (event.key === 'Backspace' && this.text() === '') {
			if (!event.repeat) this.removeLast.emit();
		} else if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'z' && this.text() === '') {
			event.preventDefault();
			if (!event.repeat) this.undo.emit();
		}
	}

	private add(name: string): void {
		this.autocomplete()?.resetValue();
		const input = this.host.querySelector('input');
		if (input) input.value = '';
		this.completer.clear();
		this.added.emit(name);
	}
}
