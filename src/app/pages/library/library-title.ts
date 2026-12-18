import { inject } from '@angular/core';
import { ResolveFn } from '@angular/router';
import { LibrariesService } from '@app/services/libraries.service';

export const libraryTitle: ResolveFn<string> = async (route) =>
	(await inject(LibrariesService).nameOf(route.paramMap.get('id') ?? '')) ?? 'Library not found';
