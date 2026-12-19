import { HttpClient } from '@angular/common/http';
import { computed, effect, inject, Injectable, signal, untracked } from '@angular/core';
import { Category, CategoryChange, CategoryColour } from '@app/models/category';
import { LibraryState } from '@app/models/library';
import { LibrariesService } from '@app/services/libraries.service';
import { libraryUrl } from '@app/shared/api';
import { categoryLabel, COLOUR_TEXT } from '@app/shared/tags';
import { firstValueFrom, Observable } from 'rxjs';

export class LibraryCategories {
	private readonly loaded = signal<readonly Category[] | undefined>(undefined);

	readonly error = signal<unknown>(null);
	readonly ready = computed(() => this.loaded() !== undefined);
	readonly failed = computed(() => (this.ready() ? null : this.error()));
	readonly list = computed(() => this.loaded() ?? []);
	readonly byId = computed(() => new Map(this.list().map((category) => [category.id, category])));
	readonly default = computed(() => this.list().find((category) => category.default));

	constructor(
		private readonly http: HttpClient,
		private readonly url: string,
	) {}

	colour(categoryId: number): string {
		const category = this.byId().get(categoryId);
		return category ? COLOUR_TEXT[category.colour] : '';
	}

	label(categoryId: number): string {
		const category = this.byId().get(categoryId);
		return category ? categoryLabel(category.name) : '';
	}

	async reload(): Promise<void> {
		try {
			this.use(await firstValueFrom(this.http.get<Category[]>(this.url)));
		} catch (error) {
			this.error.set(error);
		}
	}

	add(name: string, colour: CategoryColour): Promise<void> {
		return this.apply(this.http.post<Category[]>(this.url, { name, colour }));
	}

	change(categoryId: number, change: CategoryChange): Promise<void> {
		return this.apply(this.http.patch<Category[]>(`${this.url}/${categoryId}`, change));
	}

	delete(categoryId: number, moveTagsTo: number): Promise<void> {
		return this.apply(this.http.delete<Category[]>(`${this.url}/${categoryId}`, { params: { moveTagsTo } }));
	}

	addPrefix(categoryId: number, name: string): Promise<void> {
		return this.apply(this.http.post<Category[]>(`${this.url}/${categoryId}/prefixes`, { name }));
	}

	removePrefix(categoryId: number, name: string): Promise<void> {
		return this.apply(this.http.delete<Category[]>(`${this.url}/${categoryId}/prefixes`, { params: { name } }));
	}

	private async apply(request: Observable<Category[]>): Promise<void> {
		this.use(await firstValueFrom(request));
	}

	private use(categories: Category[]): void {
		this.loaded.set(categories);
		this.error.set(null);
	}
}

@Injectable({ providedIn: 'root' })
export class CategoriesService {
	private readonly http = inject(HttpClient);
	private readonly libraries = inject(LibrariesService);
	private readonly cached = new Map<string, LibraryCategories>();
	private readonly states = new Map<string, LibraryState>();

	constructor() {
		effect(() => {
			const libraries = this.libraries.libraries.hasValue() ? this.libraries.libraries.value() : [];
			untracked(() => {
				for (const library of libraries) {
					const was = this.states.get(library.id);
					this.states.set(library.id, library.state);
					if (library.state === 'ready' && was !== undefined && was !== 'ready') void this.cached.get(library.id)?.reload();
				}
			});
		});
	}

	fresh(libraryId: string): LibraryCategories {
		const cached = this.cached.has(libraryId);
		const categories = this.of(libraryId);
		if (cached) void categories.reload();
		return categories;
	}

	of(libraryId: string): LibraryCategories {
		return untracked(() => {
			let categories = this.cached.get(libraryId);
			if (!categories) {
				categories = new LibraryCategories(this.http, `${libraryUrl(libraryId)}/categories`);
				this.cached.set(libraryId, categories);
				void categories.reload();
			}
			return categories;
		});
	}
}
