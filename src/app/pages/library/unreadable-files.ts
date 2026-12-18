import { DecimalPipe } from '@angular/common';
import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { Library, UnreadableFile } from '@app/models/library';
import { API, apiErrorMessage } from '@app/shared/api';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

@Component({
	selector: 'kura-unreadable-files',
	imports: [DecimalPipe, HlmSkeletonImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	template: `
		<details class="rounded-lg border bg-card px-4 py-3" (toggle)="toggled($event)">
			<summary class="cursor-pointer rounded-sm text-sm text-destructive outline-none focus-visible:ring-3 focus-visible:ring-ring/50">
				Couldn't read {{ count() | number }} {{ count() === 1 ? 'file' : 'files' }}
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
					<p class="text-sm text-destructive">{{ errorMessage() }}</p>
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

	protected readonly count = computed(() => this.library().unreadableCount);
	protected readonly expanded = signal(false);
	protected readonly files = httpResource<UnreadableFile[]>(() =>
		this.expanded()
			? { url: `${API}/libraries/${encodeURIComponent(this.library().id)}/unreadable`, params: { count: this.count() } }
			: undefined,
	);
	protected readonly errorMessage = computed(() => apiErrorMessage(this.files.error()));

	protected toggled(event: Event): void {
		this.expanded.set((event.target as HTMLDetailsElement).open);
	}
}
