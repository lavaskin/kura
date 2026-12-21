import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { DuplicateList, KeptFiles } from '@app/models/duplicate';
import { libraryUrl } from '@app/shared/api';
import { firstValueFrom } from 'rxjs';

@Injectable({ providedIn: 'root' })
export class DuplicatesService {
	private readonly http = inject(HttpClient);

	list(libraryId: string, safe: boolean): Promise<DuplicateList> {
		return firstValueFrom(this.http.get<DuplicateList>(`${libraryUrl(libraryId)}/duplicates`, { params: safe ? { safe } : {} }));
	}

	keep(libraryId: string, files: number[], others: number[]): Promise<KeptFiles> {
		return firstValueFrom(this.http.post<KeptFiles>(`${libraryUrl(libraryId)}/duplicates/keep`, { files, others }));
	}

	async keepAll(libraryId: string, files: number[]): Promise<void> {
		await firstValueFrom(this.http.post(`${libraryUrl(libraryId)}/duplicates/keep-all`, { files }));
	}
}
