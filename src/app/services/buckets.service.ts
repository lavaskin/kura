import { computed, Injectable } from '@angular/core';
import { KeyedTag } from '@app/models/tag';
import { CachedList, PerLibrary } from '@app/services/per-library';
import { libraryUrl } from '@app/shared/api';
import { NUMBER_KEYS } from '@app/shared/keys';

export class LibraryBuckets extends CachedList<KeyedTag> {
	readonly byKey = computed(() => new Map(this.list().map((bucket) => [bucket.key, bucket])));
	readonly full = computed(() => this.list().length >= NUMBER_KEYS.length);

	add(name: string): Promise<void> {
		return this.apply(this.http.post<KeyedTag[]>(this.url, { name }));
	}

	remove(tagId: number): Promise<void> {
		return this.apply(this.http.delete<KeyedTag[]>(`${this.url}/${tagId}`));
	}
}

@Injectable({ providedIn: 'root' })
export class BucketsService extends PerLibrary<LibraryBuckets> {
	protected make(libraryId: string): LibraryBuckets {
		return new LibraryBuckets(this.http, `${libraryUrl(libraryId)}/buckets`);
	}
}
