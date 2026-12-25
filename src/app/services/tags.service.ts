import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Tag, TagChange, TagCompletion, TagDetails, TagList, TagSort, TypedTag } from '@app/models/tag';
import { libraryUrl } from '@app/shared/api';
import { firstValueFrom } from 'rxjs';

export interface TagListRequest {
	search: string;
	categories: readonly number[];
	sort: TagSort;
	offset?: number;
	limit?: number;
}

export interface TagCompletionLinking {
	parentOf?: number;
	childOf?: number;
	except?: readonly number[];
}

@Injectable({ providedIn: 'root' })
export class TagsService {
	private readonly http = inject(HttpClient);

	list(libraryId: string, request: TagListRequest): Promise<TagList> {
		let params = new HttpParams().set('sort', request.sort);
		if (request.search) params = params.set('search', request.search);
		for (const category of request.categories) params = params.append('category', category);
		if (request.offset !== undefined) params = params.set('offset', request.offset);
		if (request.limit !== undefined) params = params.set('limit', request.limit);
		return firstValueFrom(this.http.get<TagList>(`${libraryUrl(libraryId)}/tags`, { params }));
	}

	create(libraryId: string, name: string, categoryId: number | undefined): Promise<Tag> {
		return firstValueFrom(this.http.post<Tag>(`${libraryUrl(libraryId)}/tags`, { name, categoryId }));
	}

	autocomplete(libraryId: string, typed: string, linking: TagCompletionLinking = {}): Promise<TagCompletion[]> {
		let params = new HttpParams().set('q', typed);
		if (linking.parentOf !== undefined) params = params.set('parentOf', linking.parentOf);
		if (linking.childOf !== undefined) params = params.set('childOf', linking.childOf);
		for (const id of linking.except ?? []) params = params.append('except', id);
		return firstValueFrom(this.http.get<TagCompletion[]>(`${libraryUrl(libraryId)}/tags/autocomplete`, { params }));
	}

	find(libraryId: string, name: string): Promise<Tag> {
		return firstValueFrom(this.http.get<Tag>(`${libraryUrl(libraryId)}/tags/find`, { params: { name } }));
	}

	resolve(libraryId: string, name: string): Promise<TypedTag> {
		return firstValueFrom(this.http.get<TypedTag>(`${libraryUrl(libraryId)}/tags/resolve`, { params: { name } }));
	}

	details(libraryId: string, tagId: number): Promise<TagDetails> {
		return firstValueFrom(this.http.get<TagDetails>(`${libraryUrl(libraryId)}/tags/${tagId}`));
	}

	change(libraryId: string, tagId: number, change: TagChange): Promise<TagDetails> {
		return firstValueFrom(this.http.patch<TagDetails>(`${libraryUrl(libraryId)}/tags/${tagId}`, change));
	}

	async delete(libraryId: string, tagId: number): Promise<void> {
		await firstValueFrom(this.http.delete(`${libraryUrl(libraryId)}/tags/${tagId}`));
	}

	async deleteUnused(libraryId: string, tagId: number): Promise<void> {
		await firstValueFrom(this.http.delete(`${libraryUrl(libraryId)}/tags/${tagId}`, { params: { unused: true } }));
	}

	async addAlias(libraryId: string, tagId: number, name: string): Promise<void> {
		await firstValueFrom(this.http.post(`${libraryUrl(libraryId)}/tags/${tagId}/aliases`, { name }));
	}

	async removeAlias(libraryId: string, tagId: number, name: string): Promise<void> {
		await firstValueFrom(this.http.delete(`${libraryUrl(libraryId)}/tags/${tagId}/aliases`, { params: { name } }));
	}

	async addParent(libraryId: string, tagId: number, name: string): Promise<void> {
		await firstValueFrom(this.http.post(`${libraryUrl(libraryId)}/tags/${tagId}/parents`, { name }));
	}

	async removeParent(libraryId: string, tagId: number, parentId: number): Promise<void> {
		await firstValueFrom(this.http.delete(`${libraryUrl(libraryId)}/tags/${tagId}/parents/${parentId}`));
	}

	async addChild(libraryId: string, tagId: number, name: string): Promise<void> {
		await firstValueFrom(this.http.post(`${libraryUrl(libraryId)}/tags/${tagId}/children`, { name }));
	}

	async removeChild(libraryId: string, tagId: number, childId: number): Promise<void> {
		await firstValueFrom(this.http.delete(`${libraryUrl(libraryId)}/tags/${tagId}/children/${childId}`));
	}
}
