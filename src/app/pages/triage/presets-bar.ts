import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { Preset } from '@app/models/preset';
import { CategoriesService } from '@app/services/categories.service';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCheck, lucidePencil } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTooltipImports } from '@spartan-ng/helm/tooltip';

@Component({
	selector: 'footer[kura-presets-bar]',
	imports: [NgIcon, HlmButtonImports, HlmSkeletonImports, HlmTooltipImports],
	providers: [provideIcons({ lucideCheck, lucidePencil })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex h-14 shrink-0 items-center gap-2 border-t px-4' },
	templateUrl: './presets-bar.html',
})
export class PresetsBar {
	readonly libraryId = input.required<string>();
	readonly presets = input.required<readonly Preset[]>();
	readonly loaded = input.required<boolean>();
	readonly error = input<unknown>(null);
	readonly given = input.required<ReadonlySet<number>>();
	readonly disabled = input(false);
	readonly toggled = output<number>();
	readonly edit = output<void>();
	readonly retry = output<void>();

	private readonly categoriesService = inject(CategoriesService);

	protected readonly categories = computed(() => this.categoriesService.of(this.libraryId()));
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
