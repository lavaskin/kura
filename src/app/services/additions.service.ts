import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { AddedFile, Addition } from '@app/models/addition';
import { libraryUrl } from '@app/shared/api';
import { firstValueFrom, Observable } from 'rxjs';

@Injectable({ providedIn: 'root' })
export class AdditionsService {
	private readonly http = inject(HttpClient);

	start(libraryId: string, tags: string[], archive: boolean, makeSet = false): Promise<Addition> {
		return firstValueFrom(this.http.post<Addition>(`${libraryUrl(libraryId)}/additions`, { tags, archive, makeSet }));
	}

	get(libraryId: string, additionId: number): Promise<Addition> {
		return firstValueFrom(this.http.get<Addition>(`${libraryUrl(libraryId)}/additions/${additionId}`));
	}

	add(libraryId: string, additionId: number, file: File): Observable<AddedFile> {
		const params = new HttpParams().set('name', file.name).set('modified', file.lastModified);
		return this.http.post<AddedFile>(`${libraryUrl(libraryId)}/additions/${additionId}/files`, file, {
			params,
			headers: { 'Content-Type': 'application/octet-stream' },
		});
	}
}
