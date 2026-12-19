import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { FolderGives, ImportChoices, ImportReview, TypedTag } from '@app/models/folder';
import { libraryUrl } from '@app/shared/api';
import { firstValueFrom } from 'rxjs';

function givesRequest(gives: FolderGives | null): object | null {
	return gives && { tags: gives.tags.map((tag) => ({ name: tag.name, categoryId: tag.categoryId })), ratings: gives.ratings, inbox: gives.inbox };
}

function choicesRequest(choices: ImportChoices): object {
	return {
		...choices,
		names: choices.names.map((name) => ({ ...name, gives: givesRequest(name.gives) })),
		folders: choices.folders.map((folder) => ({ ...folder, gives: givesRequest(folder.gives) })),
	};
}

@Injectable({ providedIn: 'root' })
export class FolderImportService {
	private readonly http = inject(HttpClient);

	review(libraryId: string, choices: ImportChoices): Promise<ImportReview> {
		return firstValueFrom(this.http.post<ImportReview>(`${libraryUrl(libraryId)}/import/review`, choicesRequest(choices)));
	}

	async import(libraryId: string, choices: ImportChoices): Promise<void> {
		await firstValueFrom(this.http.post(`${libraryUrl(libraryId)}/import`, choicesRequest(choices)));
	}

	resolve(libraryId: string, name: string): Promise<TypedTag> {
		return firstValueFrom(this.http.get<TypedTag>(`${libraryUrl(libraryId)}/tags/resolve`, { params: { name } }));
	}
}
