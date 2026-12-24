import { DOCUMENT } from '@angular/common';
import { inject, Injectable, Signal, signal } from '@angular/core';

function matching(query: string): Signal<boolean> {
	const media = inject(DOCUMENT).defaultView?.matchMedia(query);
	const matches = signal(media?.matches ?? false);
	media?.addEventListener('change', (event) => matches.set(event.matches));
	return matches.asReadonly();
}

@Injectable({ providedIn: 'root' })
export class PhoneWidth {
	readonly phone = matching('(width < 48rem)');
	readonly wide = matching('(width >= 37.5rem)');
}
