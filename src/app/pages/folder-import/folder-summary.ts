import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { TypedTagName } from '@app/components/typed-tag-name/typed-tag-name';
import { FolderGives } from '@app/models/folder';
import { ratingsLabel } from '@app/shared/tags';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';

@Component({
	selector: 'kura-folder-summary',
	imports: [TypedTagName, HlmBadgeImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-w-0 flex-wrap items-center gap-x-3 gap-y-1' },
	template: `
		@for (tag of gives().tags; track tag.name) {
			<kura-typed-tag-name [libraryId]="libraryId()" [tag]="tag" />
		}
		@if (ratings()) {
			<span hlmBadge variant="outline">{{ ratings() }}</span>
		}
		@if (gives().inbox) {
			<span hlmBadge variant="secondary">Inbox</span>
		}
	`,
})
export class FolderSummary {
	readonly libraryId = input.required<string>();
	readonly gives = input.required<FolderGives>();

	protected readonly ratings = computed(() => ratingsLabel(this.gives().ratings));
}
