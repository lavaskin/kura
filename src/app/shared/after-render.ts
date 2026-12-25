import { afterNextRender, DestroyRef, inject, Injector } from '@angular/core';

export function injectAfterRender(): (work: () => void) => void {
	const injector = inject(Injector);
	const destroyRef = inject(DestroyRef);
	return (work) => {
		if (!destroyRef.destroyed) afterNextRender(work, { injector });
	};
}
