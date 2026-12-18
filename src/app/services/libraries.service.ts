import { HttpClient, httpResource } from '@angular/common/http';
import { computed, DestroyRef, inject, Injectable, signal } from '@angular/core';
import { Library } from '@app/models/library';
import { API } from '@app/shared/api';
import { firstValueFrom } from 'rxjs';

const LIBRARIES_EVENT = 'libraries';

@Injectable({ providedIn: 'root' })
export class LibrariesService {
	private readonly http = inject(HttpClient);

	readonly libraries = httpResource<Library[]>(() => `${API}/libraries`);
	readonly openId = signal<string | null>(null);
	readonly open = computed(() => {
		const id = this.openId();
		return this.libraries.hasValue() ? (this.libraries.value().find((library) => library.id === id) ?? null) : null;
	});

	constructor() {
		const events = new EventSource(`${API}/events`);
		events.addEventListener(LIBRARIES_EVENT, (event) => this.libraries.set(JSON.parse(event.data) as Library[]));
		inject(DestroyRef).onDestroy(() => events.close());
	}

	async add(path: string): Promise<Library> {
		const library = await firstValueFrom(this.http.post<Library>(`${API}/libraries`, { path }));
		this.libraries.update((libraries) => [...(libraries ?? []).filter((l) => l.id !== library.id), library]);
		return library;
	}

	async remove(id: string): Promise<void> {
		await firstValueFrom(this.http.delete(`${API}/libraries/${encodeURIComponent(id)}`));
		this.libraries.update((libraries) => libraries?.filter((library) => library.id !== id));
	}

	async nameOf(id: string): Promise<string | undefined> {
		try {
			const library = await firstValueFrom(this.http.get<Library>(`${API}/libraries/${encodeURIComponent(id)}`));
			return library.name;
		} catch {
			return undefined;
		}
	}
}
