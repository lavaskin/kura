import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { FolderGives, FolderGivesRequest, ImportChoices, ImportRequest, ImportReview } from '@app/models/folder';
import { TagsService } from '@app/services/tags.service';
import { libraryUrl } from '@app/shared/api';
import { firstValueFrom } from 'rxjs';

const LAST_IMPORTS_CHOICES: ImportChoices = { levels: null, nested: null, names: null, folders: null, implications: false };

function givesRequest(gives: FolderGives): FolderGivesRequest {
	return { tags: gives.tags.map((tag) => ({ name: tag.name, categoryId: tag.categoryId })), ratings: gives.ratings, inbox: gives.inbox };
}

function choicesRequest(choices: ImportChoices): ImportRequest {
	return {
		...choices,
		names: choices.names?.map((name) => ({ ...name, gives: name.gives && givesRequest(name.gives) })) ?? null,
		folders: choices.folders?.map((folder) => ({ ...folder, gives: givesRequest(folder.gives) })) ?? null,
	};
}

@Injectable({ providedIn: 'root' })
export class FolderImportService {
	private readonly http = inject(HttpClient);
	private readonly tags = inject(TagsService);

	review(libraryId: string, choices: ImportChoices = LAST_IMPORTS_CHOICES): Promise<ImportReview> {
		return firstValueFrom(this.http.post<ImportReview>(`${libraryUrl(libraryId)}/import/review`, choicesRequest(choices)));
	}

	async import(libraryId: string, choices: ImportChoices): Promise<void> {
		await firstValueFrom(this.http.post(`${libraryUrl(libraryId)}/import`, choicesRequest(choices)));
	}

	async offered(libraryId: string): Promise<boolean> {
		if ((await this.tags.list(libraryId, { search: '', categories: [], sort: 'count', limit: 1 })).total > 0) return false;
		return (await this.review(libraryId)).folders.some((folder) => folder.depth > 0);
	}
}
