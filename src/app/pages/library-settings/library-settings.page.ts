import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, resource } from '@angular/core';
import { RouterLink } from '@angular/router';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LibraryFallback } from '@app/components/library-fallback/library-fallback';
import { LoadError } from '@app/components/load-error/load-error';
import { LibrariesService } from '@app/services/libraries.service';
import { BytesPipe } from '@app/shared/bytes-pipe';
import { injectOpenLibrary } from '@app/shared/open-library';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowLeft, lucideDatabaseBackup } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

@Component({
	selector: 'kura-library-settings-page',
	imports: [DatePipe, BytesPipe, RouterLink, NgIcon, EmptyState, LibraryFallback, LoadError, HlmButtonImports, HlmSkeletonImports],
	providers: [provideIcons({ lucideArrowLeft, lucideDatabaseBackup })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	templateUrl: './library-settings.page.html',
})
export class LibrarySettingsPage {
	readonly id = input.required<string>();

	private readonly service = inject(LibrariesService);

	protected readonly library = injectOpenLibrary(this.id);
	private readonly libraryId = computed(() => this.library()?.id);
	private readonly state = computed(() => this.library()?.state);

	protected readonly snapshots = resource({
		params: () => {
			const id = this.libraryId();
			return id === undefined ? undefined : { id, state: this.state() };
		},
		loader: ({ params }) => this.service.snapshots(params.id),
	});
}
