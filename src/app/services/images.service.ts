import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { ImagePage } from '@app/models/library-image';
import { API } from '@app/shared/api';
import { firstValueFrom } from 'rxjs';

export interface PageRequest {
	before?: number;
	after?: number;
}

@Injectable({ providedIn: 'root' })
export class ImagesService {
	private readonly http = inject(HttpClient);

	page(libraryId: string, request: PageRequest = {}): Promise<ImagePage> {
		let params = new HttpParams();
		if (request.before !== undefined) params = params.set('before', request.before);
		if (request.after !== undefined) params = params.set('after', request.after);
		return firstValueFrom(this.http.get<ImagePage>(`${API}/libraries/${encodeURIComponent(libraryId)}/images`, { params }));
	}

	thumbnail(libraryId: string, sha256: string): string {
		return `${API}/libraries/${encodeURIComponent(libraryId)}/thumbnails/${sha256}`;
	}
}
