import { ChangeDetectionStrategy, Component, computed, inject, input, resource, signal } from '@angular/core';
import { LoadError } from '@app/components/load-error/load-error';
import { Library } from '@app/models/library';
import { LibrariesService } from '@app/services/libraries.service';
import { CountPipe } from '@app/shared/count-pipe';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

@Component({
	selector: 'kura-unreadable-files',
	imports: [CountPipe, LoadError, HlmSkeletonImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	template: `
		<details class="rounded-lg border bg-card px-4 py-3" (toggle)="toggled($event)">
			<summary class="cursor-pointer rounded-sm text-sm text-destructive outline-none focus-visible:ring-3 focus-visible:ring-ring/50">
				Couldn't read {{ count() | count: 'file' }}
			</summary>
			<div class="flex flex-col gap-2 pt-4">
				@if (files.hasValue()) {
					<ul class="flex flex-col gap-2">
						@for (file of files.value(); track file.path) {
							<li class="flex gap-4 text-sm">
								<span class="min-w-0 flex-1 truncate">{{ file.path }}</span>
								<span class="shrink-0 text-muted-foreground">{{ file.reason }}</span>
							</li>
						}
					</ul>
				} @else if (files.error()) {
					<kura-load-error title="Couldn't load the list" [error]="files.error()" [level]="2" (retry)="files.reload()" />
				} @else {
					<hlm-skeleton class="h-5 w-full" />
					<hlm-skeleton class="h-5 w-2/3" />
				}
			</div>
		</details>
	`,
})
export class UnreadableFiles {
	readonly library = input.required<Library>();

	private readonly libraries = inject(LibrariesService);
	private readonly expanded = signal(false);
	private readonly id = computed(() => this.library().id);
	protected readonly count = computed(() => this.library().unreadableCount);

	protected readonly files = resource({
		params: () => (this.expanded() ? { id: this.id(), count: this.count() } : undefined),
		loader: ({ params }) => this.libraries.unreadable(params.id),
	});

	protected toggled(event: Event): void {
		this.expanded.set((event.target as HTMLDetailsElement).open);
	}
}
