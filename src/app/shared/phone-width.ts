import { DOCUMENT } from '@angular/common';
import { inject, Injectable, Signal, signal } from '@angular/core';
import { ButtonVariants } from '@spartan-ng/helm/button';

export type ButtonSize = NonNullable<ButtonVariants['size']>;

const TAPPABLE = {
	xs: 'lg',
	sm: 'lg',
	default: 'lg',
	lg: 'lg',
	'icon-xs': 'icon-lg',
	'icon-sm': 'icon-lg',
	icon: 'icon-lg',
	'icon-lg': 'icon-lg',
} as const satisfies Record<ButtonSize, ButtonSize>;

function matching(query: string): Signal<boolean> {
	const media = inject(DOCUMENT).defaultView?.matchMedia?.(query);
	const matches = signal(media?.matches ?? false);
	media?.addEventListener('change', (event) => matches.set(event.matches));
	return matches.asReadonly();
}

@Injectable({ providedIn: 'root' })
export class PhoneWidth {
	readonly phone = matching('(width < 48rem)');
	readonly widePhone = matching('(width >= 37.5rem)');

	readonly buttonSize = <Size extends ButtonSize>(desktop: Size): Size | (typeof TAPPABLE)[Size] => (this.phone() ? TAPPABLE[desktop] : desktop);
}
