import { DOCUMENT } from '@angular/common';
import { ChangeDetectionStrategy, Component, Directive, effect, ElementRef, inject, input, output, viewChild } from '@angular/core';
import { FolderMark } from '@app/components/folder-mark/folder-mark';
import { ImpliedMark } from '@app/components/implied-mark/implied-mark';
import { TagLink } from '@app/components/tag-link/tag-link';
import { Tag } from '@app/models/tag';
import { BrowseQuery } from '@app/shared/browse-query';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideX } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';

let headings = 0;

function inOrder(elements: Iterable<HTMLElement>): HTMLElement[] {
	return [...elements].sort((a, b) => (a.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING ? -1 : 1));
}

@Directive({ selector: '[kuraTagRemovalFocus]' })
export class TagRemovalFocus {
	readonly field = input.required<{ focus(): void }>({ alias: 'kuraTagRemovalFocus' });

	private readonly document = inject(DOCUMENT);
	private readonly buttons = new Set<HTMLElement>();

	register(button: HTMLElement): () => void {
		this.buttons.add(button);
		return () => this.buttons.delete(button);
	}

	handles(element: Element): boolean {
		return element instanceof HTMLElement && this.buttons.has(element);
	}

	left(event: FocusEvent): void {
		const button = event.target;
		if (!(button instanceof HTMLElement) || event.relatedTarget !== null) return;
		const index = inOrder(new Set([...this.buttons, button]).values()).indexOf(button);
		queueMicrotask(() => {
			const active = this.document.activeElement;
			if (button.isConnected || (active !== null && active !== this.document.body)) return;
			const after = inOrder([...this.buttons].filter((other) => other.isConnected));
			(after[index] ?? after[index - 1] ?? this.field()).focus();
		});
	}
}

@Component({
	selector: 'kura-category-tags',
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-1' },
	template: `
		@if (label()) {
			<h4 class="text-xs text-muted-foreground" [id]="headingId">{{ label() }}</h4>
		}
		<ul class="flex flex-col gap-1" [attr.aria-labelledby]="label() ? headingId : null">
			<ng-content />
		</ul>
	`,
})
export class CategoryTags {
	readonly label = input.required<string>();

	protected readonly headingId = `category-tags-${++headings}`;
}

@Component({
	selector: 'li[kura-category-tag]',
	imports: [NgIcon, FolderMark, ImpliedMark, TagLink, HlmButtonImports],
	providers: [provideIcons({ lucideX })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-h-6 items-center gap-2 text-sm' },
	template: `
		<kura-tag-link class="flex-1" [libraryId]="libraryId()" [tag]="tag()" [browsing]="browsing()" />
		@if (fromFolder()) {
			<kura-folder-mark />
		}
		<ng-content />
		@if (removable()) {
			<button
				#remove
				hlmBtn
				variant="ghost"
				size="icon-xs"
				type="button"
				[attr.aria-label]="'Remove ' + tag().name"
				(click)="removed.emit()"
				(focusout)="removals?.left($event)"
			>
				<ng-icon name="lucideX" aria-hidden="true" />
			</button>
		} @else {
			<kura-implied-mark [impliedBy]="tag().impliedBy" />
		}
	`,
})
export class CategoryTag {
	readonly libraryId = input.required<string>();
	readonly tag = input.required<Pick<Tag, 'id' | 'name' | 'categoryId'> & { impliedBy: readonly string[] }>();
	readonly browsing = input.required<BrowseQuery>();
	readonly removable = input.required<boolean>();
	readonly fromFolder = input(false);
	readonly removed = output();

	protected readonly removals = inject(TagRemovalFocus, { optional: true });
	private readonly removeButton = viewChild<ElementRef<HTMLElement>>('remove');

	constructor() {
		effect((onCleanup) => {
			const button = this.removeButton()?.nativeElement;
			if (button && this.removals) onCleanup(this.removals.register(button));
		});
	}
}

export const CategoryTagsImports = [CategoryTags, CategoryTag, TagRemovalFocus] as const;
