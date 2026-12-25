import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, inject, input, linkedSignal, output, signal, untracked } from '@angular/core';
import { EmptyState } from '@app/components/empty-state/empty-state';
import { SimilarPair } from '@app/models/duplicate';
import { Library } from '@app/models/library';
import { LibraryImage } from '@app/models/library-image';
import { LibrariesService } from '@app/services/libraries.service';
import { apiErrorMessage } from '@app/shared/api';
import { CountPipe } from '@app/shared/count-pipe';
import { provideIcons } from '@ng-icons/core';
import { lucideCopyCheck } from '@ng-icons/lucide';
import { HlmSliderImports } from '@spartan-ng/helm/slider';
import { keepSimilarId, notDuplicatesId, SimilarPairCard } from './similar-pair';

const LEAST_ALIKE = 70;
const SAVE_CUTOFF_AFTER_MS = 400;

export interface KeptSimilarChoice {
	pair: SimilarPair;
	image: LibraryImage;
}

@Component({
	selector: 'section[kura-similar-images]',
	imports: [CountPipe, EmptyState, HlmSliderImports, SimilarPairCard],
	providers: [provideIcons({ lucideCopyCheck })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-4', 'aria-labelledby': 'similar-heading' },
	templateUrl: './similar-images.html',
})
export class SimilarImages {
	readonly library = input.required<Library>();
	readonly pairs = input.required<SimilarPair[]>();
	readonly safe = input(false);
	readonly acting = input(false);
	readonly kept = output<KeptSimilarChoice>();
	readonly notDuplicates = output<SimilarPair>();

	private readonly libraries = inject(LibrariesService);

	private readonly savedCutoff = computed(() => this.library().similarAlike);
	protected readonly cutoff = linkedSignal<{ id: string; saved: number }, number>({
		source: () => ({ id: this.library().id, saved: this.savedCutoff() }),
		computation: (source, previous) => (previous !== undefined && previous.source.id === source.id ? previous.value : source.saved),
	});
	protected readonly cutoffError = signal<string | null>(null);
	protected readonly leastAlike = LEAST_ALIKE;
	readonly shown = computed(() => this.pairs().filter((pair) => pair.alike >= this.cutoff()));
	private saving = false;
	private unsaved = false;

	constructor() {
		effect((onCleanup) => {
			const cutoff = this.cutoff();
			this.unsaved = cutoff !== untracked(() => this.savedCutoff());
			if (!this.unsaved) return;
			const timer = setTimeout(() => void this.saveCutoff(), SAVE_CUTOFF_AFTER_MS);
			onCleanup(() => clearTimeout(timer));
		});
		inject(DestroyRef).onDestroy(() => {
			if (this.unsaved) void this.saveCutoff();
		});
	}

	controlAt(index: number, kind: 'keepSimilar' | 'notDuplicates'): string | null {
		const shown = this.shown();
		const next = shown[index] ?? shown[index - 1];
		if (!next) return null;
		return kind === 'notDuplicates' ? notDuplicatesId(next) : keepSimilarId(next, next.suggested);
	}

	protected setCutoff(value: number[]): void {
		if (value.length > 0) this.cutoff.set(value[0]);
	}

	private async saveCutoff(): Promise<void> {
		this.unsaved = false;
		if (this.saving) return;
		this.saving = true;
		this.cutoffError.set(null);
		const id = this.library().id;
		let sent = this.savedCutoff();
		try {
			while (this.library().id === id && this.cutoff() !== sent) {
				sent = this.cutoff();
				await this.libraries.change(id, { similarAlike: sent });
			}
		} catch (error) {
			this.cutoff.set(this.savedCutoff());
			this.cutoffError.set(apiErrorMessage(error));
		} finally {
			this.saving = false;
		}
	}
}
