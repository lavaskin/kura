import { Component, computed, inject, input, linkedSignal, LOCALE_ID, signal, WritableSignal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { SectionCard } from '@app/components/section-card/section-card';
import { SwitchRow } from '@app/components/switch-row/switch-row';
import { Library, LibraryChange } from '@app/models/library';
import { LibrariesService } from '@app/services/libraries.service';
import { SuggestionsService } from '@app/services/suggestions.service';
import { attempt, saveChoice } from '@app/shared/api';
import { count } from '@app/shared/count-pipe';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideSearch } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';

@Component({
	selector: 'kura-suggestion-settings',
	imports: [NgIcon, RouterLink, SectionCard, SwitchRow, HlmButtonImports, HlmSwitchImports, HlmToggleGroupImports],
	providers: [provideIcons({ lucideSearch })],
	host: { class: 'block' },
	templateUrl: './suggestion-settings.html',
})
export class SuggestionSettings {
	readonly library = input.required<Library>();

	private readonly libraries = inject(LibrariesService);
	private readonly suggestions = inject(SuggestionsService);
	private readonly locale = inject(LOCALE_ID);

	protected readonly enabled = linkedSignal(() => this.library().suggestions);
	protected readonly from = linkedSignal(() => this.library().lookUpFrom);
	protected readonly automatically = linkedSignal(() => this.library().lookUpAutomatically);
	protected readonly existingOnly = linkedSignal(() => this.library().suggestExistingOnly);
	protected readonly error = signal<string | null>(null);
	protected readonly shownError = computed(() => this.error() ?? this.library().lookUpError);
	protected readonly summary = computed(() => {
		const { lookingUp, lastLookUp } = this.library();
		if (lookingUp) return `Looking up ${count(lookingUp.images, this.locale, 'image')}.`;
		if (!lastLookUp) return "Asks about the images kura hasn't asked about yet.";
		if (lastLookUp.images === 0) return 'Every image has been looked up already.';
		return `Looked up ${count(lastLookUp.images, this.locale, 'image')}, and found ${count(lastLookUp.found, this.locale, 'image')} with something to suggest.`;
	});

	protected setEnabled(suggestions: boolean): Promise<void> {
		return this.save(this.enabled, suggestions, { suggestions }, () => this.library().suggestions);
	}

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
		return attempt({ error: this.error }, () => this.suggestions.lookUp(this.library().id));
	}

	private save<T>(field: WritableSignal<T>, value: T, change: LibraryChange, saved: () => T): Promise<void> {
		return saveChoice({ field, saved, error: this.error }, value, () => this.libraries.change(this.library().id, change));
	}
}
