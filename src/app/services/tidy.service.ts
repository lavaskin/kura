import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { TidySummary } from '@app/models/tidy';
import { libraryUrl } from '@app/shared/api';
import { firstValueFrom } from 'rxjs';

@Injectable({ providedIn: 'root' })
export class TidyService {
	private readonly http = inject(HttpClient);

	summary(libraryId: string): Promise<TidySummary> {
		return firstValueFrom(this.http.get<TidySummary>(`${libraryUrl(libraryId)}/tidy`));
	}

	async tidy(libraryId: string): Promise<void> {
		await firstValueFrom(this.http.post(`${libraryUrl(libraryId)}/tidy`, null));
	}

	async undo(libraryId: string): Promise<void> {
		await firstValueFrom(this.http.post(`${libraryUrl(libraryId)}/tidy/undo`, null));
	}
}
