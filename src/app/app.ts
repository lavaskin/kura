import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { IndexingProgress } from '@app/components/indexing-progress/indexing-progress';
import { LibrarySwitcher } from '@app/components/library-switcher/library-switcher';
import { LibrariesService } from '@app/services/libraries.service';
import { StatusService } from '@app/services/status.service';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

@Component({
	selector: 'kura-root',
	imports: [RouterOutlet, RouterLink, IndexingProgress, LibrarySwitcher, HlmSkeletonImports],
	templateUrl: './app.html',
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-h-dvh flex-col' },
})
export class App {
	protected readonly status = inject(StatusService).status;
	protected readonly indexing = inject(LibrariesService).indexing;
}
