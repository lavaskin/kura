import { HttpClient, HttpErrorResponse, HttpStatusCode, httpResource } from '@angular/common/http';
import { computed, DestroyRef, inject, Injectable, signal } from '@angular/core';
import { ChosenFolder, Importing, Indexing, Library, LibraryChange, SnapshotList } from '@app/models/library';
import { API } from '@app/shared/api';
import { firstValueFrom, map, Observable } from 'rxjs';

const LIBRARIES_EVENT = 'libraries';
const RECONNECT_AFTER_MS = 3000;

@Injectable({ providedIn: 'root' })
export class LibrariesService {
	private readonly http = inject(HttpClient);

	readonly libraries = httpResource<Library[]>(() => `${API}/libraries`);
	readonly openId = signal<string | null>(null);
	readonly open = computed(() => {
		const id = this.openId();
		return this.libraries.hasValue() ? (this.libraries.value().find((library) => library.id === id) ?? null) : null;
	});
	readonly indexing = computed<Indexing | null>(() => {
		const busy = (this.libraries.hasValue() ? this.libraries.value() : []).flatMap((library) => library.indexing ?? []);
		if (busy.length === 0) return null;
		return {
			done: busy.reduce((total, indexing) => total + indexing.done, 0),
			found: busy.reduce((total, indexing) => total + indexing.found, 0),
			paused: busy.some((indexing) => indexing.paused),
		};
	});

	readonly importing = computed<Importing | null>(() => {
		const busy = (this.libraries.hasValue() ? this.libraries.value() : []).flatMap((library) => library.importing ?? []);
		if (busy.length === 0) return null;
		return {
			done: busy.reduce((total, importing) => total + importing.done, 0),
			images: busy.reduce((total, importing) => total + importing.images, 0),
		};
	});

	constructor() {
		let events: EventSource | undefined;
		let reconnect: ReturnType<typeof setTimeout> | undefined;
		const connect = (): void => {
			const source = new EventSource(`${API}/events`);
			source.addEventListener(LIBRARIES_EVENT, (event) => this.libraries.set(JSON.parse(event.data) as Library[]));
			source.addEventListener('error', () => {
				if (source.readyState === EventSource.CLOSED) reconnect = setTimeout(connect, RECONNECT_AFTER_MS);
			});
			events = source;
		};
		connect();
		inject(DestroyRef).onDestroy(() => {
			clearTimeout(reconnect);
			events?.close();
		});
	}

	async add(path: string): Promise<Library> {
		const library = await firstValueFrom(this.http.post<Library>(`${API}/libraries`, { path }));
		this.changeList((libraries) => [...libraries.filter((l) => l.id !== library.id), library]);
		return library;
	}

	async change(id: string, change: LibraryChange): Promise<void> {
		const library = await firstValueFrom(this.http.patch<Library>(`${API}/libraries/${encodeURIComponent(id)}`, change));
		this.changeList((libraries) => libraries.map((l) => (l.id === id ? library : l)));
	}

	async remove(id: string): Promise<void> {
		await firstValueFrom(this.http.delete(`${API}/libraries/${encodeURIComponent(id)}`));
		this.changeList((libraries) => libraries.filter((library) => library.id !== id));
	}

	chooseFolder(from: string): Observable<string | null> {
		return this.http.post<ChosenFolder>(`${API}/folders/choose`, { from }).pipe(map((chosen) => chosen.path));
	}

	snapshots(id: string): Promise<SnapshotList> {
		return firstValueFrom(this.http.get<SnapshotList>(`${API}/libraries/${encodeURIComponent(id)}/snapshots`));
	}

	async nameOf(id: string): Promise<string | null> {
		if (this.libraries.hasValue()) return this.libraries.value().find((library) => library.id === id)?.name ?? null;
		try {
			return (await firstValueFrom(this.http.get<Library>(`${API}/libraries/${encodeURIComponent(id)}`))).name;
		} catch (error) {
			return error instanceof HttpErrorResponse && error.status === HttpStatusCode.NotFound ? null : id;
		}
	}

	private changeList(change: (libraries: Library[]) => Library[]): void {
		if (this.libraries.hasValue()) {
			this.libraries.set(change(this.libraries.value()));
		} else {
			this.libraries.reload();
		}
	}
}
