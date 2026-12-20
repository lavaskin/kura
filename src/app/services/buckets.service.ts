import { computed, Injectable } from '@angular/core';
import { Bucket } from '@app/models/bucket';
import { CachedList, PerLibrary } from '@app/services/per-library';
import { libraryUrl } from '@app/shared/api';

export const MOST_BUCKETS = 9;

export class LibraryBuckets extends CachedList<Bucket> {
	readonly byKey = computed(() => new Map(this.list().map((bucket) => [bucket.key, bucket])));
	readonly full = computed(() => this.list().length >= MOST_BUCKETS);

	add(name: string): Promise<void> {
		return this.apply(this.http.post<Bucket[]>(this.url, { name }));
	}

	remove(tagId: number): Promise<void> {
		return this.apply(this.http.delete<Bucket[]>(`${this.url}/${tagId}`));
	}
}

@Injectable({ providedIn: 'root' })
export class BucketsService extends PerLibrary<LibraryBuckets> {
	protected make(libraryId: string): LibraryBuckets {
		return new LibraryBuckets(this.http, `${libraryUrl(libraryId)}/buckets`);
	}
}
