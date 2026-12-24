import { ChangeDetectionStrategy, Component, inject, input, output } from '@angular/core';
import { FolderMark } from '@app/components/folder-mark/folder-mark';
import { ImpliedMark } from '@app/components/implied-mark/implied-mark';
import { TagLink } from '@app/components/tag-link/tag-link';
import { Tag } from '@app/models/tag';
import { SessionService } from '@app/services/session.service';
import { BrowseQuery } from '@app/shared/browse-query';
import { PhoneWidth } from '@app/shared/phone-width';
import { RemovalFocus, Removable } from '@app/shared/removal-focus';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideX } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';

let headings = 0;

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
	imports: [NgIcon, FolderMark, ImpliedMark, TagLink, Removable, HlmButtonImports],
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
			@if (thisPc()) {
				<button
					hlmBtn
					kuraRemovable
					variant="ghost"
					[size]="buttonSize('icon-xs')"
					type="button"
					[attr.aria-label]="'Remove ' + tag().name"
					(click)="removed.emit()"
				>
					<ng-icon name="lucideX" aria-hidden="true" />
				</button>
			}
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

	protected readonly thisPc = inject(SessionService).thisPc;
	protected readonly buttonSize = inject(PhoneWidth).buttonSize;
}

export const CategoryTagsImports = [CategoryTags, CategoryTag, RemovalFocus] as const;
