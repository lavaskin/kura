import { HttpClient } from '@angular/common/http';
import { computed, Injectable } from '@angular/core';
import { Category, CategoryChange, CategoryColour } from '@app/models/category';
import { FolderLevelChoices } from '@app/models/library';
import { CachedList, PerLibrary } from '@app/services/per-library';
import { libraryUrl } from '@app/shared/api';
import { categoryLabel, COLOUR_TEXT } from '@app/shared/tags';

export class LibraryCategories extends CachedList<Category> {
	readonly byId = computed(() => new Map(this.list().map((category) => [category.id, category])));
	readonly default = computed(() => this.list().find((category) => category.default));

	constructor(
		http: HttpClient,
		private readonly libraryId: string,
	) {
		super(http, `${libraryUrl(libraryId)}/categories`);
	}

	colour(categoryId: number): string {
		const category = this.byId().get(categoryId);
		return category ? COLOUR_TEXT[category.colour] : '';
	}

	label(categoryId: number): string {
		const category = this.byId().get(categoryId);
		return category ? categoryLabel(category.name) : '';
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

	saveFolderLevels(choices: FolderLevelChoices): Promise<void> {
		return this.apply(this.http.put<Category[]>(`${libraryUrl(this.libraryId)}/folder-levels`, choices));
	}
}

@Injectable({ providedIn: 'root' })
export class CategoriesService extends PerLibrary<LibraryCategories> {
	protected make(libraryId: string): LibraryCategories {
		return new LibraryCategories(this.http, libraryId);
	}
}
