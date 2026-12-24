import { HttpClient, httpResource } from '@angular/common/http';
import { computed, DestroyRef, inject, Injectable, signal } from '@angular/core';
import { ChosenFolder, FolderLevelChoices, Library, LibraryChange, RestoredSnapshot, SnapshotList } from '@app/models/library';
import { API, isNotFound } from '@app/shared/api';
import { backgroundFailures, importingWork, indexingWork, lookUpWork, tidyingWork } from '@app/shared/background-work';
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
	private readonly all = computed(() => (this.libraries.hasValue() ? this.libraries.value() : []));
	readonly indexing = computed(() => indexingWork(this.all()));
	readonly importing = computed(() => importingWork(this.all()));
	readonly tidying = computed(() => tidyingWork(this.all()));
	readonly lookingUp = computed(() => lookUpWork(this.all()));
	readonly failures = computed(() => backgroundFailures(this.all()));
	readonly several = computed(() => this.all().length > 1);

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

	folderLevelsSaved(id: string, choices: FolderLevelChoices): void {
		this.changeList((libraries) =>
			libraries.map((l) =>
				l.id === id ? { ...l, nestedLevels: choices.nested, fallbackCategoryId: choices.fallback, keepSorted: false } : l,
			),
		);
	}

	async remove(id: string): Promise<void> {
		await firstValueFrom(this.http.delete(`${API}/libraries/${encodeURIComponent(id)}`));
		this.changeList((libraries) => libraries.filter((library) => library.id !== id));
	}

	chooseFolder(from: string): Observable<string | null> {
		return this.http.post<ChosenFolder>(`${API}/folders/choose`, { from }).pipe(map((chosen) => chosen.path));
	}

	async retryIndexing(id: string): Promise<void> {
		await firstValueFrom(this.http.post(`${API}/libraries/${encodeURIComponent(id)}/indexing/retry`, null));
	}

	snapshots(id: string): Promise<SnapshotList> {
		return firstValueFrom(this.http.get<SnapshotList>(`${API}/libraries/${encodeURIComponent(id)}/snapshots`));
	}

	async restoreSnapshot(id: string, fileName: string): Promise<RestoredSnapshot> {
		const restored = await firstValueFrom(
			this.http.post<RestoredSnapshot>(`${API}/libraries/${encodeURIComponent(id)}/snapshots/restore`, { fileName }),
		);
		this.changeList((libraries) => libraries.map((l) => (l.id === id ? restored.library : l)));
		return restored;
	}

	async nameOf(id: string): Promise<string | null> {
		if (this.libraries.hasValue()) return this.libraries.value().find((library) => library.id === id)?.name ?? null;
		try {
			return (await firstValueFrom(this.http.get<Library>(`${API}/libraries/${encodeURIComponent(id)}`))).name;
		} catch (error) {
			return isNotFound(error) ? null : id;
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
