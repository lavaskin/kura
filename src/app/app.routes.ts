import { Routes } from '@angular/router';
import { librarySettingsTitle } from './pages/library-settings/library-settings-title';
import { libraryTitle } from './pages/library/library-title';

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
		path: 'libraries/:id',
		title: libraryTitle,
		loadComponent: () => import('./pages/library/library.page').then((m) => m.LibraryPage),
	},
	{
		path: '**',
		title: 'Page not found',
		loadComponent: () => import('./pages/not-found/not-found.page').then((m) => m.NotFoundPage),
	},
];
