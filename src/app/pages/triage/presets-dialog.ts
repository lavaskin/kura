import { DOCUMENT } from '@angular/common';
import { afterNextRender, ChangeDetectionStrategy, Component, computed, effect, ElementRef, inject, Injector, signal, untracked, viewChild, viewChildren } from '@angular/core';
import { RemovableChip } from '@app/components/removable-chip/removable-chip';
import { LeftOutTag, TagField } from '@app/components/tag-field/tag-field';
import { CategoriesService } from '@app/services/categories.service';
import { PresetsService } from '@app/services/presets.service';
import { apiErrorMessage } from '@app/shared/api';
import { injectRefocusIfLost } from '@app/shared/focus-lost';
import { NUMBER_KEYS } from '@app/shared/keys';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmLabelImports } from '@spartan-ng/helm/label';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';

interface PresetsContext {
	libraryId: string;
}

@Component({
	selector: 'kura-presets-dialog',
	imports: [RemovableChip, TagField, HlmButtonImports, HlmDialogImports, HlmLabelImports, HlmSkeletonImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './presets-dialog.html',
})
export class PresetsDialog {
	protected readonly dialog = inject(BrnDialogRef);
	private readonly document = inject(DOCUMENT);
	private readonly injector = inject(Injector);
	private readonly context = injectBrnDialogContext<PresetsContext>();

	protected readonly libraryId = this.context.libraryId;
	protected readonly categories = inject(CategoriesService).of(this.libraryId);
	protected readonly keys = NUMBER_KEYS;
	protected readonly presets = inject(PresetsService).of(this.libraryId);
	protected readonly byKey = this.presets.byKey;
	protected readonly failure = computed(() => {
		const error = this.presets.failed();
		return error ? apiErrorMessage(error) : '';
	});
	protected readonly presetTags = computed(() => this.presets.list().map((preset) => preset.tag));
	protected readonly onAKey = (tag: LeftOutTag): string => {
		const key = this.presets.list().find((preset) => preset.tag.id === tag.id)?.key;
		return `${tag.name} is on ${key} already. Enter moves it here.`;
	};
	private readonly chips = viewChildren(RemovableChip);
	private readonly doneButton = viewChild<ElementRef<HTMLButtonElement>>('done');
	private readonly retryButton = viewChild<ElementRef<HTMLButtonElement>>('retry');
	private readonly refocusIfLost = injectRefocusIfLost();
	protected readonly error = signal<string | null>(null);

	constructor() {
		if (this.presets.ready()) return;
		effect(() => {
			if (this.presets.ready()) untracked(() => this.focusFirst());
		});
	}

	protected async reload(): Promise<void> {
		await this.presets.reload();
		if (this.presets.failed()) this.refocusIfLost(() => this.retryButton()?.nativeElement.focus());
	}

	protected async set(key: number, name: string): Promise<void> {
		if (await this.change(() => this.presets.set(key, name))) {
			const next = NUMBER_KEYS.find((other) => other > key && !this.byKey().has(other));
			if (next !== undefined) {
				this.focusField(next);
			} else {
				this.focusChip(key);
			}
		}
	}

	protected async remove(key: number): Promise<void> {
		if (await this.change(() => this.presets.remove(key))) this.focusField(key);
	}

	private async change(request: () => Promise<void>): Promise<boolean> {
		this.error.set(null);
		try {
			await request();
			return true;
		} catch (error) {
			this.error.set(apiErrorMessage(error));
			return false;
		}
	}

	private focusFirst(): void {
		const empty = NUMBER_KEYS.find((key) => !this.byKey().has(key));
		if (empty !== undefined) {
			this.focusField(empty);
		} else {
			this.focusChip(NUMBER_KEYS[0]);
		}
	}

	private focusField(key: number): void {
		afterNextRender(() => this.document.getElementById(`preset-field-${key}`)?.focus(), { injector: this.injector });
	}

	private focusChip(key: number): void {
		afterNextRender(
			() => {
				const index = NUMBER_KEYS.filter((other) => this.byKey().has(other)).indexOf(key);
				const chip = index >= 0 ? this.chips()[index] : undefined;
				(chip ?? this.doneButton()?.nativeElement)?.focus();
			},
			{ injector: this.injector },
		);
	}
}

export function injectPresetsDialog(): (libraryId: string, closedTo: HTMLElement) => void {
	const dialogs = inject(HlmDialogService);
	return (libraryId, closedTo) => dialogs.open<void, PresetsContext>(PresetsDialog, { context: { libraryId }, restoreFocus: closedTo });
}
