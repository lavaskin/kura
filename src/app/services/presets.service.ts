import { computed, Injectable } from '@angular/core';
import { KeyedTag } from '@app/models/tag';
import { CachedList, PerLibrary } from '@app/services/per-library';
import { libraryUrl } from '@app/shared/api';

export class LibraryPresets extends CachedList<KeyedTag> {
	readonly byKey = computed(() => new Map(this.list().map((preset) => [preset.key, preset])));

	set(key: number, name: string): Promise<void> {
		return this.apply(this.http.put<KeyedTag[]>(`${this.url}/${key}`, { name }));
	}

	remove(key: number): Promise<void> {
		return this.apply(this.http.delete<KeyedTag[]>(`${this.url}/${key}`));
	}
}

@Injectable({ providedIn: 'root' })
export class PresetsService extends PerLibrary<LibraryPresets> {
	protected make(libraryId: string): LibraryPresets {
		return new LibraryPresets(this.http, `${libraryUrl(libraryId)}/presets`);
	}
}
