import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { Tag } from '@app/models/tag';
import { CategoriesService } from '@app/services/categories.service';
import { CachedList } from '@app/services/per-library';
import { apiErrorMessage } from '@app/shared/api';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCheck, lucidePencil } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';

export interface KeyedTag {
	key: number;
	tag: Tag;
}

export interface KeyPressed {
	key: number;
	shiftKey: boolean;
}

@Component({
	selector: 'footer[kura-tag-keys-bar]',
	imports: [DecimalPipe, NgIcon, HlmButtonImports, HlmSkeletonImports, HlmTooltipImports],
	providers: [provideIcons({ lucideCheck, lucidePencil })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex h-14 shrink-0 items-center gap-2 border-t px-4' },
	templateUrl: './tag-keys-bar.html',
})
export class TagKeysBar {
	readonly libraryId = input.required<string>();
	readonly name = input.required<string>();
	readonly tags = input.required<Pick<CachedList<KeyedTag>, 'list' | 'ready' | 'failed' | 'reload'>>();
	readonly given = input.required<ReadonlySet<number>>();
	readonly counts = input<ReadonlyMap<number, number> | null>(null);
	readonly toggles = input(false);
	readonly disabled = input(false);
	readonly empty = input.required<string>();
	readonly pressed = output<KeyPressed>();
	readonly edit = output<void>();

	private readonly categoriesService = inject(CategoriesService);

	protected readonly categories = computed(() => this.categoriesService.of(this.libraryId()));
	protected readonly noun = computed(() => this.name().toLowerCase());
	protected readonly failure = computed(() => {
		const error = this.tags().failed();
		return error ? apiErrorMessage(error) : '';
	});
	protected readonly shortened = signal<ReadonlySet<number>>(new Set());

	protected measure(key: number, name: HTMLElement): void {
		const short = name.scrollWidth > name.clientWidth;
		if (short === this.shortened().has(key)) return;
		this.shortened.update((keys) => {
			const next = new Set(keys);
			if (short) {
				next.add(key);
			} else {
				next.delete(key);
			}
			return next;
		});
	}
}
