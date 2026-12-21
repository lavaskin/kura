import { Routes } from '@angular/router';
import {
	libraryBucketsTitle,
	libraryDuplicatesTitle,
	libraryImportTitle,
	librarySettingsTitle,
	libraryTagsTitle,
	libraryTitle,
	libraryTriageTitle,
	libraryUnreadableTitle,
} from './pages/library/library-title';
import { tagTitle } from './pages/tag/tag-title';

export const routes: Routes = [
	{
		path: '',
		title: 'Libraries',
		loadComponent: () => import('./pages/libraries/libraries.page').then((m) => m.LibrariesPage),
	},
	{
		path: 'libraries/:id/settings',
		title: librarySettingsTitle,
		loadComponent: () => import('./pages/library-settings/library-settings.page').then((m) => m.LibrarySettingsPage),
	},
	{
		path: 'libraries/:id/unreadable',
		title: libraryUnreadableTitle,
		loadComponent: () => import('./pages/unreadable-files/unreadable-files.page').then((m) => m.UnreadableFilesPage),
	},
	{
		path: 'libraries/:id/duplicates',
		title: libraryDuplicatesTitle,
		loadComponent: () => import('./pages/duplicates/duplicates.page').then((m) => m.DuplicatesPage),
	},
	{
		path: 'libraries/:id/tags',
		title: libraryTagsTitle,
		loadComponent: () => import('./pages/tags/tags.page').then((m) => m.TagsPage),
	},
	{
		path: 'libraries/:id/import',
		title: libraryImportTitle,
		loadComponent: () => import('./pages/folder-import/folder-import.page').then((m) => m.FolderImportPage),
	},
	{
		path: 'libraries/:id/triage',
		title: libraryTriageTitle,
		loadComponent: () => import('./pages/triage/triage.page').then((m) => m.TriagePage),
	},
	{
		path: 'libraries/:id/buckets',
		title: libraryBucketsTitle,
		loadComponent: () => import('./pages/buckets/buckets.page').then((m) => m.BucketsPage),
	},
	{
		path: 'libraries/:id/tags/:tagId',
		title: tagTitle,
		loadComponent: () => import('./pages/tag/tag.page').then((m) => m.TagPage),
	},
	{
		path: 'libraries/:id',
		title: libraryTitle,
		loadComponent: () => import('./pages/library/library.page').then((m) => m.LibraryPage),
		children: [
			{
				path: 'images/:imageId',
				loadComponent: () => import('./pages/image/image.page').then((m) => m.ImagePage),
			},
		],
	},
	{
		path: '**',
		title: 'Page not found',
		loadComponent: () => import('./pages/not-found/not-found.page').then((m) => m.NotFoundPage),
	},
];
