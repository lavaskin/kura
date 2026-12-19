import { DOCUMENT } from '@angular/common';
import { afterNextRender, ChangeDetectionStrategy, Component, computed, inject, Injector, signal, WritableSignal } from '@angular/core';
import { RemovableChip } from '@app/components/removable-chip/removable-chip';
import { TagField } from '@app/components/tag-field/tag-field';
import { Preset } from '@app/models/preset';
import { CategoriesService } from '@app/services/categories.service';
import { PresetsService } from '@app/services/presets.service';
import { apiErrorMessage } from '@app/shared/api';
import { BrnDialogRef, injectBrnDialogContext } from '@spartan-ng/brain/dialog';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDialogImports, HlmDialogService } from '@spartan-ng/helm/dialog';
import { HlmLabelImports } from '@spartan-ng/helm/label';

export const PRESET_KEYS = [1, 2, 3, 4, 5, 6, 7, 8, 9] as const;

interface PresetsContext {
	libraryId: string;
	presets: WritableSignal<Preset[]>;
}

@Component({
	selector: 'kura-presets-dialog',
	imports: [RemovableChip, TagField, HlmButtonImports, HlmDialogImports, HlmLabelImports],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-6' },
	templateUrl: './presets-dialog.html',
})
export class PresetsDialog {
	protected readonly dialog = inject(BrnDialogRef);
	private readonly service = inject(PresetsService);
	private readonly document = inject(DOCUMENT);
	private readonly injector = inject(Injector);
	private readonly context = injectBrnDialogContext<PresetsContext>();

	protected readonly libraryId = this.context.libraryId;
	protected readonly categories = inject(CategoriesService).of(this.libraryId);
	protected readonly keys = PRESET_KEYS;
	protected readonly byKey = computed(() => new Map(this.context.presets().map((preset) => [preset.key, preset])));
	protected readonly error = signal<string | null>(null);

	protected async set(key: number, name: string): Promise<void> {
		if (await this.change(() => this.service.set(this.libraryId, key, name))) {
			const next = PRESET_KEYS.find((other) => other > key && !this.byKey().has(other));
			if (next !== undefined) this.focusField(next);
		}
	}

	protected async remove(key: number): Promise<void> {
		if (await this.change(() => this.service.remove(this.libraryId, key))) this.focusField(key);
	}

	private async change(request: () => Promise<Preset[]>): Promise<boolean> {
		this.error.set(null);
		try {
			this.context.presets.set(await request());
			return true;
		} catch (error) {
			this.error.set(apiErrorMessage(error));
			return false;
		}
	}

	private focusField(key: number): void {
		afterNextRender(() => this.document.getElementById(`preset-field-${key}`)?.focus(), { injector: this.injector });
	}
}

export function injectPresetsDialog(): (libraryId: string, presets: WritableSignal<Preset[]>) => void {
	const dialogs = inject(HlmDialogService);
	return (libraryId, presets) => dialogs.open<void, PresetsContext>(PresetsDialog, { context: { libraryId, presets } });
}
