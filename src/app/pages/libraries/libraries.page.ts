import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { injectAddLibrary } from '@app/components/add-library-dialog/add-library-dialog';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LibrarySummary } from '@app/components/library-summary/library-summary';
import { LoadError } from '@app/components/load-error/load-error';
import { Library } from '@app/models/library';
import { LibrariesService } from '@app/services/libraries.service';
import { apiErrorMessage } from '@app/shared/api';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideFolderPlus, lucideImages } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

@Component({
	selector: 'kura-libraries-page',
	imports: [RouterLink, NgIcon, EmptyState, LibrarySummary, LoadError, HlmButtonImports, HlmSkeletonImports],
	providers: [provideIcons({ lucideFolderPlus, lucideImages })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	template: `
		@if (libraries.hasValue()) {
			@if (libraries.value().length === 0) {
				<kura-empty-state
					icon="lucideImages"
					title="No libraries yet"
					description="A library is a folder of images. Add one, and kura indexes everything in it."
				>
					<button hlmBtn type="button" (click)="add()">
						<ng-icon name="lucideFolderPlus" aria-hidden="true" />
						Add a library
					</button>
				</kura-empty-state>
			} @else {
				<div class="mx-auto flex w-full max-w-5xl flex-col gap-6 p-6">
					<div class="flex items-center justify-between gap-4">
						<h1 class="text-title font-semibold">Libraries</h1>
						<button hlmBtn type="button" (click)="add()">
							<ng-icon name="lucideFolderPlus" aria-hidden="true" />
							Add a library
						</button>
					</div>
					@if (removeError()) {
						<p class="text-sm text-destructive">{{ removeError() }}</p>
					}
					<ul class="flex flex-col gap-2">
						@for (library of libraries.value(); track library.id) {
							<li class="flex items-center gap-4 rounded-lg border bg-card p-4">
								<a
									class="flex min-w-0 flex-1 flex-col gap-1 rounded-md outline-none focus-visible:ring-3 focus-visible:ring-ring/50"
									[routerLink]="['/libraries', library.id]"
								>
									<span class="truncate text-sm font-semibold">{{ library.name }}</span>
									<span class="truncate text-xs text-muted-foreground">{{ library.path }}</span>
								</a>
								<kura-library-summary [library]="library" />
								<button
									hlmBtn
									variant="ghost"
									size="sm"
									type="button"
									[attr.aria-label]="'Remove ' + library.name + ' from kura'"
									(click)="remove(library)"
								>
									Remove
								</button>
							</li>
						}
					</ul>
				</div>
			}
		} @else if (libraries.error()) {
			<kura-load-error title="Couldn't load the libraries" [error]="libraries.error()" (retry)="libraries.reload()" />
		} @else {
			<div class="mx-auto flex w-full max-w-5xl flex-col gap-6 p-6">
				<hlm-skeleton class="h-8 w-40" />
				<hlm-skeleton class="h-18 w-full" />
				<hlm-skeleton class="h-18 w-full" />
			</div>
		}
	`,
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
