import { Injectable, signal, Signal, WritableSignal } from '@angular/core';

const KEPT = 10;

function storageKey(libraryId: string): string {
	return `kura.recentSearches.${libraryId}`;
}

function stored(libraryId: string): string[] {
	try {
		const value: unknown = JSON.parse(localStorage.getItem(storageKey(libraryId)) ?? '[]');
		return Array.isArray(value) ? value.filter((search): search is string => typeof search === 'string').slice(0, KEPT) : [];
	} catch {
		return [];
	}
}

@Injectable({ providedIn: 'root' })
export class RecentSearchesService {
	private readonly libraries = new Map<string, WritableSignal<string[]>>();

	of(libraryId: string): Signal<readonly string[]> {
		return this.searches(libraryId).asReadonly();
	}

	add(libraryId: string, search: string): void {
		const searches = this.searches(libraryId);
		searches.update((recent) => [search, ...recent.filter((other) => other !== search)].slice(0, KEPT));
		localStorage.setItem(storageKey(libraryId), JSON.stringify(searches()));
	}

	private searches(libraryId: string): WritableSignal<string[]> {
		let searches = this.libraries.get(libraryId);
		if (!searches) {
			searches = signal(stored(libraryId));
			this.libraries.set(libraryId, searches);
		}
		return searches;
	}
}
