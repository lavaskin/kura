import { computed, DestroyRef, inject, linkedSignal, WritableSignal } from '@angular/core';

export interface Visit {
	state<T>(initial: T): WritableSignal<T>;
	begin(): () => boolean;
}

export function injectVisit(address: () => readonly unknown[]): Visit {
	const destroyRef = inject(DestroyRef);
	const visit = computed(() => ({ address: address() }));
	return {
		state: <T>(initial: T) => linkedSignal<unknown, T>({ source: visit, computation: () => initial }),
		begin: () => {
			const begun = visit();
			return () => !destroyRef.destroyed && visit() === begun;
		},
	};
}
