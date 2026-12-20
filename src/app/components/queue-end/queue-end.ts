import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { CountPipe } from '@app/shared/count-pipe';
import { Ended, QueueWords } from '@app/shared/image-queue';
import { provideIcons } from '@ng-icons/core';
import { lucideCircleCheck, lucideInbox } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';

@Component({
	selector: 'kura-queue-end',
	imports: [CountPipe, EmptyState, HlmButtonImports],
	providers: [provideIcons({ lucideCircleCheck, lucideInbox })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-1 flex-col' },
	templateUrl: './queue-end.html',
})
export class QueueEnd {
	readonly ended = input.required<Ended>();
	readonly words = input.required<QueueWords>();
	readonly done = input.required<number>();
	readonly emptyTitle = input.required<string>();
	readonly restart = output<void>();
	readonly close = output<void>();
}
