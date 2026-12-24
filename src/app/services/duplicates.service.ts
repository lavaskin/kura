import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Duplicate, KeptFiles, KeptSimilar, SimilarPair } from '@app/models/duplicate';
import { libraryUrl } from '@app/shared/api';
import { firstValueFrom } from 'rxjs';

@Injectable({ providedIn: 'root' })
export class DuplicatesService {
	private readonly http = inject(HttpClient);

	list(libraryId: string): Promise<Duplicate[]> {
		return firstValueFrom(this.http.get<Duplicate[]>(`${libraryUrl(libraryId)}/duplicates`));
	}

	keep(libraryId: string, files: number[], others: number[]): Promise<KeptFiles> {
		return firstValueFrom(this.http.post<KeptFiles>(`${libraryUrl(libraryId)}/duplicates/keep`, { files, others }));
	}

	async keepAll(libraryId: string, files: number[]): Promise<void> {
		await firstValueFrom(this.http.post(`${libraryUrl(libraryId)}/duplicates/keep-all`, { files }));
	}

	similar(libraryId: string): Promise<SimilarPair[]> {
		return firstValueFrom(this.http.get<SimilarPair[]>(`${libraryUrl(libraryId)}/similar`));
	}

	keepSimilar(libraryId: string, keep: number, deleting: number): Promise<KeptSimilar> {
		return firstValueFrom(this.http.post<KeptSimilar>(`${libraryUrl(libraryId)}/similar/keep`, { keep, delete: deleting }));
	}

	async notDuplicates(libraryId: string, images: number[]): Promise<void> {
		await firstValueFrom(this.http.post(`${libraryUrl(libraryId)}/similar/not-duplicates`, { images }));
	}
}
