import { Route, Routes } from '@angular/router';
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
import { onOtherDevice, onThisPc } from './shared/sign-in';

function onThisPcOnly(route: Route): Route[] {
	return [
		{ ...route, canMatch: [onThisPc] },
		{ path: route.path, title: route.title, loadComponent: () => import('./pages/pc-only/pc-only.page').then((m) => m.PcOnlyPage) },
	];
}

export const routes: Routes = [
	{
		path: 'sign-in',
		title: 'Sign in',
		canActivate: [onOtherDevice],
		loadComponent: () => import('./pages/sign-in/sign-in.page').then((m) => m.SignInPage),
	},
	{
		path: '',
		title: 'Libraries',
		loadComponent: () => import('./pages/libraries/libraries.page').then((m) => m.LibrariesPage),
	},
	...onThisPcOnly({
		path: 'libraries/:id/settings',
		title: librarySettingsTitle,
		loadComponent: () => import('./pages/library-settings/library-settings.page').then((m) => m.LibrarySettingsPage),
	}),
	...onThisPcOnly({
		path: 'libraries/:id/unreadable',
		title: libraryUnreadableTitle,
		loadComponent: () => import('./pages/unreadable-files/unreadable-files.page').then((m) => m.UnreadableFilesPage),
	}),
	...onThisPcOnly({
		path: 'libraries/:id/duplicates',
		title: libraryDuplicatesTitle,
		loadComponent: () => import('./pages/duplicates/duplicates.page').then((m) => m.DuplicatesPage),
	}),
	...onThisPcOnly({
		path: 'libraries/:id/tags',
		title: libraryTagsTitle,
		loadComponent: () => import('./pages/tags/tags.page').then((m) => m.TagsPage),
	}),
	...onThisPcOnly({
		path: 'libraries/:id/import',
		title: libraryImportTitle,
		loadComponent: () => import('./pages/folder-import/folder-import.page').then((m) => m.FolderImportPage),
	}),
	...onThisPcOnly({
		path: 'libraries/:id/triage',
		title: libraryTriageTitle,
		loadComponent: () => import('./pages/triage/triage.page').then((m) => m.TriagePage),
	}),
	...onThisPcOnly({
		path: 'libraries/:id/buckets',
		title: libraryBucketsTitle,
		loadComponent: () => import('./pages/buckets/buckets.page').then((m) => m.BucketsPage),
	}),
	...onThisPcOnly({
		path: 'libraries/:id/tags/:tagId',
		title: tagTitle,
		loadComponent: () => import('./pages/tag/tag.page').then((m) => m.TagPage),
	}),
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
