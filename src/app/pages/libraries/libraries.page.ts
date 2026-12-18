import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { injectAddLibrary } from '@app/components/add-library-dialog/add-library-dialog';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LoadError } from '@app/components/load-error/load-error';
import { Library } from '@app/models/library';
import { LibrariesService } from '@app/services/libraries.service';
import { apiErrorMessage } from '@app/shared/api';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideFolderPlus, lucideImages } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { LibrarySummary } from './library-summary';

@Component({
	selector: 'kura-libraries-page',
	imports: [RouterLink, NgIcon, EmptyState, LibrarySummary, LoadError, HlmButtonImports, HlmSkeletonImports],
	providers: [provideIcons({ lucideFolderPlus, lucideImages })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	templateUrl: './libraries.page.html',
})
export class LibrariesPage {
	private readonly service = inject(LibrariesService);

	protected readonly libraries = this.service.libraries;
	protected readonly add = injectAddLibrary();
	protected readonly removeError = signal<string | null>(null);

	protected async remove(library: Library): Promise<void> {
		this.removeError.set(null);
		try {
			await this.service.remove(library.id);
		} catch (error) {
			this.removeError.set(apiErrorMessage(error));
		}
	}
}
