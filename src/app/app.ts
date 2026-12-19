import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { IndexingProgress } from '@app/components/indexing-progress/indexing-progress';
import { LibrarySwitcher } from '@app/components/library-switcher/library-switcher';
import { LibrariesService } from '@app/services/libraries.service';
import { SafeModeService } from '@app/services/safe-mode.service';
import { StatusService } from '@app/services/status.service';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';

@Component({
	selector: 'kura-root',
	imports: [RouterOutlet, RouterLink, IndexingProgress, LibrarySwitcher, HlmLabelImports, HlmSkeletonImports, HlmSwitchImports],
	templateUrl: './app.html',
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex h-dvh flex-col' },
})
export class App {
	protected readonly status = inject(StatusService).status;
	protected readonly indexing = inject(LibrariesService).indexing;
	protected readonly safeMode = inject(SafeModeService);
}
