import { inject } from '@angular/core';
import { ResolveFn } from '@angular/router';
import { LibrariesService } from '@app/services/libraries.service';

export const librarySettingsTitle: ResolveFn<string> = async (route) => {
	const name = await inject(LibrariesService).nameOf(route.paramMap.get('id') ?? '');
	return name === null ? 'Library not found' : `${name} settings`;
};
