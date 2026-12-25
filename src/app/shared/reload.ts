import { effect, ResourceRef, signal } from '@angular/core';

export function injectReload(resource: ResourceRef<unknown>): () => void {
	const waiting = signal(false);
	const reload = (): void => waiting.set(!resource.reload() && resource.isLoading());
	effect(() => {
		if (waiting() && !resource.isLoading()) reload();
	});
	return reload;
}
