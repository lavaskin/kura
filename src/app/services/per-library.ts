import { HttpClient } from '@angular/common/http';
import { computed, effect, inject, signal, untracked } from '@angular/core';
import { LibraryState } from '@app/models/library';
import { LibrariesService } from '@app/services/libraries.service';
import { firstValueFrom, Observable } from 'rxjs';

export class CachedList<T> {
	private readonly loaded = signal<readonly T[] | undefined>(undefined);

	readonly error = signal<unknown>(null);
	readonly ready = computed(() => this.loaded() !== undefined);
	readonly failed = computed(() => (this.ready() ? null : this.error()));
	readonly list = computed(() => this.loaded() ?? []);

	constructor(
		protected readonly http: HttpClient,
		protected readonly url: string,
	) {}

	async reload(): Promise<void> {
		this.error.set(null);
		try {
			this.use(await firstValueFrom(this.http.get<T[]>(this.url)));
		} catch (error) {
			this.error.set(error);
		}
	}

	protected async apply(request: Observable<T[]>): Promise<void> {
		this.use(await firstValueFrom(request));
	}

	private use(items: T[]): void {
		this.loaded.set(items);
		this.error.set(null);
	}
}

export abstract class PerLibrary<L extends CachedList<unknown>> {
	protected readonly http = inject(HttpClient);
	private readonly libraries = inject(LibrariesService);
	private readonly cached = new Map<string, L>();
	private readonly states = new Map<string, LibraryState>();
	private readonly restoredAt = new Map<string, string | null>();

	constructor() {
		effect(() => {
			const libraries = this.libraries.libraries.hasValue() ? this.libraries.libraries.value() : [];
			untracked(() => {
				for (const library of libraries) {
					const was = this.states.get(library.id);
					this.states.set(library.id, library.state);
					if (library.state !== 'ready') continue;
					const restoredAt = this.restoredAt.get(library.id);
					this.restoredAt.set(library.id, library.restoredAt);
					const reopened = was !== undefined && was !== 'ready';
					const restored = restoredAt !== undefined && restoredAt !== library.restoredAt;
					if (reopened || restored) void this.cached.get(library.id)?.reload();
				}
			});
		});
	}

	protected abstract make(libraryId: string): L;

	fresh(libraryId: string): L {
		const cached = this.cached.has(libraryId);
		const list = this.of(libraryId);
		if (cached) void list.reload();
		return list;
	}

	of(libraryId: string): L {
		return untracked(() => {
			let list = this.cached.get(libraryId);
			if (!list) {
				list = this.make(libraryId);
				this.cached.set(libraryId, list);
				void list.reload();
			}
			return list;
		});
	}
}
