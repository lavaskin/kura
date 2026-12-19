import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Preset } from '@app/models/preset';
import { libraryUrl } from '@app/shared/api';
import { firstValueFrom } from 'rxjs';

@Injectable({ providedIn: 'root' })
export class PresetsService {
	private readonly http = inject(HttpClient);

	list(libraryId: string): Promise<Preset[]> {
		return firstValueFrom(this.http.get<Preset[]>(`${libraryUrl(libraryId)}/presets`));
	}

	set(libraryId: string, key: number, name: string): Promise<Preset[]> {
		return firstValueFrom(this.http.put<Preset[]>(`${libraryUrl(libraryId)}/presets/${key}`, { name }));
	}

	remove(libraryId: string, key: number): Promise<Preset[]> {
		return firstValueFrom(this.http.delete<Preset[]>(`${libraryUrl(libraryId)}/presets/${key}`));
	}
}
