import { computed, DestroyRef, effect, inject, Signal, untracked } from '@angular/core';
import { Library } from '@app/models/library';
import { LibrariesService } from '@app/services/libraries.service';

export function injectOpenLibrary(id: Signal<string>): Signal<Library | undefined> {
	const service = inject(LibrariesService);
	effect(() => service.openId.set(id()));
	inject(DestroyRef).onDestroy(() => service.openId.set(null));
	return computed(() =>
		service.libraries.hasValue() ? service.libraries.value().find((library) => library.id === id()) : undefined,
	);
}

export function injectReloadWhenChanged(
	library: Signal<Library | undefined>,
	versionOf: (library: Library) => readonly (string | number | null)[],
	reload: () => void,
): void {
	let seen: { id: string; version: string } | null = null;
	effect(() => {
		const current = library();
		if (!current) return;
		const version = versionOf(current).join(':');
		if (seen?.id === current.id && seen.version !== version) untracked(reload);
		seen = { id: current.id, version };
	});
}
