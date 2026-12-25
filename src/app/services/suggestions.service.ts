import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { AcceptedSuggestions, ImageSuggestions, SuggestionChoice, UndoneSuggestions, UndoSuggestions } from '@app/models/suggestion';
import { libraryUrl } from '@app/shared/api';
import { firstValueFrom } from 'rxjs';

@Injectable({ providedIn: 'root' })
export class SuggestionsService {
	private readonly http = inject(HttpClient);

	ofImage(libraryId: string, imageId: number): Promise<ImageSuggestions> {
		return firstValueFrom(this.http.get<ImageSuggestions>(`${libraryUrl(libraryId)}/images/${imageId}/suggestions`));
	}

	async lookUp(libraryId: string): Promise<void> {
		await firstValueFrom(this.http.post(`${libraryUrl(libraryId)}/suggestions/look-up`, null));
	}

	accept(libraryId: string, imageId: number, choice: SuggestionChoice): Promise<AcceptedSuggestions> {
		return firstValueFrom(this.http.post<AcceptedSuggestions>(`${libraryUrl(libraryId)}/images/${imageId}/suggestions/accept`, choice));
	}

	undo(libraryId: string, imageId: number, choice: UndoSuggestions): Promise<UndoneSuggestions> {
		return firstValueFrom(this.http.post<UndoneSuggestions>(`${libraryUrl(libraryId)}/images/${imageId}/suggestions/undo`, choice));
	}

	dismiss(libraryId: string, imageId: number, choice: SuggestionChoice, dismissed: boolean): Promise<ImageSuggestions> {
		return firstValueFrom(
			this.http.post<ImageSuggestions>(`${libraryUrl(libraryId)}/images/${imageId}/suggestions/dismiss`, { ...choice, dismissed }),
		);
	}
}
