import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal, untracked } from '@angular/core';
import { Preset } from '@app/models/preset';
import { libraryUrl } from '@app/shared/api';
import { firstValueFrom, Observable } from 'rxjs';

export class LibraryPresets {
	private readonly loaded = signal<readonly Preset[] | undefined>(undefined);

	readonly error = signal<unknown>(null);
	readonly ready = computed(() => this.loaded() !== undefined);
	readonly failed = computed(() => (this.ready() ? null : this.error()));
	readonly list = computed(() => this.loaded() ?? []);
	readonly byKey = computed(() => new Map(this.list().map((preset) => [preset.key, preset])));

	constructor(
		private readonly http: HttpClient,
		private readonly url: string,
	) {}

	async reload(): Promise<void> {
		this.error.set(null);
		try {
			this.use(await firstValueFrom(this.http.get<Preset[]>(this.url)));
		} catch (error) {
			this.error.set(error);
		}
	}

	set(key: number, name: string): Promise<void> {
		return this.apply(this.http.put<Preset[]>(`${this.url}/${key}`, { name }));
	}

	remove(key: number): Promise<void> {
		return this.apply(this.http.delete<Preset[]>(`${this.url}/${key}`));
	}

	private async apply(request: Observable<Preset[]>): Promise<void> {
		this.use(await firstValueFrom(request));
	}

	private use(presets: Preset[]): void {
		this.loaded.set(presets);
		this.error.set(null);
	}
}

@Injectable({ providedIn: 'root' })
export class PresetsService {
	private readonly http = inject(HttpClient);
	private readonly cached = new Map<string, LibraryPresets>();

	fresh(libraryId: string): LibraryPresets {
		const cached = this.cached.has(libraryId);
		const presets = this.of(libraryId);
		if (cached) void presets.reload();
		return presets;
	}

	of(libraryId: string): LibraryPresets {
		return untracked(() => {
			let presets = this.cached.get(libraryId);
			if (!presets) {
				presets = new LibraryPresets(this.http, `${libraryUrl(libraryId)}/presets`);
				this.cached.set(libraryId, presets);
				void presets.reload();
			}
			return presets;
		});
	}
}
