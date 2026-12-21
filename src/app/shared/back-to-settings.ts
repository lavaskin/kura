import { computed, inject, Signal } from '@angular/core';
import { Router } from '@angular/router';
import { Library } from '@app/models/library';

export interface BackToSettingsState {
	backToSettings?: boolean;
}

export interface BackLink {
	route: string[];
	label: string;
}

export const BACK_TO_SETTINGS: BackToSettingsState = { backToSettings: true };

export function injectBackLink(library: Signal<Library | undefined>): Signal<BackLink> {
	const router = inject(Router);
	const fromSettings = computed(() => (router.lastSuccessfulNavigation()?.extras.state as BackToSettingsState | undefined)?.backToSettings === true);
	return computed(() => {
		const id = library()?.id ?? '';
		return fromSettings() ? { route: ['/libraries', id, 'settings'], label: 'Settings' } : { route: ['/libraries', id], label: library()?.name ?? '' };
	});
}
