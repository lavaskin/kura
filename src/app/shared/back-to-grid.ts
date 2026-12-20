import { Location } from '@angular/common';
import { inject } from '@angular/core';
import { Router } from '@angular/router';

export interface BackToGridState {
	closeGoesBack?: boolean;
}

export const CLOSE_GOES_BACK: BackToGridState = { closeGoesBack: true };

export function injectBackToGrid(libraryId: () => string): () => void {
	const location = inject(Location);
	const router = inject(Router);
	return () => {
		if ((location.getState() as BackToGridState | null)?.closeGoesBack) {
			location.back();
		} else {
			void router.navigate(['/libraries', libraryId()], { queryParamsHandling: 'preserve' });
		}
	};
}
