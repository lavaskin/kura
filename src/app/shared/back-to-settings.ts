import { computed, inject, Signal } from '@angular/core';
import { Router } from '@angular/router';

export interface BackToSettingsState {
	backToSettings?: boolean;
}

export const BACK_TO_SETTINGS: BackToSettingsState = { backToSettings: true };

export function injectBackToSettings(): Signal<boolean> {
	const router = inject(Router);
	return computed(() => (router.lastSuccessfulNavigation()?.extras.state as BackToSettingsState | undefined)?.backToSettings === true);
}
