import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, inject, input, resource } from '@angular/core';
import { RouterLink } from '@angular/router';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { LoadError } from '@app/components/load-error/load-error';
import { LibrariesService } from '@app/services/libraries.service';
import { BytesPipe } from '@app/shared/bytes-pipe';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideArrowLeft, lucideDatabaseBackup, lucideFolderX } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

@Component({
	selector: 'kura-library-settings-page',
	imports: [DatePipe, BytesPipe, RouterLink, NgIcon, EmptyState, LoadError, HlmButtonImports, HlmSkeletonImports],
	providers: [provideIcons({ lucideArrowLeft, lucideDatabaseBackup, lucideFolderX })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	templateUrl: './library-settings.page.html',
})
export class LibrarySettingsPage {
	readonly id = input.required<string>();

	private readonly service = inject(LibrariesService);

	protected readonly libraries = this.service.libraries;
	protected readonly library = computed(() =>
		this.libraries.hasValue() ? this.libraries.value().find((library) => library.id === this.id()) : undefined,
	);
	private readonly libraryId = computed(() => this.library()?.id);
	private readonly state = computed(() => this.library()?.state);

	protected readonly snapshots = resource({
		params: () => {
			const id = this.libraryId();
			return id === undefined ? undefined : { id, state: this.state() };
		},
		loader: ({ params }) => this.service.snapshots(params.id),
	});

	constructor() {
		effect(() => this.service.openId.set(this.id()));
		inject(DestroyRef).onDestroy(() => this.service.openId.set(null));
	}
}
