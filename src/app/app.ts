import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink, RouterOutlet } from '@angular/router';
import { StatusService } from '@app/services/status.service';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

@Component({
	selector: 'kura-root',
	imports: [RouterOutlet, RouterLink, HlmSkeletonImports],
	templateUrl: './app.html',
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex min-h-dvh flex-col' },
})
export class App {
	protected readonly status = inject(StatusService).status;
}
