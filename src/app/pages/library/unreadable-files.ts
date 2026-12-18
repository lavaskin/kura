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
	templateUrl: './unreadable-files.html',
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
