import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { ImageChoice, ImageFilter, ImageSet, RemovedFromSet } from '@app/models/library-image';
import { libraryUrl } from '@app/shared/api';
import { ImageSort } from '@app/shared/browse-query';
import { firstValueFrom } from 'rxjs';

export type MakeSetChoice = ImageChoice | { matching: ImageFilter & { sort: ImageSort; seed?: number }; through: number };

@Injectable({ providedIn: 'root' })
export class SetsService {
	private readonly http = inject(HttpClient);

	make(libraryId: string, choice: MakeSetChoice): Promise<ImageSet> {
		return firstValueFrom(this.http.post<ImageSet>(`${libraryUrl(libraryId)}/sets`, choice));
	}

	move(libraryId: string, setId: number, imageId: number, before: number | null, safe = false): Promise<ImageSet> {
		let params = new HttpParams();
		if (safe) params = params.set('safe', true);
		return firstValueFrom(this.http.patch<ImageSet>(`${libraryUrl(libraryId)}/sets/${setId}`, { imageId, before }, { params }));
	}

	remove(libraryId: string, choice: ImageChoice): Promise<RemovedFromSet> {
		return firstValueFrom(this.http.post<RemovedFromSet>(`${libraryUrl(libraryId)}/sets/remove`, choice));
	}
}
