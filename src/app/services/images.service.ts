import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { ChangedImages, DeletedImages, ImageChoice, ImageDetails, ImagePage, ImagesChange, Rating, Restored, SelectedImages } from '@app/models/library-image';
import { ImageTags, TaggedImages } from '@app/models/tag';
import { libraryUrl } from '@app/shared/api';
import { browseApiParams, BrowseQuery, DEFAULT_QUERY } from '@app/shared/browse-query';
import { firstValueFrom } from 'rxjs';

export interface PageRequest {
	cursor?: string;
	after?: number;
	limit?: number;
}

export interface DetailsRequest {
	remaining?: boolean;
	fold?: boolean;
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
		const params = browseApiParams({ ...DEFAULT_QUERY, safe }).set('tag', tagId).set('limit', limit);
		return firstValueFrom(this.http.get<ImagePage>(`${libraryUrl(libraryId)}/images`, { params }));
	}

	details(libraryId: string, imageId: number, query: BrowseQuery, request: DetailsRequest = {}): Promise<ImageDetails> {
		let params = browseApiParams(query);
		if (request.remaining) params = params.set('remaining', true);
		if (request.fold === false) params = params.set('fold', false);
		return firstValueFrom(this.http.get<ImageDetails>(`${libraryUrl(libraryId)}/images/${imageId}`, { params }));
	}

	async count(libraryId: string, query: BrowseQuery, through: number): Promise<number> {
		const params = browseApiParams(query).set('through', through);
		return (await firstValueFrom(this.http.get<{ count: number }>(`${libraryUrl(libraryId)}/images/count`, { params }))).count;
	}

	selected(libraryId: string, choice: ImageChoice): Promise<SelectedImages> {
		return firstValueFrom(this.http.post<SelectedImages>(`${libraryUrl(libraryId)}/images/selection`, choice));
	}

	change(libraryId: string, choice: ImageChoice, change: ImagesChange): Promise<ChangedImages> {
		return firstValueFrom(this.http.patch<ChangedImages>(`${libraryUrl(libraryId)}/images`, { ...choice, ...change }));
	}

	async archive(libraryId: string, ids: number[], archived: boolean): Promise<void> {
		await this.change(libraryId, { ids }, { archived });
	}

	async rate(libraryId: string, ids: number[], rating: Rating): Promise<void> {
		await this.change(libraryId, { ids }, { rating });
	}

	tagMany(libraryId: string, choice: ImageChoice, tag: string | number): Promise<TaggedImages> {
		const body = typeof tag === 'string' ? { ...choice, name: tag } : { ...choice, tagId: tag };
		return firstValueFrom(this.http.post<TaggedImages>(`${libraryUrl(libraryId)}/images/tags`, body));
	}

	untagMany(libraryId: string, choice: ImageChoice, tagId: number, deleteIfUnused = false): Promise<TaggedImages> {
		return firstValueFrom(this.http.post<TaggedImages>(`${libraryUrl(libraryId)}/images/tags/remove`, { ...choice, tagId, deleteIfUnused }));
	}

	addTag(libraryId: string, imageId: number, tag: string | number): Promise<ImageTags> {
		const body = typeof tag === 'string' ? { name: tag } : { tagId: tag };
		return firstValueFrom(this.http.post<ImageTags>(`${libraryUrl(libraryId)}/images/${imageId}/tags`, body));
	}

	removeTag(libraryId: string, imageId: number, tagId: number, deleteIfUnused = false): Promise<ImageTags> {
		const params: Record<string, boolean> = deleteIfUnused ? { deleteIfUnused } : {};
		return firstValueFrom(this.http.delete<ImageTags>(`${libraryUrl(libraryId)}/images/${imageId}/tags/${tagId}`, { params }));
	}

	async setSource(libraryId: string, imageId: number, source: string | null): Promise<string | null> {
		const url = `${libraryUrl(libraryId)}/images/${imageId}/source`;
		return (await firstValueFrom(this.http.put<{ source: string | null }>(url, { source }))).source;
	}

	delete(libraryId: string, ids: number[]): Promise<DeletedImages> {
		return this.deleteMany(libraryId, { ids });
	}

	deleteMany(libraryId: string, choice: ImageChoice): Promise<DeletedImages> {
		return firstValueFrom(this.http.post<DeletedImages>(`${libraryUrl(libraryId)}/images/delete`, choice));
	}

	restore(libraryId: string, ids: number[]): Promise<Restored> {
		return firstValueFrom(this.http.post<Restored>(`${libraryUrl(libraryId)}/images/restore`, { ids }));
	}

	async showInFolder(libraryId: string, fileId: number): Promise<void> {
		await firstValueFrom(this.http.post(`${libraryUrl(libraryId)}/files/${fileId}/show-in-folder`, null));
	}

	thumbnail(libraryId: string, sha256: string): string {
		return `${libraryUrl(libraryId)}/thumbnails/${sha256}`;
	}

	original(libraryId: string, sha256: string, fileName?: string): string {
		const url = `${libraryUrl(libraryId)}/originals/${sha256}`;
		return fileName === undefined ? url : `${url}/${encodeURIComponent(fileName)}`;
	}
}
