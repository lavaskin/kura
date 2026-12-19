import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { ImageDetails, ImagePage, Rating } from '@app/models/library-image';
import { ImageTags } from '@app/models/tag';
import { libraryUrl } from '@app/shared/api';
import { browseApiParams, BrowseQuery } from '@app/shared/browse-query';
import { firstValueFrom } from 'rxjs';

export interface PageRequest {
	cursor?: string;
	after?: number;
	limit?: number;
}

@Injectable({ providedIn: 'root' })
export class ImagesService {
	private readonly http = inject(HttpClient);

	page(libraryId: string, query: BrowseQuery, request: PageRequest = {}): Promise<ImagePage> {
		let params = browseApiParams(query);
		if (request.cursor !== undefined) params = params.set('cursor', request.cursor);
		if (request.after !== undefined) params = params.set('after', request.after);
		if (request.limit !== undefined) params = params.set('limit', request.limit);
		return firstValueFrom(this.http.get<ImagePage>(`${libraryUrl(libraryId)}/images`, { params }));
	}

	tagged(libraryId: string, tagId: number, limit: number, safe: boolean): Promise<ImagePage> {
		let params = new HttpParams().set('tag', tagId).set('limit', limit);
		if (safe) params = params.set('safe', true);
		return firstValueFrom(this.http.get<ImagePage>(`${libraryUrl(libraryId)}/images`, { params }));
	}

	details(libraryId: string, imageId: number, query: BrowseQuery): Promise<ImageDetails> {
		return firstValueFrom(
			this.http.get<ImageDetails>(`${libraryUrl(libraryId)}/images/${imageId}`, { params: browseApiParams(query) }),
		);
	}

	async archive(libraryId: string, ids: number[], archived: boolean): Promise<void> {
		await firstValueFrom(this.http.patch(`${libraryUrl(libraryId)}/images`, { ids, archived }));
	}

	async rate(libraryId: string, ids: number[], rating: Rating): Promise<void> {
		await firstValueFrom(this.http.patch(`${libraryUrl(libraryId)}/images`, { ids, rating }));
	}

	addTag(libraryId: string, imageId: number, name: string): Promise<ImageTags> {
		return firstValueFrom(this.http.post<ImageTags>(`${libraryUrl(libraryId)}/images/${imageId}/tags`, { name }));
	}

	removeTag(libraryId: string, imageId: number, tagId: number): Promise<ImageTags> {
		return firstValueFrom(this.http.delete<ImageTags>(`${libraryUrl(libraryId)}/images/${imageId}/tags/${tagId}`));
	}

	async delete(libraryId: string, ids: number[]): Promise<void> {
		await firstValueFrom(this.http.post(`${libraryUrl(libraryId)}/images/delete`, { ids }));
	}

	async showInFolder(libraryId: string, fileId: number): Promise<void> {
		await firstValueFrom(this.http.post(`${libraryUrl(libraryId)}/files/${fileId}/show-in-folder`, null));
	}

	thumbnail(libraryId: string, sha256: string): string {
		return `${libraryUrl(libraryId)}/thumbnails/${sha256}`;
	}

	original(libraryId: string, sha256: string): string {
		return `${libraryUrl(libraryId)}/originals/${sha256}`;
	}
}
