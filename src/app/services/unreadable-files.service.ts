import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { UnreadableFile } from '@app/models/library';
import { libraryUrl } from '@app/shared/api';
import { firstValueFrom } from 'rxjs';

@Injectable({ providedIn: 'root' })
export class UnreadableFilesService {
	private readonly http = inject(HttpClient);

	list(libraryId: string): Promise<UnreadableFile[]> {
		return firstValueFrom(this.http.get<UnreadableFile[]>(`${libraryUrl(libraryId)}/unreadable`));
	}

	async ignore(libraryId: string, ids: number[], ignored: boolean): Promise<void> {
		await firstValueFrom(this.http.patch(`${libraryUrl(libraryId)}/unreadable`, { ids, ignored }));
	}

	async delete(libraryId: string, ids: number[]): Promise<void> {
		await firstValueFrom(this.http.post(`${libraryUrl(libraryId)}/unreadable/delete`, { ids }));
	}

	async retry(libraryId: string, ids: number[]): Promise<void> {
		await firstValueFrom(this.http.post(`${libraryUrl(libraryId)}/unreadable/retry`, { ids }));
	}
}
