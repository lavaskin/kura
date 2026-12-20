import { computed, Injectable } from '@angular/core';
import { Preset } from '@app/models/preset';
import { CachedList, PerLibrary } from '@app/services/per-library';
import { libraryUrl } from '@app/shared/api';

export class LibraryPresets extends CachedList<Preset> {
	readonly byKey = computed(() => new Map(this.list().map((preset) => [preset.key, preset])));

	set(key: number, name: string): Promise<void> {
		return this.apply(this.http.put<Preset[]>(`${this.url}/${key}`, { name }));
	}

	remove(key: number): Promise<void> {
		return this.apply(this.http.delete<Preset[]>(`${this.url}/${key}`));
	}
}

@Injectable({ providedIn: 'root' })
export class PresetsService extends PerLibrary<LibraryPresets> {
	protected make(libraryId: string): LibraryPresets {
		return new LibraryPresets(this.http, `${libraryUrl(libraryId)}/presets`);
	}
}
