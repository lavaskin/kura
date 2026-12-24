import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal, LOCALE_ID, signal, WritableSignal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Library, LibraryChange } from '@app/models/library';
import { LibrariesService } from '@app/services/libraries.service';
import { SuggestionsService } from '@app/services/suggestions.service';
import { apiErrorMessage } from '@app/shared/api';
import { count } from '@app/shared/count-pipe';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideSearch } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';

@Component({
	selector: 'section[kura-suggestion-settings]',
	imports: [NgIcon, RouterLink, HlmButtonImports, HlmSwitchImports, HlmToggleGroupImports],
	providers: [provideIcons({ lucideSearch })],
	changeDetection: ChangeDetectionStrategy.OnPush,
	host: { class: 'flex flex-col gap-4 rounded-lg border bg-card p-4', 'aria-labelledby': 'suggestions-settings-heading' },
	templateUrl: './suggestion-settings.html',
})
export class SuggestionSettings {
	readonly library = input.required<Library>();

	private readonly libraries = inject(LibrariesService);
	private readonly suggestions = inject(SuggestionsService);
	private readonly locale = inject(LOCALE_ID);

	protected readonly from = linkedSignal(() => this.library().lookUpFrom);
	protected readonly automatically = linkedSignal(() => this.library().lookUpAutomatically);
	protected readonly existingOnly = linkedSignal(() => this.library().suggestExistingOnly);
	protected readonly error = signal<string | null>(null);
	protected readonly summary = computed(() => {
		const { lookingUp, lastLookUp } = this.library();
		if (lookingUp) return `Looking up ${count(lookingUp.images, this.locale, 'image')}.`;
		if (!lastLookUp) return "Asks about the images kura hasn't asked about yet.";
		if (lastLookUp.images === 0) return 'Every image has been looked up already.';
		return `Looked up ${count(lastLookUp.images, this.locale, 'image')}, and found ${count(lastLookUp.found, this.locale, 'image')} with something to suggest.`;
	});

	protected setFrom(value: unknown): Promise<void> {
		if (value !== 'inbox' && value !== 'all') return Promise.resolve();
		return this.save(this.from, value, { lookUpFrom: value }, () => this.library().lookUpFrom);
	}

	protected setAutomatically(automatically: boolean): Promise<void> {
		return this.save(this.automatically, automatically, { lookUpAutomatically: automatically }, () => this.library().lookUpAutomatically);
	}

	protected setExistingOnly(existingOnly: boolean): Promise<void> {
		return this.save(this.existingOnly, existingOnly, { suggestExistingOnly: existingOnly }, () => this.library().suggestExistingOnly);
	}

	protected lookUp(): Promise<boolean> {
		return this.attempt(() => this.suggestions.lookUp(this.library().id));
	}

	private async save<T>(field: WritableSignal<T>, value: T, change: LibraryChange, current: () => T): Promise<void> {
		field.set(value);
		if (!(await this.attempt(() => this.libraries.change(this.library().id, change)))) field.set(current());
	}

	private async attempt(task: () => Promise<void>): Promise<boolean> {
		this.error.set(null);
		try {
			await task();
			return true;
		} catch (error) {
			this.error.set(apiErrorMessage(error));
			return false;
		}
	}
}
