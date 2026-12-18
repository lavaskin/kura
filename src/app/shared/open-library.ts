import { computed, DestroyRef, effect, inject, Signal } from '@angular/core';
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
