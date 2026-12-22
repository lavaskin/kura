import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { BackgroundFailure } from '@app/components/background-failure/background-failure';
import { BackgroundProgress } from '@app/components/background-progress/background-progress';
import { LibrarySwitcher } from '@app/components/library-switcher/library-switcher';
import { LibrariesService } from '@app/services/libraries.service';
import { StatusService } from '@app/services/status.service';
import { SafeMode } from '@app/shared/safe-mode';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';

@Component({
	selector: 'kura-root',
	imports: [RouterOutlet, RouterLink, BackgroundFailure, BackgroundProgress, LibrarySwitcher, HlmLabelImports, HlmSkeletonImports, HlmSwitchImports],
	templateUrl: './app.html',
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex h-dvh flex-col' },
})
export class App {
	protected readonly status = inject(StatusService).status;
	protected readonly indexing = inject(LibrariesService).indexing;
	protected readonly importing = inject(LibrariesService).importing;
	protected readonly tidying = inject(LibrariesService).tidying;
	protected readonly failures = inject(LibrariesService).failures;
	protected readonly several = inject(LibrariesService).several;
	protected readonly safeMode = inject(SafeMode);
}
