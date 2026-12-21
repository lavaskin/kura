import { inject } from '@angular/core';
import { ResolveFn } from '@angular/router';
import { LibrariesService } from '@app/services/libraries.service';

function titleFrom(page: (name: string) => string): ResolveFn<string> {
	return async (route) => {
		const name = await inject(LibrariesService).nameOf(route.paramMap.get('id') ?? '');
		return name === null ? 'Library not found' : page(name);
	};
}

export const libraryTitle = titleFrom((name) => name);

export const librarySettingsTitle = titleFrom((name) => `${name} settings`);

export const libraryTagsTitle = titleFrom((name) => `${name} tags`);

export const libraryUnreadableTitle = titleFrom((name) => `${name} unreadable files`);

export const libraryDuplicatesTitle = titleFrom((name) => `${name} duplicates`);

export const libraryImportTitle = titleFrom((name) => `Import ${name}'s folders`);

export const libraryTriageTitle = titleFrom((name) => `Triage ${name}`);

export const libraryBucketsTitle = titleFrom((name) => `Sort ${name} into buckets`);
